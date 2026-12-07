using System;
using System.Collections.Generic;
using System.Globalization;
using GameBot.Domain.Commands.SelfReschedule;
using GameBot.Domain.Queues;
using GameBot.Domain.Parameters;
using Microsoft.Extensions.Logging;

namespace GameBot.Service.Services.QueueExecution;

/// <summary>
/// Default <see cref="ISelfRescheduleCoordinator"/> (feature 065). Looks up the active run via the
/// <see cref="IQueueRunRegistry"/> and injects one ephemeral <see cref="SelfRescheduleEntry"/> into
/// the register matching the chosen option. The entry keeps the parameter scope of the run that
/// makes the booking (feature 116). When the booking fires, the run loop uses the current values of the template entry
/// of that scope, when the entry is in the run plan. The kept scope is the fallback (feature 196). All wall-clock reads go through the injected
/// <see cref="TimeProvider"/> so timing is deterministic under test.
/// </summary>
internal sealed class SelfRescheduleCoordinator : ISelfRescheduleCoordinator {
  private readonly IQueueRunRegistry _registry;
  private readonly TimeProvider _timeProvider;
  private readonly ILogger? _logger;

  public SelfRescheduleCoordinator(
    IQueueRunRegistry registry,
    TimeProvider? timeProvider = null,
    ILogger<SelfRescheduleCoordinator>? logger = null) {
    _registry = registry;
    _timeProvider = timeProvider ?? TimeProvider.System;
    _logger = logger;
  }

  public SelfRescheduleResult ScheduleSelf(
    string queueId,
    string sequenceId,
    SelfRescheduleOption option,
    TimeOnly? timerTimeOfDay,
    TimeSpan? timerRelativeOffset,
    ParameterScope? scope = null,
    SelfRescheduleKeep keep = SelfRescheduleKeep.None,
    string? runId = null,
    SmartSchedulingRequest? smartScheduling = null) {
    var entryId = Guid.NewGuid().ToString("n");

    if (!_registry.TryGet(queueId, out var handle)) {
      // Race: the run ended between dispatch and here. Treated as a logged no-op (data-model §5).
      return new SelfRescheduleResult(SelfRescheduleOutcome.NotRunning, entryId, option, null, "run not active");
    }

    switch (option) {
      case SelfRescheduleOption.OncePerRun: {
        var entry = new SelfRescheduleEntry(entryId, sequenceId, option, null, scope);
        handle.PendingOncePerRun.Enqueue(entry);
        handle.NotifyChanged();
        return new SelfRescheduleResult(SelfRescheduleOutcome.Scheduled, entryId, option, null, "this cycle");
      }

      case SelfRescheduleOption.EveryStep: {
        // Idempotent per sequence: re-registering the same sequence does not stack (loop-safe, FR-008).
        var entry = new SelfRescheduleEntry(entryId, sequenceId, option, null, scope);
        handle.EveryStepInjections[sequenceId] = entry;
        handle.NotifyChanged();
        return new SelfRescheduleResult(SelfRescheduleOutcome.Scheduled, entryId, option, null, "after every step");
      }

      case SelfRescheduleOption.AtQueueStart: {
        var entry = new SelfRescheduleEntry(entryId, sequenceId, option, null, scope);
        if (handle.CycleExecution) {
          handle.PendingNextCycleStart.Enqueue(entry);
          handle.NotifyChanged();
          return new SelfRescheduleResult(SelfRescheduleOutcome.Scheduled, entryId, option, null, "next cycle");
        }
        // Non-cycling fallback: fire at the next iteration boundary, i.e. the once-per-run drain.
        handle.PendingOncePerRun.Enqueue(entry);
        handle.NotifyChanged();
        return new SelfRescheduleResult(SelfRescheduleOutcome.Scheduled, entryId, option, null, "next iteration boundary");
      }

      case SelfRescheduleOption.Timer: {
        var requestedAt = ResolveTimerFireAt(timerTimeOfDay, timerRelativeOffset);
        // Feature 189: with a request, the booking can move to a pending firing of a different sequence.
        var decision = smartScheduling is null
          ? new SmartSchedulingDecision(requestedAt, null)
          : SmartSchedulingRule.Resolve(
              requestedAt,
              TimeSpan.FromMinutes(smartScheduling.WindowMinutes),
              CollectSmartCandidates(handle, sequenceId));
        var fireAt = decision.BookedAt;
        var target = decision.Target;
        var postponement = target is null ? null : new SmartPostponement(requestedAt, target.SequenceId, target.Kind);
        var entry = new SelfRescheduleEntry(entryId, sequenceId, option, fireAt, scope, runId, postponement);
        var booking = handle.AddTimerFiring(entry, keep == SelfRescheduleKeep.Earliest);
        var timing = fireAt.ToString("u", CultureInfo.InvariantCulture);
        DateTimeOffset? postponedFrom = target is null ? null : requestedAt;
        if (booking.Kind == TimerBookingKind.KeptPending && booking.PendingFireAt is { } pendingAt) {
          // Feature 125: a losing booking is a normal event. The step is a success.
          if (_logger is not null) {
            SelfRescheduleLog.KeptPending(_logger, sequenceId, pendingAt, fireAt);
          }
          return new SelfRescheduleResult(
            SelfRescheduleOutcome.Scheduled, entryId, option, fireAt, timing,
            KeptPending: true, PendingFireAt: pendingAt, RequestedAt: postponedFrom, SmartTarget: target);
        }
        if (target is not null && _logger is not null) {
          SelfRescheduleLog.Postponed(_logger, sequenceId, requestedAt, fireAt, target.SequenceId, smartScheduling!.WindowMinutes);
        }
        return new SelfRescheduleResult(
          SelfRescheduleOutcome.Scheduled, entryId, option, fireAt, timing, RequestedAt: postponedFrom, SmartTarget: target);
      }

      default:
        throw new ArgumentOutOfRangeException(nameof(option), option, "Unknown self-reschedule option.");
    }
  }

  public SelfRescheduleCancelResult CancelSelf(string queueId, string sequenceId) {
    if (!_registry.TryGet(queueId, out var handle)) {
      return new SelfRescheduleCancelResult(SelfRescheduleCancelOutcome.NotRunning, 0);
    }

    var removed = handle.RemovePendingBookings(sequenceId);
    return removed > 0
      ? new SelfRescheduleCancelResult(SelfRescheduleCancelOutcome.Cancelled, removed)
      : new SelfRescheduleCancelResult(SelfRescheduleCancelOutcome.NothingPending, 0);
  }

  /// <summary>
  /// Collects the pending firings of the run that can be a smart scheduling target (feature 189), in this order: the
  /// pending Timer bookings, the template Timer entries and the armed daily retries, and the pending live schedules.
  /// It removes each firing of <paramref name="sequenceId"/>, because the booking replaces its own firings.
  /// </summary>
  private List<SmartCandidate> CollectSmartCandidates(QueueRunHandle handle, string sequenceId) {
    var candidates = new List<SmartCandidate>();
    foreach (var firing in handle.SnapshotPendingTimerFirings()) {
      if (firing.FireAt is { } fireAt) {
        candidates.Add(new SmartCandidate(fireAt, firing.SequenceId, SmartTargetKind.SelfReschedule));
      }
    }
    if (handle.Schedule is { } schedule) {
      candidates.AddRange(schedule.SnapshotTimedEntryDueTimes(_timeProvider.GetLocalNow()));
    }
    foreach (var live in handle.PendingLiveSchedules) {
      candidates.Add(new SmartCandidate(live.Value, live.Key, SmartTargetKind.LiveSchedule));
    }
    candidates.RemoveAll(c => string.Equals(c.SequenceId, sequenceId, StringComparison.Ordinal));
    return candidates;
  }

  /// <summary>
  /// Resolves a Timer option to an absolute fire instant. A relative offset resolves to
  /// <c>now + offset</c>. A time of day resolves to its next occurrence on the local clock: today
  /// when it is later than the local time now, else the next day (feature 109, issue #227). The
  /// offset is the offset of the local time zone for that date and time.
  /// </summary>
  public DateTimeOffset ResolveTimerFireAt(TimeOnly? timeOfDay, TimeSpan? relativeOffset) {
    var now = _timeProvider.GetLocalNow();
    if (relativeOffset is { } offset) {
      return now + offset;
    }
    if (timeOfDay is { } tod) {
      return NextOccurrence(now, tod, _timeProvider.LocalTimeZone);
    }
    // Defensive: a Timer with no field should have been rejected by validation; fire next boundary.
    return now;
  }

  /// <summary>
  /// Gives the next occurrence of <paramref name="tod"/> after <paramref name="now"/> on the local
  /// clock of <paramref name="zone"/>. A time of day that is equal to or earlier than the local time
  /// now gives the next day. A booking for "now" makes the sequence run again immediately.
  /// </summary>
  private static DateTimeOffset NextOccurrence(DateTimeOffset now, TimeOnly tod, TimeZoneInfo zone) {
    var localNow = DateTime.SpecifyKind(now.DateTime, DateTimeKind.Unspecified);
    var local = DateOnly.FromDateTime(localNow).ToDateTime(tod, DateTimeKind.Unspecified);
    if (local <= localNow) {
      local = local.AddDays(1);
    }
    return new DateTimeOffset(local, zone.GetUtcOffset(local));
  }
}

internal static partial class SelfRescheduleLog {
  [LoggerMessage(EventId = 1161, Level = LogLevel.Information, Message = "Sequence {SequenceId} kept its pending booking for {PendingFireAt:u}; the new booking for {NewFireAt:u} is dropped (keep earliest)")]
  public static partial void KeptPending(ILogger logger, string SequenceId, DateTimeOffset PendingFireAt, DateTimeOffset NewFireAt);

  [LoggerMessage(EventId = 1162, Level = LogLevel.Information, Message = "Sequence {SequenceId} booking moved from {RequestedAt:u} to {BookedAt:u}, the firing of {TargetSequenceId} (smart scheduling, window {WindowMinutes} min)")]
  public static partial void Postponed(ILogger logger, string SequenceId, DateTimeOffset RequestedAt, DateTimeOffset BookedAt, string TargetSequenceId, int WindowMinutes);
}
