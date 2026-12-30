using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace GameBot.Service.Contracts.Queues {
  /// <summary>
  /// Read-only snapshot of a queue's live run plan for the monitor panel: the sequence running now,
  /// the ordered up-next list, and (when not running) the best-effort last outcome. Serialized
  /// camelCase; <c>scheduleKind</c> as a string enum. Returned by <c>GET {id}/monitor</c>.
  /// </summary>
  internal sealed class QueueMonitorResponse {
    public string QueueId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    /// <summary>Whether a run is currently registered for the queue.</summary>
    public bool Running { get; set; }

    /// <summary>Queue repeats its once-per-run steps each cycle (drives the "repeats" marker).</summary>
    public bool CycleExecution { get; set; }

    /// <summary>Local-clock instant the run loop started (anchor for relative timers); null when not running.</summary>
    public DateTimeOffset? RunStartedAt { get; set; }

    /// <summary>
    /// The emulator serial this run exclusively holds (feature 079); null when not running. Lets the
    /// operator see which device each concurrently running queue is driving.
    /// </summary>
    public string? DeviceSerial { get; set; }

    /// <summary>The sequence executing right now; null when idle or not running.</summary>
    public QueueMonitorItemResponse? Current { get; set; }

    /// <summary>Ordered next items (once-per-run spine → every-step → timed/live/self-reschedule).</summary>
    public Collection<QueueMonitorItemResponse> Upcoming { get; } = new();

    /// <summary>Running but nothing to execute (no template/entries and no pending firings).</summary>
    public bool NothingScheduled { get; set; }

    /// <summary>Best-effort last finalized run outcome when <see cref="Running"/> is false; null otherwise.</summary>
    public RunOutcomeResponse? LastOutcome { get; set; }

    /// <summary>
    /// State of each enabled template entry that has an ID (feature 184): running, queued, scheduled or idle.
    /// Empty when the queue does not run.
    /// </summary>
    public Dictionary<string, string> EntryStates { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// True when the run has work now: a running or prepared sequence, or a due item (feature 239). False for a queue
    /// that does not run. Always present.
    /// </summary>
    public bool HasDueWork { get; set; }

    /// <summary>
    /// The emulator session of the run (feature 239). Null when the queue does not run, when the run has no session, or
    /// when the service does not know the session. Always present.
    /// </summary>
    public string? SessionId { get; set; }

    /// <summary>
    /// The device liveness of the run: live or not_live, with the same values as in the queue list (feature 240). Null
    /// when the queue does not run, when the run has no report, or when the state is unknown. Always present.
    /// </summary>
    public string? DeviceLiveness { get; set; }

    /// <summary>
    /// The smart scheduling settings of the stored queue (feature 189). Present for a running queue and for a
    /// stopped queue.
    /// </summary>
    public QueueMonitorSmartSchedulingResponse SmartScheduling { get; set; } = new();
  }

  /// <summary>The smart scheduling settings of the stored queue, in the monitor response (feature 189).</summary>
  internal sealed class QueueMonitorSmartSchedulingResponse {
    /// <summary>True when the stored queue has smart scheduling on.</summary>
    public bool Enabled { get; set; }

    /// <summary>The window in minutes, from 1 to 120.</summary>
    public int WindowMinutes { get; set; } = GameBot.Domain.Queues.SmartSchedulingLimits.DefaultWindowMinutes;
  }

  /// <summary>A single now/up-next monitor item (camelCase wire shape).</summary>
  internal sealed class QueueMonitorItemResponse {
    public string SequenceId { get; set; } = string.Empty;

    /// <summary>Resolved sequence display name; null when the reference is stale/unresolved.</summary>
    public string? SequenceName { get; set; }

    /// <summary>True when the referenced sequence can no longer be resolved.</summary>
    public bool Stale { get; set; }

    /// <summary>One of AtQueueStart/OncePerRun/EveryStep/BeforeEachRun/TimerTimeOfDay/TimerRelative/LiveSchedule/SelfReschedule.</summary>
    public string ScheduleKind { get; set; } = string.Empty;

    /// <summary>Human-readable schedule reason for display.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>Absolute expected time when known; null for spine steps with no wall-clock time.</summary>
    public DateTimeOffset? ExpectedAt { get; set; }

    /// <summary>Hint when there is no absolute time: now / next / up next / waiting.</summary>
    public string? RelativeLabel { get; set; }

    /// <summary>Item recurs every cycle (cycling queues).</summary>
    public bool Repeats { get; set; }

    /// <summary>Stable position within the list.</summary>
    public int Order { get; set; }

    /// <summary>
    /// The requested time of a self-reschedule firing that smart scheduling postponed (feature 189).
    /// <see cref="ExpectedAt"/> is then the booked time. Absent for all other items.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? RequestedAt { get; set; }
  }

  /// <summary>Best-effort last finalized run outcome for a stopped queue.</summary>
  internal sealed class RunOutcomeResponse {
    public string Status { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
  }
}
