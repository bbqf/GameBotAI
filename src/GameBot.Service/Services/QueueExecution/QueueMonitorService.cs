using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GameBot.Domain.Commands;
using GameBot.Domain.Logging;
using GameBot.Domain.Queues;
using GameBot.Domain.QueueTemplates;
using GameBot.Service.Services.ExecutionLog;

namespace GameBot.Service.Services.QueueExecution;

/// <summary>
/// Pure projection of a queue's live run plan for the monitor panel. Reads the active
/// <see cref="QueueRunHandle"/> (via <see cref="IQueueRunRegistry"/>) and — for a running queue — the
/// <see cref="QueueRunSchedule"/> that run publishes, folding them with the current local wall-clock
/// into an ordered now/up-next snapshot. When the queue is not running it instead surfaces the
/// best-effort last finalized run outcome from the execution log. No side effects.
///
/// Projecting from the run's own schedule state (rather than re-deriving a plan from the linked
/// <see cref="QueueTemplate"/>) is deliberate: work the run has already consumed — finished
/// once-per-run steps, spent one-shot relative timers, time-of-day timers that fired today — must not
/// be listed as upcoming, and the projection must agree with the resume time an idle pause reports.
/// </summary>
internal sealed class QueueMonitorService : IQueueMonitorService {
  private readonly IQueueRunRegistry _registry;
  private readonly IQueueRepository _queues;
  private readonly IQueueTemplateRepository _templates;
  private readonly ISequenceRepository _sequences;
  private readonly IExecutionLogService _log;
  private readonly TimeProvider _timeProvider;

  public QueueMonitorService(
    IQueueRunRegistry registry,
    IQueueRepository queues,
    IQueueTemplateRepository templates,
    ISequenceRepository sequences,
    IExecutionLogService log,
    TimeProvider? timeProvider = null) {
    _registry = registry;
    _queues = queues;
    _templates = templates;
    _sequences = sequences;
    _log = log;
    _timeProvider = timeProvider ?? TimeProvider.System;
  }

  public async Task<QueueMonitorSnapshot> BuildAsync(string queueId, CancellationToken ct = default) {
    var queue = await _queues.GetAsync(queueId).ConfigureAwait(false);
    var name = queue?.Name ?? string.Empty;
    // Feature 189: the settings of the stored queue, also while it runs (each booking reads them there).
    var smart = new QueueMonitorSmartScheduling(
      queue?.SmartScheduling ?? false,
      queue?.SmartSchedulingWindowMinutes ?? SmartSchedulingLimits.DefaultWindowMinutes);

    // Not running → 200 envelope with best-effort last outcome (the endpoint maps a missing queue to 404).
    if (!_registry.TryGet(queueId, out var handle)) {
      var lastOutcome = await BuildLastOutcomeAsync(queueId, ct).ConfigureAwait(false);
      return new QueueMonitorSnapshot(
        queueId, name, Running: false, CycleExecution: queue?.CycleExecution ?? false,
        RunStartedAt: null, Current: null, Upcoming: Array.Empty<QueueMonitorItem>(),
        NothingScheduled: false, LastOutcome: lastOutcome, DeviceSerial: null, SmartScheduling: smart);
    }

    var template = string.IsNullOrEmpty(queue?.LinkedTemplateId)
      ? null
      : await _templates.GetAsync(queue!.LinkedTemplateId).ConfigureAwait(false);
    var names = await ResolveSequenceNamesAsync().ConfigureAwait(false);
    var now = _timeProvider.GetLocalNow();
    var cycling = handle.CycleExecution;

    // The run publishes its own schedule state (entry snapshot + already-consumed work) on the handle;
    // projecting from that — rather than re-deriving an idealized plan from the template — is what
    // keeps "up next" honest about steps this run has already finished. The template fallback covers
    // only the brief window before the run loop assigns it (nothing consumed yet).
    // Feature 239: before the run sets its start time, the current time is the anchor, so no relative timer shows as due.
    var schedule = handle.Schedule
      ?? new QueueRunSchedule(
        QueueRunPlan.Build(template?.Entries ?? Enumerable.Empty<QueueTemplateEntry>(), 0),
        handle.RunStartedAt == default ? now : handle.RunStartedAt, cycling);

    var current = BuildCurrent(handle, schedule, names, cycling);
    var (upcoming, hasDueWork) = QueueUpcomingBuilder.Build(handle, schedule, names, now, cycling, current);

    // Feature 184: the state of each entry, read by the same class as the run-next call. Before the run loop
    // publishes its schedule (the fallback above), no entry has a state.
    var entryStates = handle.Schedule is null
      ? new Dictionary<string, string>(StringComparer.Ordinal)
      : QueueEntryStateReader.ReadAll(handle, handle.Schedule, now);

    // NothingScheduled (FR-011): running with nothing left to do of ANY kind. Derived from the
    // projection itself so the banner can never contradict the list next to it — a live-scheduled-only
    // run still has an upcoming item and so must NOT read as "nothing scheduled".
    var nothingScheduled = current is null && upcoming.Count == 0;

    return new QueueMonitorSnapshot(
      // The run sets RunStartedAt after it binds its session. Before that, the handle has the default value,
      // which is not a start time. The monitor then sends null.
      queueId, name, Running: true, CycleExecution: cycling,
      RunStartedAt: handle.RunStartedAt == default ? null : handle.RunStartedAt,
      Current: current, Upcoming: upcoming, NothingScheduled: nothingScheduled, LastOutcome: null,
      // Feature 079 (FR-018): the device this run holds, taken from its own handle so concurrent runs
      // never report one another's emulator. Falls back to the queue's bound serial for a handle
      // built before the run assigned it (and in tests that hand-build one).
      DeviceSerial: string.IsNullOrWhiteSpace(handle.DeviceSerial) ? queue?.EmulatorSerial : handle.DeviceSerial,
      EntryStates: entryStates,
      SmartScheduling: smart,
      HasDueWork: hasDueWork,
      SessionId: handle.SessionId,
      DeviceLiveness: handle.Liveness.Snapshot().MarkState);
  }

  // ── Current ("now") ────────────────────────────────────────────────────────────────────────

  private static QueueMonitorItem? BuildCurrent(
    QueueRunHandle handle, QueueRunSchedule schedule, IReadOnlyDictionary<string, string> names, bool cycling) {
    var sequenceId = handle.CurrentSequenceId;
    if (string.IsNullOrEmpty(sequenceId)) {
      // Idle-pause (feature 073): no sequence is executing, but the run is intentionally backed out
      // waiting for the next firing. Surface a synthetic "Idle Pause" current item with the resume
      // time so an idle queue never reads as hung. A real CurrentSequenceId always wins (above);
      // by invariant it is null while idle-paused.
      if (handle.IdlePausedUntil is { } resumeAt) {
        return new QueueMonitorItem(
          SequenceId: string.Empty,
          SequenceName: "Idle Pause",
          Stale: false,
          ScheduleKind: ScheduleKind.IdlePause,
          Reason: $"Game paused — resumes at {resumeAt:HH:mm}",
          ExpectedAt: resumeAt,
          RelativeLabel: "paused",
          Repeats: false,
          Order: 0);
      }
      return null;
    }

    // Best-effort schedule kind: the first template entry referencing this sequence, else OncePerRun.
    var entry = schedule.Entries.FirstOrDefault(e => string.Equals(e.SequenceId, sequenceId, StringComparison.Ordinal));
    var kind = entry is null ? ScheduleKind.OncePerRun : QueueUpcomingBuilder.KindFor(entry);
    return QueueUpcomingBuilder.NewItem(sequenceId, names, kind, QueueUpcomingBuilder.ReasonFor(kind, entry), expectedAt: null,
      relativeLabel: "now", repeats: QueueUpcomingBuilder.Repeats(kind, cycling));
  }

  // ── Last outcome (not running) ──────────────────────────────────────────────────────────────

  private async Task<RunOutcome?> BuildLastOutcomeAsync(string queueId, CancellationToken ct) {
    // Feature 228: the standard log has one entry for each queue run, also when the verbose log is off.
    // Runs from before the upgrade have only the verbose entry, so the verbose store is the fallback.
    var standard = await _log.QueryStandardAsync(
      new StandardLogQuery { Kind = StandardLogKinds.Queue, QueueId = queueId, PageSize = 20 }, ct)
      .ConfigureAwait(false);
    var standardLatest = standard.Items.FirstOrDefault(e =>
      !string.Equals(e.Result, StandardLogResults.Running, StringComparison.OrdinalIgnoreCase));
    if (standardLatest is not null) {
      return new RunOutcome(standardLatest.Result, standardLatest.Message ?? string.Empty);
    }

    var page = await _log.QueryAsync(
      new ExecutionLogQuery { ObjectType = "queue", ObjectId = queueId, RootsOnly = true, PageSize = 20 }, ct)
      .ConfigureAwait(false);
    // Default sort is timestamp descending → the first finalized queue-run entry is the latest one.
    var latest = page.Items.FirstOrDefault(e =>
      string.Equals(e.ObjectRef.ObjectType, "queue", StringComparison.OrdinalIgnoreCase)
      && string.Equals(e.ObjectRef.ObjectId, queueId, StringComparison.Ordinal)
      && !string.Equals(e.FinalStatus, "running", StringComparison.OrdinalIgnoreCase));
    return latest is null ? null : new RunOutcome(latest.FinalStatus, latest.Summary);
  }

  // ── Helpers ─────────────────────────────────────────────────────────────────────────────────

  private async Task<IReadOnlyDictionary<string, string>> ResolveSequenceNamesAsync() {
    var all = await _sequences.ListAsync().ConfigureAwait(false);
    return all.ToDictionary(s => s.Id, s => s.Name, StringComparer.Ordinal);
  }
}
