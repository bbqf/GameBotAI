using GameBot.Domain.Alerts;
using GameBot.Service.Contracts.Alerts;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace GameBot.Service.Swagger;

/// <summary>
/// Feature 215: describes the alert event list. It adds the status enum and the texts of the fields and
/// of the query parameters of <c>GET /api/alerts/events</c>.
/// </summary>
internal sealed class AlertEventsSchemaFilter : ISchemaFilter, IOperationFilter {
  private static readonly Dictionary<string, string> FieldDescriptions = new(StringComparer.Ordinal) {
    ["id"] = "The unique ID of the event.",
    ["occurredAtUtc"] = "The time when the notification worker decided to send the message, in UTC.",
    ["timeText"] = "The time as yyyy-MM-dd HH:mm:ss in the offset of the client (tzOffsetMinutes).",
    ["kind"] = "The kind of the event: run, device, or notify.",
    ["status"] = "The status key of the event.",
    ["statusText"] = "The status text that the table shows, for example Goal reached.",
    ["queueId"] = "The queue ID. Not in the answer for a notify text outside a queue.",
    ["queueLabel"] = "The queue name, else the queue ID, else an empty text.",
    ["sequenceId"] = "The sequence ID. Not in the answer for a device alert.",
    ["sequenceLabel"] = "The sequence name, else the sequence ID, else an empty text.",
    ["text"] = "The extra text: the goal message, the device reason, or the text of the notify step. Not in the answer when there is none."
  };

  private static readonly Dictionary<string, string> ParameterDescriptions = new(StringComparer.Ordinal) {
    ["sortBy"] = "The sort column: time, status, queue, sequence, or text. The default is time.",
    ["sortDirection"] = "The sort direction: asc or desc. The default is desc.",
    ["filterTime"] = "Keep the rows with this part in the time text. The case is ignored. At most 200 characters.",
    ["filterStatus"] = "Keep the rows with this part in the status text. The case is ignored. At most 200 characters.",
    ["filterQueue"] = "Keep the rows with this part in the queue label. The case is ignored. At most 200 characters.",
    ["filterSequence"] = "Keep the rows with this part in the sequence label. The case is ignored. At most 200 characters.",
    ["filterText"] = "Keep the rows with this part in the extra text. The case is ignored. At most 200 characters.",
    ["q"] = "Keep the rows with this part in any of the five texts. The case is ignored. At most 200 characters.",
    ["page"] = "The page number, 1 or more. The default is 1.",
    ["pageSize"] = "The count of rows on a page, from 1 to 100. The default is 25.",
    ["tzOffsetMinutes"] = "The offset of the client from UTC in minutes, from -840 to 840. The default is 0."
  };

  public void Apply(OpenApiSchema schema, SchemaFilterContext context) {
    if (context.Type != typeof(AlertEventDto) || schema.Properties is null) return;

    foreach (var (name, description) in FieldDescriptions) {
      if (schema.Properties.TryGetValue(name, out var property)) property.Description = description;
    }

    if (schema.Properties.TryGetValue("status", out var status)) {
      status.Enum = AlertEventStatuses.All.Select(key => (IOpenApiAny)new OpenApiString(key)).ToList();
    }
  }

  public void Apply(OpenApiOperation operation, OperationFilterContext context) {
    if (operation.OperationId == "ClearAlertEvents") {
      operation.Summary = "Removes all alert events";
      operation.Description = "Removes all alert events from the list and from the disk. You cannot undo this.";
      if (operation.Responses.TryGetValue("200", out var cleared) && cleared.Content.TryGetValue("application/json", out var clearedJson)) {
        clearedJson.Example = new OpenApiObject { ["removed"] = new OpenApiInteger(132) };
      }

      return;
    }

    if (operation.OperationId != "ListAlertEvents") return;

    operation.Summary = "Lists the alert events";
    operation.Description = "Gives one page of the alert events of the notification worker. The filters and the sort apply to all stored events.";
    foreach (var parameter in operation.Parameters) {
      if (ParameterDescriptions.TryGetValue(parameter.Name, out var description)) parameter.Description = description;
      if (parameter.Name is "page" or "pageSize" or "tzOffsetMinutes") parameter.Schema = new OpenApiSchema { Type = "integer", Format = "int32" };
    }

    if (operation.Responses.TryGetValue("200", out var ok) && ok.Content.TryGetValue("application/json", out var json)) {
      json.Example = new OpenApiObject {
        ["items"] = new OpenApiArray {
          new OpenApiObject {
            ["id"] = new OpenApiString("3f2a9c1e5b7d4a6f8e0c1d2b3a4f5e6d"),
            ["occurredAtUtc"] = new OpenApiString("2026-12-02T13:45:10.123Z"),
            ["timeText"] = new OpenApiString("2026-12-02 14:45:10"),
            ["kind"] = new OpenApiString("run"),
            ["status"] = new OpenApiString("goalReached"),
            ["statusText"] = new OpenApiString("Goal reached"),
            ["queueId"] = new OpenApiString("q1"),
            ["queueLabel"] = new OpenApiString("Farm A"),
            ["sequenceId"] = new OpenApiString("s1"),
            ["sequenceLabel"] = new OpenApiString("Daily quest"),
            ["text"] = new OpenApiString("Level 40 reached")
          }
        },
        ["total"] = new OpenApiInteger(132),
        ["page"] = new OpenApiInteger(1),
        ["pageSize"] = new OpenApiInteger(25)
      };
    }
  }
}
