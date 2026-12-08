using GameBot.Domain.Logging;

namespace GameBot.Service.Services.ExecutionLog;

/// <summary>
/// Builds the entries of the standard log (feature 228) from the data of the verbose log calls.
/// </summary>
internal static class StandardLogWriter {
  internal const int MaxMessageLength = 500;

  /// <summary>Builds the entry that a sequence start call writes. The result is "running".</summary>
  internal static StandardLogEntry BuildSequenceStart(
    string id,
    string sequenceId,
    string sequenceName,
    ExecutionLogContext? parentContext,
    DateTimeOffset startedAtUtc,
    DateTimeOffset retentionExpiresUtc,
    bool hasVerboseEntry,
    string? verboseRootId)
    => new() {
      Id = id,
      Kind = StandardLogKinds.Sequence,
      QueueId = QueueIdOf(parentContext),
      QueueName = QueueIdOf(parentContext) is null ? null : parentContext?.OriginatingQueueName,
      SequenceId = sequenceId,
      SequenceName = sequenceName,
      StartedAtUtc = startedAtUtc,
      EndedAtUtc = null,
      Result = StandardLogResults.Running,
      Origin = parentContext?.Origin,
      HasVerboseEntry = hasVerboseEntry,
      VerboseRootId = hasVerboseEntry ? verboseRootId : null,
      RetentionExpiresUtc = retentionExpiresUtc
    };

  /// <summary>
  /// Builds the final entry of a sequence run. It keeps the data of the start entry (<paramref name="start"/>)
  /// when it exists. Else it uses the context of the finalize call.
  /// </summary>
  internal static StandardLogEntry BuildSequenceFinal(
    StandardLogEntry? start,
    string id,
    string sequenceId,
    string sequenceName,
    string finalStatus,
    string summary,
    ExecutionLogContext context,
    IReadOnlyList<ExecutionStepOutcome> stepOutcomes,
    DateTimeOffset startedFallbackUtc,
    DateTimeOffset endedAtUtc,
    DateTimeOffset retentionExpiresUtc,
    bool hasVerboseEntryFallback,
    string? verboseRootIdFallback) {
    var (result, message) = ResolveResult(finalStatus, context, summary, stepOutcomes);
    var queueId = start is not null ? start.QueueId : QueueIdOf(context);
    var queueName = start is not null ? start.QueueName : (queueId is null ? null : context.OriginatingQueueName);
    var hasVerbose = start?.HasVerboseEntry ?? hasVerboseEntryFallback;
    var verboseRootId = start is not null ? start.VerboseRootId : verboseRootIdFallback;
    return new StandardLogEntry {
      Id = id,
      Kind = StandardLogKinds.Sequence,
      QueueId = queueId,
      QueueName = queueName,
      SequenceId = start?.SequenceId ?? sequenceId,
      SequenceName = start?.SequenceName ?? sequenceName,
      StartedAtUtc = start?.StartedAtUtc ?? startedFallbackUtc,
      EndedAtUtc = endedAtUtc,
      Result = result,
      GoalReached = string.Equals(result, StandardLogResults.Success, StringComparison.Ordinal) && context.GoalReached,
      Message = message,
      Origin = start?.Origin ?? context.Origin,
      HasVerboseEntry = hasVerbose,
      VerboseRootId = hasVerbose ? verboseRootId : null,
      RetentionExpiresUtc = start?.RetentionExpiresUtc ?? retentionExpiresUtc
    };
  }

  /// <summary>Builds the entry that a queue start call writes. The result is "running".</summary>
  internal static StandardLogEntry BuildQueueStart(
    string id,
    string queueId,
    string queueName,
    DateTimeOffset startedAtUtc,
    DateTimeOffset retentionExpiresUtc,
    bool hasVerboseEntry)
    => new() {
      Id = id,
      Kind = StandardLogKinds.Queue,
      QueueId = queueId,
      QueueName = queueName,
      StartedAtUtc = startedAtUtc,
      Result = StandardLogResults.Running,
      HasVerboseEntry = hasVerboseEntry,
      VerboseRootId = hasVerboseEntry ? id : null,
      RetentionExpiresUtc = retentionExpiresUtc
    };

  /// <summary>Builds the final entry of a queue run. The message is the run summary.</summary>
  internal static StandardLogEntry BuildQueueFinal(
    StandardLogEntry? start,
    string id,
    string queueId,
    string queueName,
    string finalStatus,
    string summary,
    DateTimeOffset startedFallbackUtc,
    DateTimeOffset endedAtUtc,
    DateTimeOffset retentionExpiresUtc,
    bool hasVerboseEntryFallback)
    => new() {
      Id = id,
      Kind = StandardLogKinds.Queue,
      QueueId = start?.QueueId ?? queueId,
      QueueName = start?.QueueName ?? queueName,
      StartedAtUtc = start?.StartedAtUtc ?? startedFallbackUtc,
      EndedAtUtc = endedAtUtc,
      Result = string.Equals(finalStatus, "success", StringComparison.OrdinalIgnoreCase)
        ? StandardLogResults.Success
        : StandardLogResults.Failure,
      Message = CutMessage(summary),
      HasVerboseEntry = start?.HasVerboseEntry ?? hasVerboseEntryFallback,
      VerboseRootId = (start?.HasVerboseEntry ?? hasVerboseEntryFallback) ? (start?.VerboseRootId ?? id) : null,
      RetentionExpiresUtc = start?.RetentionExpiresUtc ?? retentionExpiresUtc
    };

  /// <summary>
  /// Gives the result and the message of a sequence run (data model, "Result rules"). The final status of the
  /// verbose log and the flags of the context decide.
  /// </summary>
  internal static (string Result, string? Message) ResolveResult(
    string finalStatus,
    ExecutionLogContext context,
    string summary,
    IReadOnlyList<ExecutionStepOutcome> stepOutcomes) {
    if (string.Equals(finalStatus, "success", StringComparison.OrdinalIgnoreCase)
        || string.Equals(finalStatus, "goalReached", StringComparison.OrdinalIgnoreCase)) {
      return (StandardLogResults.Success, null);
    }

    if (string.Equals(finalStatus, "running", StringComparison.OrdinalIgnoreCase)) {
      return (StandardLogResults.Running, null);
    }

    var summaryText = string.IsNullOrWhiteSpace(summary) ? null : CutMessage(summary);
    if (!string.IsNullOrWhiteSpace(context.CancellationReason) || context.Stopped) {
      return (StandardLogResults.Cancelled, summaryText);
    }

    for (var i = stepOutcomes.Count - 1; i >= 0; i--) {
      var step = stepOutcomes[i];
      if (string.Equals(ExecutionLogService.MapStepStatus(step.Outcome), "failure", StringComparison.Ordinal)
          && !string.IsNullOrWhiteSpace(step.ReasonText)) {
        return (StandardLogResults.Failure, CutMessage(step.ReasonText));
      }
    }

    return (StandardLogResults.Failure, summaryText);
  }

  private static string? QueueIdOf(ExecutionLogContext? context)
    => string.IsNullOrWhiteSpace(context?.OriginatingQueueId) ? null : context!.OriginatingQueueId;

  private static string? CutMessage(string? text) {
    if (string.IsNullOrWhiteSpace(text)) return null;
    var trimmed = text.Trim();
    return trimmed.Length <= MaxMessageLength ? trimmed : trimmed[..MaxMessageLength];
  }
}
