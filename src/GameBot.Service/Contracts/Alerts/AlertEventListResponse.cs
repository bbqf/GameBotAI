using System.Text.Json.Serialization;

namespace GameBot.Service.Contracts.Alerts;

/// <summary>One row of the alert event table (feature 215).</summary>
internal sealed class AlertEventDto {
  /// <summary>The unique ID of the event.</summary>
  public string Id { get; init; } = string.Empty;

  /// <summary>The time of the record, UTC.</summary>
  public DateTimeOffset OccurredAtUtc { get; init; }

  /// <summary>The time text in the offset of the client.</summary>
  public string TimeText { get; init; } = string.Empty;

  /// <summary>The kind: run, device, or notify.</summary>
  public string Kind { get; init; } = string.Empty;

  /// <summary>The status key.</summary>
  public string Status { get; init; } = string.Empty;

  /// <summary>The status text.</summary>
  public string StatusText { get; init; } = string.Empty;

  /// <summary>The queue ID. Not in the answer when there is none.</summary>
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? QueueId { get; init; }

  /// <summary>The queue name, else the ID, else an empty text.</summary>
  public string QueueLabel { get; init; } = string.Empty;

  /// <summary>The sequence ID. Not in the answer when there is none.</summary>
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? SequenceId { get; init; }

  /// <summary>The sequence name, else the ID, else an empty text.</summary>
  public string SequenceLabel { get; init; } = string.Empty;

  /// <summary>The extra text. Not in the answer when there is none.</summary>
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? Text { get; init; }
}

/// <summary>One page of alert events (feature 215).</summary>
internal sealed class AlertEventListResponseDto {
  /// <summary>The rows of the page.</summary>
  public IReadOnlyList<AlertEventDto> Items { get; init; } = [];

  /// <summary>The count of rows that match the filters, on all pages.</summary>
  public int Total { get; init; }

  /// <summary>The page number.</summary>
  public int Page { get; init; }

  /// <summary>The page size.</summary>
  public int PageSize { get; init; }
}

/// <summary>The answer of a clear of the alert events (feature 216).</summary>
internal sealed class AlertEventClearResponseDto {
  /// <summary>The count of removed events.</summary>
  public int Removed { get; init; }
}
