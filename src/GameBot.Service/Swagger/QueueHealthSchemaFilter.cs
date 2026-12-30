using System.Collections.Generic;
using GameBot.Service.Contracts.Queues;
using GameBot.Service.Services.QueueExecution;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace GameBot.Service.Swagger;

/// <summary>
/// Feature 096 (FR-009, issue #199): describes the pause fields on a queue's <c>health</c> block. The
/// service does not feed XML comments to Swagger, and it was the unpublished meaning of <c>paused</c> that
/// let an idle-paused queue be read as not paused. Feature 240 adds the text of two fields for a closed emulator.
/// </summary>
internal sealed class QueueHealthSchemaFilter : ISchemaFilter {
  private const string PausedDescription =
    "Whether the run is paused right now, for one of three reasons: an idle pause (routine; the game is backed out "
    + "between firings and the pause ends by itself when the next firing is due), a failure-policy pause "
    + "(the run is parked after too many consecutive failed cycles and is released only by "
    + "POST /api/queues/{id}/resume), or an operator pause (the operator asked for a pause with "
    + "POST /api/queues/{id}/pause, and the queue waits between sequences until a resume). pauseKind tells them apart. "
    + "A queue in the state 'pausing' is not paused yet: see operatorPause.";

  private const string OperatorPauseDescription =
    "The state of the operator pause: 'none', 'pausing' (a pause is requested and a sequence still runs), or 'paused' "
    + "(the queue waits between sequences and starts no new sequence). Start it with POST /api/queues/{id}/pause. "
    + "End it, or cancel it while 'pausing', with POST /api/queues/{id}/resume. This is not the 'Pause when idle' setting.";

  private const string PausedAtDescription =
    "When the reported pause began (service-local clock). Null when not paused.";

  private const string PauseReasonDescription =
    "Why the run is paused: 'idle pause: resumes at HH:mm' for an idle pause, a text starting "
    + "'failure policy:' for a failure-policy pause, or 'operator pause: waiting for resume'. Null when not paused.";

  private const string PauseKindDescription =
    $"Which pause is in force: '{QueuePauseKinds.Idle}', '{QueuePauseKinds.FailurePolicy}', or '{QueuePauseKinds.Operator}'; "
    + $"null when not paused. If more than one were in force at once, '{QueuePauseKinds.FailurePolicy}' is reported first, "
    + $"then '{QueuePauseKinds.Operator}', because they need an operator's resume.";

  private const string EmulatorClosedDescription =
    "True when GameBot closed the emulator of this queue for a long idle time and the emulator is not ready again.";

  private const string MonitorDeviceLivenessDescription =
    "The device liveness of the run: 'live' or 'not_live'. Null when the queue does not run, when the run has no "
    + "report, or when the state is unknown. It has the same values as in the queue list.";

  public void Apply(OpenApiSchema schema, SchemaFilterContext context) {
    if (schema.Properties is null) return;
    // Feature 240: the monitor also shows a missing device.
    if (context.Type == typeof(QueueMonitorResponse)) Describe(schema, "deviceLiveness", MonitorDeviceLivenessDescription);
    if (context.Type != typeof(QueueHealthResponse)) return;
    Describe(schema, "emulatorClosed", EmulatorClosedDescription);

    Describe(schema, "paused", PausedDescription);
    Describe(schema, "pausedAt", PausedAtDescription);
    Describe(schema, "pauseReason", PauseReasonDescription);
    Describe(schema, "operatorPause", OperatorPauseDescription);
    // Feature 106: the device liveness of the run.
    Describe(schema, "deviceLiveness", DeviceLivenessSchemaFilter.QueueDeviceLivenessDescription);
    // Feature 121: the last alert result also shows for a queue with no failure policy.
    Describe(schema, "lastNotificationAt",
      "When the last notification was tried: a queue sequence message or a device alert (feature 121). A device alert "
      + "sets it also when the queue has no failure policy and the notification level is none.");
    if (schema.Properties.TryGetValue("pauseKind", out var pauseKind)) {
      pauseKind.Description = PauseKindDescription;
      pauseKind.Enum = new List<IOpenApiAny> {
        new OpenApiString(QueuePauseKinds.Idle),
        new OpenApiString(QueuePauseKinds.FailurePolicy),
        new OpenApiString(QueuePauseKinds.Operator)
      };
    }
  }

  private static void Describe(OpenApiSchema schema, string property, string description) {
    if (schema.Properties.TryGetValue(property, out var propertySchema)) {
      propertySchema.Description = description;
    }
  }
}
