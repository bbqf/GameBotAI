using System.Text.Json.Serialization;

namespace GameBot.Domain.Logging;

/// <summary>
/// The small part of an execution log entry that the execution log store keeps in memory (feature 229).
/// It has the fields that the filters, the sort, the subtree search, the start sweep, and the retention
/// cleanup use. It does not have the details. The store reads the full entry from its file on request.
/// </summary>
public sealed record ExecutionLogSummary(
  string Id,
  DateTimeOffset TimestampUtc,
  string FinalStatus,
  string ObjectType,
  string ObjectId,
  string DisplayNameSnapshot,
  string RootExecutionId,
  string? ParentExecutionId,
  string? Origin) {
  /// <summary>Makes the summary of a full entry.</summary>
  /// <param name="entry">The full entry. Must not be null.</param>
  /// <returns>The summary of the entry.</returns>
  public static ExecutionLogSummary From(ExecutionLogEntry entry) {
    ArgumentNullException.ThrowIfNull(entry);
    return new ExecutionLogSummary(
      entry.Id,
      entry.TimestampUtc,
      entry.FinalStatus,
      entry.ObjectRef.ObjectType,
      entry.ObjectRef.ObjectId,
      entry.ObjectRef.DisplayNameSnapshot,
      entry.Hierarchy.RootExecutionId,
      entry.Hierarchy.ParentExecutionId,
      entry.Origin);
  }
}

/// <summary>
/// The JSON read type for the start load of the execution log store (feature 229). It has only the
/// properties of <see cref="ExecutionLogSummary"/>. The JSON reader skips all other properties of the
/// file, so the large details make no objects.
/// </summary>
internal sealed class ExecutionLogSummaryFile {
  [JsonPropertyName("id")]
  public string? Id { get; set; }

  [JsonPropertyName("timestampUtc")]
  public DateTimeOffset TimestampUtc { get; set; }

  [JsonPropertyName("finalStatus")]
  public string? FinalStatus { get; set; }

  [JsonPropertyName("objectRef")]
  public ObjectRefPart? ObjectRef { get; set; }

  [JsonPropertyName("hierarchy")]
  public HierarchyPart? Hierarchy { get; set; }

  [JsonPropertyName("origin")]
  public string? Origin { get; set; }

  /// <summary>The object reference properties that the summary uses.</summary>
  internal sealed class ObjectRefPart {
    [JsonPropertyName("objectType")]
    public string? ObjectType { get; set; }

    [JsonPropertyName("objectId")]
    public string? ObjectId { get; set; }

    [JsonPropertyName("displayNameSnapshot")]
    public string? DisplayNameSnapshot { get; set; }
  }

  /// <summary>The hierarchy properties that the summary uses.</summary>
  internal sealed class HierarchyPart {
    [JsonPropertyName("rootExecutionId")]
    public string? RootExecutionId { get; set; }

    [JsonPropertyName("parentExecutionId")]
    public string? ParentExecutionId { get; set; }
  }

  /// <summary>
  /// Converts the read data to a summary. Returns null when the id, the object reference, or the
  /// hierarchy is missing, because then the file is not a valid entry.
  /// </summary>
  public ExecutionLogSummary? ToSummary() {
    if (string.IsNullOrWhiteSpace(Id) || ObjectRef is null || Hierarchy is null) return null;
    return new ExecutionLogSummary(
      Id,
      TimestampUtc,
      FinalStatus ?? "success",
      ObjectRef.ObjectType ?? string.Empty,
      ObjectRef.ObjectId ?? string.Empty,
      ObjectRef.DisplayNameSnapshot ?? string.Empty,
      Hierarchy.RootExecutionId ?? string.Empty,
      Hierarchy.ParentExecutionId,
      Origin);
  }
}
