using GameBot.Domain.Installs;
using GameBot.Service.Services.GameInstall;

namespace GameBot.Service.Endpoints;

/// <summary>The body of <c>POST /api/installs/{id}/accept-risk</c>.</summary>
internal sealed record AcceptRiskBody(bool? AcceptRisk);

/// <summary>The body of <c>POST /api/installs/{id}/gamepack-decision</c>.</summary>
internal sealed record GamepackDecisionBody(bool? GetGamepack);

/// <summary>The endpoints of the game install (feature 230, contracts/game-install-api.md).</summary>
internal static class GameInstallEndpoints {
  private const string Tag = "Game install";

  public static IEndpointRouteBuilder MapGameInstallEndpoints(this IEndpointRouteBuilder app) {
    app.MapPost(ApiRoutes.Installs, async (StartInstallRequest? body, HttpContext http, IGameInstallService service, CancellationToken ct) => {
      if (body is null) return Problem(InstallApiError.Plain(400, "validation_error", "The request has no body."));
      var result = await service.StartAsync(body, UserName(http), ct).ConfigureAwait(false);
      if (result.Error is not null) return Problem(result.Error);
      var view = result.Value!;
      return Results.Accepted($"{ApiRoutes.InstallRuns}/{view.Run.Id}", new { run = view.Run, jobs = view.Jobs });
    }).WithName("StartGameInstall").WithTags(Tag);

    app.MapGet(ApiRoutes.Installs, (int? limit, string? deviceSerial, string? gameId, string? runId, IGameInstallService service) => {
      var max = limit ?? 20;
      if (max is < 1 or > 100) return Problem(InstallApiError.Plain(400, "validation_error", "limit must be 1 to 100."));
      return Results.Ok(new { items = service.List(max, deviceSerial, gameId, runId) });
    }).WithName("ListGameInstalls").WithTags(Tag);

    app.MapGet(ApiRoutes.InstallEmulators, async (IGameInstallService service, CancellationToken ct) => {
      if (!service.IsSupported) return Problem(InstallApiError.FromCode(501, InstallErrorCodes.NotSupported));
      var list = await service.ListEmulatorsAsync(ct).ConfigureAwait(false);
      return Results.Ok(new { ldPlayerFound = list.LdPlayerFound, items = list.Items });
    }).WithName("ListInstallEmulators").WithTags(Tag);

    app.MapGet(ApiRoutes.InstallStatus, async (string? gameId, int? instanceIndex, string? deviceSerial, IGameInstallService service, CancellationToken ct) => {
      var result = await service.GetStatusAsync(gameId, instanceIndex, deviceSerial, ct).ConfigureAwait(false);
      return result.Error is not null ? Problem(result.Error) : Results.Ok(result.Value);
    }).WithName("GetGameInstallStatus").WithTags(Tag);

    app.MapGet(ApiRoutes.InstallRuns + "/{runId}", (string runId, IGameInstallService service) => {
      var view = service.GetRun(runId);
      return view is null
        ? Problem(InstallApiError.Plain(404, "install_run_not_found", "The install run does not exist."))
        : Results.Ok(new { run = view.Run, jobs = view.Jobs });
    }).WithName("GetGameInstallRun").WithTags(Tag);

    app.MapPost(ApiRoutes.InstallRuns + "/{runId}/cancel", async (string runId, IGameInstallService service, CancellationToken ct) => {
      var result = await service.CancelRunAsync(runId, ct).ConfigureAwait(false);
      return result.Error is not null ? Problem(result.Error) : Results.Accepted(value: new { run = result.Value!.Run, jobs = result.Value.Jobs });
    }).WithName("CancelGameInstallRun").WithTags(Tag);

    app.MapGet(ApiRoutes.Installs + "/{id}", (string id, IGameInstallService service) => {
      var job = service.Get(id);
      return job is null ? Problem(InstallApiError.Plain(404, "install_not_found", "The install does not exist.")) : Results.Ok(job);
    }).WithName("GetGameInstall").WithTags(Tag);

    app.MapPost(ApiRoutes.Installs + "/{id}/cancel", async (string id, IGameInstallService service, CancellationToken ct) => {
      var result = await service.CancelAsync(id, ct).ConfigureAwait(false);
      return result.Error is not null ? Problem(result.Error) : Results.Accepted(value: result.Value);
    }).WithName("CancelGameInstall").WithTags(Tag);

    app.MapGet(ApiRoutes.Installs + "/{id}/screen", async (string id, HttpContext http, IGameInstallService service, CancellationToken ct) => {
      if (!service.IsSupported) return Problem(InstallApiError.FromCode(501, InstallErrorCodes.NotSupported));
      var result = await service.GetScreenAsync(id, ct).ConfigureAwait(false);
      if (result.Error is not null) return Problem(result.Error);
      http.Response.Headers.CacheControl = "no-store";
      return Results.File(result.Value!, "image/png");
    }).WithName("GetGameInstallScreen").WithTags(Tag);

    app.MapPost(ApiRoutes.Installs + "/{id}/accept-risk", async (string id, AcceptRiskBody? body, HttpContext http, IGameInstallService service, CancellationToken ct) => {
      if (body?.AcceptRisk != true) {
        return Problem(InstallApiError.Plain(400, "risk_acceptance_required", "Confirm the risk with acceptRisk: true."));
      }
      var result = await service.AcceptRiskAsync(id, UserName(http), ct).ConfigureAwait(false);
      return result.Error is not null ? Problem(result.Error) : Results.Accepted(value: result.Value);
    }).WithName("AcceptGameInstallRisk").WithTags(Tag);

    app.MapPost(ApiRoutes.Installs + "/{id}/gamepack-decision", async (string id, GamepackDecisionBody? body, HttpContext http, IGameInstallService service, CancellationToken ct) => {
      if (body?.GetGamepack is not bool getGamepack) {
        return Problem(InstallApiError.Plain(400, "validation_error", "The field getGamepack is required."));
      }
      var result = await service.AnswerGamepackOfferAsync(id, getGamepack, UserName(http), ct).ConfigureAwait(false);
      return result.Error is not null ? Problem(result.Error) : Results.Accepted(value: result.Value);
    }).WithName("AnswerGameInstallGamepackOffer").WithTags(Tag);

    // Read only. Only a gamepack apply changes the list (research.md R-012).
    app.MapGet(ApiRoutes.TrustedGameCertificates, (string? packageName, GameBot.Domain.Installs.ITrustedGameCertificateStore store) => {
      var name = string.IsNullOrWhiteSpace(packageName) ? null : packageName.Trim();
      return Results.Ok(new { items = store.List(name) });
    }).WithName("ListTrustedGameCertificates").WithTags(Tag);

    // US3 (Advanced): the package folder.
    app.MapGet(ApiRoutes.PackageFiles, (PackageFolderService folder) => {
      var listing = folder.List();
      return listing is null
        ? Problem(InstallApiError.FromCode(409, InstallErrorCodes.PackagesFolderMissing))
        : Results.Ok(new { folder = listing.Folder, files = listing.Files });
    }).WithName("ListGamePackageFiles").WithTags(Tag);

    // US3 (Advanced): the saved sources.
    app.MapGet(ApiRoutes.InstallSources, (IInstallSourceRepository sources) => Results.Ok(new { items = sources.List() }))
      .WithName("ListInstallSources").WithTags(Tag);

    app.MapPost(ApiRoutes.InstallSources, (InstallSourceInput? body, IInstallSourceRepository sources) => {
      var (result, source, problem) = sources.Add(body ?? new InstallSourceInput(null, null, null, null));
      return result == InstallSourceChange.Ok
        ? Results.Created(ApiRoutes.InstallSources + "/" + source!.Id, source)
        : SourceProblem(result, problem);
    }).WithName("CreateInstallSource").WithTags(Tag);

    app.MapPut(ApiRoutes.InstallSources + "/{id}", (string id, InstallSourceInput? body, IInstallSourceRepository sources) => {
      var (result, source, problem) = sources.Update(id, body ?? new InstallSourceInput(null, null, null, null));
      return result == InstallSourceChange.Ok ? Results.Ok(source) : SourceProblem(result, problem);
    }).WithName("UpdateInstallSource").WithTags(Tag);

    app.MapDelete(ApiRoutes.InstallSources + "/{id}", (string id, IInstallSourceRepository sources) =>
      sources.Delete(id) ? Results.NoContent() : Problem(InstallApiError.FromCode(404, InstallErrorCodes.SavedSourceMissing)))
      .WithName("DeleteInstallSource").WithTags(Tag);

    return app;
  }

  private static IResult SourceProblem(InstallSourceChange result, string? problem) => result switch {
    InstallSourceChange.Missing => Problem(InstallApiError.FromCode(404, InstallErrorCodes.SavedSourceMissing)),
    InstallSourceChange.NameExists => Problem(InstallApiError.Plain(409, "source_name_exists", "A saved source with this name exists. Use another name.")),
    _ => Problem(InstallApiError.Plain(400, "validation_error", problem ?? "The values are not valid."))
  };

  /// <summary>The signed-in user name, or null when the authentication is off.</summary>
  internal static string? UserName(HttpContext http) =>
    http.User.Identity is { IsAuthenticated: true, Name: { Length: > 0 } name } ? name : null;

  /// <summary>Makes the problem details answer with the extensions <c>fixSteps</c>, <c>actions</c>, and <c>runId</c>.</summary>
  internal static IResult Problem(InstallApiError error) {
    var extensions = new Dictionary<string, object?>(StringComparer.Ordinal) {
      ["fixSteps"] = error.FixSteps,
      ["actions"] = error.Actions
    };
    if (error.RunId is not null) extensions["runId"] = error.RunId;
    return Results.Problem(statusCode: error.StatusCode, title: error.Code, detail: error.Detail, extensions: extensions);
  }
}
