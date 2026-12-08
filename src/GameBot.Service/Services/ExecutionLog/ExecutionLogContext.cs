namespace GameBot.Service.Services.ExecutionLog;

internal sealed class ExecutionLogContext {
  public string? ParentExecutionId { get; init; }
  public string? RootExecutionId { get; init; }
  public int Depth { get; init; }
  public int? SequenceIndex { get; init; }
  public string? ParentObjectType { get; init; }
  public string? ParentObjectId { get; init; }
  public string? SequenceId { get; init; }
  public string? SequenceLabel { get; init; }
  public string? StepId { get; init; }
  public string? StepLabel { get; init; }

  /// <summary>
  /// The id of the queue run that launched this sequence firing, propagated through nesting
  /// (feature 065, FR-018). Non-empty ⇒ the sequence was "started from a queue" and a
  /// self-reschedule action may schedule into that run; null/empty ⇒ standalone run (no-op success).
  /// </summary>
  public string? OriginatingQueueId { get; init; }

  /// <summary>
  /// The name of the queue of <see cref="OriginatingQueueId"/> at the time of the run (feature 228).
  /// The standard log keeps it, so a later rename does not change an old entry.
  /// </summary>
  public string? OriginatingQueueName { get; init; }

  /// <summary>
  /// On a sequence finalize: true when a user stopped the run (feature 228). The standard log then shows
  /// the result "cancelled".
  /// </summary>
  public bool Stopped { get; init; }

  /// <summary>On a sequence finalize: true when the run reached its goal (feature 228).</summary>
  public bool GoalReached { get; init; }

  /// <summary>
  /// When set, this firing was produced by a self-reschedule action; carries the originating
  /// action's entry id for attribution in the execution log (feature 065, FR-014).
  /// </summary>
  public string? SelfRescheduleOriginActionId { get; init; }

  /// <summary>
  /// On a sequence finalize: why the platform ended the run early (feature 094), e.g.
  /// <c>sequence_time_limit</c>. Null when it did not. Copied onto the entry as-is.
  /// </summary>
  public string? CancellationReason { get; init; }

  /// <summary>On a sequence finalize: the time bound (ms) that applied; set together with <see cref="CancellationReason"/>.</summary>
  public int? TimeLimitMs { get; init; }

  /// <summary>
  /// Where the run came from (feature 127), for example <see cref="GameBot.Domain.Logging.ExecutionOrigins.StepThrough"/>.
  /// Copied onto the entry as it is. Null for an ordinary run.
  /// </summary>
  public string? Origin { get; init; }
}
