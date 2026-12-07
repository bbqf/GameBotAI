using System;
using System.Collections.Generic;
using System.Linq;
using GameBot.Domain.Commands.SelfReschedule;
using GameBot.Domain.Parameters;
using GameBot.Domain.Queues;
using GameBot.Domain.QueueTemplates;

namespace GameBot.Service.Services.QueueExecution;

/// <summary>One saved item that the restore did not use, and why (feature 226).</summary>
/// <param name="Item">What the item is: <c>entry state</c>, <c>booking</c>, <c>live schedule</c>, or <c>run-next request</c>.</param>
/// <param name="Id">The key, the booking ID, or the sequence ID of the item.</param>
/// <param name="Reason">The reason in short words.</param>
internal sealed record ResumeDropped(string Item, string Id, string Reason);

/// <summary>The result of a restore of a saved state (feature 226).</summary>
/// <param name="RestoredEntryKeys">The keys of the entry states that the restore used.</param>
/// <param name="RestoredBookings">The number of bookings that the restore put back in the registers.</param>
/// <param name="Dropped">The items that the restore did not use.</param>
internal sealed record ResumeRestoreResult(
  IReadOnlyList<string> RestoredEntryKeys,
  int RestoredBookings,
  IReadOnlyList<ResumeDropped> Dropped);

/// <summary>
/// Converts the schedule state of a run to a <see cref="QueueResumeState"/> and back (feature 226).
/// </summary>
internal static class QueueResumeStateMapper {
  /// <summary>
  /// Takes the state of a run. A booking that the loop fires now (in flight) goes back in its register, at the first
  /// place. An item of an at-queue-start hold is not saved, because the at-queue-start pass runs again at a resume.
  /// </summary>
  public static QueueResumeState Capture(
      string queueId,
      string templateId,
      QueueRunSchedule schedule,
      QueueRunHandle handle,
      DateTimeOffset now) {
    ArgumentNullException.ThrowIfNull(schedule);
    ArgumentNullException.ThrowIfNull(handle);
    var inFlight = handle.SnapshotInFlight();

    // Timer: one booking for each sequence. A booking in the register is newer than the one in flight.
    var timers = handle.SnapshotPendingTimerFirings();
    var timerBookings = InFlightFirings(inFlight, InFlightKind.Timer)
      .Where(f => !timers.Any(t => string.Equals(t.SequenceId, f.SequenceId, StringComparison.Ordinal)))
      .Concat(timers)
      .Select(ToBooking)
      .ToList();

    var oncePerRun = InFlightFirings(inFlight, InFlightKind.OncePerRun).Concat(handle.PendingOncePerRun.ToArray()).Select(ToBooking).ToList();
    var nextCycle = InFlightFirings(inFlight, InFlightKind.NextCycleStart)
      .Concat(handle.PendingNextCycleStart.ToArray())
      .Where(f => !f.Id.StartsWith(QueueRunHandle.AtQueueStartHoldIdPrefix, StringComparison.Ordinal))
      .Select(ToBooking)
      .ToList();
    var everyStep = handle.EveryStepInjections.Values.OrderBy(f => f.SequenceId, StringComparer.Ordinal).Select(ToBooking).ToList();

    var live = handle.PendingLiveSchedules.ToArray()
      .Select(kv => new ResumeLiveSchedule { SequenceId = kv.Key, FireAt = kv.Value })
      .ToList();
    foreach (var item in inFlight.Where(i => i.Kind == InFlightKind.LiveSchedule && i.LiveSequenceId is not null && i.LiveFireAt is not null)) {
      if (live.Any(l => string.Equals(l.SequenceId, item.LiveSequenceId, StringComparison.Ordinal))) continue;
      live.Insert(0, new ResumeLiveSchedule { SequenceId = item.LiveSequenceId!, FireAt = item.LiveFireAt!.Value });
    }

    var runNextRegister = handle.SnapshotRunNext();
    var runNext = inFlight.Where(i => i.Kind == InFlightKind.RunNext && i.RunNext is not null)
      .Select(i => i.RunNext!)
      .Where(r => !runNextRegister.Any(x => string.Equals(x.EntryId, r.EntryId, StringComparison.Ordinal)))
      .Concat(runNextRegister)
      .Select(r => new ResumeRunNext { EntryId = r.EntryId, SequenceId = r.SequenceId, RequestedAt = r.RequestedAt })
      .ToList();

    return new QueueResumeState {
      QueueId = queueId,
      TemplateId = templateId,
      SavedAt = now,
      RunStartedAt = schedule.RunStartedAt,
      OncePerRunPassDone = schedule.OncePerRunPassDone,
      Entries = schedule.CaptureEntryStates(),
      TimerFirings = timerBookings,
      OncePerRunFirings = oncePerRun,
      NextCycleStartFirings = nextCycle,
      EveryStepInjections = everyStep,
      LiveSchedules = live,
      RunNextRequests = runNext
    };
  }

  /// <summary>
  /// Puts a saved state into a new schedule and a new handle. The rules are in <c>data-model.md</c> of feature 226.
  /// The method does not raise a change event of the schedule or of the handle for the registers that it fills, so
  /// the caller makes the writer after it.
  /// </summary>
  /// <param name="state">The saved state.</param>
  /// <param name="schedule">The new schedule. It has the saved run start time.</param>
  /// <param name="handle">The new handle.</param>
  /// <param name="entryScope">Makes the parameter scope of a template entry.</param>
  /// <param name="queueScope">The parameter scope of the queue.</param>
  public static ResumeRestoreResult Restore(
      QueueResumeState state,
      QueueRunSchedule schedule,
      QueueRunHandle handle,
      Func<QueueTemplateEntry, ParameterScope> entryScope,
      ParameterScope queueScope) {
    ArgumentNullException.ThrowIfNull(state);
    ArgumentNullException.ThrowIfNull(schedule);
    ArgumentNullException.ThrowIfNull(handle);
    ArgumentNullException.ThrowIfNull(entryScope);
    ArgumentNullException.ThrowIfNull(queueScope);

    var dropped = new List<ResumeDropped>();
    var (restoredKeys, droppedKeys) = schedule.RestoreEntryStates(state.Entries);
    foreach (var (key, reason) in droppedKeys) dropped.Add(new ResumeDropped("entry state", key, reason));
    if (state.OncePerRunPassDone) schedule.RestoreOncePerRunPassDone(true);

    var bookings = 0;

    ParameterScope? ScopeOf(ResumeBooking booking) {
      if (booking.EntryKey is null) return queueScope;
      if (schedule.TryGetEntry(booking.EntryKey, out var entry, out _)) return entryScope(entry);
      dropped.Add(new ResumeDropped("booking", booking.Id, "the entry of the booking is not in the template"));
      return null;
    }

    SelfRescheduleEntry? ToEntry(ResumeBooking booking) {
      if (!Enum.TryParse<SelfRescheduleOption>(booking.Option, ignoreCase: true, out var option)) {
        dropped.Add(new ResumeDropped("booking", booking.Id, "the option of the booking is not known"));
        return null;
      }
      if (option == SelfRescheduleOption.Timer && booking.FireAt is null) {
        dropped.Add(new ResumeDropped("booking", booking.Id, "a Timer booking has no fire time"));
        return null;
      }
      var scope = ScopeOf(booking);
      if (scope is null) return null;
      SmartPostponement? postponement = null;
      if (booking.Postponement is { } p && Enum.TryParse<SmartTargetKind>(p.TargetKind, ignoreCase: true, out var kind)) {
        postponement = new SmartPostponement(p.RequestedAt, p.TargetSequenceId, kind);
      }
      // A restored booking has no run ID: it is not a booking of the new run (the rule of RearmTimerFiring).
      return new SelfRescheduleEntry(booking.Id, booking.SequenceId, option, booking.FireAt, scope, null, postponement);
    }

    foreach (var booking in state.TimerFirings) {
      if (ToEntry(booking) is not { } entry) continue;
      handle.AddTimerFiring(entry);
      bookings++;
    }
    foreach (var booking in state.OncePerRunFirings) {
      if (ToEntry(booking) is not { } entry) continue;
      handle.PendingOncePerRun.Enqueue(entry);
      bookings++;
    }
    foreach (var booking in state.NextCycleStartFirings) {
      if (booking.Id.StartsWith(QueueRunHandle.AtQueueStartHoldIdPrefix, StringComparison.Ordinal)) {
        dropped.Add(new ResumeDropped("booking", booking.Id, "the at-queue-start pass runs again"));
        continue;
      }
      if (ToEntry(booking) is not { } entry) continue;
      handle.PendingNextCycleStart.Enqueue(entry);
      bookings++;
    }
    foreach (var booking in state.EveryStepInjections) {
      if (ToEntry(booking) is not { } entry) continue;
      handle.EveryStepInjections[entry.SequenceId] = entry;
      bookings++;
    }
    foreach (var live in state.LiveSchedules) {
      handle.PendingLiveSchedules[live.SequenceId] = live.FireAt;
      bookings++;
    }
    foreach (var request in state.RunNextRequests) {
      if (!schedule.Plan.TryGetByKey(request.EntryId, out var entry)) {
        dropped.Add(new ResumeDropped("run-next request", request.EntryId, "the entry is not in the template"));
        continue;
      }
      if (handle.TryAddRunNext(new PendingRunNext(request.EntryId, request.SequenceId, entryScope(entry), request.RequestedAt))) bookings++;
    }

    return new ResumeRestoreResult(restoredKeys, bookings, dropped);
  }

  private static IEnumerable<SelfRescheduleEntry> InFlightFirings(IReadOnlyList<InFlightBooking> inFlight, InFlightKind kind) =>
    inFlight.Where(i => i.Kind == kind && i.Firing is not null).Select(i => i.Firing!);

  private static ResumeBooking ToBooking(SelfRescheduleEntry entry) => new() {
    Id = entry.Id,
    SequenceId = entry.SequenceId,
    Option = entry.Option.ToString(),
    FireAt = entry.FireAt,
    EntryKey = entry.Scope?.EntryKey,
    Postponement = entry.Postponement is { } p
      ? new ResumePostponement { RequestedAt = p.RequestedAt, TargetSequenceId = p.TargetSequenceId, TargetKind = p.TargetKind.ToString() }
      : null
  };
}
