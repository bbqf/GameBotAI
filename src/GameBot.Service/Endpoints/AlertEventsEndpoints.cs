using System.Globalization;
using GameBot.Domain.Alerts;
using GameBot.Service.Contracts.Alerts;
using Microsoft.AspNetCore.Mvc;

namespace GameBot.Service.Endpoints;

/// <summary>The endpoints of the alert event table (features 215 and 216).</summary>
internal static partial class AlertEventsEndpoints {
  private const int MaxFilterLength = 200;
  private static readonly string[] SortColumns = ["time", "status", "queue", "sequence", "text"];
  private static readonly string[] SortDirections = ["asc", "desc"];

  public static IEndpointRouteBuilder MapAlertEventEndpoints(this IEndpointRouteBuilder app) {
    var group = app.MapGroup(ApiRoutes.AlertEvents).WithTags("Alerts");
    group.WithMetadata(new ProducesResponseTypeAttribute(StatusCodes.Status401Unauthorized));

    group.MapGet("", (
      string? sortBy,
      string? sortDirection,
      string? filterTime,
      string? filterStatus,
      string? filterQueue,
      string? filterSequence,
      string? filterText,
      string? q,
      string? page,
      string? pageSize,
      string? tzOffsetMinutes,
      IAlertEventStore store) => {
        var request = TryBuild(sortBy, sortDirection, filterTime, filterStatus, filterQueue, filterSequence, filterText, q, page, pageSize, tzOffsetMinutes, out var failure);
        if (request is null) return failure!;

        var result = AlertEventQuery.Run(store.Snapshot(), request);
        return Results.Ok(new AlertEventListResponseDto {
          Items = result.Items.Select(ToDto).ToArray(),
          Total = result.Total,
          Page = result.Page,
          PageSize = result.PageSize
        });
      }).WithName("ListAlertEvents")
      .Produces<AlertEventListResponseDto>(StatusCodes.Status200OK)
      .Produces(StatusCodes.Status400BadRequest);

    group.MapDelete("", async (IAlertEventStore store, ILoggerFactory loggers, CancellationToken ct) => {
      var logger = loggers.CreateLogger(typeof(AlertEventsEndpoints).FullName!);
      try {
        var removed = await store.ClearAsync(ct).ConfigureAwait(false);
        Log.Cleared(logger, removed);
        return Results.Ok(new AlertEventClearResponseDto { Removed = removed });
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
        Log.ClearFailed(logger, ex.GetType().Name);
        return Results.Json(
          new { error = new { code = "clear_failed", message = "The alert events could not be removed.", hint = "Make sure that the service can write to its data folder, then try again." } },
          statusCode: StatusCodes.Status500InternalServerError);
      }
    }).WithName("ClearAlertEvents")
      .Produces<AlertEventClearResponseDto>(StatusCodes.Status200OK)
      .Produces(StatusCodes.Status500InternalServerError);

    return app;
  }

  private static partial class Log {
    [LoggerMessage(EventId = 12055, Level = LogLevel.Information, Message = "The operator cleared the alert events. {Count} events were removed.")]
    public static partial void Cleared(ILogger logger, int count);

    [LoggerMessage(EventId = 12056, Level = LogLevel.Warning, Message = "The alert events could not be cleared. Error type: {ErrorType}.")]
    public static partial void ClearFailed(ILogger logger, string errorType);
  }

  private static AlertEventQueryRequest? TryBuild(
    string? sortBy, string? sortDirection, string? filterTime, string? filterStatus, string? filterQueue, string? filterSequence,
    string? filterText, string? q, string? page, string? pageSize, string? tzOffsetMinutes, out IResult? failure) {
    failure = null;
    var sort = string.IsNullOrWhiteSpace(sortBy) ? "time" : sortBy.Trim();
    if (!SortColumns.Contains(sort, StringComparer.OrdinalIgnoreCase)) {
      failure = Invalid("The value of sortBy is not valid.", "Use time, status, queue, sequence, or text.");
      return null;
    }

    var direction = string.IsNullOrWhiteSpace(sortDirection) ? "desc" : sortDirection.Trim();
    if (!SortDirections.Contains(direction, StringComparer.OrdinalIgnoreCase)) {
      failure = Invalid("The value of sortDirection is not valid.", "Use asc or desc.");
      return null;
    }

    if (!TryNumber(page, 1, 1, int.MaxValue, out var pageNumber)) {
      failure = Invalid("The value of page is not valid.", "Use a number of 1 or more.");
      return null;
    }

    if (!TryNumber(pageSize, 25, 1, 100, out var size)) {
      failure = Invalid("The value of pageSize is not valid.", "Use a number from 1 to 100.");
      return null;
    }

    if (!TryNumber(tzOffsetMinutes, 0, -840, 840, out var offset)) {
      failure = Invalid("The value of tzOffsetMinutes is not valid.", "Use a number from -840 to 840.");
      return null;
    }

    foreach (var filter in new[] { filterTime, filterStatus, filterQueue, filterSequence, filterText, q }) {
      if (filter is { Length: > MaxFilterLength }) {
        failure = Invalid("A filter has more than 200 characters.", "Use a shorter filter.");
        return null;
      }
    }

    return new AlertEventQueryRequest {
      SortBy = sort,
      SortDirection = direction,
      FilterTime = filterTime,
      FilterStatus = filterStatus,
      FilterQueue = filterQueue,
      FilterSequence = filterSequence,
      FilterText = filterText,
      Q = q,
      Page = pageNumber,
      PageSize = size,
      TzOffsetMinutes = offset
    };
  }

  private static bool TryNumber(string? text, int fallback, int min, int max, out int value) {
    if (string.IsNullOrWhiteSpace(text)) {
      value = fallback;
      return true;
    }

    return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value) && value >= min && value <= max;
  }

  private static IResult Invalid(string message, string hint) =>
    Results.BadRequest(new { error = new { code = "invalid_query", message, hint } });

  private static AlertEventDto ToDto(AlertEventRow row) => new() {
    Id = row.Event.Id,
    OccurredAtUtc = row.Event.OccurredAtUtc,
    TimeText = row.TimeText,
    Kind = row.Event.Kind,
    Status = row.Event.Status,
    StatusText = row.StatusText,
    QueueId = row.Event.QueueId,
    QueueLabel = row.QueueLabel,
    SequenceId = row.Event.SequenceId,
    SequenceLabel = row.SequenceLabel,
    Text = row.Event.Text
  };
}
