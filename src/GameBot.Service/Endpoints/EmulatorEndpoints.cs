using GameBot.Domain.Emulators;
using GameBot.Service.Services.Emulators;

namespace GameBot.Service.Endpoints;

/// <summary>The endpoints of the emulator management (feature 234, contracts/emulators-api.md).</summary>
internal static class EmulatorEndpoints {
  private const string Tag = "Emulators";

  public static IEndpointRouteBuilder MapEmulatorEndpoints(this IEndpointRouteBuilder app) {
    app.MapGet(ApiRoutes.EmulatorTypes, async (IEmulatorManagementService service, CancellationToken ct) =>
      Results.Ok(await service.ListTypesAsync(ct).ConfigureAwait(false))).WithName("ListEmulatorTypes").WithTags(Tag);

    app.MapGet(ApiRoutes.Emulators, async (IEmulatorManagementService service, CancellationToken ct) =>
      Results.Ok(await service.ListAsync(ct).ConfigureAwait(false))).WithName("ListEmulators").WithTags(Tag);

    app.MapGet(ApiRoutes.EmulatorRecommended, (string? typeId, IEmulatorManagementService service) =>
      Answer(service.GetRecommended(typeId))).WithName("GetRecommendedEmulatorSettings").WithTags(Tag);

    app.MapPut(ApiRoutes.EmulatorRecommended, async (SaveRecommendedRequest? body, IEmulatorManagementService service, CancellationToken ct) => {
      if (body is null) return Problem(EmulatorApiError.Plain(400, EmulatorErrorCodes.ValidationError, "The request has no body."));
      return Answer(await service.SaveRecommendedAsync(body.TypeId, body.Settings, ct).ConfigureAwait(false));
    }).WithName("SaveRecommendedEmulatorSettings").WithTags(Tag);

    app.MapPost(ApiRoutes.Emulators + "/apply-recommended", async (ApplyRecommendedRequest? body, HttpContext http, IEmulatorManagementService service, CancellationToken ct) => {
      if (body is null) return Problem(EmulatorApiError.Plain(400, EmulatorErrorCodes.ValidationError, "The request has no body."));
      var result = await service.StartApplyRecommendedAsync(body.Keys, body.ConfirmRestart, GameInstallEndpoints.UserName(http), ct).ConfigureAwait(false);
      return result.Error is not null ? Problem(result.Error) : Results.Accepted(ApiRoutes.EmulatorJobs + "?batchId=" + result.Value!.BatchId, result.Value);
    }).WithName("ApplyRecommendedEmulatorSettings").WithTags(Tag);

    // Feature 240: the close limit of the idle close.
    app.MapGet(ApiRoutes.EmulatorIdleClose, (IdleCloseSettingsService idleClose) => Results.Ok(idleClose.Get()))
      .WithName("GetEmulatorIdleClose").WithTags(Tag);

    app.MapPut(ApiRoutes.EmulatorIdleClose, (SaveIdleCloseRequest? body, IdleCloseSettingsService idleClose) =>
      Answer(idleClose.Save(body))).WithName("SaveEmulatorIdleClose").WithTags(Tag);

    app.MapGet(ApiRoutes.EmulatorJobs, (string? batchId, int? limit, IEmulatorManagementService service) => {
      var max = limit ?? 20;
      if (max is < 1 or > 100) return Problem(EmulatorApiError.Plain(400, EmulatorErrorCodes.ValidationError, "limit must be 1 to 100."));
      return Results.Ok(new { items = service.ListJobs(batchId, max) });
    }).WithName("ListEmulatorJobs").WithTags(Tag);

    app.MapGet(ApiRoutes.EmulatorJobs + "/{id}", (string id, IEmulatorManagementService service) =>
      service.FindJob(id) is { } job ? Results.Ok(job) : Problem(EmulatorApiError.FromCode(EmulatorErrorCodes.JobNotFound)))
      .WithName("GetEmulatorJob").WithTags(Tag);

    app.MapPost(ApiRoutes.EmulatorJobs + "/{id}/retry", (string id, HttpContext http, IEmulatorManagementService service) => {
      var result = service.RetryJob(id, GameInstallEndpoints.UserName(http));
      return result.Error is not null ? Problem(result.Error) : Results.Accepted(ApiRoutes.EmulatorJobs + "/" + result.Value!.Id, result.Value);
    }).WithName("RetryEmulatorJob").WithTags(Tag);

    app.MapPost(ApiRoutes.EmulatorJobs + "/{id}/dismiss", (string id, IEmulatorManagementService service) =>
      service.DismissJob(id) is { } error ? Problem(error) : Results.NoContent())
      .WithName("DismissEmulatorJob").WithTags(Tag);

    app.MapPost(ApiRoutes.Emulators, async (CreateEmulatorRequest? body, HttpContext http, IEmulatorManagementService service, CancellationToken ct) => {
      var result = await service.StartCreateAsync(body, GameInstallEndpoints.UserName(http), ct).ConfigureAwait(false);
      return result.Error is not null ? Problem(result.Error) : Results.Accepted(ApiRoutes.EmulatorJobs + "/" + result.Value!.Id, result.Value);
    }).WithName("CreateEmulator").WithTags(Tag);

    app.MapGet(ApiRoutes.Emulators + "/{key}", async (string key, IEmulatorManagementService service, CancellationToken ct) =>
      Answer(await service.GetAsync(key, ct).ConfigureAwait(false))).WithName("GetEmulator").WithTags(Tag);

    app.MapPut(ApiRoutes.Emulators + "/{key}/settings", async (string key, ChangeSettingsRequest? body, IEmulatorManagementService service, CancellationToken ct) => {
      if (body is null) return Problem(EmulatorApiError.Plain(400, EmulatorErrorCodes.ValidationError, "The request has no body."));
      return Answer(await service.ChangeSettingsAsync(key, body.Settings, body.ConfirmRestart, ct).ConfigureAwait(false));
    }).WithName("ChangeEmulatorSettings").WithTags(Tag);

    app.MapPost(ApiRoutes.Emulators + "/{key}/start", async (string key, IEmulatorManagementService service, CancellationToken ct) => {
      var result = await service.StartAsync(key, ct).ConfigureAwait(false);
      return result.Error is not null ? Problem(result.Error) : Results.Accepted(ApiRoutes.Emulators + "/" + key, result.Value);
    }).WithName("StartEmulator").WithTags(Tag);

    app.MapPost(ApiRoutes.Emulators + "/{key}/stop", async (string key, bool? confirm, IEmulatorManagementService service, CancellationToken ct) =>
      Answer(await service.StopAsync(key, confirm == true, ct).ConfigureAwait(false))).WithName("StopEmulator").WithTags(Tag);

    app.MapDelete(ApiRoutes.Emulators + "/{key}", async (string key, bool? confirm, bool? skipBackup, HttpContext http, IEmulatorManagementService service, CancellationToken ct) => {
      var result = await service.StartDeleteAsync(key, confirm == true, skipBackup == true, GameInstallEndpoints.UserName(http), ct).ConfigureAwait(false);
      return result.Error is not null ? Problem(result.Error) : Results.Accepted(ApiRoutes.EmulatorJobs + "/" + result.Value!.Id, result.Value);
    }).WithName("DeleteEmulator").WithTags(Tag);

    return app;
  }

  private static IResult Answer<T>(EmulatorResult<T> result) where T : class =>
    result.Error is not null ? Problem(result.Error) : Results.Ok(result.Value);

  /// <summary>Makes the problem details answer with the extensions <c>fixSteps</c>, <c>fields</c>, and <c>queues</c>.</summary>
  internal static IResult Problem(EmulatorApiError error) {
    var extensions = new Dictionary<string, object?>(StringComparer.Ordinal) { ["fixSteps"] = error.FixSteps };
    if (error.Fields is not null) extensions["fields"] = error.Fields;
    if (error.Queues is not null) extensions["queues"] = error.Queues;
    return Results.Problem(statusCode: error.StatusCode, title: error.Code, detail: error.Detail, extensions: extensions);
  }
}
