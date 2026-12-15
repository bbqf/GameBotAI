namespace GameBot.Domain.Logging;

public sealed record ExecutionObjectReference(
  string ObjectType,
  string ObjectId,
  string DisplayNameSnapshot,
  string? VersionSnapshot = null);

public sealed record ExecutionNavigationContext(
  string DirectPath,
  string? ParentPath,
  string PathKind = "relative-route");

public sealed record ExecutionHierarchyContext(
  string RootExecutionId,
  string? ParentExecutionId,
  int Depth,
  int? SequenceIndex);

/// <summary>
/// Captures the outcome of a single iteration within a loop step execution.
/// </summary>
public sealed record LoopIterationOutcome(
  /// <summary>1-based iteration index.</summary>
  int IterationIndex,
  /// <summary>Whether a break step terminated this iteration early.</summary>
  bool BreakTriggered,
  /// <summary>Outcomes of the individual body steps run during this iteration.</summary>
  IReadOnlyList<string> StepOutcomes);

public sealed record WaitForImageDetailAttributes(
  int? TimeoutMs,
  int? EffectiveTimeoutMs,
  string? ReferenceImageId,
  double? Confidence,
  string? ExitCondition,
  string? ImageLoadStatus,
  string? MatchedImageId = null,
  // Feature 197 (FR-007): the frame data of the last pass and the pass counts. Omitted from JSON when null.
  [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  string? CaptureId = null,
  [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  long? FrameAgeMs = null,
  [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  double? BestScore = null,
  [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  int? PassCount = null,
  [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  int? StalePassCount = null,
  [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  string? StaleReason = null,
  // Feature 232: the transparent captures of the step. Omitted from JSON when null.
  [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  string? CaptureEvent = null,
  [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  int? TransparentCaptureCount = null,
  [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  long? TransparentWaitMs = null);

public sealed record ExecutionStepOutcome(
  int StepOrder,
  string StepType,
  string Outcome,
  string? ReasonCode,
  string? ReasonText,
  string? SequenceId = null,
  string? StepId = null,
  string? SequenceLabel = null,
  string? StepLabel = null,
  ConditionEvaluationTrace? ConditionTrace = null,
  int? AppliedDelayMs = null) {
  /// <summary>
  /// Per-iteration outcomes recorded for loop steps.  <c>null</c> for non-loop steps.
  /// </summary>
  public IReadOnlyList<LoopIterationOutcome>? LoopIterations { get; init; }

  /// <summary>
  /// Structured wait-for-image details when the step represents a wait primitive.
  /// </summary>
  public WaitForImageDetailAttributes? DetailAttributes { get; init; }

  /// <summary>
  /// Human-readable command name for command-backed sequence steps when available.
  /// </summary>
  public string? CommandName { get; init; }

  /// <summary>
  /// Identifier of the command invoked by this step (for command-backed steps). Used to
  /// correlate the step with its linked child execution entry when building the nested tree.
  /// </summary>
  public string? CommandId { get; init; }
}

public sealed record ExecutionDetailItem(
  string Kind,
  string Message,
  Dictionary<string, object?>? Attributes,
  string Sensitivity);

public sealed class ExecutionLogEntry {
  public string Id { get; init; } = Guid.NewGuid().ToString("N");
  public DateTimeOffset TimestampUtc { get; init; } = DateTimeOffset.UtcNow;
  public string ExecutionType { get; init; } = "command";
  /// <summary>
  /// Lifecycle status: "running" (in-progress sequence root), "success", or "failure".
  /// </summary>
  public string FinalStatus { get; init; } = "success";
  public required ExecutionObjectReference ObjectRef { get; init; }
  public required ExecutionNavigationContext Navigation { get; init; }
  public required ExecutionHierarchyContext Hierarchy { get; init; }
  public string Summary { get; init; } = string.Empty;
  public IReadOnlyList<ExecutionDetailItem> Details { get; init; } = Array.Empty<ExecutionDetailItem>();
  public IReadOnlyList<ExecutionStepOutcome> StepOutcomes { get; init; } = Array.Empty<ExecutionStepOutcome>();
  public DateTimeOffset RetentionExpiresUtc { get; init; }

  /// <summary>
  /// On a queue-run root entry closed out by log rotation: the id of the root entry that continues
  /// the run. Null on every other entry, including runs that never rotated.
  /// </summary>
  public string? RotatedToExecutionId { get; init; }

  /// <summary>
  /// On a queue-run root entry opened by log rotation: the id of the root entry it continues from.
  /// Null on every other entry, including runs that never rotated.
  /// </summary>
  public string? RotatedFromExecutionId { get; init; }

  /// <summary>
  /// Why the platform ended this execution early, when it did (feature 094):
  /// <see cref="ExecutionCancellationReasons.SequenceTimeLimit"/> on a queue firing's sequence entry
  /// that ran out of its time bound. Null for every other entry, including user stops, ordinary
  /// failures, successes and entries written before this field existed. <see cref="FinalStatus"/>
  /// stays <c>failure</c> either way.
  /// </summary>
  public string? CancellationReason { get; init; }

  /// <summary>The time bound in milliseconds that applied; set exactly when <see cref="CancellationReason"/> is.</summary>
  public int? TimeLimitMs { get; init; }

  /// <summary>
  /// Where the run came from (feature 127). <see cref="ExecutionOrigins.StepThrough"/> for a step that the author
  /// ran in a step-through. Null for every other entry, including entries written before this field existed.
  /// </summary>
  public string? Origin { get; init; }
}

/// <summary>Values of <see cref="ExecutionLogEntry.Origin"/>.</summary>
public static class ExecutionOrigins {
  /// <summary>A step that the author ran in a step-through of a saved sequence.</summary>
  public const string StepThrough = "step-through";
}

/// <summary>Values of <see cref="ExecutionLogEntry.CancellationReason"/>.</summary>
public static class ExecutionCancellationReasons {
  /// <summary>A queue firing's sequence was cut off by its time bound (the default or its <c>watchdogTimeoutMs</c>).</summary>
  public const string SequenceTimeLimit = "sequence_time_limit";
}

public sealed class ExecutionLogQuery {
  public string? SortBy { get; init; } = "timestamp";
  public string? SortDirection { get; init; } = "desc";
  public string? FilterTimestamp { get; init; }
  public string? FilterObjectName { get; init; }
  public string? FilterStatus { get; init; }
  public string? PageToken { get; init; }

  public DateTimeOffset? FromUtc { get; init; }
  public DateTimeOffset? ToUtc { get; init; }
  public string? FinalStatus { get; init; }
  public string? ObjectType { get; init; }
  public string? ObjectId { get; init; }

  /// <summary>Feature 127: only entries with this <see cref="ExecutionLogEntry.Origin"/> (not case-sensitive).</summary>
  public string? Origin { get; init; }
  public int PageSize { get; init; } = 50;
  public string? Cursor { get; init; }

  /// <summary>
  /// When true, only top-level (root) entries are returned — those whose
  /// <see cref="ExecutionHierarchyContext.ParentExecutionId"/> is null. Child executions
  /// (e.g. commands invoked by a sequence) are excluded from the result.
  /// </summary>
  public bool RootsOnly { get; init; }
}

public sealed record ExecutionLogPage(IReadOnlyList<ExecutionLogEntry> Items, string? NextCursor);
