using GameBot.Domain.Logging;
using GameBot.Service.Services;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace GameBot.Service.Services.ExecutionLog;

internal sealed record ExecutionLogRelatedProjection(
  string Label,
  string TargetType,
  string TargetId,
  bool IsAvailable,
  string? UnavailableReason);

internal sealed record ExecutionLogStepProjection(
  string SequenceId,
  string SequenceLabel,
  string? StepId,
  string StepLabel,
  string StepName,
  string? CommandName,
  string StepType,
  string Status,
  string Message,
  WaitForImageDetailAttributes? DetailAttributes,
  ExecutionLogStepDeepLinkProjection DeepLink,
  ConditionEvaluationTrace? ConditionTrace,
  int? AppliedDelayMs);

internal sealed record ExecutionLogStepDeepLinkProjection(
  string SequenceId,
  string? StepId,
  string SequenceLabel,
  string StepLabel,
  string ResolutionStatus,
  string DirectPath,
  string? FallbackRoute);

internal sealed record ExecutionLogDetailProjection(
  string Summary,
  IReadOnlyList<ExecutionLogRelatedProjection> RelatedObjects,
  bool HasSnapshot,
  string? SnapshotCaption,
  IReadOnlyList<ExecutionLogStepProjection> StepOutcomes);

internal sealed record ExecutionTreeNodeProjection(
  string NodeKind,
  string? ExecutionId,
  int Order,
  string Label,
  string Status,
  string? Message,
  int? AppliedDelayMs,
  string? CommandName,
  WaitForImageDetailAttributes? DetailAttributes,
  ConditionEvaluationTrace? ConditionTrace,
  ExecutionLogStepDeepLinkProjection? DeepLink,
  IReadOnlyList<ExecutionTreeNodeProjection> Children) {
  /// <summary>
  /// When this node corresponds to a recorded execution (queue/sequence/command), the moment it ran.
  /// Null for primitive step nodes, which have no independently recorded execution time.
  /// </summary>
  public DateTimeOffset? TimestampUtc { get; init; }

  /// <summary>The recorded execution's cancellation reason (feature 094); null for step nodes.</summary>
  public string? CancellationReason { get; init; }

  /// <summary>The time bound (ms) that applied when <see cref="CancellationReason"/> is set; null otherwise.</summary>
  public int? TimeLimitMs { get; init; }

  /// <summary>The parameter values that this step used (feature 168); null when the step used none.</summary>
  public IReadOnlyList<ExecutionParameterProjection>? Parameters { get; init; }
}

/// <summary>One parameter value of a step: the value as logged (masked when needed) and the option label of a choice.</summary>
internal sealed record ExecutionParameterProjection(string Name, string Value, string? Label);

internal sealed record ExecutionSubtreeProjection(
  string ExecutionId,
  string FinalStatus,
  ExecutionTreeNodeProjection Root);

internal interface IExecutionLogService {
  Task LogCommandExecutionAsync(string commandId, string commandName, string finalStatus, IReadOnlyList<PrimitiveTapStepOutcome> primitiveOutcomes, string? parentExecutionId, int depth, CancellationToken ct = default);
  Task LogCommandExecutionAsync(string commandId, string commandName, string finalStatus, IReadOnlyList<PrimitiveTapStepOutcome> primitiveOutcomes, ExecutionLogContext context, CancellationToken ct = default);
  /// <summary>
  /// Feature 112 (issue #222): writes one root entry of the execution type <c>step</c> for one
  /// <c>POST /api/steps/execute</c> call. The object type is <c>step</c> and the object id is the session id.
  /// </summary>
  Task LogStepExecutionAsync(StepExecutionLogRecord record, CancellationToken ct = default);
  Task LogSequenceExecutionAsync(string sequenceId, string sequenceName, string finalStatus, string summary, string? parentExecutionId, int depth, IReadOnlyList<ExecutionDetailItem>? details = null, CancellationToken ct = default);
  Task LogSequenceExecutionAsync(string sequenceId, string sequenceName, string finalStatus, string summary, ExecutionLogContext context, IReadOnlyList<ExecutionDetailItem>? details = null, CancellationToken ct = default);
  Task<string> LogSequenceStartAsync(string sequenceId, string sequenceName, CancellationToken ct = default);
  Task<string> LogSequenceStartAsync(string sequenceId, string sequenceName, ExecutionLogContext parentContext, CancellationToken ct = default);
  Task LogSequenceFinalizeAsync(string executionId, string sequenceId, string sequenceName, string finalStatus, string summary, ExecutionLogContext context, IReadOnlyList<ExecutionDetailItem>? details = null, CancellationToken ct = default);
  Task<string> LogQueueStartAsync(string queueId, string queueName, CancellationToken ct = default);
  /// <summary>
  /// Ends a queue run. <paramref name="runId"/> is the first root id of the run (feature 228). The log rotation can
  /// give a newer <paramref name="executionId"/>, but the standard entry of the run keeps the first id.
  /// </summary>
  Task LogQueueFinalizeAsync(string executionId, string queueId, string queueName, string finalStatus, string summary, IReadOnlyList<ExecutionDetailItem>? details = null, string? runId = null, CancellationToken ct = default);
  Task<string> LogQueueRotateAsync(string currentRootId, string queueId, string queueName, CancellationToken ct = default);

  /// <summary>
  /// Feature 106 (FR-017, research R-014): writes one failed <c>queue</c> entry for a device fault
  /// episode, as a depth-1 child of the run root, with the summary <c>device_not_live: &lt;reason&gt;</c>.
  /// </summary>
  Task LogQueueDeviceFaultAsync(string rootExecutionId, string queueId, string queueName, string reason, CancellationToken ct = default);
  Task<ExecutionSubtreeProjection?> GetSubtreeAsync(string executionId, CancellationToken ct = default);
  Task<ExecutionLogPage> QueryAsync(ExecutionLogQuery query, CancellationToken ct = default);
  Task<ExecutionLogEntry?> GetAsync(string id, CancellationToken ct = default);
  Task<ExecutionLogRetentionPolicy> GetRetentionAsync(CancellationToken ct = default);
  Task<ExecutionLogRetentionPolicy> UpdateRetentionAsync(bool enabled, int? retentionDays, int? cleanupIntervalMinutes, CancellationToken ct = default);
  Task<ExecutionLogCleanupResult> CleanupExpiredAsync(CancellationToken ct = default);

  /// <summary>Feature 228: gives one page of the standard log.</summary>
  Task<StandardLogPage> QueryStandardAsync(StandardLogQuery query, CancellationToken ct = default);

  /// <summary>Feature 228: gives the execution log settings.</summary>
  Task<ExecutionLogSettings> GetSettingsAsync(CancellationToken ct = default);

  /// <summary>Feature 228: sets the verbose log on or off for the runs that start after the change.</summary>
  Task<ExecutionLogSettings> UpdateSettingsAsync(bool verboseEnabled, CancellationToken ct = default);
}

internal sealed partial class ExecutionLogService : IExecutionLogService {
  private readonly IExecutionLogRepository _repository;
  private readonly IExecutionLogRetentionPolicyRepository _retentionRepository;
  private readonly IStandardLogRepository? _standardRepository;
  private readonly IExecutionLogSettingsRepository? _settingsRepository;
  private readonly ILogger<ExecutionLogService>? _logger;

  /// <param name="standardRepository">The standard log store. Null means that no standard log is written.</param>
  /// <param name="settingsRepository">The settings store. Null means that the verbose log is on.</param>
  public ExecutionLogService(
    IExecutionLogRepository repository,
    IExecutionLogRetentionPolicyRepository retentionRepository,
    IStandardLogRepository? standardRepository = null,
    IExecutionLogSettingsRepository? settingsRepository = null,
    ILogger<ExecutionLogService>? logger = null) {
    _repository = repository;
    _retentionRepository = retentionRepository;
    _standardRepository = standardRepository;
    _settingsRepository = settingsRepository;
    _logger = logger;
  }

  private async Task<bool> IsVerboseAsync(CancellationToken ct) {
    if (_settingsRepository is null) return true;
    var settings = await _settingsRepository.GetAsync(ct).ConfigureAwait(false);
    return settings.VerboseEnabled;
  }

  // A standard write must never stop a run or the verbose write (feature 228).
  // The write does not use the run's token. A start writes the verbose entry first. If a cancel
  // stopped the standard write after that, the start would not return its id. Then the caller
  // cannot close the verbose entry, and it stays "running". The write is small, so it is safe to
  // let it finish.
  private async Task WriteStandardAsync(StandardLogEntry entry, CancellationToken ct) {
    _ = ct;
    if (_standardRepository is null) return;
    try {
      await _standardRepository.UpsertAsync(entry, CancellationToken.None).ConfigureAwait(false);
    }
    catch (Exception ex) {
      if (_logger is not null) Log.StandardWriteFailed(_logger, entry.Id, ex);
    }
  }

  private async Task<StandardLogEntry?> ReadStandardAsync(string id, CancellationToken ct) {
    if (_standardRepository is null) return null;
    try {
      return await _standardRepository.GetAsync(id, ct).ConfigureAwait(false);
    }
    catch (Exception ex) when (ex is not OperationCanceledException) {
      if (_logger is not null) Log.StandardWriteFailed(_logger, id, ex);
      return null;
    }
  }

  private static DateTimeOffset RetentionExpires(ExecutionLogRetentionPolicy retention, DateTimeOffset from)
    => retention.Enabled ? from.AddDays(Math.Max(1, retention.RetentionDays)) : DateTimeOffset.MaxValue;

  /// <summary>
  /// Feature 228: decides whether a verbose entry with the parent of <paramref name="context"/> can be written.
  /// A child entry needs its parent entry, so a run keeps the decision of its start. A queue root that is missing
  /// (the setting was off when the queue run started) is written first.
  /// </summary>
  private async Task<bool> CanWriteVerboseChildAsync(ExecutionLogContext? context, string ownId, CancellationToken ct) {
    var rootId = context?.RootExecutionId;
    var parentId = string.IsNullOrWhiteSpace(context?.ParentExecutionId) ? rootId : context!.ParentExecutionId;
    if (string.IsNullOrWhiteSpace(parentId) || string.Equals(parentId, ownId, StringComparison.Ordinal)) return true;

    if (string.Equals(parentId, rootId, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(context!.OriginatingQueueId)) {
      await EnsureQueueRootAsync(rootId!, context.OriginatingQueueId!, context.OriginatingQueueName, ct).ConfigureAwait(false);
      return true;
    }

    return await _repository.GetAsync(parentId, ct).ConfigureAwait(false) is not null;
  }

  /// <summary>
  /// Feature 228: writes the queue root entry with the status "running" when it does not exist. The queue root
  /// is missing when the operator sets the verbose log during a queue run.
  /// </summary>
  internal async Task EnsureQueueRootAsync(string rootId, string queueId, string? queueName, CancellationToken ct) {
    if (await _repository.GetAsync(rootId, ct).ConfigureAwait(false) is not null) return;
    var retention = await _retentionRepository.GetAsync(ct).ConfigureAwait(false);
    var now = DateTimeOffset.UtcNow;
    var name = string.IsNullOrWhiteSpace(queueName) ? queueId : queueName!;
    await _repository.AddAsync(new ExecutionLogEntry {
      Id = rootId,
      TimestampUtc = now,
      ExecutionType = "queue",
      FinalStatus = "running",
      ObjectRef = new ExecutionObjectReference("queue", queueId, name),
      Navigation = ExecutionNavigationBuilder.Build("queue", queueId, new ExecutionLogContext()),
      Hierarchy = new ExecutionHierarchyContext(rootId, null, 0, null),
      Summary = TrimSummary($"Queue '{name}' running."),
      RetentionExpiresUtc = RetentionExpires(retention, now)
    }, ct).ConfigureAwait(false);
  }

  private static partial class Log {
    [LoggerMessage(EventId = 7106, Level = LogLevel.Warning, Message = "The standard log could not write the entry {Id}. The run continues.")]
    public static partial void StandardWriteFailed(ILogger logger, string id, Exception ex);
  }

  public async Task LogCommandExecutionAsync(string commandId, string commandName, string finalStatus, IReadOnlyList<PrimitiveTapStepOutcome> primitiveOutcomes, string? parentExecutionId, int depth, CancellationToken ct = default)
    => await LogCommandExecutionAsync(
      commandId,
      commandName,
      finalStatus,
      primitiveOutcomes,
      new ExecutionLogContext {
        ParentExecutionId = parentExecutionId,
        Depth = depth
      },
      ct).ConfigureAwait(false);

  public async Task LogCommandExecutionAsync(string commandId, string commandName, string finalStatus, IReadOnlyList<PrimitiveTapStepOutcome> primitiveOutcomes, ExecutionLogContext context, CancellationToken ct = default) {
    // Feature 228: a command that is the child of a run is written only when the entry of its parent exists.
    // A command with no parent is written only when the verbose log is on.
    if (!string.IsNullOrWhiteSpace(context.ParentExecutionId)) {
      if (await _repository.GetAsync(context.ParentExecutionId!, ct).ConfigureAwait(false) is null) return;
    }
    else if (!await IsVerboseAsync(ct).ConfigureAwait(false)) {
      return;
    }

    var retention = await _retentionRepository.GetAsync(ct).ConfigureAwait(false);
    var now = DateTimeOffset.UtcNow;

    var stepOutcomes = primitiveOutcomes
      .Select(o => {
        var stepType = string.IsNullOrWhiteSpace(o.StepType) ? "primitiveTap" : o.StepType!;
        var outcome = string.Equals(stepType, "waitForImage", StringComparison.OrdinalIgnoreCase)
          ? o.Status
          : (string.Equals(o.Status, "executed", StringComparison.OrdinalIgnoreCase) ? "executed" : "not_executed");

        return new ExecutionStepOutcome(
          o.StepOrder,
          stepType,
          outcome,
          o.Status,
          o.Reason) {
          DetailAttributes = BuildWaitForImageDetailAttributes(o)
        };
      })
      .ToList();

    var details = new List<ExecutionDetailItem>();
    foreach (var outcome in primitiveOutcomes) {
      if (string.Equals(outcome.StepType, "waitForImage", StringComparison.OrdinalIgnoreCase)) {
        details.Add(new ExecutionDetailItem(
          "step",
          $"Wait for image step ended with {outcome.Reason ?? outcome.Status}.",
          BuildWaitForImageDetailAttributeMap(outcome),
          "normal"));
      }
      else if (string.Equals(outcome.Status, "executed", StringComparison.OrdinalIgnoreCase) && outcome.ResolvedPoint is not null) {
        // Report both the pre-jitter target (ResolvedPoint) and the post-jitter executed point
        // when they differ; keep the original single-point text when no jitter was applied.
        var executed = outcome.ExecutedPoint;
        var moved = executed is not null && executed != outcome.ResolvedPoint;
        var tapAttributes = new Dictionary<string, object?> {
          ["x"] = outcome.ResolvedPoint.X,
          ["y"] = outcome.ResolvedPoint.Y,
          ["executedX"] = (executed ?? outcome.ResolvedPoint).X,
          ["executedY"] = (executed ?? outcome.ResolvedPoint).Y,
          ["confidence"] = outcome.DetectionConfidence
        };
        string text;
        if (outcome.HoldMs is > 0 and var holdMs) {
          // Feature 111: a press and hold shows the point and the hold duration.
          text = moved
            ? $"Press and hold targeted ({outcome.ResolvedPoint.X},{outcome.ResolvedPoint.Y}), executed at ({executed!.X},{executed.Y}) for {holdMs} ms."
            : $"Press and hold at ({outcome.ResolvedPoint.X},{outcome.ResolvedPoint.Y}) for {holdMs} ms.";
          tapAttributes["holdMs"] = holdMs;
        }
        else {
          text = moved
            ? $"Tap targeted ({outcome.ResolvedPoint.X},{outcome.ResolvedPoint.Y}), executed at ({executed!.X},{executed.Y})."
            : $"Tap executed at ({outcome.ResolvedPoint.X},{outcome.ResolvedPoint.Y}).";
        }
        details.Add(new ExecutionDetailItem("tap", text, tapAttributes, "normal"));
      }
      else if (string.Equals(outcome.Status, "executed", StringComparison.OrdinalIgnoreCase)
          && string.Equals(outcome.StepType, "text-input", StringComparison.Ordinal)) {
        // Feature 192 (FR-023): the item holds the typed length, not the typed text.
        var typedLength = outcome.TypedLength ?? 0;
        details.Add(new ExecutionDetailItem(
          "text-input",
          string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Text input typed {typedLength} characters."),
          new Dictionary<string, object?> { ["typedLength"] = typedLength },
          "normal"));
      }
      else if (string.Equals(outcome.Status, "executed", StringComparison.OrdinalIgnoreCase) && outcome.ExecutedSwipe is not null) {
        var target = outcome.TargetSwipe;
        var swipe = outcome.ExecutedSwipe;
        var text = target is not null && target != swipe
          ? $"Swipe targeted ({target.Start.X},{target.Start.Y})->({target.End.X},{target.End.Y}), executed ({swipe.Start.X},{swipe.Start.Y})->({swipe.End.X},{swipe.End.Y})."
          : $"Swipe executed ({swipe.Start.X},{swipe.Start.Y})->({swipe.End.X},{swipe.End.Y}).";
        details.Add(new ExecutionDetailItem(
          "swipe",
          text,
          new Dictionary<string, object?> {
            ["targetX1"] = (target ?? swipe).Start.X,
            ["targetY1"] = (target ?? swipe).Start.Y,
            ["targetX2"] = (target ?? swipe).End.X,
            ["targetY2"] = (target ?? swipe).End.Y,
            ["executedX1"] = swipe.Start.X,
            ["executedY1"] = swipe.Start.Y,
            ["executedX2"] = swipe.End.X,
            ["executedY2"] = swipe.End.Y
          },
          "normal"));
      }
      else {
        details.Add(new ExecutionDetailItem(
          "step",
          $"Step {outcome.StepOrder} was not executed: {outcome.Reason ?? outcome.Status}",
          new Dictionary<string, object?> {
            ["reasonCode"] = outcome.Status,
            ["reason"] = outcome.Reason
          },
          "normal"));
      }

      // Feature 078 (FR-024): record which value each parametrized step actually used, and where it
      // came from, so a run can be diagnosed after the fact. Emitted only for steps that resolved at
      // least one parameter, keeping unparametrized log payloads byte-identical to before.
      if (outcome.ResolvedParameters is { Count: > 0 } resolvedParameters) {
        details.Add(new ExecutionDetailItem(
          "parameters",
          $"Step {outcome.StepOrder} resolved {resolvedParameters.Count} parameter(s): "
            + string.Join(", ", resolvedParameters.Select(p => {
                var shown = ExecutionLogSanitizer.MaskParameterValue(p.Name, p.Value);
                // Feature 168 (FR-017): a choice shows its option label after the technical value.
                return p.Label is not null && string.Equals(shown, p.Value, StringComparison.Ordinal)
                  ? $"{p.Name}={shown} ({p.Label})"
                  : $"{p.Name}={shown}";
              })),
          new Dictionary<string, object?> {
            ["stepOrder"] = outcome.StepOrder,
            ["resolvedParameters"] = resolvedParameters
              .Select(p => {
                var shown = ExecutionLogSanitizer.MaskParameterValue(p.Name, p.Value);
                var entry = new Dictionary<string, object?> {
                  ["name"] = p.Name,
                  ["value"] = shown,
                  ["originLayer"] = p.OriginLayer
                };
                // Feature 168 (FR-017): the option label of a choice. A masked name has no label.
                if (p.Label is not null && string.Equals(shown, p.Value, StringComparison.Ordinal)) {
                  entry["label"] = p.Label;
                }

                return entry;
              })
              .ToList()
          },
          "normal"));
      }
    }

    var entry = new ExecutionLogEntry {
      TimestampUtc = now,
      ExecutionType = "command",
      FinalStatus = NormalizeStatus(finalStatus),
      ObjectRef = new ExecutionObjectReference("command", commandId, commandName),
      Navigation = ExecutionNavigationBuilder.Build("command", commandId, context),
      Hierarchy = ExecutionHierarchyBuilder.Build(context),
      Summary = TrimSummary($"Command '{commandName}' {NormalizeStatus(finalStatus)} with {stepOutcomes.Count} tracked step outcomes."),
      Details = TrimDetails(ExecutionLogSanitizer.SanitizeDetails(details)),
      StepOutcomes = stepOutcomes,
      RetentionExpiresUtc = retention.Enabled ? now.AddDays(Math.Max(1, retention.RetentionDays)) : DateTimeOffset.MaxValue,
      Origin = context.Origin
    };

    await _repository.AddAsync(entry, ct).ConfigureAwait(false);
  }

  public async Task LogStepExecutionAsync(StepExecutionLogRecord record, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(record);
    if (!await IsVerboseAsync(ct).ConfigureAwait(false)) return;
    var retention = await _retentionRepository.GetAsync(ct).ConfigureAwait(false);
    var now = DateTimeOffset.UtcNow;
    var outcome = record.Outcome;
    var finalStatus = string.Equals(outcome.Status, "executed", StringComparison.OrdinalIgnoreCase) ? "success" : "failure";
    var summary = string.IsNullOrWhiteSpace(outcome.Reason)
      ? $"Step '{record.StepType}' on session '{record.SessionId}' ended with {outcome.Status}."
      : $"Step '{record.StepType}' on session '{record.SessionId}' ended with {outcome.Status}. Reason: {outcome.Reason}.";

    var stepOutcome = new ExecutionStepOutcome(
      outcome.StepOrder,
      ToCamelCase(record.StepType),
      MapSingleStepOutcome(outcome.Status),
      outcome.Status,
      outcome.Reason);

    var attributes = new Dictionary<string, object?> {
      ["sessionId"] = record.SessionId,
      ["stepType"] = record.StepType,
      ["status"] = outcome.Status,
      ["reason"] = outcome.Reason,
      ["resolvedX"] = outcome.ResolvedPoint?.X,
      ["resolvedY"] = outcome.ResolvedPoint?.Y,
      ["executedX"] = outcome.ExecutedPoint?.X,
      ["executedY"] = outcome.ExecutedPoint?.Y,
      ["detectionConfidence"] = outcome.DetectionConfidence,
      ["accepted"] = record.Accepted,
      ["startedAtUtc"] = record.StartedAtUtc,
      ["durationMs"] = record.DurationMs
    };
    var details = new List<ExecutionDetailItem> {
      new("step", summary, attributes, "normal")
    };

    var entry = new ExecutionLogEntry {
      TimestampUtc = now,
      ExecutionType = "step",
      FinalStatus = finalStatus,
      ObjectRef = new ExecutionObjectReference("step", record.SessionId, $"{record.StepType} step"),
      Navigation = ExecutionNavigationBuilder.Build("step", record.SessionId, null),
      Hierarchy = ExecutionHierarchyBuilder.Build(null),
      Summary = TrimSummary(summary),
      Details = TrimDetails(ExecutionLogSanitizer.SanitizeDetails(details)),
      StepOutcomes = new[] { stepOutcome },
      RetentionExpiresUtc = retention.Enabled ? now.AddDays(Math.Max(1, retention.RetentionDays)) : DateTimeOffset.MaxValue
    };

    await _repository.AddAsync(entry, ct).ConfigureAwait(false);
  }

  // Feature 112: "dispatch_unknown" and "timeout" keep their own value, because neither one
  // promises that no input went to the device. All other statuses except "executed" are "not_executed".
  private static string MapSingleStepOutcome(string status) => status.ToLowerInvariant() switch {
    "executed" => "executed",
    "dispatch_unknown" => "dispatch_unknown",
    "timeout" => "timeout",
    _ => "not_executed"
  };

  private static string ToCamelCase(string value)
    => string.IsNullOrEmpty(value) ? value : char.ToLowerInvariant(value[0]) + value[1..];

  public async Task LogSequenceExecutionAsync(string sequenceId, string sequenceName, string finalStatus, string summary, string? parentExecutionId, int depth, IReadOnlyList<ExecutionDetailItem>? details = null, CancellationToken ct = default)
    => await LogSequenceExecutionAsync(
      sequenceId,
      sequenceName,
      finalStatus,
      summary,
      new ExecutionLogContext {
        ParentExecutionId = parentExecutionId,
        Depth = depth
      },
      details,
      ct).ConfigureAwait(false);

  public async Task LogSequenceExecutionAsync(string sequenceId, string sequenceName, string finalStatus, string summary, ExecutionLogContext context, IReadOnlyList<ExecutionDetailItem>? details = null, CancellationToken ct = default) {
    var retention = await _retentionRepository.GetAsync(ct).ConfigureAwait(false);
    var now = DateTimeOffset.UtcNow;
    var sanitizedDetails = ExecutionLogSanitizer.SanitizeDetails(details?.ToList() ?? new List<ExecutionDetailItem>());
    // Compute step outcomes before trimming so all loop iterations are captured,
    // including "Break triggered" entries that would otherwise be truncated.
    var stepOutcomes = BuildSequenceStepOutcomes(sequenceId, sequenceName, context, sanitizedDetails);
    var trimmedDetails = TrimDetails(sanitizedDetails);

    var entry = new ExecutionLogEntry {
      TimestampUtc = now,
      ExecutionType = "sequence",
      FinalStatus = NormalizeStatus(finalStatus),
      ObjectRef = new ExecutionObjectReference("sequence", sequenceId, sequenceName),
      Navigation = ExecutionNavigationBuilder.Build("sequence", sequenceId, context),
      Hierarchy = ExecutionHierarchyBuilder.Build(context),
      Summary = TrimSummary(summary),
      Details = trimmedDetails,
      StepOutcomes = stepOutcomes,
      RetentionExpiresUtc = RetentionExpires(retention, now),
      Origin = context.Origin
    };

    var writeVerbose = await IsVerboseAsync(ct).ConfigureAwait(false)
      && await CanWriteVerboseChildAsync(context, entry.Id, ct).ConfigureAwait(false);
    if (writeVerbose) {
      await _repository.AddAsync(entry, ct).ConfigureAwait(false);
    }

    // Feature 228: the standard log gets one final entry. The start time is the end time.
    var standard = StandardLogWriter.BuildSequenceFinal(
      null, entry.Id, sequenceId, sequenceName, finalStatus, summary, context, stepOutcomes,
      now, now, entry.RetentionExpiresUtc, writeVerbose, entry.Hierarchy.RootExecutionId);
    await WriteStandardAsync(standard, ct).ConfigureAwait(false);
  }

  public async Task<string> LogSequenceStartAsync(string sequenceId, string sequenceName, CancellationToken ct = default) {
    var retention = await _retentionRepository.GetAsync(ct).ConfigureAwait(false);
    var now = DateTimeOffset.UtcNow;
    var id = Guid.NewGuid().ToString("N");
    var context = new ExecutionLogContext { SequenceId = sequenceId, SequenceLabel = sequenceName };
    var entry = new ExecutionLogEntry {
      Id = id,
      TimestampUtc = now,
      ExecutionType = "sequence",
      FinalStatus = "running",
      ObjectRef = new ExecutionObjectReference("sequence", sequenceId, sequenceName),
      Navigation = ExecutionNavigationBuilder.Build("sequence", sequenceId, context),
      Hierarchy = new ExecutionHierarchyContext(id, null, 0, null),
      Summary = TrimSummary($"Sequence '{sequenceName}' running."),
      RetentionExpiresUtc = RetentionExpires(retention, now)
    };
    var writeVerbose = await IsVerboseAsync(ct).ConfigureAwait(false);
    if (writeVerbose) {
      await _repository.AddAsync(entry, ct).ConfigureAwait(false);
    }

    await WriteStandardAsync(
      StandardLogWriter.BuildSequenceStart(id, sequenceId, sequenceName, null, now, entry.RetentionExpiresUtc, writeVerbose, id),
      ct).ConfigureAwait(false);
    return id;
  }

  public async Task<string> LogSequenceStartAsync(string sequenceId, string sequenceName, ExecutionLogContext parentContext, CancellationToken ct = default) {
    var retention = await _retentionRepository.GetAsync(ct).ConfigureAwait(false);
    var now = DateTimeOffset.UtcNow;
    var id = Guid.NewGuid().ToString("N");
    var context = new ExecutionLogContext { SequenceId = sequenceId, SequenceLabel = sequenceName };
    // Nest the sequence under its parent (e.g. a queue run): parent/root come from the caller,
    // falling back to a self-root when no parent is provided (standalone behavior).
    var hierarchy = new ExecutionHierarchyContext(
      string.IsNullOrWhiteSpace(parentContext?.RootExecutionId) ? id : parentContext!.RootExecutionId!,
      string.IsNullOrWhiteSpace(parentContext?.ParentExecutionId) ? null : parentContext!.ParentExecutionId,
      Math.Max(0, parentContext?.Depth ?? 0),
      parentContext?.SequenceIndex);
    var entry = new ExecutionLogEntry {
      Id = id,
      TimestampUtc = now,
      ExecutionType = "sequence",
      FinalStatus = "running",
      ObjectRef = new ExecutionObjectReference("sequence", sequenceId, sequenceName),
      Navigation = ExecutionNavigationBuilder.Build("sequence", sequenceId, context),
      Hierarchy = hierarchy,
      Summary = TrimSummary($"Sequence '{sequenceName}' running."),
      RetentionExpiresUtc = RetentionExpires(retention, now),
      Origin = parentContext?.Origin
    };
    var writeVerbose = await IsVerboseAsync(ct).ConfigureAwait(false)
      && await CanWriteVerboseChildAsync(parentContext, id, ct).ConfigureAwait(false);
    if (writeVerbose) {
      await _repository.AddAsync(entry, ct).ConfigureAwait(false);
    }

    await WriteStandardAsync(
      StandardLogWriter.BuildSequenceStart(id, sequenceId, sequenceName, parentContext, now, entry.RetentionExpiresUtc, writeVerbose, hierarchy.RootExecutionId),
      ct).ConfigureAwait(false);
    return id;
  }

  public async Task LogSequenceFinalizeAsync(string executionId, string sequenceId, string sequenceName, string finalStatus, string summary, ExecutionLogContext context, IReadOnlyList<ExecutionDetailItem>? details = null, CancellationToken ct = default) {
    var retention = await _retentionRepository.GetAsync(ct).ConfigureAwait(false);
    var existing = await _repository.GetAsync(executionId, ct).ConfigureAwait(false);
    var timestamp = existing?.TimestampUtc ?? DateTimeOffset.UtcNow;
    var sanitizedDetails = ExecutionLogSanitizer.SanitizeDetails(details?.ToList() ?? new List<ExecutionDetailItem>());
    var stepOutcomes = BuildSequenceStepOutcomes(sequenceId, sequenceName, context, sanitizedDetails);
    var trimmedDetails = TrimDetails(sanitizedDetails);
    // Preserve the parent hierarchy established at start (e.g. a sequence nested under a queue run)
    // rather than forcing the entry back to a root.
    var hierarchy = existing?.Hierarchy ?? new ExecutionHierarchyContext(executionId, null, 0, null);

    var entry = new ExecutionLogEntry {
      Id = executionId,
      TimestampUtc = timestamp,
      ExecutionType = "sequence",
      FinalStatus = NormalizeStatus(finalStatus),
      ObjectRef = new ExecutionObjectReference("sequence", sequenceId, sequenceName),
      Navigation = ExecutionNavigationBuilder.Build("sequence", sequenceId, context),
      Hierarchy = hierarchy,
      Summary = TrimSummary(summary),
      Details = trimmedDetails,
      StepOutcomes = stepOutcomes,
      RetentionExpiresUtc = retention.Enabled ? timestamp.AddDays(Math.Max(1, retention.RetentionDays)) : DateTimeOffset.MaxValue,
      CancellationReason = context.CancellationReason,
      TimeLimitMs = context.CancellationReason is null ? null : context.TimeLimitMs,
      Origin = existing?.Origin ?? context.Origin
    };

    // Feature 228: a verbose entry that was opened is always closed. No verbose entry is opened here.
    if (existing is not null) {
      await _repository.UpsertAsync(entry, ct).ConfigureAwait(false);
    }

    var start = await ReadStandardAsync(executionId, ct).ConfigureAwait(false);
    var standard = StandardLogWriter.BuildSequenceFinal(
      start, executionId, sequenceId, sequenceName, finalStatus, summary, context, stepOutcomes,
      timestamp, DateTimeOffset.UtcNow, entry.RetentionExpiresUtc, existing is not null, hierarchy.RootExecutionId);
    await WriteStandardAsync(standard, ct).ConfigureAwait(false);
  }

  public async Task<string> LogQueueStartAsync(string queueId, string queueName, CancellationToken ct = default) {
    var retention = await _retentionRepository.GetAsync(ct).ConfigureAwait(false);
    var now = DateTimeOffset.UtcNow;
    var id = Guid.NewGuid().ToString("N");
    var entry = new ExecutionLogEntry {
      Id = id,
      TimestampUtc = now,
      ExecutionType = "queue",
      FinalStatus = "running",
      ObjectRef = new ExecutionObjectReference("queue", queueId, queueName),
      Navigation = ExecutionNavigationBuilder.Build("queue", queueId, new ExecutionLogContext()),
      Hierarchy = new ExecutionHierarchyContext(id, null, 0, null),
      Summary = TrimSummary($"Queue '{queueName}' running."),
      RetentionExpiresUtc = RetentionExpires(retention, now)
    };
    var writeVerbose = await IsVerboseAsync(ct).ConfigureAwait(false);
    if (writeVerbose) {
      await _repository.AddAsync(entry, ct).ConfigureAwait(false);
    }

    await WriteStandardAsync(
      StandardLogWriter.BuildQueueStart(id, queueId, queueName, now, entry.RetentionExpiresUtc, writeVerbose),
      ct).ConfigureAwait(false);
    return id;
  }

  public async Task LogQueueFinalizeAsync(string executionId, string queueId, string queueName, string finalStatus, string summary, IReadOnlyList<ExecutionDetailItem>? details = null, string? runId = null, CancellationToken ct = default) {
    var retention = await _retentionRepository.GetAsync(ct).ConfigureAwait(false);
    var existing = await _repository.GetAsync(executionId, ct).ConfigureAwait(false);
    var timestamp = existing?.TimestampUtc ?? DateTimeOffset.UtcNow;
    var trimmedDetails = TrimDetails(ExecutionLogSanitizer.SanitizeDetails(details?.ToList() ?? new List<ExecutionDetailItem>()));
    var entry = new ExecutionLogEntry {
      Id = executionId,
      TimestampUtc = timestamp,
      ExecutionType = "queue",
      FinalStatus = NormalizeStatus(finalStatus),
      ObjectRef = new ExecutionObjectReference("queue", queueId, queueName),
      Navigation = ExecutionNavigationBuilder.Build("queue", queueId, new ExecutionLogContext()),
      Hierarchy = existing?.Hierarchy ?? new ExecutionHierarchyContext(executionId, null, 0, null),
      Summary = TrimSummary(summary),
      Details = trimmedDetails,
      RetentionExpiresUtc = RetentionExpires(retention, timestamp)
    };
    // Feature 228: update an opened verbose entry. Write nothing when no entry exists.
    if (existing is not null) {
      await _repository.UpsertAsync(entry, ct).ConfigureAwait(false);
    }

    var standardId = string.IsNullOrWhiteSpace(runId) ? executionId : runId!;
    var start = await ReadStandardAsync(standardId, ct).ConfigureAwait(false);
    await WriteStandardAsync(
      StandardLogWriter.BuildQueueFinal(start, standardId, queueId, queueName, finalStatus, summary, timestamp, DateTimeOffset.UtcNow, entry.RetentionExpiresUtc, existing is not null),
      ct).ConfigureAwait(false);
  }

  public async Task<string> LogQueueRotateAsync(string currentRootId, string queueId, string queueName, CancellationToken ct = default) {
    var retention = await _retentionRepository.GetAsync(ct).ConfigureAwait(false);
    var now = DateTimeOffset.UtcNow;
    var continuationId = Guid.NewGuid().ToString("N");
    var existing = await _repository.GetAsync(currentRootId, ct).ConfigureAwait(false);
    var closedTimestamp = existing?.TimestampUtc ?? now;

    // Feature 228: with the verbose log off, close the old segment and open no new segment.
    // The caller keeps the new id. A later sequence start writes the root with EnsureQueueRootAsync.
    if (!await IsVerboseAsync(ct).ConfigureAwait(false)) {
      if (existing is not null) {
        var closingOff = existing.Details.Take(9).ToList();
        closingOff.Add(new ExecutionDetailItem(
          "rotation",
          "Log rotation: this run segment was closed after 24 hours. The verbose log is off, so no new segment was opened.",
          null,
          "normal"));
        await _repository.UpsertAsync(new ExecutionLogEntry {
          Id = currentRootId,
          TimestampUtc = closedTimestamp,
          ExecutionType = "queue",
          FinalStatus = "success",
          ObjectRef = existing.ObjectRef,
          Navigation = existing.Navigation,
          Hierarchy = existing.Hierarchy,
          Summary = TrimSummary($"Queue '{queueName}' log rotated after 24h; the verbose log is off, so no new segment was opened."),
          Details = closingOff,
          StepOutcomes = existing.StepOutcomes,
          RetentionExpiresUtc = RetentionExpires(retention, closedTimestamp),
          RotatedFromExecutionId = existing.RotatedFromExecutionId
        }, ct).ConfigureAwait(false);
      }

      return continuationId;
    }

    // The closing marker is appended last so it reads as the final entry of the segment being left
    // behind. Capped at 9 prior details so the marker itself can never be dropped by trimming.
    var closingDetails = (existing?.Details ?? Array.Empty<ExecutionDetailItem>()).Take(9).ToList();
    closingDetails.Add(new ExecutionDetailItem(
      "rotation",
      $"Log rotation: this run segment was closed after 24 hours. The run continues in execution {continuationId}.",
      new Dictionary<string, object?> { ["rotatedToExecutionId"] = continuationId },
      "normal"));

    var closed = new ExecutionLogEntry {
      Id = currentRootId,
      TimestampUtc = closedTimestamp,
      ExecutionType = "queue",
      // Terminal, not "running": this segment will never be finalized again (the run's eventual
      // finalize targets the newest segment), so leaving it "running" would dangle forever.
      FinalStatus = "success",
      ObjectRef = existing?.ObjectRef ?? new ExecutionObjectReference("queue", queueId, queueName),
      Navigation = existing?.Navigation ?? ExecutionNavigationBuilder.Build("queue", queueId, new ExecutionLogContext()),
      Hierarchy = existing?.Hierarchy ?? new ExecutionHierarchyContext(currentRootId, null, 0, null),
      Summary = TrimSummary($"Queue '{queueName}' log rotated after 24h; the run continues in a new segment."),
      Details = closingDetails,
      StepOutcomes = existing?.StepOutcomes ?? Array.Empty<ExecutionStepOutcome>(),
      RetentionExpiresUtc = retention.Enabled ? closedTimestamp.AddDays(Math.Max(1, retention.RetentionDays)) : DateTimeOffset.MaxValue,
      RotatedToExecutionId = continuationId,
      RotatedFromExecutionId = existing?.RotatedFromExecutionId
    };
    await _repository.UpsertAsync(closed, ct).ConfigureAwait(false);

    var continuation = new ExecutionLogEntry {
      Id = continuationId,
      TimestampUtc = now,
      ExecutionType = "queue",
      FinalStatus = "running",
      ObjectRef = new ExecutionObjectReference("queue", queueId, queueName),
      Navigation = ExecutionNavigationBuilder.Build("queue", queueId, new ExecutionLogContext()),
      Hierarchy = new ExecutionHierarchyContext(continuationId, null, 0, null),
      Summary = TrimSummary($"Queue '{queueName}' running; continuation of an earlier run segment."),
      // The opening marker is this segment's only detail at creation, so it reads first.
      Details = new[] {
        new ExecutionDetailItem(
          "rotation",
          $"Continuation of run segment {currentRootId}, which was closed by log rotation after 24 hours.",
          new Dictionary<string, object?> { ["rotatedFromExecutionId"] = currentRootId },
          "normal")
      },
      RetentionExpiresUtc = retention.Enabled ? now.AddDays(Math.Max(1, retention.RetentionDays)) : DateTimeOffset.MaxValue,
      RotatedFromExecutionId = currentRootId
    };
    await _repository.AddAsync(continuation, ct).ConfigureAwait(false);

    return continuationId;
  }

  public async Task LogQueueDeviceFaultAsync(string rootExecutionId, string queueId, string queueName, string reason, CancellationToken ct = default) {
    if (!await IsVerboseAsync(ct).ConfigureAwait(false)) return;
    await EnsureQueueRootAsync(rootExecutionId, queueId, queueName, ct).ConfigureAwait(false);
    var retention = await _retentionRepository.GetAsync(ct).ConfigureAwait(false);
    var now = DateTimeOffset.UtcNow;
    var context = new ExecutionLogContext {
      ParentExecutionId = rootExecutionId,
      RootExecutionId = rootExecutionId,
      Depth = 1
    };
    var entry = new ExecutionLogEntry {
      TimestampUtc = now,
      ExecutionType = "queue",
      FinalStatus = "failure",
      ObjectRef = new ExecutionObjectReference("queue", queueId, queueName),
      Navigation = ExecutionNavigationBuilder.Build("queue", queueId, new ExecutionLogContext()),
      Hierarchy = ExecutionHierarchyBuilder.Build(context),
      Summary = TrimSummary($"device_not_live: {reason}"),
      Details = new[] {
        new ExecutionDetailItem(
          "device",
          $"The device of queue '{queueName}' is not live ({reason}). The queue holds the firings that need the device, and runs them when the device is live again.",
          new Dictionary<string, object?> { ["reason"] = reason },
          "normal")
      },
      RetentionExpiresUtc = retention.Enabled ? now.AddDays(Math.Max(1, retention.RetentionDays)) : DateTimeOffset.MaxValue
    };
    await _repository.AddAsync(entry, ct).ConfigureAwait(false);
  }

  public async Task<ExecutionSubtreeProjection?> GetSubtreeAsync(string executionId, CancellationToken ct = default) {
    if (string.IsNullOrWhiteSpace(executionId)) return null;
    var entries = await _repository.GetSubtreeAsync(executionId, ct).ConfigureAwait(false);
    var root = entries.FirstOrDefault(e => string.Equals(e.Id, executionId, StringComparison.Ordinal))
               ?? await _repository.GetAsync(executionId, ct).ConfigureAwait(false);
    if (root is null) return null;

    return BuildSubtree(root, entries);
  }

  internal static ExecutionSubtreeProjection BuildSubtree(ExecutionLogEntry root, IReadOnlyList<ExecutionLogEntry> all) {
    var node = BuildTreeNode(root, all);
    return new ExecutionSubtreeProjection(root.Id, NormalizeStatus(root.FinalStatus), node);
  }

  private static ExecutionTreeNodeProjection BuildTreeNode(ExecutionLogEntry entry, IReadOnlyList<ExecutionLogEntry> all) {
    var nodeKind = (entry.ExecutionType ?? string.Empty).ToLowerInvariant() switch {
      "sequence" => "sequence",
      "queue" => "queue",
      _ => "command"
    };
    var children = new List<ExecutionTreeNodeProjection>();

    var directChildren = all
      .Where(e => string.Equals(e.Hierarchy.ParentExecutionId, entry.Id, StringComparison.Ordinal))
      .OrderBy(e => e.Hierarchy.SequenceIndex ?? int.MaxValue)
      .ThenBy(e => e.TimestampUtc)
      .ToList();
    // Correlate command-backed steps to their linked child execution entries by command id,
    // preserving invocation order so repeated commands map to the right child.
    var childrenByCommandId = directChildren
      .GroupBy(e => e.ObjectRef.ObjectId, StringComparer.Ordinal)
      .ToDictionary(g => g.Key, g => new Queue<ExecutionLogEntry>(g), StringComparer.Ordinal);

    if (entry.StepOutcomes.Count > 0) {
      foreach (var step in entry.StepOutcomes.OrderBy(s => s.StepOrder)) {
        ExecutionLogEntry? childEntry = null;
        if (!string.IsNullOrWhiteSpace(step.CommandId)
            && childrenByCommandId.TryGetValue(step.CommandId!, out var queue)
            && queue.Count > 0) {
          childEntry = queue.Dequeue();
        }

        if (childEntry is not null) {
          var childNode = BuildTreeNode(childEntry, all);
          children.Add(childNode with {
            Order = step.StepOrder,
            Label = string.IsNullOrWhiteSpace(step.CommandName) ? childNode.Label : step.CommandName!,
            Status = MapStepStatus(step.Outcome),
            Message = step.ReasonText ?? step.ReasonCode,
            AppliedDelayMs = step.AppliedDelayMs,
            CommandName = step.CommandName,
            DeepLink = BuildDeepLink(entry, step),
            // Feature 224: the guard belongs to the step of the parent sequence.
            // The subtree shows the same trace as the detail.
            ConditionTrace = step.ConditionTrace ?? childNode.ConditionTrace
          });
        }
        else {
          children.Add(BuildStepNode(entry, step));
        }
      }

      // Defensive: surface any child executions that were not matched to a step.
      foreach (var leftover in childrenByCommandId.Values.SelectMany(q => q)) {
        children.Add(BuildTreeNode(leftover, all));
      }
    }
    else {
      foreach (var childEntry in directChildren) {
        children.Add(BuildTreeNode(childEntry, all));
      }
    }

    return new ExecutionTreeNodeProjection(
      nodeKind,
      entry.Id,
      entry.Hierarchy.SequenceIndex ?? 0,
      entry.ObjectRef.DisplayNameSnapshot,
      NormalizeStatus(entry.FinalStatus),
      string.IsNullOrWhiteSpace(entry.Summary) ? null : entry.Summary,
      null,
      null,
      null,
      null,
      null,
      children) {
      TimestampUtc = entry.TimestampUtc,
      CancellationReason = entry.CancellationReason,
      TimeLimitMs = entry.TimeLimitMs
    };
  }

  private static ExecutionTreeNodeProjection BuildStepNode(ExecutionLogEntry entry, ExecutionStepOutcome step)
    => new(
      MapStepKind(step.StepType),
      null,
      step.StepOrder,
      ResolveStepLabel(step),
      // A condition step IS its verdict, so a false result is that step's failure. Every other
      // kind of step merely carries the trace that explains a gate decision — a command whose
      // gate was false was skipped, not broken — so there its own outcome decides the status.
      IsConditionStep(step) ? (step.ConditionTrace!.FinalResult ? "success" : "failure") : ResolveStepStatus(entry, step),
      step.ReasonText ?? step.ReasonCode,
      step.AppliedDelayMs,
      step.CommandName,
      step.DetailAttributes,
      step.ConditionTrace,
      BuildDeepLink(entry, step),
      Array.Empty<ExecutionTreeNodeProjection>()) {
      Parameters = ReadStepParameters(entry, step.StepOrder)
    };

  /// <summary>
  /// Gives the status of a step node that is not a condition step. Feature 200 (issue #414): a reschedule-self
  /// Cancel that removed its bookings did its work. Other steps with the outcome cancelled were cut off by a stop
  /// and keep the status failure. The status is calculated when the log is read, so the logs stored before the
  /// fix also show it.
  /// </summary>
  private static string ResolveStepStatus(ExecutionLogEntry entry, ExecutionStepOutcome step) {
    if (string.Equals(step.StepType, "reschedule-self", StringComparison.OrdinalIgnoreCase)) {
      if (string.Equals(step.Outcome, "cancelled", StringComparison.OrdinalIgnoreCase)) {
        return "success";
      }

      // Feature 200: a Cancel that has nothing to remove also did its work. Only the stored step detail
      // tells that a noop step is a Cancel step, so the option is read from it.
      if (string.Equals(step.Outcome, "noop", StringComparison.OrdinalIgnoreCase)
          && string.Equals(ReadRescheduleOption(entry, step.StepOrder), "Cancel", StringComparison.OrdinalIgnoreCase)) {
        return "success";
      }
    }

    return MapStepStatus(step.Outcome);
  }

  /// <summary>
  /// Reads the option of a reschedule-self step from the "step" detail item of the entry with the same step
  /// order (feature 200). The attributes are plain objects in memory and JSON elements after a read from disk,
  /// so both go through one JSON element. Gives null when the entry has no such item or no option.
  /// </summary>
  private static string? ReadRescheduleOption(ExecutionLogEntry entry, int stepOrder) {
    foreach (var item in entry.Details) {
      if (!string.Equals(item.Kind, "step", StringComparison.Ordinal) || item.Attributes is null) continue;
      if (!item.Attributes.TryGetValue("stepOrder", out var order)
          || !item.Attributes.TryGetValue("stepType", out var type)
          || !item.Attributes.TryGetValue("option", out var option)) continue;
      var orderElement = JsonSerializer.SerializeToElement(order);
      if (orderElement.ValueKind != JsonValueKind.Number || orderElement.GetInt32() != stepOrder) continue;
      var typeElement = JsonSerializer.SerializeToElement(type);
      if (typeElement.ValueKind != JsonValueKind.String
          || !string.Equals(typeElement.GetString(), "reschedule-self", StringComparison.OrdinalIgnoreCase)) continue;
      var optionElement = JsonSerializer.SerializeToElement(option);
      return optionElement.ValueKind == JsonValueKind.String ? optionElement.GetString() : null;
    }

    return null;
  }

  /// <summary>
  /// Reads the parameter values that the step used from the "parameters" detail item of the entry
  /// (feature 168). The attributes are plain objects in memory and JSON elements after a read from disk,
  /// so both go through one JSON element.
  /// </summary>
  private static List<ExecutionParameterProjection>? ReadStepParameters(ExecutionLogEntry entry, int stepOrder) {
    List<ExecutionParameterProjection>? result = null;
    foreach (var item in entry.Details) {
      if (!string.Equals(item.Kind, "parameters", StringComparison.Ordinal) || item.Attributes is null) continue;
      if (!item.Attributes.TryGetValue("stepOrder", out var order) || !item.Attributes.TryGetValue("resolvedParameters", out var list)) continue;
      var orderElement = JsonSerializer.SerializeToElement(order);
      if (orderElement.ValueKind != JsonValueKind.Number || orderElement.GetInt32() != stepOrder) continue;
      var listElement = JsonSerializer.SerializeToElement(list);
      if (listElement.ValueKind != JsonValueKind.Array) continue;
      result ??= new List<ExecutionParameterProjection>();
      foreach (var parameter in listElement.EnumerateArray()) {
        if (!parameter.TryGetProperty("name", out var name) || !parameter.TryGetProperty("value", out var value)) continue;
        var label = parameter.TryGetProperty("label", out var labelElement) && labelElement.ValueKind == JsonValueKind.String
          ? labelElement.GetString()
          : null;
        result.Add(new ExecutionParameterProjection(name.GetString() ?? string.Empty, value.GetString() ?? string.Empty, label));
      }
    }

    return result;
  }

  private static bool IsConditionStep(ExecutionStepOutcome step)
    => step.ConditionTrace is not null
       && string.Equals(step.StepType, "condition", StringComparison.OrdinalIgnoreCase);

  private static string MapStepKind(string? stepType)
    => (stepType ?? string.Empty).ToLowerInvariant() switch {
      "waitforimage" => "wait",
      "condition" => "condition",
      "loop" => "loop",
      "if" => "if",
      "primitivetap" or "tap" => "tap",
      "command" => "command",
      _ => "step"
    };

  internal static string MapStepStatus(string? outcome)
    => (outcome ?? string.Empty).ToLowerInvariant() switch {
      "executed" or "success" or "image_detected" or "image_absent" or "true" or "break" => "success",
      // A while loop whose condition finally goes false, and a count loop that runs every
      // iteration, have both done exactly what they were asked. Without these the runner's own
      // "false"/"Succeeded" loop statuses fell through to the failure default and painted a
      // healthy guard red on every single run.
      "false" or "succeeded" => "success",
      // A loop that ran out of iterations while opted out of failing (LoopConfig.ExitOnMaxIterations):
      // the body ran, the goal was not reached, and the sequence continued.
      "exhausted" => "not_executed",
      "failed" => "failure",
      // feature 065: self-reschedule outcomes. Scheduling the next firing is the step working.
      "scheduled" => "success",
      // feature 129: a restart step stopped and started the game. That is the step working.
      "restarted" => "success",
      // feature 174: a WaitForStill step ends with still or with the time limit. Both end the wait as designed.
      "still" or "timeout_elapsed" => "success",
      // feature 137: a notify step with a dedupe key either sent the alert or skipped it on purpose.
      "sent" or "suppressed" => "success",
      // feature 214: a goal-reached step ended the run. It has its own status.
      "goal_reached" => "goal_reached",
      "noop" => "skipped",
      // feature 067: if-step branch decisions — a taken branch is a success, a no-op is skipped.
      "then" or "else" => "success",
      "none" => "skipped",
      "no_break" => "no_break",
      "skipped" => "skipped",
      "not_executed" => "not_executed",
      "running" => "running",
      _ => "failure"
    };

  public Task<ExecutionLogPage> QueryAsync(ExecutionLogQuery query, CancellationToken ct = default) {
    var normalized = NormalizeQuery(query);
    return _repository.QueryAsync(normalized, ct);
  }

  public Task<ExecutionLogEntry?> GetAsync(string id, CancellationToken ct = default)
    => _repository.GetAsync(id, ct);

  public Task<ExecutionLogRetentionPolicy> GetRetentionAsync(CancellationToken ct = default)
    => _retentionRepository.GetAsync(ct);

  public async Task<ExecutionLogRetentionPolicy> UpdateRetentionAsync(bool enabled, int? retentionDays, int? cleanupIntervalMinutes, CancellationToken ct = default) {
    var current = await _retentionRepository.GetAsync(ct).ConfigureAwait(false);
    var updated = new ExecutionLogRetentionPolicy {
      Enabled = enabled,
      RetentionDays = retentionDays ?? current.RetentionDays,
      CleanupIntervalMinutes = cleanupIntervalMinutes ?? current.CleanupIntervalMinutes,
      UpdatedAtUtc = DateTimeOffset.UtcNow
    };
    return await _retentionRepository.SaveAsync(updated, ct).ConfigureAwait(false);
  }

  public async Task<ExecutionLogCleanupResult> CleanupExpiredAsync(CancellationToken ct = default) {
    var policy = await _retentionRepository.GetAsync(ct).ConfigureAwait(false);
    if (!policy.Enabled) return ExecutionLogCleanupResult.None;
    var retention = TimeSpan.FromDays(Math.Max(1, policy.RetentionDays));
    var now = DateTimeOffset.UtcNow;
    var verbose = await _repository.DeleteExpiredAsync(now, retention, ct).ConfigureAwait(false);
    if (_standardRepository is null) return verbose;

    var standard = await _standardRepository.DeleteExpiredAsync(now, retention, ct).ConfigureAwait(false);
    return new ExecutionLogCleanupResult(
      verbose.DeletedEntries + standard.DeletedEntries,
      verbose.DeletedStrayFiles + standard.DeletedStrayFiles,
      verbose.FailedDeletes + standard.FailedDeletes,
      verbose.FirstError ?? standard.FirstError);
  }

  public Task<StandardLogPage> QueryStandardAsync(StandardLogQuery query, CancellationToken ct = default)
    => _standardRepository is null
      ? Task.FromResult(new StandardLogPage(Array.Empty<StandardLogEntry>(), null))
      : _standardRepository.QueryAsync(query ?? new StandardLogQuery(), ct);

  public async Task<ExecutionLogSettings> GetSettingsAsync(CancellationToken ct = default)
    => _settingsRepository is null
      ? new ExecutionLogSettings { VerboseEnabled = true }
      : await _settingsRepository.GetAsync(ct).ConfigureAwait(false);

  public async Task<ExecutionLogSettings> UpdateSettingsAsync(bool verboseEnabled, CancellationToken ct = default)
    => _settingsRepository is null
      ? new ExecutionLogSettings { VerboseEnabled = true }
      : await _settingsRepository.SaveAsync(verboseEnabled, ct).ConfigureAwait(false);

  internal static ExecutionLogDetailProjection BuildDetailProjection(ExecutionLogEntry entry) {
    var summary = string.IsNullOrWhiteSpace(entry.Summary) ? "Execution completed." : entry.Summary;

    var relatedObjects = new List<ExecutionLogRelatedProjection>
    {
      new(
        entry.ObjectRef.DisplayNameSnapshot,
        entry.ObjectRef.ObjectType,
        entry.ObjectRef.ObjectId,
        true,
        null)
    };

    if (!string.IsNullOrWhiteSpace(entry.Navigation.ParentPath)) {
      relatedObjects.Add(new ExecutionLogRelatedProjection(
        "Parent execution",
        "execution",
        entry.Hierarchy.ParentExecutionId ?? string.Empty,
        !string.IsNullOrWhiteSpace(entry.Hierarchy.ParentExecutionId),
        string.IsNullOrWhiteSpace(entry.Hierarchy.ParentExecutionId) ? "Parent execution is unavailable." : null));
    }

    if (!string.IsNullOrWhiteSpace(entry.RotatedFromExecutionId)) {
      relatedObjects.Add(new ExecutionLogRelatedProjection(
        "Continued from earlier run segment",
        "execution",
        entry.RotatedFromExecutionId!,
        true,
        null));
    }

    if (!string.IsNullOrWhiteSpace(entry.RotatedToExecutionId)) {
      relatedObjects.Add(new ExecutionLogRelatedProjection(
        "Continues in newer run segment",
        "execution",
        entry.RotatedToExecutionId!,
        true,
        null));
    }

    var hasSnapshot = entry.Details.Any(detail =>
      string.Equals(detail.Kind, "snapshot", StringComparison.OrdinalIgnoreCase) ||
      (detail.Attributes?.ContainsKey("imageUrl") ?? false));

    var storedOrDerivedStepOutcomes = entry.StepOutcomes.Count > 0
      ? entry.StepOutcomes
      : BuildSequenceStepOutcomes(
        entry.ObjectRef.ObjectId,
        entry.ObjectRef.DisplayNameSnapshot,
        new ExecutionLogContext {
          SequenceId = entry.ObjectRef.ObjectId,
          SequenceLabel = entry.ObjectRef.DisplayNameSnapshot
        },
        entry.Details);

    var stepOutcomes = storedOrDerivedStepOutcomes
      .Select(step => new ExecutionLogStepProjection(
        ResolveSequenceId(entry, step),
        ResolveSequenceLabel(entry, step),
        step.StepId,
        ResolveStepLabel(step),
        ResolveStepLabel(step),
        step.CommandName,
        step.StepType,
        step.Outcome,
        step.ReasonText ?? step.ReasonCode ?? "Step completed.",
        step.DetailAttributes,
        BuildDeepLink(entry, step),
        step.ConditionTrace,
        step.AppliedDelayMs))
      .ToArray();

    return new ExecutionLogDetailProjection(
      summary,
      relatedObjects,
      hasSnapshot,
      hasSnapshot ? "Snapshot captured during execution." : null,
      stepOutcomes);
  }

  private static string NormalizeStatus(string status) {
    if (string.Equals(status, "success", StringComparison.OrdinalIgnoreCase)) return "success";
    if (string.Equals(status, "running", StringComparison.OrdinalIgnoreCase)) return "running";
    if (string.Equals(status, "goalReached", StringComparison.OrdinalIgnoreCase)) return "goalReached";
    return "failure";
  }

  private static List<ExecutionStepOutcome> BuildSequenceStepOutcomes(
    string sequenceId,
    string sequenceName,
    ExecutionLogContext context,
    IReadOnlyList<ExecutionDetailItem> details) {
    var results = new List<ExecutionStepOutcome>();
    var stepOrder = 1;

    foreach (var detail in details.Where(detail => string.Equals(detail.Kind, "step", StringComparison.OrdinalIgnoreCase))) {
      var attributes = detail.Attributes;
      var order = TryGetInt(attributes, "stepOrder") ?? stepOrder;
      stepOrder = Math.Max(stepOrder, order + 1);

      var status = TryGetString(attributes, "actionOutcome") ?? TryGetString(attributes, "status") ?? "executed";
      var stepType = TryGetString(attributes, "stepType") ?? "step";
      var reasonCode = TryGetString(attributes, "reasonCode");
      var resolvedSequenceId = TryGetString(attributes, "sequenceId") ?? context.SequenceId ?? sequenceId;
      var resolvedSequenceLabel = TryGetString(attributes, "sequenceLabel") ?? context.SequenceLabel ?? sequenceName;
      var resolvedStepId = TryGetString(attributes, "stepId") ?? context.StepId;
      var resolvedStepLabel = TryGetString(attributes, "stepLabel") ?? context.StepLabel;
      var resolvedCommandName = TryGetString(attributes, "commandName");
      var resolvedCommandId = TryGetString(attributes, "commandId");
      var appliedDelayMs = TryGetInt(attributes, "appliedDelayMs");
      var conditionTrace = TryGetConditionTrace(attributes, "conditionTrace")
                           ?? BuildConditionTraceFromAttributes(attributes);
      var detailAttributes = BuildWaitForImageDetailAttributes(attributes, stepType, reasonCode);

      results.Add(new ExecutionStepOutcome(
        order,
        stepType,
        status,
        reasonCode,
        detail.Message,
        resolvedSequenceId,
        resolvedStepId,
        resolvedSequenceLabel,
        resolvedStepLabel,
        conditionTrace,
        appliedDelayMs) {
        CommandName = resolvedCommandName,
        CommandId = resolvedCommandId,
        DetailAttributes = detailAttributes
      });
    }

    return results;
  }

  private static ExecutionLogStepDeepLinkProjection BuildDeepLink(ExecutionLogEntry entry, ExecutionStepOutcome step) {
    var sequenceId = ResolveSequenceId(entry, step);
    var sequenceLabel = ResolveSequenceLabel(entry, step);
    var stepLabel = ResolveStepLabel(step);
    if (string.IsNullOrWhiteSpace(sequenceId)) {
      return new ExecutionLogStepDeepLinkProjection(
        string.Empty,
        step.StepId,
        sequenceLabel,
        stepLabel,
        "sequence_missing",
        "/authoring/sequences",
        "/authoring/sequences");
    }

    if (string.IsNullOrWhiteSpace(step.StepId)) {
      var fallbackRoute = $"/authoring/sequences/{sequenceId}";
      return new ExecutionLogStepDeepLinkProjection(
        sequenceId,
        null,
        sequenceLabel,
        stepLabel,
        "step_missing",
        fallbackRoute,
        fallbackRoute);
    }

    return new ExecutionLogStepDeepLinkProjection(
      sequenceId,
      step.StepId,
      sequenceLabel,
      stepLabel,
      "resolved",
      $"/authoring/sequences/{sequenceId}?stepId={Uri.EscapeDataString(step.StepId)}",
      null);
  }

  private static string ResolveSequenceId(ExecutionLogEntry entry, ExecutionStepOutcome step)
    => string.IsNullOrWhiteSpace(step.SequenceId) ? entry.ObjectRef.ObjectId : step.SequenceId;

  private static string ResolveSequenceLabel(ExecutionLogEntry entry, ExecutionStepOutcome step)
    => string.IsNullOrWhiteSpace(step.SequenceLabel) ? entry.ObjectRef.DisplayNameSnapshot : step.SequenceLabel;

  private static string ResolveStepLabel(ExecutionStepOutcome step)
    => string.IsNullOrWhiteSpace(step.StepLabel)
      ? (string.IsNullOrWhiteSpace(step.StepType) ? $"Step {step.StepOrder}" : step.StepType)
      : step.StepLabel;

  private static string? TryGetString(Dictionary<string, object?>? attributes, string key) {
    if (attributes is null || !attributes.TryGetValue(key, out var value) || value is null) {
      return null;
    }

    return value switch {
      string s => s,
      _ => value.ToString()
    };
  }

  private static int? TryGetInt(Dictionary<string, object?>? attributes, string key) {
    if (attributes is null || !attributes.TryGetValue(key, out var value) || value is null) {
      return null;
    }

    return value switch {
      int intValue => intValue,
      long longValue => (int)longValue,
      JsonElement { ValueKind: JsonValueKind.Number } element when element.TryGetInt32(out var parsed) => parsed,
      string text when int.TryParse(text, out var parsed) => parsed,
      _ => null
    };
  }

  private static double? TryGetDouble(Dictionary<string, object?>? attributes, string key) {
    if (attributes is null || !attributes.TryGetValue(key, out var value) || value is null) {
      return null;
    }

    return value switch {
      double doubleValue => doubleValue,
      float floatValue => floatValue,
      decimal decimalValue => (double)decimalValue,
      JsonElement { ValueKind: JsonValueKind.Number } element when element.TryGetDouble(out var parsed) => parsed,
      string text when double.TryParse(text, out var parsed) => parsed,
      _ => null
    };
  }

  internal static ConditionEvaluationTrace? TryGetConditionTrace(Dictionary<string, object?>? attributes, string key) {
    if (attributes is null || !attributes.TryGetValue(key, out var value) || value is null) {
      return null;
    }

    if (value is ConditionEvaluationTrace trace) {
      return trace;
    }

    if (value is JsonElement element && element.ValueKind == JsonValueKind.Object) {
      var finalResult = element.TryGetProperty("finalResult", out var finalResultElement) && finalResultElement.ValueKind is JsonValueKind.True or JsonValueKind.False
        ? finalResultElement.GetBoolean()
        : false;
      var selectedBranch = element.TryGetProperty("selectedBranch", out var selectedBranchElement) && selectedBranchElement.ValueKind == JsonValueKind.String
        ? selectedBranchElement.GetString() ?? "none"
        : "none";
      var failureReason = element.TryGetProperty("failureReason", out var failureReasonElement) && failureReasonElement.ValueKind == JsonValueKind.String
        ? failureReasonElement.GetString()
        : null;

      return new ConditionEvaluationTrace(
        finalResult,
        selectedBranch,
        failureReason,
        ReadEntryList(element, "operandResults"),
        ReadEntryList(element, "operatorSteps"));
    }

    return null;
  }

  /// <summary>
  /// Feature 223: reads one list of objects of a stored condition trace. A missing or wrong property gives an
  /// empty list. Each value of an entry stays a <see cref="JsonElement"/>, and a JSON null becomes null.
  /// </summary>
  private static IReadOnlyList<Dictionary<string, object?>> ReadEntryList(JsonElement trace, string name) {
    if (!trace.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array) {
      return Array.Empty<Dictionary<string, object?>>();
    }

    var entries = new List<Dictionary<string, object?>>();
    foreach (var item in list.EnumerateArray()) {
      if (item.ValueKind != JsonValueKind.Object) continue;
      var entry = new Dictionary<string, object?>(StringComparer.Ordinal);
      foreach (var property in item.EnumerateObject()) {
        entry[property.Name] = property.Value.ValueKind == JsonValueKind.Null ? null : property.Value.Clone();
      }

      entries.Add(entry);
    }

    return entries;
  }

  private static ConditionEvaluationTrace? BuildConditionTraceFromAttributes(Dictionary<string, object?>? attributes) {
    var raw = TryGetString(attributes, "conditionResult");
    if (string.IsNullOrWhiteSpace(raw)) {
      return null;
    }

    var value = raw.Trim();
    if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)) {
      return new ConditionEvaluationTrace(true, "true", null, Array.Empty<Dictionary<string, object?>>(), Array.Empty<Dictionary<string, object?>>());
    }

    if (string.Equals(value, "false", StringComparison.OrdinalIgnoreCase)) {
      return new ConditionEvaluationTrace(false, "false", null, Array.Empty<Dictionary<string, object?>>(), Array.Empty<Dictionary<string, object?>>());
    }

    if (string.Equals(value, "error", StringComparison.OrdinalIgnoreCase)) {
      return new ConditionEvaluationTrace(false, "error", "condition-evaluation-error", Array.Empty<Dictionary<string, object?>>(), Array.Empty<Dictionary<string, object?>>());
    }

    return null;
  }

  private static WaitForImageDetailAttributes? BuildWaitForImageDetailAttributes(PrimitiveTapStepOutcome outcome) {
    if (!string.Equals(outcome.StepType, "waitForImage", StringComparison.OrdinalIgnoreCase)) {
      return null;
    }

    return new WaitForImageDetailAttributes(
      outcome.TimeoutMs,
      outcome.EffectiveTimeoutMs,
      outcome.ReferenceImageId,
      outcome.ConfiguredConfidence,
      outcome.Reason,
      outcome.ImageLoadStatus,
      outcome.MatchedImageId);
  }

  private static WaitForImageDetailAttributes? BuildWaitForImageDetailAttributes(
    Dictionary<string, object?>? attributes,
    string? stepType,
    string? reasonCode) {
    var transparentCount = TryGetInt(attributes, "transparentCaptureCount");
    if (!string.Equals(stepType, "waitForImage", StringComparison.OrdinalIgnoreCase)) {
      // Feature 232: a step that is not a wait step has detail attributes only when it saw transparent captures.
      return transparentCount is > 0
        ? new WaitForImageDetailAttributes(
          null, null, null, null, null, null,
          CaptureEvent: TryGetString(attributes, "captureEvent"),
          TransparentCaptureCount: transparentCount,
          TransparentWaitMs: TryGetLong(attributes, "transparentWaitMs"))
        : null;
    }

    return new WaitForImageDetailAttributes(
      TryGetInt(attributes, "timeoutMs"),
      TryGetInt(attributes, "effectiveTimeoutMs"),
      TryGetString(attributes, "referenceImageId"),
      TryGetDouble(attributes, "confidence"),
      TryGetString(attributes, "exitCondition") ?? reasonCode,
      TryGetString(attributes, "imageLoadStatus"),
      TryGetString(attributes, "matchedImageId"),
      TryGetString(attributes, "captureId"),
      TryGetLong(attributes, "frameAgeMs"),
      TryGetDouble(attributes, "bestScore"),
      TryGetInt(attributes, "passCount"),
      TryGetInt(attributes, "stalePassCount"),
      TryGetString(attributes, "staleReason"),
      TryGetString(attributes, "captureEvent"),
      transparentCount,
      TryGetLong(attributes, "transparentWaitMs"));
  }

  private static long? TryGetLong(Dictionary<string, object?>? attributes, string key) {
    if (attributes is null || !attributes.TryGetValue(key, out var value) || value is null) {
      return null;
    }

    return value switch {
      long longValue => longValue,
      int intValue => intValue,
      JsonElement { ValueKind: JsonValueKind.Number } element when element.TryGetInt64(out var parsed) => parsed,
      string text when long.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsed) => parsed,
      _ => null
    };
  }

  private static Dictionary<string, object?> BuildWaitForImageDetailAttributeMap(PrimitiveTapStepOutcome outcome) {
    var map = new Dictionary<string, object?> {
      ["stepOrder"] = outcome.StepOrder,
      ["stepType"] = outcome.StepType,
      ["status"] = outcome.Status,
      ["actionOutcome"] = outcome.Reason,
      ["reasonCode"] = outcome.Reason,
      ["timeoutMs"] = outcome.TimeoutMs,
      ["effectiveTimeoutMs"] = outcome.EffectiveTimeoutMs,
      ["referenceImageId"] = outcome.ReferenceImageId,
      ["confidence"] = outcome.ConfiguredConfidence,
      ["exitCondition"] = outcome.Reason,
      ["imageLoadStatus"] = outcome.ImageLoadStatus
    };
    // Feature 180: the image of a list that matched. Null is not written.
    if (outcome.MatchedImageId is not null) map["matchedImageId"] = outcome.MatchedImageId;
    return map;
  }

  private static string TrimSummary(string summary) {
    var text = string.IsNullOrWhiteSpace(summary) ? "Execution completed." : summary.Trim();
    return text.Length <= 240 ? text : text[..240];
  }

  private static IReadOnlyList<ExecutionDetailItem> TrimDetails(IReadOnlyList<ExecutionDetailItem> details) {
    if (details.Count <= 10) return details;
    var trimmed = details.Take(9).ToList();
    trimmed.Add(new ExecutionDetailItem("meta", "Additional details were truncated.", null, "normal"));
    return trimmed;
  }

  private static ExecutionLogQuery NormalizeQuery(ExecutionLogQuery? query) {
    var source = query ?? new ExecutionLogQuery();

    var sortByRaw = source.SortBy?.Trim();
    var normalizedSortBy = sortByRaw?.ToUpperInvariant() switch {
      "TIMESTAMP" => "timestamp",
      "OBJECTNAME" => "objectName",
      "STATUS" => "status",
      _ => "timestamp"
    };

    var normalizedDirection = string.Equals(source.SortDirection, "asc", StringComparison.OrdinalIgnoreCase)
      ? "asc"
      : "desc";

    return new ExecutionLogQuery {
      SortBy = normalizedSortBy,
      SortDirection = normalizedDirection,
      FilterTimestamp = source.FilterTimestamp,
      FilterObjectName = source.FilterObjectName,
      FilterStatus = source.FilterStatus,
      PageToken = source.PageToken,
      FromUtc = source.FromUtc,
      ToUtc = source.ToUtc,
      FinalStatus = source.FinalStatus,
      ObjectType = source.ObjectType,
      ObjectId = source.ObjectId,
      Origin = source.Origin,
      PageSize = source.PageSize <= 0 ? 50 : source.PageSize,
      Cursor = source.Cursor,
      RootsOnly = source.RootsOnly
    };
  }
}
