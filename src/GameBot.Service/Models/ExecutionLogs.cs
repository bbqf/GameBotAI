namespace GameBot.Service.Models;

internal sealed class ExecutionLogQueryDto {
  public DateTimeOffset? FromUtc { get; init; }
  public DateTimeOffset? ToUtc { get; init; }
  public string? FinalStatus { get; init; }
  public string? ObjectType { get; init; }
  public string? ObjectId { get; init; }
  public int? PageSize { get; init; }
  public string? Cursor { get; init; }
}

internal sealed class ExecutionObjectReferenceDto {
  public required string ObjectType { get; init; }
  public required string ObjectId { get; init; }
  public required string DisplayNameSnapshot { get; init; }
  public string? VersionSnapshot { get; init; }
}

internal sealed class ExecutionNavigationContextDto {
  public required string DirectPath { get; init; }
  public string? ParentPath { get; init; }
  public required string PathKind { get; init; }
}

internal sealed class ExecutionHierarchyContextDto {
  public required string RootExecutionId { get; init; }
  public string? ParentExecutionId { get; init; }
  public int Depth { get; init; }
  public int? SequenceIndex { get; init; }
}

internal sealed class ExecutionStepOutcomeDto {
  public int StepOrder { get; init; }
  public required string StepType { get; init; }
  public required string Outcome { get; init; }
  public string? ReasonCode { get; init; }
  public string? ReasonText { get; init; }
  public int? AppliedDelayMs { get; init; }
}

internal sealed class ExecutionDetailItemDto {
  public required string Kind { get; init; }
  public required string Message { get; init; }
  public Dictionary<string, object?>? Attributes { get; init; }
  public required string Sensitivity { get; init; }
}

internal sealed class ExecutionLogEntryDto {
  public required string Id { get; init; }
  public DateTimeOffset TimestampUtc { get; init; }
  public required string ExecutionType { get; init; }
  public required string FinalStatus { get; init; }
  public required ExecutionObjectReferenceDto ObjectRef { get; init; }
  public required ExecutionNavigationContextDto Navigation { get; init; }
  public required ExecutionHierarchyContextDto Hierarchy { get; init; }
  public required string Summary { get; init; }
  public required IReadOnlyList<ExecutionDetailItemDto> Details { get; init; }
  public required IReadOnlyList<ExecutionStepOutcomeDto> StepOutcomes { get; init; }
  /// <summary>Number of direct child executions (0 ⇒ leaf, not expandable).</summary>
  public int ChildCount { get; init; }
  /// <summary>Set on a queue-run segment closed by log rotation: the segment continuing the run.</summary>
  public string? RotatedToExecutionId { get; init; }
  /// <summary>Set on a queue-run segment opened by log rotation: the segment it continues from.</summary>
  public string? RotatedFromExecutionId { get; init; }
  /// <summary>Feature 094: <c>sequence_time_limit</c> when a queue firing's time bound ended this sequence; otherwise null.</summary>
  public string? CancellationReason { get; init; }
  /// <summary>Feature 094: the time bound (ms) that applied; set exactly when <see cref="CancellationReason"/> is.</summary>
  public int? TimeLimitMs { get; init; }
  /// <summary>Feature 127: <c>step-through</c> for a step that the author ran in a step-through; otherwise null.</summary>
  public string? Origin { get; init; }
}

internal sealed class ExecutionTreeNodeDto {
  public required string NodeKind { get; init; }
  public string? ExecutionId { get; init; }
  public int Order { get; init; }
  public required string Label { get; init; }
  public required string Status { get; init; }
  public string? Message { get; init; }
  /// <summary>When the node's execution ran (queue/sequence/command). Null for primitive step nodes.</summary>
  public DateTimeOffset? TimestampUtc { get; init; }
  public int? AppliedDelayMs { get; init; }
  public string? CommandName { get; init; }
  public ExecutionLogWaitForImageDetailAttributesDto? DetailAttributes { get; init; }
  public ConditionEvaluationTraceDto? ConditionTrace { get; init; }
  public AuthoringDeepLinkDto? DeepLink { get; init; }
  /// <summary>Feature 094: <c>sequence_time_limit</c> when a queue firing's time bound ended this execution; otherwise null.</summary>
  public string? CancellationReason { get; init; }
  /// <summary>Feature 094: the time bound (ms) that applied; set exactly when <see cref="CancellationReason"/> is.</summary>
  public int? TimeLimitMs { get; init; }

  /// <summary>Feature 168: the parameter values that a step used. Omitted when the step used none.</summary>
  [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  public IReadOnlyList<ExecutionTreeParameterDto>? Parameters { get; init; }
  public IReadOnlyList<ExecutionTreeNodeDto> Children { get; init; } = Array.Empty<ExecutionTreeNodeDto>();
}

internal sealed class ExecutionTreeParameterDto {
  public required string Name { get; init; }
  public required string Value { get; init; }

  /// <summary>The readable label of a choice option; omitted for other kinds.</summary>
  [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  public string? Label { get; init; }
}

internal sealed class ExecutionSubtreeResponseDto {
  public required string ExecutionId { get; init; }
  public required string FinalStatus { get; init; }
  public required ExecutionTreeNodeDto Root { get; init; }
}

internal sealed class ExecutionLogListResponseDto {
  public required IReadOnlyList<ExecutionLogEntryDto> Items { get; init; }
  public string? NextPageToken { get; init; }
  public string? NextCursor { get; init; }
}

internal sealed class ExecutionLogListItemDto {
  public required string Id { get; init; }
  public DateTimeOffset TimestampUtc { get; init; }
  public required string ObjectName { get; init; }
  public required string Status { get; init; }
  public bool HasSnapshot { get; init; }
}

internal sealed class RelatedObjectLinkDto {
  public required string Label { get; init; }
  public required string TargetType { get; init; }
  public required string TargetId { get; init; }
  public bool IsAvailable { get; init; }
  public string? UnavailableReason { get; init; }
}

internal sealed class SnapshotReferenceDto {
  public bool IsAvailable { get; init; }
  public string? ImageUrl { get; init; }
  public string? Caption { get; init; }
}

internal sealed class StepOutcomeDetailDto {
  public string? SequenceId { get; init; }
  public string? SequenceLabel { get; init; }
  public string? StepId { get; init; }
  public string? StepLabel { get; init; }
  public required string StepName { get; init; }
  public string? CommandName { get; init; }
  public string? StepType { get; init; }
  public required string Status { get; init; }
  public required string Message { get; init; }
  public int? AppliedDelayMs { get; init; }
  public ExecutionLogWaitForImageDetailAttributesDto? DetailAttributes { get; init; }
  public AuthoringDeepLinkDto? DeepLink { get; init; }
  public ConditionEvaluationTraceDto? ConditionTrace { get; init; }
  public DateTimeOffset? StartedAtUtc { get; init; }
  public DateTimeOffset? EndedAtUtc { get; init; }
}

internal sealed class ExecutionLogWaitForImageDetailAttributesDto {
  public int? TimeoutMs { get; init; }
  public int? EffectiveTimeoutMs { get; init; }
  public string? ReferenceImageId { get; init; }
  public double? Confidence { get; init; }
  public string? ExitCondition { get; init; }
  public string? ImageLoadStatus { get; init; }

  /// <summary>The id of the image that matched (issue 386). Omitted from the JSON when null.</summary>
  [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  public string? MatchedImageId { get; init; }

  /// <summary>The frame id of the frame of the last pass (feature 197). Omitted from the JSON when null.</summary>
  [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  public string? CaptureId { get; init; }

  /// <summary>The age of that frame at the read, in milliseconds (feature 197). Omitted from the JSON when null.</summary>
  [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  public long? FrameAgeMs { get; init; }

  /// <summary>The best score of the last pass (feature 197). Omitted from the JSON when null.</summary>
  [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  public double? BestScore { get; init; }

  /// <summary>The number of passes (feature 197). Omitted from the JSON when null.</summary>
  [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  public int? PassCount { get; init; }

  /// <summary>The number of passes on a stale frame (feature 197). Omitted from the JSON when null.</summary>
  [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  public int? StalePassCount { get; init; }

  /// <summary><c>stale_frame</c> when the step timed out on a stale frame (feature 197). Omitted from the JSON when null.</summary>
  [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  public string? StaleReason { get; init; }

  /// <summary><c>capture_transparent</c> when transparent captures occurred in the step (feature 232). Omitted from the JSON when null.</summary>
  [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  public string? CaptureEvent { get; init; }

  /// <summary>The count of transparent captures in the step (feature 232). Omitted from the JSON when null.</summary>
  [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  public int? TransparentCaptureCount { get; init; }

  /// <summary>The time that the frame gate waited because of transparent captures (feature 232). Omitted from the JSON when null.</summary>
  [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  public long? TransparentWaitMs { get; init; }
}

internal sealed class AuthoringDeepLinkDto {
  public required string SequenceId { get; init; }
  public string? StepId { get; init; }
  public required string SequenceLabel { get; init; }
  public required string StepLabel { get; init; }
  public required string ResolutionStatus { get; init; }
  public required string DirectPath { get; init; }
  public string? FallbackRoute { get; init; }
}

internal sealed class ConditionEvaluationTraceDto {
  public bool FinalResult { get; init; }
  public required string SelectedBranch { get; init; }
  public string? FailureReason { get; init; }
  public required IReadOnlyList<Dictionary<string, object?>> OperandResults { get; init; }
  public required IReadOnlyList<Dictionary<string, object?>> OperatorSteps { get; init; }
}

internal sealed class ExecutionLogDetailDto {
  public required string ExecutionId { get; init; }
  public required string Summary { get; init; }
  public required IReadOnlyList<RelatedObjectLinkDto> RelatedObjects { get; init; }
  public required SnapshotReferenceDto Snapshot { get; init; }
  public required IReadOnlyList<StepOutcomeDetailDto> StepOutcomes { get; init; }
}

internal sealed class ExecutionLogRetentionPolicyDto {
  public bool Enabled { get; init; }
  public int RetentionDays { get; init; }
  public int CleanupIntervalMinutes { get; init; }
  public DateTimeOffset UpdatedAtUtc { get; init; }
}

internal sealed class ExecutionLogRetentionPolicyPatchDto {
  public bool Enabled { get; init; }
  public int? RetentionDays { get; init; }
  public int? CleanupIntervalMinutes { get; init; }
}

/// <summary>One entry of the standard log in the API (feature 228).</summary>
internal sealed class StandardLogEntryDto {
  public required string Id { get; init; }
  /// <summary>'sequence' or 'install' (feature 230).</summary>
  public string Kind { get; init; } = GameBot.Domain.Logging.StandardLogKinds.Sequence;
  public string? QueueId { get; init; }
  public string? QueueName { get; init; }
  public string? SequenceId { get; init; }
  public string? SequenceName { get; init; }
  public DateTimeOffset StartedAtUtc { get; init; }
  public DateTimeOffset? EndedAtUtc { get; init; }
  public required string Result { get; init; }
  public bool GoalReached { get; init; }
  public string? Message { get; init; }
  public string? Origin { get; init; }
  public bool HasVerboseEntry { get; init; }
  public string? VerboseRootId { get; init; }
}

internal sealed class StandardLogListResponseDto {
  public required IReadOnlyList<StandardLogEntryDto> Items { get; init; }
  public string? NextCursor { get; init; }
}

internal sealed class ExecutionLogSettingsDto {
  public bool VerboseEnabled { get; init; }
  public DateTimeOffset? UpdatedAtUtc { get; init; }
}

internal sealed class ExecutionLogSettingsPatchDto {
  /// <summary>Null gives the status 400.</summary>
  public bool? VerboseEnabled { get; init; }
}
