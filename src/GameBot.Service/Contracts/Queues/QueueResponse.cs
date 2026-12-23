using GameBot.Domain.Queues;

namespace GameBot.Service.Contracts.Queues {
  /// <summary>List/summary representation of a queue (config + runtime status snapshot).</summary>
  internal class QueueResponse {
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string EmulatorSerial { get; set; } = string.Empty;
    public bool CycleExecution { get; set; }

    /// <summary>Whether idle-pause is enabled for this queue (feature 073).</summary>
    public bool PauseWhenIdle { get; set; }

    /// <summary>Idle-detection threshold in seconds (default 30).</summary>
    public int IdleThresholdSeconds { get; set; } = 30;

    /// <summary>Optional LDPlayer instance name cold-started before session creation (feature 074); null when unset.</summary>
    public string? EmulatorInstanceName { get; set; }

    /// <summary>Optional LDPlayer instance index for the pre-session cold-start (feature 074); null when unset.</summary>
    public int? EmulatorInstanceIndex { get; set; }

    public QueueExecutionStatus Status { get; set; } = QueueExecutionStatus.Stopped;
    public int EntryCount { get; set; }

    /// <summary>Stable ID of the linked queue template, or null when the queue is unlinked.</summary>
    public string? LinkedTemplateId { get; set; }

    /// <summary>Stable ID of the linked game, or null when the queue is unlinked from a game.</summary>
    public string? LinkedGameId { get; set; }

    /// <summary>Display name of the linked game, resolved at response time; null when unlinked or unresolvable.</summary>
    public string? LinkedGameName { get; set; }

    /// <summary>
    /// The queue's failure policy (feature 087); null when none is configured. Inherited by
    /// <see cref="QueueDetailResponse"/>, so it appears on both the list and the detail response.
    /// </summary>
    public QueueFailurePolicyDto? FailurePolicy { get; set; }

    /// <summary>
    /// The device recovery settings of the queue (feature 121), with the default values filled in; null
    /// when none is configured. Inherited by <see cref="QueueDetailResponse"/>.
    /// </summary>
    public QueueDeviceRecoveryDto? DeviceRecovery { get; set; }

    /// <summary>Whether the queue is started again after a service restart if it was running (feature 098).</summary>
    public bool ResumeOnServiceStart { get; set; }

    /// <summary>
    /// How much the queue tells the operator (feature 120): <c>none</c>, <c>failure</c> or
    /// <c>successAndFailure</c>. The value is <c>none</c> for a queue that never had a level.
    /// </summary>
    public string NotificationLevel { get; set; } = "none";

    /// <summary>
    /// Whether smart scheduling is on (feature 189). When true, a Timer booking of a sequence moves to a pending
    /// firing that is not more than the window later. False for a queue from before feature 189.
    /// </summary>
    public bool SmartScheduling { get; set; }

    /// <summary>The smart scheduling window in minutes, from 1 to 120 (feature 189). 15 for a queue from before feature 189.</summary>
    public int SmartSchedulingWindowMinutes { get; set; } = GameBot.Domain.Queues.SmartSchedulingLimits.DefaultWindowMinutes;

    /// <summary>
    /// The operator pause state of a running queue (feature 171): <c>none</c>, <c>pausing</c> or <c>paused</c>.
    /// The list gives it so a client needs no detail call (feature 173). The field is absent for a queue that does not run.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? OperatorPause { get; set; }

    /// <summary>
    /// The device state of a running queue: live or not_live (feature 199). Only the list gives it. It can be up to one
    /// liveness check old. Absent when the queue does not run or has no report.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? DeviceLiveness { get; set; }

    /// <summary>
    /// True when the failure policy paused the running queue (feature 239). Only the list gives it. Absent when the
    /// queue does not run.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? FailurePolicyPaused { get; set; }
  }
}
