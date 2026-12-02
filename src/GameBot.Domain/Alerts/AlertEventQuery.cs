using System.Globalization;

namespace GameBot.Domain.Alerts;

/// <summary>The request of an alert event query (feature 215). The caller checks the values.</summary>
public sealed record AlertEventQueryRequest {
  /// <summary>The sort column: time, status, queue, sequence, or text.</summary>
  public string SortBy { get; init; } = "time";

  /// <summary>The sort direction: asc or desc.</summary>
  public string SortDirection { get; init; } = "desc";

  /// <summary>A part of the time text. Blank means no filter.</summary>
  public string? FilterTime { get; init; }

  /// <summary>A part of the status text. Blank means no filter.</summary>
  public string? FilterStatus { get; init; }

  /// <summary>A part of the queue label. Blank means no filter.</summary>
  public string? FilterQueue { get; init; }

  /// <summary>A part of the sequence label. Blank means no filter.</summary>
  public string? FilterSequence { get; init; }

  /// <summary>A part of the extra text. Blank means no filter.</summary>
  public string? FilterText { get; init; }

  /// <summary>A part of any of the five texts. Blank means no filter.</summary>
  public string? Q { get; init; }

  /// <summary>The page number, 1 or more.</summary>
  public int Page { get; init; } = 1;

  /// <summary>The count of rows on a page.</summary>
  public int PageSize { get; init; } = 25;

  /// <summary>The offset of the client from UTC, in minutes.</summary>
  public int TzOffsetMinutes { get; init; }
}

/// <summary>One row of a result page: the event and its five display texts.</summary>
/// <param name="Event">The stored event.</param>
/// <param name="TimeText">The time as <c>yyyy-MM-dd HH:mm:ss</c> in the client offset.</param>
/// <param name="StatusText">The status text, for example "Goal reached".</param>
/// <param name="QueueLabel">The queue name, else the ID, else an empty text.</param>
/// <param name="SequenceLabel">The sequence name, else the ID, else an empty text.</param>
/// <param name="Text">The extra text, or an empty text.</param>
public sealed record AlertEventRow(AlertEvent Event, string TimeText, string StatusText, string QueueLabel, string SequenceLabel, string Text);

/// <summary>One page of a query result.</summary>
/// <param name="Items">The rows of the page.</param>
/// <param name="Total">The count of rows that match the filters, on all pages.</param>
/// <param name="Page">The page number of the request.</param>
/// <param name="PageSize">The page size of the request.</param>
public sealed record AlertEventPage(IReadOnlyList<AlertEventRow> Items, int Total, int Page, int PageSize);

/// <summary>Filters, sorts, and pages the alert events (feature 215, research R-006 and R-009).</summary>
public static class AlertEventQuery {
  private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

  /// <summary>Runs a query over a snapshot of the store.</summary>
  /// <param name="snapshot">The events in time order, oldest first.</param>
  /// <param name="request">The checked request.</param>
  /// <returns>The page. This method does not throw for a checked request.</returns>
  public static AlertEventPage Run(IReadOnlyList<AlertEvent> snapshot, AlertEventQueryRequest request) {
    ArgumentNullException.ThrowIfNull(snapshot);
    ArgumentNullException.ThrowIfNull(request);

    var offset = TimeSpan.FromMinutes(request.TzOffsetMinutes);
    var ascending = string.Equals(request.SortDirection, "asc", StringComparison.OrdinalIgnoreCase);
    var sortBy = request.SortBy.ToUpperInvariant();
    var skip = (long)(Math.Max(1, request.Page) - 1) * request.PageSize;
    var hasFilter = !string.IsNullOrWhiteSpace(request.FilterTime) || !string.IsNullOrWhiteSpace(request.FilterStatus)
      || !string.IsNullOrWhiteSpace(request.FilterQueue) || !string.IsNullOrWhiteSpace(request.FilterSequence)
      || !string.IsNullOrWhiteSpace(request.FilterText) || !string.IsNullOrWhiteSpace(request.Q);

    // Fast path: no filter and a sort by time. The snapshot is already in time order, so only the
    // rows of the page get their texts.
    if (!hasFilter && sortBy == "TIME") {
      var count = snapshot.Count;
      var items = new List<AlertEventRow>();
      for (long n = skip; n < count && items.Count < request.PageSize; n++) {
        var index = ascending ? (int)n : count - 1 - (int)n;
        items.Add(ToRow(snapshot[index], offset));
      }

      return new AlertEventPage(items, count, request.Page, request.PageSize);
    }

    var rows = new List<(AlertEventRow Row, int Index)>();
    for (var i = 0; i < snapshot.Count; i++) {
      var row = ToRow(snapshot[i], offset);
      if (Matches(row, request)) rows.Add((row, i));
    }

    Comparison<(AlertEventRow Row, int Index)> compare = sortBy switch {
      "STATUS" => (a, b) => string.Compare(a.Row.StatusText, b.Row.StatusText, StringComparison.OrdinalIgnoreCase),
      "QUEUE" => (a, b) => string.Compare(a.Row.QueueLabel, b.Row.QueueLabel, StringComparison.OrdinalIgnoreCase),
      "SEQUENCE" => (a, b) => string.Compare(a.Row.SequenceLabel, b.Row.SequenceLabel, StringComparison.OrdinalIgnoreCase),
      "TEXT" => (a, b) => string.Compare(a.Row.Text, b.Row.Text, StringComparison.OrdinalIgnoreCase),
      _ => (a, b) => a.Row.Event.OccurredAtUtc.CompareTo(b.Row.Event.OccurredAtUtc)
    };

    // Rows with the same sort value stay in time order, newest first.
    rows.Sort((a, b) => {
      var primary = compare(a, b);
      if (primary != 0) return ascending ? primary : -primary;
      var byTime = b.Row.Event.OccurredAtUtc.CompareTo(a.Row.Event.OccurredAtUtc);
      return byTime != 0 ? byTime : b.Index.CompareTo(a.Index);
    });

    var page = rows.Skip((int)Math.Min(skip, int.MaxValue)).Take(request.PageSize).Select(x => x.Row).ToList();
    return new AlertEventPage(page, rows.Count, request.Page, request.PageSize);
  }

  private static AlertEventRow ToRow(AlertEvent e, TimeSpan offset) => new(
    e,
    e.OccurredAtUtc.ToOffset(offset).ToString(TimeFormat, CultureInfo.InvariantCulture),
    AlertEventStatuses.TextOf(e.Status),
    Label(e.QueueName, e.QueueId),
    Label(e.SequenceName, e.SequenceId),
    e.Text ?? string.Empty);

  private static string Label(string? name, string? id) =>
    !string.IsNullOrWhiteSpace(name) ? name : id ?? string.Empty;

  private static bool Matches(AlertEventRow row, AlertEventQueryRequest request) =>
    Contains(row.TimeText, request.FilterTime)
    && Contains(row.StatusText, request.FilterStatus)
    && Contains(row.QueueLabel, request.FilterQueue)
    && Contains(row.SequenceLabel, request.FilterSequence)
    && Contains(row.Text, request.FilterText)
    && (string.IsNullOrWhiteSpace(request.Q)
      || Contains(row.TimeText, request.Q) || Contains(row.StatusText, request.Q) || Contains(row.QueueLabel, request.Q)
      || Contains(row.SequenceLabel, request.Q) || Contains(row.Text, request.Q));

  private static bool Contains(string text, string? part) =>
    string.IsNullOrWhiteSpace(part) || text.Contains(part, StringComparison.OrdinalIgnoreCase);
}
