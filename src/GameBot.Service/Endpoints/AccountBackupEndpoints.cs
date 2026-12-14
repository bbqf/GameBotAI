using GameBot.Domain.AccountBackups;
using GameBot.Service.Services.AccountBackups;
using Microsoft.AspNetCore.Mvc;

namespace GameBot.Service.Endpoints;

/// <summary>The body of <c>PATCH /api/account-backups/{id}</c>. A missing member is no change.</summary>
internal sealed class AccountBackupPatch {
  public string? Name { get; set; }
  public string? Note { get; set; }
  /// <summary>True when the body has the member <c>note</c> (also with a null value).</summary>
  public bool HasNote { get; set; }
}

/// <summary>The endpoints of the account backups (feature 231, contracts/account-backups-api.md).</summary>
internal static class AccountBackupEndpoints {
  private const string Tag = "Account backups";

  public static IEndpointRouteBuilder MapAccountBackupEndpoints(this IEndpointRouteBuilder app) {
    app.MapGet(ApiRoutes.AccountDataDeclarations, (IAccountDataDeclarationStore store) => Results.Ok(new { items = store.ListEffective() }))
      .WithName("ListAccountDataDeclarations").WithTags(Tag);

    app.MapGet(ApiRoutes.AccountBackups + "/emulators", async (IAccountBackupService service, CancellationToken ct) => {
      if (!service.IsSupported) return Problem(AccountApiError.FromCode(501, AccountErrorCodes.NotSupported));
      var (found, items) = await service.ListEmulatorsAsync(ct).ConfigureAwait(false);
      return Results.Ok(new { ldPlayerFound = found, items });
    }).WithName("ListAccountBackupEmulators").WithTags(Tag);

    app.MapPost(ApiRoutes.AccountBackups + "/precheck", async (PrecheckRequest? body, IAccountBackupService service, CancellationToken ct) => {
      if (body is null) return Problem(AccountApiError.Plain(400, AccountErrorCodes.ValidationError, "The request has no body."));
      var result = await service.PrecheckAsync(body, ct).ConfigureAwait(false);
      return result.Error is not null ? Problem(result.Error) : Results.Ok(result.Value);
    }).WithName("PrecheckAccountJob").WithTags(Tag);

    app.MapGet(ApiRoutes.AccountBackupJobs, (int? limit, IAccountBackupService service) => {
      var max = limit ?? 20;
      if (max is < 1 or > 100) return Problem(AccountApiError.Plain(400, AccountErrorCodes.ValidationError, "limit must be 1 to 100."));
      return Results.Ok(new { items = service.ListJobs(max) });
    }).WithName("ListAccountJobs").WithTags(Tag);

    app.MapGet(ApiRoutes.AccountBackupJobs + "/{jobId}", (string jobId, IAccountBackupService service) =>
      service.FindJob(jobId) is { } job ? Results.Ok(job) : Problem(AccountApiError.FromCode(404, AccountErrorCodes.AccountJobNotFound)))
      .WithName("GetAccountJob").WithTags(Tag);

    app.MapPost(ApiRoutes.AccountBackupJobs + "/{jobId}/cancel", async (string jobId, IAccountBackupService service, CancellationToken ct) => {
      var result = await service.CancelAsync(jobId, ct).ConfigureAwait(false);
      return result.Error is not null ? Problem(result.Error) : Results.Accepted(value: result.Value);
    }).WithName("CancelAccountJob").WithTags(Tag);

    // US1: backup.
    app.MapPost(ApiRoutes.AccountBackups, async (StartBackupRequest? body, HttpContext http, IAccountBackupService service, CancellationToken ct) => {
      if (body is null) return Problem(AccountApiError.Plain(400, AccountErrorCodes.ValidationError, "The request has no body."));
      var result = await service.StartBackupAsync(body, GameInstallEndpoints.UserName(http), ct).ConfigureAwait(false);
      return result.Error is not null ? Problem(result.Error) : Results.Accepted($"{ApiRoutes.AccountBackupJobs}/{result.Value!.Id}", result.Value);
    }).WithName("StartAccountBackup").WithTags(Tag);

    app.MapGet(ApiRoutes.AccountBackups, (string? gameId, string? packageName, string? instanceName, IAccountBackupStore store, IRestoreRecordStore records) =>
      Results.Ok(new { items = store.List(gameId, packageName, instanceName), lastRestores = records.List() }))
      .WithName("ListAccountBackups").WithTags(Tag);

    app.MapGet(ApiRoutes.AccountBackups + "/{id}", (string id, IAccountBackupStore store) =>
      store.Find(id) is { } backup ? Results.Ok(backup) : Problem(AccountApiError.FromCode(404, AccountErrorCodes.AccountBackupNotFound)))
      .WithName("GetAccountBackup").WithTags(Tag);

    // US2: restore.
    app.MapPost(ApiRoutes.AccountBackupRestores, async (StartRestoreRequest? body, HttpContext http, IAccountBackupService service, CancellationToken ct) => {
      if (body is null) return Problem(AccountApiError.Plain(400, AccountErrorCodes.ValidationError, "The request has no body."));
      var result = await service.StartRestoreAsync(body, GameInstallEndpoints.UserName(http), ct).ConfigureAwait(false);
      return result.Error is not null ? Problem(result.Error) : Results.Accepted($"{ApiRoutes.AccountBackupJobs}/{result.Value!.Id}", result.Value);
    }).WithName("StartAccountRestore").WithTags(Tag);

    // US3: manage.
    app.MapPatch(ApiRoutes.AccountBackups + "/{id}", async (string id, HttpContext http, IAccountBackupStore store, AccountBackupService service) => {
      var patch = await ReadPatchAsync(http).ConfigureAwait(false);
      if (patch is null) return Problem(AccountApiError.Plain(400, AccountErrorCodes.ValidationError, "The body is not valid JSON."));
      if (patch.Name is not null && AccountBackup.ValidateName(patch.Name) is { } nameProblem) return Problem(AccountApiError.Plain(400, AccountErrorCodes.ValidationError, nameProblem));
      if (AccountBackup.ValidateNote(patch.Note) is { } noteProblem) return Problem(AccountApiError.Plain(400, AccountErrorCodes.ValidationError, noteProblem));
      var before = store.Find(id);
      var updated = store.Update(id, patch.Name, patch.HasNote, patch.Note);
      if (updated is null) return Problem(AccountApiError.FromCode(404, AccountErrorCodes.AccountBackupNotFound));
      var action = patch.Name is not null && patch.Name.Trim() != before?.Name ? "Rename" : "Note change";
      await service.WriteChangeLogAsync(action, updated, "done").ConfigureAwait(false);
      return Results.Ok(updated);
    }).WithName("UpdateAccountBackup").WithTags(Tag);

    app.MapDelete(ApiRoutes.AccountBackups + "/{id}", async (string id, bool? confirm, IAccountBackupStore store, AccountBackupService service) => {
      if (confirm != true) return Problem(AccountApiError.FromCode(400, AccountErrorCodes.ConfirmationRequired));
      var backup = store.Find(id);
      if (backup is null) return Problem(AccountApiError.FromCode(404, AccountErrorCodes.AccountBackupNotFound));
      if (service.IsBackupInUse(id)) return Problem(AccountApiError.FromCode(409, AccountErrorCodes.AccountBackupInUse));
      store.Delete(id);
      await service.WriteChangeLogAsync("Delete", backup, "done").ConfigureAwait(false);
      return Results.NoContent();
    }).WithName("DeleteAccountBackup").WithTags(Tag);

    app.MapGet(ApiRoutes.AccountBackups + "/{id}/download", (string id, HttpContext http, IAccountBackupStore store) => {
      var backup = store.Find(id);
      if (backup is null) return Problem(AccountApiError.FromCode(404, AccountErrorCodes.AccountBackupNotFound));
      var stream = new MemoryStream();
      AccountBackupArchive.Export(backup, store, stream);
      stream.Position = 0;
      http.Response.Headers.CacheControl = "no-store";
      return Results.File(stream, "application/zip", AccountBackupArchive.FileName(backup));
    }).WithName("DownloadAccountBackup").WithTags(Tag);

    app.MapPost(ApiRoutes.AccountBackups + "/import", async (HttpRequest request, [FromServices] IAccountBackupStore store,
        [FromServices] IAccountDataDeclarationStore declarations,
        [FromServices] AccountBackupService service, [FromServices] TimeProvider? time, CancellationToken ct) => {
      // The options come from the service container and not from a bound parameter, so the temporary folder is clearly
      // not request data (CodeQL path-injection).
      var options = request.HttpContext.RequestServices.GetRequiredService<AccountBackupOptions>();
      if (request.ContentLength > AccountBackupArchive.MaxBytes + (1024 * 1024)) {
        return await ImportError(service, AccountErrorCodes.InvalidBackupFile, "The file is larger than 50 MB.").ConfigureAwait(false);
      }
      if (!request.HasFormContentType) return await ImportError(service, AccountErrorCodes.InvalidBackupFile, "The body is not multipart/form-data.").ConfigureAwait(false);
      var form = await request.ReadFormAsync(ct).ConfigureAwait(false);
      var file = form.Files.GetFile("file");
      if (file is null) return await ImportError(service, AccountErrorCodes.InvalidBackupFile, "The form has no field file.").ConfigureAwait(false);
      if (file.Length > AccountBackupArchive.MaxBytes) return await ImportError(service, AccountErrorCodes.InvalidBackupFile, "The file is larger than 50 MB.").ConfigureAwait(false);

      using var buffer = new MemoryStream();
      await file.CopyToAsync(buffer, ct).ConfigureAwait(false);
      buffer.Position = 0;
      Directory.CreateDirectory(options.TempRoot);
      var result = AccountBackupArchive.Import(buffer, declarations, store, options.TempRoot, (time ?? TimeProvider.System).GetUtcNow());
      if (result.ErrorCode is not null) return await ImportError(service, result.ErrorCode, result.Details).ConfigureAwait(false);
      await service.WriteChangeLogAsync("Import", result.Backup, "done").ConfigureAwait(false);
      return Results.Created(ApiRoutes.AccountBackups + "/" + result.Backup!.Id, result.Backup);
    }).WithName("ImportAccountBackup").WithTags(Tag).DisableAntiforgery()
      .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(AccountBackupArchive.MaxBytes + (1024 * 1024)));

    return app;
  }

  private static async Task<IResult> ImportError(AccountBackupService service, string code, string? details) {
    await service.WriteChangeLogAsync("Import", null, "refused", code).ConfigureAwait(false);
    var status = code == AccountErrorCodes.GameNotSupported ? 409 : 400;
    var error = AccountApiError.FromCode(status, code);
    return Problem(details is null ? error : error with { FixSteps = error.FixSteps });
  }

  private static async Task<AccountBackupPatch?> ReadPatchAsync(HttpContext http) {
    try {
      using var doc = await System.Text.Json.JsonDocument.ParseAsync(http.Request.Body).ConfigureAwait(false);
      if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object) return null;
      var patch = new AccountBackupPatch();
      foreach (var p in doc.RootElement.EnumerateObject()) {
        if (p.NameEquals("name") && p.Value.ValueKind == System.Text.Json.JsonValueKind.String) patch.Name = p.Value.GetString();
        if (p.NameEquals("note")) {
          patch.HasNote = true;
          patch.Note = p.Value.ValueKind == System.Text.Json.JsonValueKind.String ? p.Value.GetString() : null;
        }
      }
      return patch;
    }
    catch (System.Text.Json.JsonException) {
      return null;
    }
  }

  /// <summary>Makes the problem details answer with the extensions <c>fixSteps</c>, <c>actions</c>, and <c>jobId</c>.</summary>
  internal static IResult Problem(AccountApiError error) {
    var extensions = new Dictionary<string, object?>(StringComparer.Ordinal) {
      ["fixSteps"] = error.FixSteps,
      ["actions"] = error.Actions
    };
    if (error.JobId is not null) extensions["jobId"] = error.JobId;
    return Results.Problem(statusCode: error.StatusCode, title: error.Code, detail: error.Detail, extensions: extensions);
  }
}
