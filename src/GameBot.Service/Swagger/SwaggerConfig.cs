using System;
using System.Collections.Generic;
using System.Linq;
using GameBot.Service;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;
using GameBot.Service.Endpoints;

namespace GameBot.Service.Swagger;

internal static class SwaggerConfig {
  private static readonly string[] CommandsTags = ["Commands"];
  private static readonly string[] GamesTags = ["Games"];
  private static readonly string[] SequencesTags = ["Sequences"];
  private static readonly string[] SessionsTags = ["Sessions"];
  private static readonly string[] ConfigurationTags = ["Configuration"];
  private static readonly string[] TriggersTags = ["Triggers"];
  private static readonly string[] ImagesTags = ["Images"];
  private static readonly string[] MetricsTags = ["Metrics"];
  private static readonly string[] EmulatorsTags = ["Emulators"];

  public static IServiceCollection AddSwaggerDocs(this IServiceCollection services) {
    services.AddSwaggerGen(options => {
      options.SwaggerDoc("v1", new OpenApiInfo {
        Title = "GameBot API",
        Version = "v1",
        Description = "Canonical GameBot endpoints under /api",
      });

      options.TagActionsBy(api => {
        var tags = api.ActionDescriptor.EndpointMetadata.OfType<TagsAttribute>()
                      .SelectMany(t => t.Tags)
                      .ToList();
        if (tags.Count > 0) {
          return tags;
        }

        var derived = DeriveTags(api.RelativePath);
        if (derived.Length > 0) {
          return derived;
        }

        return Array.Empty<string>();
      });

      options.OperationFilter<SwaggerExamplesOperationFilter>();
    });

    return services;
  }

  private static string[] DeriveTags(string? relativePath) {
    if (string.IsNullOrWhiteSpace(relativePath)) {
      return Array.Empty<string>();
    }

    var path = "/" + relativePath.TrimStart('/');

    if (path.StartsWith(ApiRoutes.Commands, StringComparison.OrdinalIgnoreCase)) {
      return CommandsTags;
    }

    if (path.StartsWith(ApiRoutes.Games, StringComparison.OrdinalIgnoreCase)) {
      return GamesTags;
    }

    if (path.StartsWith(ApiRoutes.Sequences, StringComparison.OrdinalIgnoreCase)) {
      return SequencesTags;
    }

    if (path.StartsWith(ApiRoutes.Sessions, StringComparison.OrdinalIgnoreCase)) {
      return SessionsTags;
    }

    if (path.StartsWith(ApiRoutes.ConfigLogging, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(ApiRoutes.Config, StringComparison.OrdinalIgnoreCase)) {
      return ConfigurationTags;
    }

    if (path.StartsWith(ApiRoutes.Triggers, StringComparison.OrdinalIgnoreCase)) {
      return TriggersTags;
    }

    if (path.StartsWith(ApiRoutes.Images, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(ApiRoutes.ImageDetect, StringComparison.OrdinalIgnoreCase)) {
      return ImagesTags;
    }

    if (path.StartsWith(ApiRoutes.Metrics, StringComparison.OrdinalIgnoreCase)) {
      return MetricsTags;
    }

    if (path.StartsWith(ApiRoutes.Adb, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(ApiRoutes.Ocr, StringComparison.OrdinalIgnoreCase)) {
      return EmulatorsTags;
    }

    return Array.Empty<string>();
  }

  public static IApplicationBuilder UseSwaggerDocs(this IApplicationBuilder app) {
    app.UseSwagger();
    app.UseSwaggerUI(options => {
      options.SwaggerEndpoint("/swagger/v1/swagger.json", "GameBot API v1");
      options.DisplayRequestDuration();
      options.DocExpansion(Swashbuckle.AspNetCore.SwaggerUI.DocExpansion.List);
    });
    return app;
  }
}

internal sealed class SwaggerExamplesOperationFilter : IOperationFilter {
  public void Apply(OpenApiOperation operation, OperationFilterContext context) {
    var path = NormalizePath(context.ApiDescription.RelativePath);
    var isApiRoute = path.StartsWith(ApiRoutes.Base, StringComparison.OrdinalIgnoreCase);
    var isInstallerRoute = path.StartsWith("/installer", StringComparison.OrdinalIgnoreCase);
    var isVersioningRoute = path.StartsWith("/versioning", StringComparison.OrdinalIgnoreCase);
    if (!isApiRoute && !isInstallerRoute && !isVersioningRoute) {
      return;
    }

    var method = context.ApiDescription.HttpMethod ?? string.Empty;

    // Apply by path so examples appear even if tags are missing or reordered
    ApplyCommandExamples(operation, path, method, context);
    ApplyStepExamples(operation, path, method, context);
    ApplySequenceExamples(operation, path, method, context);
    ApplySessionExamples(operation, path, method, context);
    ApplyConfigurationExamples(operation, path, method, context);
    ApplyTriggerExamples(operation, path, method, context);
    ApplyGameExamples(operation, path, method, context);
    ApplyQueueExamples(operation, path, method, context);
    ApplyQueueTemplateExamples(operation, path, method, context);
    ApplyImageExamples(operation, path, method, context);
    ApplyExecutionLogExamples(operation, path, method, context);
    ApplyStepThroughExamples(operation, path, method, context);
    ApplyOcrReadExamples(operation, path, method, context);
    ApplyMonitoringExamples(operation, path, method, context);
    ApplyQuizExamples(operation, path, method, context);
    ApplyGamepackExamples(operation, path, method, context);
    ApplyGamepackSignatureExamples(operation, path, method, context);
    ApplyGamepackCatalogExamples(operation, path, method, context);
    ApplyManagedUpdateExamples(operation, path, method, context);
    ApplyQueueSettingsExamples(operation, path, method, context);
    ApplyVersionExamples(operation, path, method, context);
    ApplyUpdateExamples(operation, path, method, context);
    ApplyInstallerExamples(operation, path, method, context);
    ApplyBackupRestoreExamples(operation, path, method, context);
    ApplyCaptureStalenessDocs(operation, path, method, context);
    ApplySessionInputErrorDocs(operation, path, method, context);
    ApplyAuthExamples(operation, path, method, context);
    ApplyGameInstallExamples(operation, path, method, context);
    ApplyAccountBackupExamples(operation, path, method, context);
    ApplyEmulatorExamples(operation, path, method, context);
  }

  // Feature 231: game account backups.

  private static void ApplyAccountBackupExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (!IsMethod(method, HttpMethods.Post)) return;
    if (IsPath(path, ApiRoutes.AccountBackups + "/precheck")) {
      SetRequestExample(operation, new OpenApiObject {
        ["kind"] = new OpenApiString("restore"),
        ["backupId"] = new OpenApiString("3f2a9c1d4b5e6f708192a3b4c5d6e7f8"),
        ["instanceIndex"] = new OpenApiInteger(2)
      }, context, typeof(GameBot.Service.Services.AccountBackups.PrecheckRequest));
    }
    else if (IsPath(path, ApiRoutes.AccountBackups)) {
      SetRequestExample(operation, new OpenApiObject {
        ["gameId"] = new OpenApiString("pns"),
        ["instanceIndex"] = new OpenApiInteger(0),
        ["name"] = new OpenApiString("Main account"),
        ["confirmations"] = new OpenApiArray { new OpenApiString("rootRestart") }
      }, context, typeof(GameBot.Service.Services.AccountBackups.StartBackupRequest));
    }
    else if (IsPath(path, ApiRoutes.AccountBackupRestores)) {
      SetRequestExample(operation, new OpenApiObject {
        ["backupId"] = new OpenApiString("3f2a9c1d4b5e6f708192a3b4c5d6e7f8"),
        ["instanceIndex"] = new OpenApiInteger(2),
        ["confirmations"] = new OpenApiArray { new OpenApiString("replaceAccount") }
      }, context, typeof(GameBot.Service.Services.AccountBackups.StartRestoreRequest));
    }
  }

  // Feature 234: emulator management.

  private static OpenApiObject EmulatorSettingsExample() => new() {
    ["width"] = new OpenApiInteger(540),
    ["height"] = new OpenApiInteger(960),
    ["dpi"] = new OpenApiInteger(240),
    ["cpuCores"] = new OpenApiInteger(4),
    ["memoryMb"] = new OpenApiInteger(4096),
    ["fps"] = new OpenApiInteger(30),
    ["lockWindow"] = new OpenApiBoolean(true),
    ["autoRotate"] = new OpenApiBoolean(true),
    ["root"] = new OpenApiBoolean(false)
  };

  private static void ApplyEmulatorExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (IsPath(path, ApiRoutes.EmulatorIdleClose)) {
      ApplyIdleCloseDocs(operation, method, context);
    }
    else if (IsMethod(method, HttpMethods.Put) && IsPath(path, ApiRoutes.EmulatorRecommended)) {
      SetRequestExample(operation, new OpenApiObject {
        ["typeId"] = new OpenApiString("ldplayer"),
        ["settings"] = EmulatorSettingsExample()
      }, context, typeof(GameBot.Service.Services.Emulators.SaveRecommendedRequest));
    }
    else if (IsMethod(method, HttpMethods.Put) && IsPath(path, ApiRoutes.Emulators + "/{key}/settings")) {
      SetRequestExample(operation, new OpenApiObject {
        ["settings"] = EmulatorSettingsExample(),
        ["confirmRestart"] = new OpenApiBoolean(false)
      }, context, typeof(GameBot.Service.Services.Emulators.ChangeSettingsRequest));
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.Emulators + "/apply-recommended")) {
      SetRequestExample(operation, new OpenApiObject {
        ["keys"] = new OpenApiArray { new OpenApiString("ldplayer:3") },
        ["confirmRestart"] = new OpenApiBoolean(false)
      }, context, typeof(GameBot.Service.Services.Emulators.ApplyRecommendedRequest));
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.Emulators)) {
      SetRequestExample(operation, new OpenApiObject {
        ["typeId"] = new OpenApiString("ldplayer"),
        ["name"] = new OpenApiString("Farm-9"),
        ["applyRecommended"] = new OpenApiBoolean(true)
      }, context, typeof(GameBot.Service.Services.Emulators.CreateEmulatorRequest));
    }
  }

  // Feature 240: the close limit of the idle close.
  private const string IdleCloseDescription =
    "The close limit in minutes. It applies to queues with \"pause when idle\" on. When such a queue goes idle and its "
    + "next task is more than this time away, GameBot closes its emulator. GameBot starts the emulator again when the "
    + "task is due. The default is 20. The range is 0 to 1440. The value 0 turns the function off.";

  private static void ApplyIdleCloseDocs(OpenApiOperation operation, string method, OperationFilterContext context) {
    var isPut = IsMethod(method, HttpMethods.Put);
    operation.Summary ??= isPut ? "Change the close limit" : "Get the close limit";
    operation.Description ??= isPut
      ? IdleCloseDescription + " The next idle pause of each queue uses the new value. A current idle pause does not change."
      : IdleCloseDescription;
    if (isPut) {
      SetRequestExample(operation, new OpenApiObject { ["idleCloseMinutes"] = new OpenApiInteger(45) },
        context, typeof(GameBot.Service.Services.Emulators.SaveIdleCloseRequest));
    }
    SetResponseExample(operation, "200", new OpenApiObject {
      ["idleCloseMinutes"] = new OpenApiInteger(isPut ? 45 : 20),
      ["defaultMinutes"] = new OpenApiInteger(20),
      ["minMinutes"] = new OpenApiInteger(0),
      ["maxMinutes"] = new OpenApiInteger(1440)
    }, context, typeof(GameBot.Service.Services.Emulators.IdleCloseResult));
  }

  // Feature 230: game install in the emulator.

  private const string ExampleFingerprint = "AB:CD:EF:01:23:45:67:89:AB:CD:EF:01:23:45:67:89:AB:CD:EF:01:23:45:67:89:AB:CD:EF:01:23:45:67:89";

  private static OpenApiObject InstallSourceExample() => new() {
    ["name"] = new OpenApiString("Own mirror"),
    ["downloadUrl"] = new OpenApiString("https://files.example.org/game.apk"),
    ["packageName"] = new OpenApiString("com.example.game"),
    ["certificateSha256"] = new OpenApiString(ExampleFingerprint)
  };

  private static void ApplyGameInstallExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    var isSources = IsPath(path, ApiRoutes.InstallSources);
    var isSource = IsPath(path, ApiRoutes.InstallSources + "/{id}");
    if ((isSources && IsMethod(method, HttpMethods.Post)) || (isSource && IsMethod(method, HttpMethods.Put))) {
      SetRequestExample(operation, InstallSourceExample(), context, typeof(GameBot.Domain.Installs.InstallSourceInput));
      var saved = InstallSourceExample();
      saved["id"] = new OpenApiString("src-1");
      saved["createdAtUtc"] = new OpenApiString("2026-12-14T10:00:00Z");
      saved["updatedAtUtc"] = new OpenApiString("2026-12-14T10:00:00Z");
      SetResponseExample(operation, isSources ? "201" : "200", saved, context, typeof(GameBot.Domain.Installs.InstallSource));
      return;
    }
    if (IsPath(path, ApiRoutes.PackageFiles) && IsMethod(method, HttpMethods.Get)) {
      SetResponseExample(operation, "200", new OpenApiObject {
        ["folder"] = new OpenApiString(@"C:\ProgramData\GameBot\packages"),
        ["files"] = new OpenApiArray {
          new OpenApiObject {
            ["fileName"] = new OpenApiString("game-7.0.159.apkm"),
            ["kind"] = new OpenApiString("apkm"),
            ["sizeBytes"] = new OpenApiLong(524288000),
            ["modifiedAtUtc"] = new OpenApiString("2026-12-14T10:00:00Z"),
            ["packageName"] = new OpenApiString("com.example.game"),
            ["versionName"] = new OpenApiString("7.0.159"),
            ["versionCode"] = new OpenApiLong(70159)
          }
        }
      }, context, typeof(GameBot.Service.Services.GameInstall.PackageFolderListing));
      return;
    }
    if (!IsMethod(method, HttpMethods.Post)) return;
    if (IsPath(path, ApiRoutes.Installs)) {
      SetRequestExample(operation, new OpenApiObject {
        ["gameId"] = new OpenApiString("game-1"),
        ["instanceIndexes"] = new OpenApiArray { new OpenApiInteger(0), new OpenApiInteger(1) },
        ["sourceType"] = new OpenApiString("googlePlay"),
        ["timeoutMinutes"] = new OpenApiInteger(30)
      }, context, typeof(GameBot.Service.Services.GameInstall.StartInstallRequest));
    }
    else if (IsPath(path, ApiRoutes.Installs + "/{id}/accept-risk")) {
      SetRequestExample(operation, new OpenApiObject { ["acceptRisk"] = new OpenApiBoolean(true) }, context, typeof(AcceptRiskBody));
    }
    else if (IsPath(path, ApiRoutes.Installs + "/{id}/gamepack-decision")) {
      SetRequestExample(operation, new OpenApiObject { ["getGamepack"] = new OpenApiBoolean(true) }, context, typeof(GamepackDecisionBody));
    }
  }

  // ── Feature 106 (FR-020): capture staleness headers and device errors ───────────────────────

  private static void ApplyCaptureStalenessDocs(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (!IsMethod(method, HttpMethods.Get)) return;
    var isScreenshot = IsPath(path, ApiRoutes.EmulatorScreenshot);
    var isSnapshot = IsPath(path, ApiRoutes.Sessions + "/{id}/snapshot");
    if (!isScreenshot && !isSnapshot) return;

    if (!operation.Responses.TryGetValue("200", out var ok)) {
      ok = new OpenApiResponse { Description = "Success" };
      operation.Responses["200"] = ok;
    }
    ok.Headers ??= new Dictionary<string, OpenApiHeader>();
    var when = isSnapshot
      ? " The snapshot is a direct capture; it has this header only when a capture loop runs, or ran, for the session."
      : string.Empty;
    ok.Headers["X-Capture-Age-Ms"] = CaptureHeader(
      "Milliseconds since the frame was captured, as an integer. 0 for a direct capture." + when, "integer");
    ok.Headers["X-Capture-Unchanged-Ms"] = CaptureHeader(
      "Milliseconds since the frame bytes last changed, as an integer. 0 for a direct capture when no capture loop runs." + when, "integer");
    var frameStale = isScreenshot
      ? " For a frame of the capture loop, also 'true' when the frame is older than max(FrameMaxAgeMs, 2 x capture "
        + "interval), or when it is a stale repeat (the same bytes again after a failed capture)."
      : string.Empty;
    ok.Headers["X-Capture-Stale"] = CaptureHeader(
      "'true' or 'false': the stale flag of the session liveness (see GET /api/sessions/{id}/health). 'false' for a "
      + "direct capture when no capture loop runs. A stale frame alone does not mean that the device is not live."
      + frameStale + when, "string");
    if (isScreenshot) {
      ok.Headers["X-Capture-Id"] = CaptureHeader(
        "The id of the stored capture. Use it as sourceCaptureId of POST /api/images/crop. For a frame of the capture "
        + "loop, it is the frame id: each call that returns the same frame gives the same id. A direct capture gets a "
        + "new id.", "string");
    }

    var timeoutExample = isScreenshot
      ? new OpenApiObject {
        ["error"] = new OpenApiString("capture_timeout"),
        ["message"] = new OpenApiString("The device did not return a screenshot in 10000 ms. Check the emulator, or restart it.")
      }
      : SessionError("capture_timeout", "The device did not return a screenshot in 10000 ms.", "Check the emulator, or restart it.");
    SetResponseExample(operation, "504", timeoutExample, context);
    operation.Responses["504"].Description =
      "capture_timeout: the direct capture did not complete in CaptureTimeoutMs (configuration Service:DeviceLiveness). "
      + "The service stopped the adb process.";

    // Feature 232: a fully transparent capture is never returned.
    ok.Headers["X-Capture-Transparent"] = CaptureHeader(
      "'true' when a fully transparent capture came after the returned frame, else 'false'. The body is never a fully "
      + "transparent frame. A direct capture has 'false'.", "string");
    var transparentExample = isScreenshot
      ? new OpenApiObject {
        ["error"] = new OpenApiString("capture_transparent"),
        ["hint"] = new OpenApiString("The emulator returns only fully transparent screenshots. Wait some seconds and retry, or restart the emulator.")
      }
      : SessionError("capture_transparent", "The device returned only fully transparent screenshots for 10000 ms.", "Wait some seconds and retry, or restart the emulator.");
    var transparentText = "capture_transparent: the device returned only fully transparent screenshots for TransparentWaitMs "
      + "(configuration Service:DeviceLiveness, default 10000, range 0 to 60000).";
    if (operation.Responses.TryGetValue("503", out var unavailable)) {
      unavailable.Description = string.IsNullOrWhiteSpace(unavailable.Description)
        ? transparentText
        : unavailable.Description + " " + transparentText;
    }
    else {
      SetResponseExample(operation, "503", transparentExample, context);
      operation.Responses["503"].Description = transparentText;
    }
  }

  // ── Feature 187: sign-in API examples ───────────────────────────────────────────────────────

  private static void ApplyAuthExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (!path.StartsWith(ApiRoutes.Auth, StringComparison.OrdinalIgnoreCase)) return;

    var credential = new OpenApiObject {
      ["id"] = new OpenApiString("AQID"),
      ["rawId"] = new OpenApiString("AQID"),
      ["type"] = new OpenApiString("public-key"),
      ["response"] = new OpenApiObject()
    };
    var ceremonyId = new OpenApiString("c2VydmljZS1jZXJlbW9ueQ");
    var options = new OpenApiObject {
      ["ceremonyId"] = ceremonyId,
      ["publicKey"] = new OpenApiObject { ["challenge"] = new OpenApiString("Y2hhbGxlbmdl") }
    };
    var passkey = new OpenApiObject {
      ["id"] = new OpenApiString("3fa9c1d2"),
      ["name"] = new OpenApiString("My phone"),
      ["createdUtc"] = new OpenApiString("2026-11-10T18:00:00Z"),
      ["lastUsedUtc"] = new OpenApiString("2026-11-11T07:30:00Z"),
      ["current"] = new OpenApiBoolean(true)
    };

    if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.AuthStatus)) {
      SetResponseExample(operation, "200", new OpenApiObject {
        ["signInEnabled"] = new OpenApiBoolean(true),
        ["signedIn"] = new OpenApiBoolean(false),
        ["passkeysSupportedHere"] = new OpenApiBoolean(true),
        ["source"] = new OpenApiString("internet"),
        ["publicOrigin"] = new OpenApiNull(),
        ["tokenAccessHere"] = new OpenApiBoolean(false)
      }, context, typeof(GameBot.Service.Models.AuthStatusResponse));
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.AuthSignInOptions)) {
      SetResponseExample(operation, "200", options, context, typeof(GameBot.Service.Models.AuthCeremonyResponse));
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.AuthSignInComplete)) {
      SetRequestExample(operation, new OpenApiObject { ["ceremonyId"] = ceremonyId, ["credential"] = credential }, context, typeof(GameBot.Service.Models.SignInCompleteRequest));
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.AuthRegisterOptions)) {
      SetRequestExample(operation, new OpenApiObject { ["code"] = new OpenApiString("ABCD-EFGH") }, context, typeof(GameBot.Service.Models.RegisterOptionsRequest));
      SetResponseExample(operation, "200", options, context, typeof(GameBot.Service.Models.AuthCeremonyResponse));
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.AuthRegisterComplete)) {
      SetRequestExample(operation, new OpenApiObject {
        ["ceremonyId"] = ceremonyId,
        ["name"] = new OpenApiString("My phone"),
        ["credential"] = credential
      }, context, typeof(GameBot.Service.Models.RegisterCompleteRequest));
    }
    else if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.AuthPasskeys)) {
      SetResponseExample(operation, "200", new OpenApiObject { ["passkeys"] = new OpenApiArray { passkey } }, context, typeof(GameBot.Service.Models.PasskeyListResponse));
    }
    else if (IsMethod(method, HttpMethods.Patch) && IsPath(path, ApiRoutes.AuthPasskeys + "/{id}")) {
      SetRequestExample(operation, new OpenApiObject { ["name"] = new OpenApiString("Work laptop") }, context, typeof(GameBot.Service.Models.RenamePasskeyRequest));
      SetResponseExample(operation, "200", passkey, context, typeof(GameBot.Service.Models.PasskeyItem));
    }
  }
  private static OpenApiHeader CaptureHeader(string description, string type) => new() {
    Description = description,
    Schema = new OpenApiSchema { Type = type }
  };

  private static void ApplySessionInputErrorDocs(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (!IsMethod(method, HttpMethods.Post) || !IsPath(path, ApiRoutes.Sessions + "/{id}/inputs")) return;

    SetResponseExample(operation, "503", new OpenApiObject {
      ["error"] = new OpenApiObject {
        ["code"] = new OpenApiString("device_not_live"),
        ["reason"] = new OpenApiString("no_change_after_input"),
        ["message"] = new OpenApiString("The device is not live (no_change_after_input). The inputs were sent, but the device does not apply them."),
        ["hint"] = new OpenApiString("Get GET /api/sessions/{id}/health for details. Restart the emulator if the fault stays.")
      },
      ["results"] = new OpenApiArray {
        InputResult(0, false, "device_not_live: no_change_after_input")
      }
    }, context);
    operation.Responses["503"].Description =
      "device_not_live: the service sent the inputs, but the device liveness is not_live. error.reason gives the reason. "
      + "Each result is dispatched: false.";

    SetResponseExample(operation, "504", new OpenApiObject {
      ["error"] = new OpenApiObject {
        ["code"] = new OpenApiString("device_timeout"),
        ["message"] = new OpenApiString("The device did not answer action 1 in 10000 ms. The actions after it were not sent."),
        ["hint"] = new OpenApiString("Get GET /api/sessions/{id}/health to see the device liveness.")
      },
      ["results"] = new OpenApiArray {
        InputResult(0, true, null),
        InputResult(1, false, "tap: device did not answer in 10000 ms")
      }
    }, context);
    operation.Responses["504"].Description =
      "device_timeout: one action did not complete in InputTimeoutMs (configuration Service:DeviceLiveness). The service "
      + "stopped the adb process and did not send the actions after it. The results before it keep their dispatched value.";
  }

  private static OpenApiObject InputResult(int index, bool dispatched, string? failureReason) => new() {
    ["index"] = new OpenApiInteger(index),
    ["dispatched"] = new OpenApiBoolean(dispatched),
    ["failureReason"] = failureReason is null ? new OpenApiNull() : new OpenApiString(failureReason)
  };

  private static OpenApiObject SessionError(string code, string message, string hint) => new() {
    ["error"] = new OpenApiObject {
      ["code"] = new OpenApiString(code),
      ["message"] = new OpenApiString(message),
      ["hint"] = new OpenApiString(hint)
    }
  };

  private static void ApplyInstallerExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (IsMethod(method, HttpMethods.Post) && IsPath(path, "/installer/compare")) {
      operation.Summary ??= "Compare installed and candidate installer versions";
      SetRequestExample(operation, InstallerCompareRequest(), context);
      SetResponseExample(operation, "200", InstallerCompareResponse(), context);
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, "/installer/same-build/decision")) {
      operation.Summary ??= "Resolve same-build install decision";
      SetRequestExample(operation, SameBuildDecisionRequest(), context);
      SetResponseExample(operation, "200", SameBuildDecisionResponse(), context);
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, "/versioning/resolve")) {
      operation.Summary ??= "Resolve semantic installer version from source inputs";
      SetRequestExample(operation, VersionResolveRequest(), context);
      SetResponseExample(operation, "200", VersionResolveResponse(), context);
    }
  }

  private static void ApplyCommandExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.Commands)) {
      operation.Summary ??= "Create a command";
      operation.Description ??= CommandCreateDescription;
      SetRequestExample(operation, CommandCreateRequest(), context, typeof(CommandCreateSchema));
      SetResponseExample(operation, "201", CommandCreateResponse(), context, typeof(GameBot.Service.Models.CommandResponse));
    }
    else if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.Commands)) {
      operation.Summary ??= "List commands";
      SetResponseExample(operation, "200", CommandListResponse(), context, typeof(IEnumerable<GameBot.Service.Models.CommandResponse>));
    }
    else if (IsMethod(method, HttpMethods.Get) && path.StartsWith(ApiRoutes.Commands + "/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Get a command";
      SetResponseExample(operation, "200", CommandCreateResponse(), context, typeof(GameBot.Service.Models.CommandResponse));
    }
    else if (IsMethod(method, HttpMethods.Patch) && path.StartsWith(ApiRoutes.Commands + "/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Update a command";
      operation.Description ??= CommandUpdateDescription;
      SetRequestExample(operation, CommandUpdateRequest(), context, typeof(GameBot.Service.Models.UpdateCommandRequest));
      SetResponseExample(operation, "200", CommandCreateResponse(), context, typeof(GameBot.Service.Models.CommandResponse));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.Contains("/force-execute", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Force execute a command";
      SetResponseExample(operation, "202", CommandForceExecuteResponse(), context, typeof(CommandExecuteResponseSchema));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.Contains("/evaluate-and-execute", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Evaluate trigger then execute";
      SetResponseExample(operation, "202", CommandEvaluateResponse(), context, typeof(CommandExecuteResponseSchema));
    }
  }

  private static void ApplyStepExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (IsMethod(method, HttpMethods.Post) && path.Contains(ApiRoutes.Steps + "/execute", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Execute a single recorded step against the emulator";
      // Feature 112 (issue #222): the outcome contract and the execution-log entry.
      operation.Description ??= "Executes one step on the session. "
        + "A \"not executed\" status (skipped_* or cancelled) means that the service sent no input to the device for the step. "
        + "The status executed with the reason executed_then_error or executed_then_cancelled means that the input was sent and a problem occurred after that. "
        + "The status dispatch_unknown means that an error or a cancellation occurred during the dispatch, so the device can have the input. "
        + "Each call that passes the session check writes one execution-log entry of the type step, with the session id as the object id. "
        + "A timeout (status timeout) also writes an execution-log entry. "
        + "Read the entries with GET /api/execution-logs?objectType=step&objectId={sessionId}.";
      SetRequestExample(operation, StepExecuteRequest(), context, typeof(GameBot.Service.Endpoints.ExecuteStepRequest));
      SetResponseExample(operation, "202", StepExecuteResponse(), context, typeof(CommandExecuteResponseSchema));
    }
  }

  private static OpenApiObject StepExecuteRequest() => new OpenApiObject {
    ["step"] = new OpenApiObject {
      ["type"] = new OpenApiString("KeyInput"),
      ["order"] = new OpenApiInteger(0),
      ["keyInput"] = new OpenApiObject {
        ["key"] = new OpenApiString("HOME")
      }
    },
    ["sessionId"] = new OpenApiNull()
  };

  private static OpenApiObject StepExecuteResponse() => new OpenApiObject {
    ["accepted"] = new OpenApiInteger(1),
    ["stepOutcomes"] = new OpenApiArray {
      new OpenApiObject {
        ["stepOrder"] = new OpenApiInteger(0),
        ["status"] = new OpenApiString("executed"),
        ["stepType"] = new OpenApiString("keyInput"),
        ["reason"] = new OpenApiNull()
      }
    }
  };

  // Feature 192: dryRun on the command write routes, the same as on the sequence routes.
  internal const string CommandCreateDescription =
    "Set dryRun: true to validate without a save: the service runs all save checks (the step checks, the region "
    + "checks, and the parameter checks) and stores no command. A valid body gives 200 { valid: true, dryRun: true, "
    + "errors: [] }. An invalid body gives the same 400 as a real create. A placeholder in a step field (for example "
    + "textInput.text) that the command does not declare gives 400 unresolvable_parameter_reference with the field path.";

  internal const string CommandUpdateDescription =
    "Set dryRun: true to validate without a save: the stored command does not change. A valid body gives 200 "
    + "{ valid: true, dryRun: true, errors: [] }. An invalid body gives the same 400 or 404 as a real update. A "
    + "placeholder in a step field (for example textInput.text) that the command does not declare gives 400 "
    + "unresolvable_parameter_reference with the field path.";

  // Feature 091 (FR-009): the write rules an author otherwise discovers only by breaking a live sequence.
  private const string SequenceCommandReferenceRule =
    "A command step whose payload commandId names no existing command is rejected with 400 "
    + "(\"Command reference '<id>' does not exist (used by: <stepIds>).\"), at any depth, with or without dryRun.";

  // Issue #242: dryRun applies to each body shape, and a malformed step gets a 400 that names it.
  private const string SequenceCreateDescription =
    "Set dryRun: true (any body shape) to validate without persisting: the service never stores a sequence, a valid body returns "
    + "200 { valid: true, dryRun: true, errors: [] }, and an invalid one returns the same error a real create would. "
    + "When one or more steps is an object, the service reads each step as a step object. A step that breaks the step "
    + "shape rules (for example, an Action step without primitiveAction) is rejected with 400, and the error starts with "
    + "\"steps[<index>] (stepId '<id>')\". The service never stores a sequence with fewer steps or parameters than the request declares. "
    + SequenceCommandReferenceRule;

  private const string SequenceUpdateDescription =
    "Set dryRun: true (any body shape) to validate without persisting: the sequence's version and content are left "
    + "unchanged, a valid body returns 200 { valid: true, dryRun: true, errors: [] }, and an invalid one returns the "
    + "same 400/404/409 a real update would. "
    + SequenceCommandReferenceRule
    + " A commandId the stored sequence already references is tolerated even if its command was since deleted, so "
    + "such a sequence can still be re-saved.";

  // Feature 094 (FR-009): the time bound a queue firing runs under, readable instead of observed.
  private static readonly string SequenceGetDescription =
    "watchdogTimeoutMs is the stored per-sequence time bound for queue firings (null when none is set). "
    + "effectiveWatchdogTimeoutMs is the read-only bound that actually applies: the override when set, otherwise the "
    + $"platform default of {GameBot.Domain.Commands.SequenceTimeLimits.DefaultWatchdogTimeoutMs} ms. It is ignored on writes.";

  private static void ApplySequenceExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.Sequences)) {
      operation.Summary ??= "Create a sequence";
      operation.Description ??= SequenceCreateDescription;
      SetRequestExample(operation, SequenceCreateRequest(), context, typeof(SequenceRequestSchema));
      SetResponseExample(operation, "201", SequenceCreateResponse(), context, typeof(SequenceResponseSchema));
    }
    else if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.Sequences)) {
      operation.Summary ??= "List sequences";
      SetResponseExample(operation, "200", SequenceListResponse(), context, typeof(IEnumerable<SequenceResponseSchema>));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.Contains("/validate", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Validate a sequence flow";
      SetRequestExample(operation, SequenceFlowValidateRequest(), context, typeof(GameBot.Service.Contracts.Sequences.SequenceFlowUpsertRequestDto));
      SetResponseExample(operation, "200", SequenceFlowValidateResponse(), context, typeof(SequenceValidateResponseSchema));
      SetResponseExample(operation, "400", SequenceFlowValidateErrorResponse(), context, typeof(SequenceValidateResponseSchema));
    }
    else if (IsMethod(method, HttpMethods.Get) && path.StartsWith(ApiRoutes.Sequences + "/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Get a sequence";
      if (IsPath(path, ApiRoutes.Sequences + "/{sequenceId}")) {
        operation.Description ??= SequenceGetDescription;
      }
      SetResponseExample(operation, "200", SequenceCreateResponse(), context, typeof(SequenceResponseSchema));
    }
    else if (IsMethod(method, HttpMethods.Patch) && path.StartsWith(ApiRoutes.Sequences + "/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Patch a sequence";
      operation.Description ??= SequenceUpdateDescription;
      SetRequestExample(operation, SequenceCreateRequest(), context, typeof(SequenceRequestSchema));
      SetResponseExample(operation, "200", SequenceCreateResponse(), context, typeof(SequenceResponseSchema));
    }
    else if (IsMethod(method, HttpMethods.Put) && path.StartsWith(ApiRoutes.Sequences + "/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Update a sequence";
      operation.Description ??= SequenceUpdateDescription;
      SetRequestExample(operation, SequenceCreateRequest(), context, typeof(SequenceRequestSchema));
      SetResponseExample(operation, "200", SequenceCreateResponse(), context, typeof(SequenceResponseSchema));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.Contains("/execute", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Execute a sequence";
      SetResponseExample(operation, "200", SequenceExecuteResponse(), context, typeof(GameBot.Domain.Services.SequenceExecutionResult));
    }
  }

  private static void ApplySessionExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.Sessions)) {
      operation.Summary ??= "Create a session";
      SetRequestExample(operation, SessionCreateRequest(), context, typeof(GameBot.Service.Models.CreateSessionRequest));
      SetResponseExample(operation, "201", SessionCreateResponse(), context, typeof(GameBot.Service.Models.CreateSessionResponse));
    }
    else if (IsMethod(method, HttpMethods.Get) && path.Contains(ApiRoutes.Sessions + "/running", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "List running sessions";
      SetResponseExample(operation, "200", RunningSessionsResponse(), context, typeof(GameBot.Service.Models.RunningSessionsResponse));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.Contains(ApiRoutes.Sessions + "/start", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Start a session";
      SetRequestExample(operation, SessionStartRequest(), context, typeof(GameBot.Service.Models.StartSessionRequest));
      SetResponseExample(operation, "200", SessionStartResponse(), context, typeof(GameBot.Service.Models.StartSessionResponse));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.Contains(ApiRoutes.Sessions + "/stop", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Stop a session";
      SetRequestExample(operation, SessionStopRequest(), context, typeof(GameBot.Service.Models.StopSessionRequest));
      SetResponseExample(operation, "200", SessionStopResponse(), context, typeof(GameBot.Service.Models.StopSessionResponse));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.Contains(ApiRoutes.Sessions + "/{id}/inputs", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Send inputs to a session";
      SetRequestExample(operation, SessionInputsRequest(), context, typeof(GameBot.Service.Models.InputActionsRequest));
      SetResponseExample(operation, "202", SessionInputsResponse(), context, typeof(SessionAcceptedSchema));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.Contains(ApiRoutes.Sessions + "/{id}/execute-action", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Execute an action against a session";
      SetResponseExample(operation, "202", SessionInputsResponse(), context, typeof(SessionAcceptedSchema));
    }
    else if (IsMethod(method, HttpMethods.Get) && path.Contains(ApiRoutes.Sessions + "/{id}/snapshot", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Fetch a session snapshot";
    }
    else if (IsMethod(method, HttpMethods.Get) && path.StartsWith(ApiRoutes.Sessions + "/", StringComparison.OrdinalIgnoreCase) && path.EndsWith("/device", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Get session device";
      SetResponseExample(operation, "200", SessionDeviceResponse(), context, typeof(SessionDeviceSchema));
    }
    else if (IsMethod(method, HttpMethods.Get) && path.StartsWith(ApiRoutes.Sessions + "/", StringComparison.OrdinalIgnoreCase) && path.EndsWith("/health", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Get session health";
      SetResponseExample(operation, "200", SessionHealthResponse(), context, typeof(SessionHealthSchema));
    }
    else if (IsMethod(method, HttpMethods.Get) && path.StartsWith(ApiRoutes.Sessions + "/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Get a session";
      SetResponseExample(operation, "200", SessionGetResponse(), context, typeof(SessionDetailSchema));
    }
    else if (IsMethod(method, HttpMethods.Delete) && path.StartsWith(ApiRoutes.Sessions + "/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Stop a session";
      SetResponseExample(operation, "202", SessionStopResponse(), context, typeof(SessionStopSchema));
    }
  }

  private static void ApplyConfigurationExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.Config)) {
      operation.Summary ??= "Get configuration snapshot";
      SetResponseExample(operation, "200", ConfigurationSnapshotResponse(), context, typeof(ConfigurationSnapshotSchema));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.Contains(ApiRoutes.Config + "/refresh", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Refresh configuration snapshot";
      SetResponseExample(operation, "200", ConfigurationSnapshotResponse(), context, typeof(ConfigurationSnapshotSchema));
    }
    else if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.ConfigLogging)) {
      operation.Summary ??= "Get runtime logging policy";
      SetResponseExample(operation, "200", LoggingPolicyResponse(), context, typeof(LoggingPolicySchema));
    }
    else if (IsMethod(method, HttpMethods.Put) && path.Contains(ApiRoutes.ConfigLogging + "/components/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Update logging component policy";
      SetRequestExample(operation, LoggingPolicyUpdateRequest(), context, typeof(GameBot.Service.Models.Logging.LoggingComponentPatchDto));
      SetResponseExample(operation, "200", LoggingPolicyResponse(), context, typeof(LoggingPolicySchema));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.Contains(ApiRoutes.ConfigLogging + "/reset", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Reset logging policy";
      SetRequestExample(operation, LoggingPolicyResetRequest(), context, typeof(LoggingPolicyResetRequestSchema));
      SetResponseExample(operation, "200", LoggingPolicyResponse(), context, typeof(LoggingPolicySchema));
    }
    else if (IsMethod(method, HttpMethods.Put) && IsPath(path, ApiRoutes.ConfigParameters)) {
      operation.Summary ??= "Batch-update configuration parameter values";
      SetRequestExample(operation, ConfigUpdateRequestExample(), context, typeof(GameBot.Service.Models.ConfigUpdateRequest));
      SetResponseExample(operation, "200", ConfigurationSnapshotResponse(), context, typeof(ConfigurationSnapshotSchema));
    }
    else if (IsMethod(method, HttpMethods.Put) && path.Contains(ApiRoutes.ConfigParametersReorder, StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Reorder configuration parameters";
      SetRequestExample(operation, ConfigReorderRequestExample(), context, typeof(GameBot.Service.Models.ConfigReorderRequest));
      SetResponseExample(operation, "200", ConfigurationSnapshotResponse(), context, typeof(ConfigurationSnapshotSchema));
    }
    else if (IsMethod(method, HttpMethods.Get) && path.Contains(ApiRoutes.ConfigFiles + "/{", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Get a config file as flattened parameters";
      SetResponseExample(operation, "200", ConfigFileSnapshotResponse(), context, typeof(ConfigFileSnapshotSchema));
    }
    else if (IsMethod(method, HttpMethods.Put) && path.Contains(ApiRoutes.ConfigFiles + "/{", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Update a config file via flattened parameters";
      SetRequestExample(operation, ConfigFileUpdateRequestExample(), context, typeof(GameBot.Service.Models.ConfigFileUpdateRequest));
      SetResponseExample(operation, "200", ConfigFileSnapshotResponse(), context, typeof(ConfigFileSnapshotSchema));
    }
    else if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.ConfigFiles)) {
      operation.Summary ??= "List available config files";
    }
  }

  private static void ApplyTriggerExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.Triggers)) {
      operation.Summary ??= "Create a trigger";
      SetRequestExample(operation, TriggerCreateRequest(), context, typeof(TriggerAuthoringSchema));
      SetResponseExample(operation, "201", TriggerCreateResponse(), context, typeof(TriggerResponseSchema));
    }
    else if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.Triggers)) {
      operation.Summary ??= "List triggers";
      SetResponseExample(operation, "200", TriggerListResponse(), context, typeof(IEnumerable<TriggerResponseSchema>));
    }
    else if (IsMethod(method, HttpMethods.Get) && path.StartsWith(ApiRoutes.Triggers + "/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Get a trigger";
      SetResponseExample(operation, "200", TriggerCreateResponse(), context, typeof(TriggerResponseSchema));
    }
    else if (IsMethod(method, HttpMethods.Put) && path.StartsWith(ApiRoutes.Triggers + "/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Update a trigger";
      SetRequestExample(operation, TriggerCreateRequest(), context, typeof(TriggerAuthoringSchema));
      SetResponseExample(operation, "200", TriggerCreateResponse(), context, typeof(TriggerResponseSchema));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.Contains(ApiRoutes.Triggers + "/{id}/test", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Evaluate a trigger";
      SetResponseExample(operation, "200", TriggerTestResponse(), context, typeof(TriggerTestResponseSchema));
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.ImageDetect)) {
      operation.Summary ??= "Detect reference image matches";
      operation.Description ??= ImageDetectDescription;
      SetRequestExample(operation, ImageDetectRequest(), context, typeof(GameBot.Service.Endpoints.Dto.DetectRequest));
      SetResponseExample(operation, "200", ImageDetectResponse(), context, typeof(GameBot.Service.Endpoints.Dto.DetectResponse));
      SetImageDetectErrorExamples(operation, context);
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.ImageDetectAll)) {
      operation.Summary ??= "Detect all reference image matches against a captured screenshot";
      operation.Description ??= ImageDetectAllDescription;
      SetRequestExample(operation, ImageDetectAllRequest(), context, typeof(GameBot.Service.Endpoints.Dto.DetectAllRequest));
      SetResponseExample(operation, "200", ImageDetectAllResponse(), context, typeof(GameBot.Service.Endpoints.Dto.DetectAllResponse));
    }
  }

  private static void ApplyGameExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.Games)) {
      operation.Summary ??= "Create a game";
      SetRequestExample(operation, GameCreateRequest(), context, typeof(GameCreateSchema));
      SetResponseExample(operation, "201", GameCreateResponse(), context, typeof(GameResponseSchema));
    }
    else if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.Games)) {
      operation.Summary ??= "List games";
      SetResponseExample(operation, "200", GameListResponse(), context, typeof(IEnumerable<GameResponseSchema>));
    }
    else if (IsMethod(method, HttpMethods.Get) && path.StartsWith(ApiRoutes.Games + "/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Get a game";
      SetResponseExample(operation, "200", GameCreateResponse(), context, typeof(GameResponseSchema));
    }
    else if (IsMethod(method, HttpMethods.Put) && path.StartsWith(ApiRoutes.Games + "/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Update a game";
      SetRequestExample(operation, GameUpdateRequest(), context, typeof(GameCreateSchema));
      SetResponseExample(operation, "200", GameCreateResponse(), context, typeof(GameResponseSchema));
    }
  }

  private static void ApplyQueueExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (!path.StartsWith(ApiRoutes.Queues, StringComparison.OrdinalIgnoreCase)) {
      return;
    }

    if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.Queues)) {
      operation.Summary ??= "Create a queue";
      SetRequestExample(operation, QueueCreateRequest(), context, typeof(GameBot.Service.Contracts.Queues.CreateQueueRequest));
      SetResponseExample(operation, "201", QueueResponseExample(), context, typeof(GameBot.Service.Contracts.Queues.QueueResponse));
    }
    else if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.Queues)) {
      operation.Summary ??= "List queues";
      SetResponseExample(operation, "200", new OpenApiArray { QueueResponseExample() }, context, typeof(IEnumerable<GameBot.Service.Contracts.Queues.QueueResponse>));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.Contains("/entries", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Append a sequence entry to a queue";
      operation.Description ??= QueueRosterReadPointer;
      SetRequestExample(operation, QueueEntryAddRequest(), context, typeof(GameBot.Service.Contracts.Queues.AddQueueEntryRequest));
      SetResponseExample(operation, "201", QueueEntryExample(), context, typeof(GameBot.Service.Contracts.Queues.QueueEntryResponse));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.EndsWith("/start", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Start a queue (placeholder: sets status to Running)";
      SetResponseExample(operation, "200", QueueResponseExample(), context, typeof(GameBot.Service.Contracts.Queues.QueueResponse));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.EndsWith("/stop", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Stop a queue (placeholder: sets status to Stopped)";
      SetResponseExample(operation, "200", QueueResponseExample(), context, typeof(GameBot.Service.Contracts.Queues.QueueResponse));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.EndsWith("/live-schedule", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Schedule a sequence to fire after a relative offset against the running queue";
      SetRequestExample(operation, QueueLiveScheduleRequest(), context, typeof(GameBot.Service.Contracts.Queues.LiveScheduleRequest));
      SetResponseExample(operation, "200", QueueLiveScheduleResponse(), context, typeof(GameBot.Service.Contracts.Queues.LiveScheduleResponse));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.EndsWith("/run-next", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Queue one run of a template entry to run next";
      operation.Description ??=
        "The entry runs once, right after the sequence that runs now. It runs with the parameter values of the entry. "
        + "The call is safe to repeat. A repeat for a queued entry answers 200 with alreadyQueued: true and adds nothing. "
        + "The call works while the queue is paused. The entry then runs after the resume. "
        + "The call answers 409 not_running when the queue has no active run. "
        + "It answers 409 entry_not_available when the entry is not in the plan of the run. "
        + "It answers 409 entry_running when the entry runs now. "
        + "It answers 409 entry_scheduled when the run still has a normal firing for the entry. "
        + "GET /api/queues/{id}/monitor gives the state of each entry in entryStates.";
      SetRequestExample(operation, QueueRunNextRequestExample(), context, typeof(GameBot.Service.Contracts.Queues.RunNextRequest));
      SetResponseExample(operation, "200", QueueRunNextResponseExample(), context, typeof(GameBot.Service.Contracts.Queues.RunNextResponse));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.EndsWith("/pause", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Pause a running queue between sequences (operator pause)";
      operation.Description ??=
        "The queue lets the sequence that runs finish. Then it starts no new sequence until POST /api/queues/{id}/resume. "
        + "The run, its cycle position, and all schedules stay as they are. A repeat call is safe. A queue that does not run "
        + "answers 409 not_running. This is not the 'Pause when idle' setting.";
    }
    else if (IsMethod(method, HttpMethods.Get) && path.EndsWith("/template-diff", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Differences between a running queue and its linked template";
      operation.Description ??=
        "Lists the changes that an apply can make: added, removed, enabled, disabled, parameters, schedule, and order. "
        + "A schedule change is not selected by default. Send the baseToken back with POST /api/queues/{id}/apply-template. "
        + "A template with entries that have no entry ID answers needsUpgrade: true and an empty list. "
        + "The autoApply object shows the automatic apply of a run: pending (a request waits for the next safe point), "
        + "requestedAt, sequenceRunning, and lastResult (state applied, nothing_to_apply, needs_upgrade, or failed, "
        + "with at, appliedCount, and errors; null before the first automatic apply).";
    }
    else if (IsMethod(method, HttpMethods.Post) && path.EndsWith("/apply-template", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Apply selected template changes to a paused queue";
      operation.Description ??=
        "All selected changes go in, or none. The queue must be paused (409 not_paused). The call is refused with 409 "
        + "template_changed when the template changed after the differences were read, 409 needs_upgrade when the template "
        + "has entries with no entry ID, and 409 apply_in_progress when another apply runs. The call does not resume the queue.";
      SetRequestExample(operation, QueueApplyTemplateRequestExample(), context, typeof(GameBot.Service.Contracts.Queues.ApplyTemplateRequest));
    }
    else if (IsMethod(method, HttpMethods.Get) && path.EndsWith("/monitor", StringComparison.OrdinalIgnoreCase)
      && path.StartsWith(ApiRoutes.Queues + "/", StringComparison.OrdinalIgnoreCase)) {
      // Feature 189: publish the response schema, so the smart scheduling members and requestedAt are described.
      SetResponseExample(operation, "200", QueueMonitorExample(), context, typeof(GameBot.Service.Contracts.Queues.QueueMonitorResponse));
    }
    else if (IsMethod(method, HttpMethods.Get) && path.EndsWith("/cycles", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Recent completed cycles of a running queue (newest first)";
      operation.Description ??=
        "Readable while the queue is running, so a repeatedly-failing queue can be diagnosed without "
        + "stopping it. 'limit' defaults to 20 and is clamped to 1-50 rather than rejected. A known "
        + "queue that is not running returns 200 with running:false and an empty list; an unknown "
        + "queue returns 404.";
    }
    else if (IsMethod(method, HttpMethods.Post) && path.EndsWith("/duplicate", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Duplicate a queue under a new name (same configuration, template, game, and entries; emulator target may be changed)";
      SetRequestExample(operation, QueueDuplicateRequest(), context, typeof(GameBot.Service.Contracts.Queues.DuplicateQueueRequest));
      SetResponseExample(operation, "201", QueueResponseExample(), context, typeof(GameBot.Service.Contracts.Queues.QueueResponse));
    }
    else if (IsMethod(method, HttpMethods.Put) && path.Contains("/entries", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Replace a queue's entries (used to load a template)";
      operation.Description ??= QueueRosterReadPointer;
      SetRequestExample(operation, QueueEntriesReplaceRequest(), context, typeof(GameBot.Service.Contracts.Queues.ReplaceQueueEntriesRequest));
      SetResponseExample(operation, "200", QueueDetailExample(), context, typeof(GameBot.Service.Contracts.Queues.QueueDetailResponse));
    }
    else if (IsMethod(method, HttpMethods.Put) && path.StartsWith(ApiRoutes.Queues + "/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Update a queue (name and cycle execution; emulator is immutable)";
      SetRequestExample(operation, QueueUpdateRequest(), context, typeof(GameBot.Service.Contracts.Queues.UpdateQueueRequest));
      SetResponseExample(operation, "200", QueueResponseExample(), context, typeof(GameBot.Service.Contracts.Queues.QueueResponse));
    }
    else if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.Queues + "/{id}")) {
      operation.Summary ??= "Get a queue with its ordered sequence entries";
      operation.Description ??=
        "'entries' is the queue's current roster in run order (its own entries, not its linked template's); "
        + "this is how a queue's roster is read. "
        + "Carries a 'health' block describing the current run (cycles completed, last cycle's instants "
        + "and status, consecutive failed cycles, current entry) when the queue is running; 'health' "
        + "is null when it is not, never a zeroed block. 'health.paused' is true during either kind of "
        + "pause, an idle pause between firings or a failure-policy pause, and 'health.pauseKind' "
        + "('idle' | 'failurePolicy') tells them apart. "
        + "'health.emulatorClosed' is true when GameBot closed the emulator for a long idle time and it is not ready again. "
        + "'sequenceStats' gives the run statistics of each sequence that the queue ran, keyed by sequence ID: "
        + "the last run start and end, the last run status (success | failure | cancelled | goalReached), the last success "
        + "time and the total counts. It is {} when the queue has no recorded run. The values stay after a "
        + "queue restart and a service restart.";
      SetResponseExample(operation, "200", QueueDetailExample(), context, typeof(GameBot.Service.Contracts.Queues.QueueDetailResponse));
    }
  }

  // Feature 100 (issue #179): the entries path has no GET, so its write operations point at the read path.
  private const string QueueRosterReadPointer =
    "To read a queue's roster, use GET /api/queues/{id} and its 'entries' field; there is no "
    + "GET /api/queues/{id}/entries.";

  private static OpenApiObject QueueCreateRequest() => new OpenApiObject {
    ["name"] = new OpenApiString("Daily Farm"),
    ["emulatorSerial"] = new OpenApiString("emulator-5554"),
    ["cycleExecution"] = new OpenApiBoolean(true)
  };

  private static OpenApiObject QueueUpdateRequest() => new OpenApiObject {
    ["name"] = new OpenApiString("Daily Farm v2"),
    ["cycleExecution"] = new OpenApiBoolean(false)
  };

  private static OpenApiObject QueueEntryAddRequest() => new OpenApiObject {
    ["sequenceId"] = new OpenApiString("sequence-wait-home")
  };

  private static OpenApiObject QueueLiveScheduleRequest() => new OpenApiObject {
    ["sequenceId"] = new OpenApiString("sequence-collect"),
    ["offset"] = new OpenApiString("00:10:00")
  };

  private static OpenApiObject QueueApplyTemplateRequestExample() => new OpenApiObject {
    ["baseToken"] = new OpenApiString("sha256:3b7a1c0e9f"),
    ["selectedKeys"] = new OpenApiArray {
      new OpenApiString("parameters:3f2a8d1c"),
      new OpenApiString("added:9c1b7e44")
    }
  };

  private static OpenApiObject QueueDuplicateRequest() => new OpenApiObject {
    ["name"] = new OpenApiString("Daily Farm 2"),
    ["emulatorSerial"] = new OpenApiString("emulator-5554")
  };

  private static OpenApiObject QueueRunNextRequestExample() => new OpenApiObject {
    ["entryId"] = new OpenApiString("9f1c2b7e4d5a4c0e8f31a6b2c7d8e9f0")
  };

  private static OpenApiObject QueueRunNextResponseExample() => new OpenApiObject {
    ["entryId"] = new OpenApiString("9f1c2b7e4d5a4c0e8f31a6b2c7d8e9f0"),
    ["sequenceId"] = new OpenApiString("sequence-collect"),
    ["alreadyQueued"] = new OpenApiBoolean(false),
    ["state"] = new OpenApiString("queued")
  };

  // Feature 189: a running queue with smart scheduling on and one postponed self-reschedule firing.
  private static OpenApiObject QueueMonitorExample() => new OpenApiObject {
    ["queueId"] = new OpenApiString("q1"),
    ["name"] = new OpenApiString("Daily"),
    ["running"] = new OpenApiBoolean(true),
    ["cycleExecution"] = new OpenApiBoolean(true),
    ["runStartedAt"] = new OpenApiString("2026-11-13T08:00:00+01:00"),
    ["deviceSerial"] = new OpenApiString("emulator-5554"),
    ["current"] = new OpenApiNull(),
    ["upcoming"] = new OpenApiArray {
      new OpenApiObject {
        ["sequenceId"] = new OpenApiString("46baa304d46445a9ae214ffbcf416755"),
        ["sequenceName"] = new OpenApiString("PNS.RadioQuiz"),
        ["stale"] = new OpenApiBoolean(false),
        ["scheduleKind"] = new OpenApiString("SelfReschedule"),
        ["reason"] = new OpenApiString("Rescheduled by a sequence, postponed from 12:00 (smart scheduling)"),
        ["expectedAt"] = new OpenApiString("2026-11-13T12:10:00+01:00"),
        ["requestedAt"] = new OpenApiString("2026-11-13T12:00:00+01:00"),
        ["relativeLabel"] = new OpenApiNull(),
        ["repeats"] = new OpenApiBoolean(false),
        ["order"] = new OpenApiInteger(3)
      }
    },
    ["nothingScheduled"] = new OpenApiBoolean(false),
    ["hasDueWork"] = new OpenApiBoolean(true),
    ["sessionId"] = new OpenApiString("3f0c2b9a7d5e4c1e9a0b5d6f7a8b9c0d"),
    ["deviceLiveness"] = new OpenApiString("live"),
    ["lastOutcome"] = new OpenApiNull(),
    ["entryStates"] = new OpenApiObject(),
    ["smartScheduling"] = new OpenApiObject {
      ["enabled"] = new OpenApiBoolean(true),
      ["windowMinutes"] = new OpenApiInteger(15)
    }
  };

  private static OpenApiObject QueueLiveScheduleResponse() => new OpenApiObject {
    ["sequenceId"] = new OpenApiString("sequence-collect"),
    ["offset"] = new OpenApiString("00:10:00"),
    ["expectedFireAt"] = new OpenApiString("2026-06-17T14:10:00+00:00")
  };

  private static OpenApiObject QueueEntriesReplaceRequest() => new OpenApiObject {
    ["sequenceIds"] = new OpenApiArray {
      new OpenApiString("sequence-wait-home"),
      new OpenApiString("sequence-collect")
    }
  };

  private static void ApplyQueueTemplateExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (!path.StartsWith(ApiRoutes.QueueTemplates, StringComparison.OrdinalIgnoreCase)) {
      return;
    }

    if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.QueueTemplates)) {
      operation.Summary ??= "Save (create or overwrite by name) a queue template";
      SetRequestExample(operation, QueueTemplateSaveRequest(), context, typeof(GameBot.Service.Contracts.QueueTemplates.SaveQueueTemplateRequest));
      SetResponseExample(operation, "201", QueueTemplateDetailExample(), context, typeof(GameBot.Service.Contracts.QueueTemplates.QueueTemplateDetailResponse));
      SetResponseExample(operation, "200", QueueTemplateDetailExample(), context, typeof(GameBot.Service.Contracts.QueueTemplates.QueueTemplateDetailResponse));
    }
    else if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.QueueTemplates)) {
      operation.Summary ??= "List queue templates";
      SetResponseExample(operation, "200", new OpenApiArray { QueueTemplateSummaryExample() }, context, typeof(IEnumerable<GameBot.Service.Contracts.QueueTemplates.QueueTemplateSummaryResponse>));
    }
    else if (IsMethod(method, HttpMethods.Get) && path.StartsWith(ApiRoutes.QueueTemplates + "/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Get a queue template with its ordered entries";
      SetResponseExample(operation, "200", QueueTemplateDetailExample(), context, typeof(GameBot.Service.Contracts.QueueTemplates.QueueTemplateDetailResponse));
    }
    else if (IsMethod(method, HttpMethods.Delete) && path.StartsWith(ApiRoutes.QueueTemplates + "/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Delete a queue template";
    }
    else if (IsMethod(method, HttpMethods.Post) && path.EndsWith("/upgrade", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Give an entry ID to each entry of an old template (manual upgrade)";
      operation.Description ??=
        "Gives a stable entry ID to each entry that has none. It changes no other field, and a repeat call changes 0 entries. "
        + "dryRun=true shows what the upgrade does and changes nothing. When a running queue uses the template, the real call "
        + "needs confirm=true and also gives the same IDs to the running entries, with no change to any schedule. "
        + "The call is refused with 409 unmatched_entries when it cannot match some running entries.";
    }
  }

  private static OpenApiObject QueueTemplateSaveRequest() => new OpenApiObject {
    ["name"] = new OpenApiString("Daily Farm"),
    ["sequenceIds"] = new OpenApiArray {
      new OpenApiString("sequence-wait-home"),
      new OpenApiString("sequence-collect")
    },
    ["overwrite"] = new OpenApiBoolean(false)
  };

  private static OpenApiObject QueueTemplateSummaryExample() => new OpenApiObject {
    ["id"] = new OpenApiString("template-daily-farm"),
    ["name"] = new OpenApiString("Daily Farm"),
    ["entryCount"] = new OpenApiInteger(2),
    ["createdAt"] = new OpenApiString("2026-05-31T10:00:00Z"),
    ["updatedAt"] = new OpenApiString("2026-05-31T10:00:00Z")
  };

  private static OpenApiObject QueueTemplateDetailExample() {
    var detail = QueueTemplateSummaryExample();
    detail["entries"] = new OpenApiArray {
      new OpenApiObject {
        ["sequenceId"] = new OpenApiString("sequence-wait-home"),
        ["sequenceName"] = new OpenApiString("Wait for image sequence"),
        ["stale"] = new OpenApiBoolean(false)
      },
      new OpenApiObject {
        ["sequenceId"] = new OpenApiString("sequence-removed"),
        ["sequenceName"] = new OpenApiNull(),
        ["stale"] = new OpenApiBoolean(true)
      }
    };
    return detail;
  }

  private static OpenApiObject QueueResponseExample() => new OpenApiObject {
    ["id"] = new OpenApiString("queue-daily-farm"),
    ["name"] = new OpenApiString("Daily Farm"),
    ["emulatorSerial"] = new OpenApiString("emulator-5554"),
    ["cycleExecution"] = new OpenApiBoolean(true),
    ["status"] = new OpenApiString("Stopped"),
    ["entryCount"] = new OpenApiInteger(2)
  };

  private static OpenApiObject QueueEntryExample() => new OpenApiObject {
    ["entryId"] = new OpenApiString("entry-0001"),
    ["sequenceId"] = new OpenApiString("sequence-wait-home"),
    ["sequenceName"] = new OpenApiString("Wait for image sequence"),
    ["stale"] = new OpenApiBoolean(false)
  };

  private static OpenApiObject QueueDetailExample() {
    var detail = QueueResponseExample();
    detail["entries"] = new OpenApiArray {
      QueueEntryExample(),
      new OpenApiObject {
        ["entryId"] = new OpenApiString("entry-0002"),
        ["sequenceId"] = new OpenApiString("sequence-removed"),
        ["sequenceName"] = new OpenApiNull(),
        ["stale"] = new OpenApiBoolean(true)
      }
    };
    // Feature 105: one entry of the run statistics, keyed by sequence ID.
    detail["sequenceStats"] = new OpenApiObject {
      ["sequence-wait-home"] = new OpenApiObject {
        ["sequenceName"] = new OpenApiString("Wait for image sequence"),
        ["lastRunStartedAt"] = new OpenApiString("2026-09-24T12:00:03+02:00"),
        ["lastRunEndedAt"] = new OpenApiString("2026-09-24T12:01:10+02:00"),
        ["lastRunStatus"] = new OpenApiString("failure"),
        ["lastSuccessAt"] = new OpenApiString("2026-09-24T11:30:40+02:00"),
        ["successCount"] = new OpenApiLong(2),
        ["failureCount"] = new OpenApiLong(1),
        ["cancelledCount"] = new OpenApiLong(0)
      }
    };
    return detail;
  }

  /// <summary>Examples for GET/PUT /api/images/{id}/alternates (feature 097).</summary>
  private static void ApplyImageAlternatesExamples(OpenApiOperation operation, string method, OperationFilterContext context) {
    if (IsMethod(method, HttpMethods.Put)) {
      SetRequestExample(operation, new OpenApiObject {
        ["alternates"] = new OpenApiArray { new OpenApiString("resource-anchor-night1"), new OpenApiString("resource-anchor-night2") }
      }, context, typeof(GameBot.Service.Endpoints.SetImageAlternatesRequest));
    }
    SetResponseExample(operation, "200", new OpenApiObject {
      ["id"] = new OpenApiString("resource-anchor"),
      ["alternates"] = new OpenApiArray {
        new OpenApiObject { ["id"] = new OpenApiString("resource-anchor-night1"), ["exists"] = new OpenApiBoolean(true) },
        new OpenApiObject { ["id"] = new OpenApiString("resource-anchor-night2"), ["exists"] = new OpenApiBoolean(false) }
      }
    }, context, typeof(GameBot.Service.Endpoints.ImageAlternatesResponse));
    SetResponseExample(operation, "400", new OpenApiObject {
      ["error"] = new OpenApiObject {
        ["code"] = new OpenApiString("invalid_alternates"),
        ["message"] = new OpenApiString("Every alternate must be a stored image."),
        ["hint"] = new OpenApiString("Upload the crop through POST /api/images first, then set it as an alternate."),
        ["ids"] = new OpenApiArray { new OpenApiString("resource-anchor-night9") }
      }
    }, context);
    SetResponseExample(operation, "404", new OpenApiObject {
      ["error"] = new OpenApiObject { ["code"] = new OpenApiString("not_found"), ["message"] = new OpenApiString("Image not found") }
    }, context);
  }

  // Feature 182: GET /api/images/{id} makes the browser ask the service on each use.
  private static void ApplyImageCacheHeaderDocs(OpenApiOperation operation) {
    if (!operation.Responses.TryGetValue("200", out var ok)) return;
    ok.Headers ??= new Dictionary<string, OpenApiHeader>();
    ok.Headers["Cache-Control"] = CaptureHeader(
      "Always 'no-cache'. The client can keep the image, but it must ask the service before each use.", "string");
    ok.Headers["ETag"] = CaptureHeader(
      "A strong validator of the image bytes. It changes when the bytes change. Send it back in If-None-Match.", "string");
    operation.Responses["304"] = new OpenApiResponse {
      Description = "Not modified. The image did not change (If-None-Match or If-Modified-Since). The answer has no body."
    };
  }

  private static void ApplyImageExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    // Feature 097: the alternates routes sit under /api/images/{id}/ too, but carry their own schemas
    // and descriptions; the catch-all image-reference examples below must not overwrite them.
    if (path.EndsWith("/alternates", StringComparison.OrdinalIgnoreCase)) {
      ApplyImageAlternatesExamples(operation, method, context);
      return;
    }
    if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.Images)) {
      operation.Summary ??= "List image references";
      SetResponseExample(operation, "200", ImageReferenceListResponse(), context, typeof(IEnumerable<ImageReferenceListItemSchema>));
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.Images)) {
      operation.Summary ??= "Upload an image reference";
      SetRequestExample(operation, ImageUploadRequest(), context, typeof(GameBot.Service.Endpoints.ImageReferencesEndpoints.UploadImageRequest));
      SetResponseExample(operation, "201", ImageUploadResponse(), context, typeof(ImageUploadResponseSchema));
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.ImageCrop)) {
      operation.Summary ??= "Crop and save an emulator screenshot";
      SetRequestExample(operation, ImageCropRequest(), context);
      SetResponseExample(operation, "201", ImageCropResponse(), context);
    }
    else if (IsMethod(method, HttpMethods.Put) && path.StartsWith(ApiRoutes.Images + "/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Overwrite an image reference";
      SetRequestExample(operation, ImageOverwriteRequest(), context, typeof(GameBot.Service.Endpoints.ImageReferencesEndpoints.OverwriteImageRequest));
      SetResponseExample(operation, "200", ImageOverwriteResponse(), context, typeof(ImageOverwriteResponseSchema));
    }
    else if (IsMethod(method, HttpMethods.Get) && path.StartsWith(ApiRoutes.Images + "/", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Get an image reference";
      SetResponseExample(operation, "200", ImageReferenceResponse(), context, typeof(ImageReferenceSchema));
      ApplyImageCacheHeaderDocs(operation);
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.ImageDetect)) {
      operation.Summary ??= "Detect reference image matches";
      operation.Description ??= ImageDetectDescription;
      SetRequestExample(operation, ImageDetectRequest(), context, typeof(GameBot.Service.Endpoints.Dto.DetectRequest));
      SetResponseExample(operation, "200", ImageDetectResponse(), context, typeof(GameBot.Service.Endpoints.Dto.DetectResponse));
      SetImageDetectErrorExamples(operation, context);
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.ImageDetectAll)) {
      operation.Summary ??= "Detect all reference image matches against a captured screenshot";
      operation.Description ??= ImageDetectAllDescription;
      SetRequestExample(operation, ImageDetectAllRequest(), context, typeof(GameBot.Service.Endpoints.Dto.DetectAllRequest));
      SetResponseExample(operation, "200", ImageDetectAllResponse(), context, typeof(GameBot.Service.Endpoints.Dto.DetectAllResponse));
    }
  }

  /// <summary>Feature 198 (FR-008): the rules of a queue log, for the list and subtree operations.</summary>
  internal const string QueueLogRulesDescription =
    "A queue log is the root entry of one queue run. Each sequence run of the queue is a child of this root. "
    + "There is no limit on the number of children. After 24 hours, the service closes the root at the next firing "
    + "and continues the run in a new root: rotatedToExecutionId and rotatedFromExecutionId link the two roots. "
    + "At service start, each entry that has the status running and started before the service started gets the "
    + "status failure, because its run ended when the service stopped.";

  private static void ApplyExecutionLogExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    // Feature 228: the standard log and the settings of the verbose log.
    if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.ExecutionLogs + "/standard")) {
      SetResponseExample(operation, "200", StandardLogListResponse(), context, typeof(GameBot.Service.Models.StandardLogListResponseDto));
      return;
    }
    if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.ExecutionLogs + "/settings")) {
      SetResponseExample(operation, "200", ExecutionLogSettingsResponse(), context, typeof(GameBot.Service.Models.ExecutionLogSettingsDto));
      return;
    }
    if (IsMethod(method, HttpMethods.Put) && IsPath(path, ApiRoutes.ExecutionLogs + "/settings")) {
      SetRequestExample(operation, new OpenApiObject { ["verboseEnabled"] = new OpenApiBoolean(true) }, context, typeof(GameBot.Service.Models.ExecutionLogSettingsPatchDto));
      SetResponseExample(operation, "200", ExecutionLogSettingsResponse(), context, typeof(GameBot.Service.Models.ExecutionLogSettingsDto));
      return;
    }

    if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.ExecutionLogs)) {
      operation.Summary ??= "List execution logs";
      // Feature 198 (FR-008): the queue log rules.
      operation.Description ??= QueueLogRulesDescription;
      // Feature 127: the origin filter.
      var originParameter = operation.Parameters?.FirstOrDefault(p => string.Equals(p.Name, "origin", StringComparison.OrdinalIgnoreCase));
      if (originParameter is not null) {
        originParameter.Description = "Only entries with this origin, for example 'step-through' for the steps that the author ran in a step-through.";
      }

      SetResponseExample(operation, "200", ExecutionLogListResponse(), context, typeof(GameBot.Service.Models.ExecutionLogListResponseDto));
    }
    else if (IsMethod(method, HttpMethods.Get) && path.StartsWith(ApiRoutes.ExecutionLogs + "/", StringComparison.OrdinalIgnoreCase) && !path.EndsWith("/retention", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Get an execution log entry";
      if (path.EndsWith("/subtree", StringComparison.OrdinalIgnoreCase)) {
        // Feature 094: tree nodes carry the entry's cancellation fields; their schema can't be published
        // (schema-id clash, see ConditionalFlowSchemaDocumentFilter), so they are described here.
        // Feature 198 (FR-008): the queue log rules come first.
        operation.Description ??= QueueLogRulesDescription + " "
          + "Every node that represents a recorded execution carries cancellationReason and "
          + "timeLimitMs from its entry (null on step nodes). cancellationReason: "
          + SequenceTimeLimitSchemaFilter.CancellationReasonDescription;
      }
      SetResponseExample(operation, "200", ExecutionLogEntryResponse(), context, typeof(GameBot.Service.Models.ExecutionLogEntryDto));
    }
    else if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.ExecutionLogs + "/retention")) {
      operation.Summary ??= "Get execution log retention policy";
      SetResponseExample(operation, "200", ExecutionLogRetentionResponse(), context, typeof(GameBot.Service.Models.ExecutionLogRetentionPolicyDto));
    }
    else if (IsMethod(method, HttpMethods.Put) && IsPath(path, ApiRoutes.ExecutionLogs + "/retention")) {
      operation.Summary ??= "Update execution log retention policy";
      SetRequestExample(operation, ExecutionLogRetentionUpdateRequest(), context, typeof(GameBot.Service.Models.ExecutionLogRetentionPolicyPatchDto));
      SetResponseExample(operation, "200", ExecutionLogRetentionResponse(), context, typeof(GameBot.Service.Models.ExecutionLogRetentionPolicyDto));
    }
  }

  // Feature 127: examples of the step-through API.
  private static void ApplyStepThroughExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (!path.StartsWith(ApiRoutes.StepThrough, StringComparison.OrdinalIgnoreCase)) return;

    if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.StepThrough)) {
      operation.Summary ??= "Start a step-through of a saved sequence";
      SetRequestExample(operation, new OpenApiObject {
        ["sequenceId"] = new OpenApiString("seq-abc123"),
        ["gameSessionId"] = new OpenApiString("session-1")
      }, context, typeof(GameBot.Service.Services.StepThrough.StartStepThroughRequest));
    }
    else if (IsMethod(method, HttpMethods.Post) && path.EndsWith("/select", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Select the next step";
      SetRequestExample(operation, new OpenApiObject { ["path"] = new OpenApiString("1/body/0") }, context, typeof(GameBot.Service.Services.StepThrough.SelectStepRequest));
    }
    else if (IsMethod(method, HttpMethods.Put) && path.EndsWith("/values", StringComparison.OrdinalIgnoreCase)) {
      operation.Summary ??= "Set parameter values and step outcomes";
      SetRequestExample(operation, new OpenApiObject {
        ["parameterValues"] = new OpenApiObject { ["n"] = new OpenApiString("3") },
        ["outcomes"] = new OpenApiObject { ["step-1"] = new OpenApiString("success") }
      }, context, typeof(GameBot.Service.Services.StepThrough.SetValuesRequest));
    }

    var state = new OpenApiObject {
      ["id"] = new OpenApiString("6f1c2d3e4a5b"),
      ["sequenceId"] = new OpenApiString("seq-abc123"),
      ["sequenceName"] = new OpenApiString("Daily"),
      ["gameSessionId"] = new OpenApiString("session-1"),
      ["state"] = new OpenApiString("idle"),
      ["cursor"] = new OpenApiString("0"),
      ["nodes"] = new OpenApiArray {
        new OpenApiObject {
          ["path"] = new OpenApiString("0"),
          ["depth"] = new OpenApiInteger(0),
          ["stepId"] = new OpenApiString("step-1"),
          ["type"] = new OpenApiString("action"),
          ["label"] = new OpenApiString("tap 100,200"),
          ["container"] = new OpenApiBoolean(false),
          ["selectable"] = new OpenApiBoolean(true)
        }
      },
      ["history"] = new OpenApiArray(),
      ["parameters"] = new OpenApiArray(),
      ["outcomes"] = new OpenApiObject(),
      ["leaseExpiresAt"] = new OpenApiString("2026-10-02T10:01:30Z")
    };
    foreach (var response in operation.Responses ?? new OpenApiResponses()) {
      if (response.Value.Content is not null && response.Value.Content.TryGetValue("application/json", out var media)) {
        media.Example ??= state;
        media.Schema ??= GenerateSchema(context, typeof(GameBot.Service.Services.StepThrough.StepThroughStateDto));
      }
    }
  }

  // Feature 131: examples of the update routes.
  private static void ApplyUpdateExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.Update + "/status")) {
      SetResponseExample(operation, "200", new OpenApiObject {
        ["installedVersion"] = new OpenApiString("1.7.0.412"),
        ["lastCheck"] = UpdateCheckExample(),
        ["attempt"] = new OpenApiNull(),
        ["lastResult"] = new OpenApiNull(),
        ["canInstallHere"] = new OpenApiBoolean(true),
        ["installBlockedReason"] = new OpenApiNull()
      }, context, typeof(GameBot.Service.Models.UpdateStatusResponse));
      return;
    }

    if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.Update + "/check")) {
      SetResponseExample(operation, "200", UpdateCheckExample(), context, typeof(GameBot.Service.Models.UpdateCheckDto));
      SetUpdateErrorExample(operation, "409", "update_in_progress", "An update is in progress.", "Wait until the update ends.", context);
      return;
    }

    if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.Update + "/install")) {
      SetRequestExample(operation, new OpenApiObject {
        ["targetVersion"] = new OpenApiString("1.7.0.430"),
        ["confirmStopQueues"] = new OpenApiBoolean(true)
      }, context, typeof(GameBot.Service.Models.UpdateInstallRequest));
      SetResponseExample(operation, "202", new OpenApiObject {
        ["attemptId"] = new OpenApiString("6f1c0000-0000-0000-0000-000000000001"),
        ["state"] = new OpenApiString("downloading")
      }, context, typeof(GameBot.Service.Models.UpdateInstallAccepted));
      SetUpdateErrorExample(operation, "400", "update_confirmation_required", "Confirm that all active queues stop.", "Send confirmStopQueues as true after the user confirms.", context);
      SetUpdateErrorExample(operation, "409", "update_not_installed", "Update works only for an installed bot", "Install GameBot with the installer.", context);
      SetUpdateErrorExample(operation, "422", "update_disk_space", "There is not enough free disk space for the update.", "Free disk space on the data drive, then try again.", context);
    }
  }

  private static OpenApiObject UpdateCheckExample() => new OpenApiObject {
    ["status"] = new OpenApiString("updateAvailable"),
    ["installedVersion"] = new OpenApiString("1.7.0.412"),
    ["latestVersion"] = new OpenApiString("1.7.0.430"),
    ["notes"] = new OpenApiString("Release text"),
    ["checkedAtUtc"] = new OpenApiString("2026-10-09T10:00:00Z"),
    ["error"] = new OpenApiNull()
  };

  private static void SetUpdateErrorExample(OpenApiOperation operation, string status, string code, string message, string hint, OperationFilterContext context) =>
    SetResponseExample(operation, status, new OpenApiObject {
      ["error"] = new OpenApiObject {
        ["code"] = new OpenApiString(code),
        ["message"] = new OpenApiString(message),
        ["hint"] = new OpenApiString(hint)
      }
    }, context, typeof(GameBot.Service.Models.UpdateErrorResponse));

  // Feature 128: examples of POST /api/ocr/read.
  private static void ApplyOcrReadExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (!IsMethod(method, HttpMethods.Post) || !IsPath(path, ApiRoutes.Ocr + "/read")) return;

    SetRequestExample(operation, new OpenApiObject {
      ["serial"] = new OpenApiString("emulator-5558"),
      ["region"] = new OpenApiObject {
        ["x"] = new OpenApiInteger(120), ["y"] = new OpenApiInteger(640),
        ["width"] = new OpenApiInteger(300), ["height"] = new OpenApiInteger(60)
      },
      ["parser"] = new OpenApiString("hh:mm:ss")
    }, context, typeof(GameBot.Service.Models.OcrReadRequest));

    SetResponseExample(operation, "200", new OpenApiObject {
      ["text"] = new OpenApiString("Refresh time: 02:10:35"),
      ["confidence"] = new OpenApiDouble(0.91),
      ["source"] = new OpenApiString("serial"),
      ["frameWidth"] = new OpenApiInteger(540),
      ["frameHeight"] = new OpenApiInteger(960),
      ["parser"] = new OpenApiString("hh:mm:ss"),
      ["parsed"] = new OpenApiObject { ["value"] = new OpenApiString("02:10:35"), ["totalSeconds"] = new OpenApiDouble(7835) },
      ["parseFailureReason"] = new OpenApiNull()
    }, context, typeof(GameBot.Service.Models.OcrReadResponse));

    var errors = new (string Status, string Code, string Message)[] {
      ("400", "invalid_region", "The region is not fully inside the frame. The frame is 540 x 960 pixels."),
      ("404", "serial_not_found", "No running session has this serial. Start a session for the device and try again."),
      ("502", "capture_failed", "The service has no frame for this session. Try again."),
      ("503", "ocr_unavailable", "No OCR engine is available on this host.")
    };
    foreach (var (status, code, message) in errors) {
      SetResponseExample(operation, status, new OpenApiObject {
        ["code"] = new OpenApiString(code),
        ["message"] = new OpenApiString(message)
      }, context, typeof(GameBot.Service.Models.OcrErrorResponse));
    }
  }

  private static void ApplyBackupRestoreExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.AuthoringBackup)) {
      operation.Summary ??= "Create a backup archive of selected commands and sequences";
      SetRequestExample(operation, BackupRequest(), context, typeof(GameBot.Service.Contracts.Backup.BackupRequestDto));
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.AuthoringRestoreDryRun)) {
      operation.Summary ??= "Dry-run a restore: report conflicts without modifying data";
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.AuthoringRestoreApply)) {
      operation.Summary ??= "Apply a restore: import commands and sequences from a backup archive";
    }
  }

  private static OpenApiObject BackupRequest() => new OpenApiObject {
    ["commandIds"] = new OpenApiArray { new OpenApiString("cmd-abc123") },
    ["sequenceIds"] = new OpenApiArray()
  };

  private static string NormalizePath(string? relativePath) {
    if (string.IsNullOrWhiteSpace(relativePath)) return string.Empty;
    var trimmed = relativePath.TrimStart('/');
    return "/" + trimmed;
  }

  // ── Feature 141: emulator monitoring ─────────────────────────────────────────────────────────

  private static void ApplyMonitoringExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.Sessions + "/monitoring")) {
      SetResponseExample(operation, "200", new OpenApiObject {
        ["sessions"] = new OpenApiArray {
          new OpenApiObject {
            ["id"] = new OpenApiString("a1b2"),
            ["name"] = new OpenApiString("pns (emulator-5558)"),
            ["gameId"] = new OpenApiString("pns"),
            ["deviceSerial"] = new OpenApiString("emulator-5558"),
            ["state"] = new OpenApiString("live"),
            ["reason"] = new OpenApiNull(),
            ["ownerQueueId"] = new OpenApiString("q1"),
            ["ownerQueueName"] = new OpenApiString("PNS Daily 5558"),
            ["currentSequenceName"] = new OpenApiString("Help All"),
            ["restartAvailable"] = new OpenApiBoolean(true),
            ["restartUnavailableReason"] = new OpenApiNull(),
            ["startedAtUtc"] = new OpenApiString("2026-10-13T08:00:00Z")
          }
        }
      }, context, typeof(GameBot.Service.Endpoints.Dto.SessionMonitoringListResponse));
      return;
    }

    if (!IsPath(path, ApiRoutes.Sessions + "/{id}/restart")) return;

    if (IsMethod(method, HttpMethods.Post)) {
      SetResponseExample(operation, "202", RestartRecordExample("restarting", "rebooting"), context,
        typeof(GameBot.Service.Endpoints.Dto.SessionRestartRecordDto));
      SetResponseExample(operation, "404", MonitoringError("not_found", "Session not found"), context);
      SetResponseExample(operation, "409", MonitoringError("restart_in_progress", "A restart is already running for this emulator."), context);
      SetResponseExample(operation, "422", MonitoringError("restart_unavailable",
        "The system cannot restart this emulator (unsupported_serial). The emulator did not change."), context);
    }
    else if (IsMethod(method, HttpMethods.Get)) {
      SetResponseExample(operation, "200", RestartRecordExample("success", "done"), context,
        typeof(GameBot.Service.Endpoints.Dto.SessionRestartRecordDto));
      SetResponseExample(operation, "404", MonitoringError("no_restart", "No restart was made for this session."), context);
    }
  }

  // Feature 142: examples of the quiz record routes.
  // ── Feature 143: gamepack install, list, and rollback ───────────────────────────────────────

  private static void ApplyVersionExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (!IsMethod(method, HttpMethods.Get) || !IsPath(path, ApiRoutes.Version)) return;
    SetResponseExample(operation, "200", new OpenApiObject {
      ["major"] = new OpenApiInteger(1),
      ["minor"] = new OpenApiInteger(0),
      ["patch"] = new OpenApiInteger(0),
      ["schemaFormat"] = new OpenApiInteger(1)
    }, context, typeof(GameBot.Service.Endpoints.Dto.ApiVersionResponse));
  }

  private static void ApplyGamepackExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.Gamepacks + "/install")) {
      operation.Summary ??= "Install a gamepack as one unit, or check it with dryRun=true";
      SetRequestExample(operation, new OpenApiObject {
        ["manifest"] = new OpenApiObject {
          ["name"] = new OpenApiString("demo-pack"),
          ["version"] = new OpenApiString("1.0.0"),
          ["changelog"] = new OpenApiString("First version.")
        },
        ["sequences"] = new OpenApiArray(),
        ["commands"] = new OpenApiArray(),
        ["images"] = new OpenApiArray(),
        // Feature 230: the trusted signing certificates of the games of the gamepack. Optional.
        ["games"] = new OpenApiArray {
          new OpenApiObject {
            ["packageName"] = new OpenApiString("com.example.game"),
            ["trustedCertificateSha256"] = new OpenApiArray { new OpenApiString(ExampleFingerprint) }
          }
        }
      }, context, typeof(GameBot.Service.Endpoints.GamepacksEndpoints.GamepackInstallRequestBody));
      var gamepack = new OpenApiObject { ["name"] = new OpenApiString("demo-pack"), ["version"] = new OpenApiString("1.0.0") };
      SetResponseExample(operation, "200", new OpenApiObject {
        ["dryRun"] = new OpenApiBoolean(false),
        ["valid"] = new OpenApiBoolean(true),
        ["summary"] = new OpenApiObject {
          ["headline"] = new OpenApiString("No problems."),
          ["entries"] = new OpenApiArray()
        },
        ["wouldInstallWithTakeOver"] = new OpenApiBoolean(true),
        ["problems"] = new OpenApiArray(),
        ["gamepack"] = gamepack,
        ["created"] = new OpenApiInteger(3),
        ["updated"] = new OpenApiInteger(0),
        ["removed"] = new OpenApiInteger(0),
        ["takenOver"] = new OpenApiInteger(0),
        ["signature"] = new OpenApiObject {
          ["status"] = new OpenApiString("valid"),
          ["policy"] = new OpenApiString("required"),
          ["wouldReject"] = new OpenApiBoolean(false)
        }
      }, context, typeof(GameBot.Service.Endpoints.Dto.GamepackInstallResponse));
      var problems = new OpenApiArray { GamepackProblemExample() };
      var invalid = new OpenApiObject {
        ["dryRun"] = new OpenApiBoolean(false),
        ["valid"] = new OpenApiBoolean(false),
        ["summary"] = new OpenApiObject {
          ["headline"] = new OpenApiString("1 conflict."),
          ["entries"] = new OpenApiArray {
            new OpenApiObject {
              ["category"] = new OpenApiString("conflict"),
              ["count"] = new OpenApiInteger(1),
              ["label"] = new OpenApiString("conflict: objects owned by the user"),
              ["remedy"] = new OpenApiString("Install with take-over to replace them, or rename or delete them."),
              ["resolvedByTakeOver"] = new OpenApiBoolean(true)
            }
          }
        },
        ["wouldInstallWithTakeOver"] = new OpenApiBoolean(true),
        ["problems"] = problems,
        ["created"] = new OpenApiInteger(0),
        ["updated"] = new OpenApiInteger(0),
        ["removed"] = new OpenApiInteger(0)
      };
      SetResponseExample(operation, "422", invalid, context, typeof(GameBot.Service.Endpoints.Dto.GamepackInstallResponse));
      SetResponseExample(operation, "400", invalid, context, typeof(GameBot.Service.Endpoints.Dto.GamepackInstallResponse));
    }
    else if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.Gamepacks)) {
      SetResponseExample(operation, "200", new OpenApiArray {
        new OpenApiObject {
          ["name"] = new OpenApiString("demo-pack"),
          ["version"] = new OpenApiString("1.0.0"),
          ["changelog"] = new OpenApiString("First version."),
          ["requiredApiMajor"] = new OpenApiNull(),
          ["hasPreviousVersion"] = new OpenApiBoolean(false),
          ["installedAtUtc"] = new OpenApiString("2026-10-15T10:00:00Z")
        }
      }, context, typeof(List<GameBot.Service.Endpoints.Dto.GamepackListItemDto>));
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.Gamepacks + "/takeover-backups/{backupId}/restore")) {
      SetResponseExample(operation, "200", new OpenApiObject {
        ["backupId"] = new OpenApiString("to-20261016T101500123-1a2b3c4d"),
        ["result"] = new OpenApiString("restored"),
        ["restored"] = new OpenApiInteger(3)
      }, context, typeof(GameBot.Service.Endpoints.Dto.GamepackTakeOverRestoreResponse));
      SetResponseExample(operation, "409", new OpenApiObject {
        ["backupId"] = new OpenApiString("to-20261016T101500123-1a2b3c4d"),
        ["result"] = new OpenApiString("refused"),
        ["reasons"] = new OpenApiArray {
          new OpenApiObject {
            ["code"] = new OpenApiString("object_changed"),
            ["type"] = new OpenApiString("sequence"),
            ["name"] = new OpenApiString("Daily"),
            ["message"] = new OpenApiString("The sequence 'Daily' changed after the install.")
          }
        }
      }, context, typeof(GameBot.Service.Endpoints.Dto.GamepackTakeOverRestoreRefusedResponse));
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.Gamepacks + "/{name}/rollback")) {
      SetResponseExample(operation, "200", new OpenApiObject {
        ["name"] = new OpenApiString("demo-pack"),
        ["version"] = new OpenApiString("1.0.0"),
        ["result"] = new OpenApiString("rolled_back"),
        ["created"] = new OpenApiInteger(0),
        ["updated"] = new OpenApiInteger(2),
        ["removed"] = new OpenApiInteger(1)
      }, context, typeof(GameBot.Service.Endpoints.Dto.GamepackRollbackResponse));
      SetResponseExample(operation, "422", new OpenApiObject {
        ["result"] = new OpenApiString("refused"),
        ["valid"] = new OpenApiBoolean(false),
        ["problems"] = new OpenApiArray { GamepackProblemExample() }
      }, context, typeof(GameBot.Service.Endpoints.Dto.GamepackRollbackRefusedResponse));
    }
    else if (IsMethod(method, HttpMethods.Delete) && IsPath(path, ApiRoutes.Gamepacks + "/{name}")) {
      SetProblemExample(operation, "404", 404, "No gamepack has this name.", "not_found");
      SetProblemExample(operation, "500", 500, "A write failed. All objects stay as before.", "failed");
    }
  }

  // Adds an example to the problem response of an operation. The media type is the one that the route already declares.
  private static void SetProblemExample(OpenApiOperation operation, string statusCode, int status, string title, string result) {
    if (!operation.Responses.TryGetValue(statusCode, out var response) || response.Content is null) {
      return;
    }

    var example = new OpenApiObject {
      ["status"] = new OpenApiInteger(status),
      ["title"] = new OpenApiString(title),
      ["result"] = new OpenApiString(result)
    };
    foreach (var media in response.Content.Values) {
      media.Example = example;
    }
  }

  // ── Feature 146: gamepack signature policy and trusted keys ─────────────────────────────────

  private static void ApplyGamepackSignatureExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    var policyPath = ApiRoutes.GamepackSignature + "/policy";
    var keysPath = ApiRoutes.GamepackSignature + "/keys";
    var policy = new OpenApiObject { ["policy"] = new OpenApiString("required") };
    var key = new OpenApiObject {
      ["label"] = new OpenApiString("Builder A"),
      ["fingerprint"] = new OpenApiString("3b7f0c1d5e9a4f6b8c2d1e0f9a8b7c6d5e4f3a2b1c0d9e8f7a6b5c4d3e2f1a0b")
    };
    if (IsMethod(method, HttpMethods.Get) && IsPath(path, policyPath)) {
      SetResponseExample(operation, "200", policy, context, typeof(GameBot.Service.Endpoints.Dto.GamepackSignaturePolicyDto));
    }
    else if (IsMethod(method, HttpMethods.Put) && IsPath(path, policyPath)) {
      SetRequestExample(operation, policy, context, typeof(GameBot.Service.Endpoints.Dto.GamepackSignaturePolicyDto));
      SetResponseExample(operation, "200", policy, context, typeof(GameBot.Service.Endpoints.Dto.GamepackSignaturePolicyDto));
    }
    else if (IsMethod(method, HttpMethods.Get) && IsPath(path, keysPath)) {
      SetResponseExample(operation, "200", new OpenApiArray { key }, context, typeof(List<GameBot.Service.Endpoints.Dto.GamepackSignatureKeyDto>));
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, keysPath)) {
      SetRequestExample(operation, new OpenApiObject {
        ["label"] = new OpenApiString("Builder A"),
        ["publicKey"] = new OpenApiString("MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE...")
      }, context, typeof(GameBot.Service.Endpoints.Dto.GamepackSignatureKeyRequest));
      SetResponseExample(operation, "201", key, context, typeof(GameBot.Service.Endpoints.Dto.GamepackSignatureKeyDto));
    }
  }

  // ── Feature 147: gamepack remote catalog ────────────────────────────────────────────────────

  private static void ApplyGamepackCatalogExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    var settingsPath = ApiRoutes.GamepackCatalog + "/settings";
    var settings = new OpenApiObject {
      ["location"] = new OpenApiString("https://example.com/catalog/"),
      ["allowInsecure"] = new OpenApiBoolean(false),
      ["tokenSet"] = new OpenApiBoolean(true)
    };
    if (IsMethod(method, HttpMethods.Get) && IsPath(path, settingsPath)) {
      SetResponseExample(operation, "200", settings, context, typeof(GameBot.Service.Endpoints.Dto.GamepackCatalogSettingsDto));
    }
    else if (IsMethod(method, HttpMethods.Put) && IsPath(path, settingsPath)) {
      SetRequestExample(operation, new OpenApiObject {
        ["location"] = new OpenApiString("https://example.com/catalog/"),
        ["allowInsecure"] = new OpenApiBoolean(false),
        ["token"] = new OpenApiNull()
      }, context, typeof(GameBot.Service.Endpoints.Dto.GamepackCatalogSettingsRequest));
      SetResponseExample(operation, "200", settings, context, typeof(GameBot.Service.Endpoints.Dto.GamepackCatalogSettingsDto));
    }
    else if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.GamepackCatalog)) {
      SetResponseExample(operation, "200", new OpenApiObject {
        ["gamepacks"] = new OpenApiArray {
          new OpenApiObject {
            ["name"] = new OpenApiString("demo-pack"),
            ["installedVersion"] = new OpenApiString("1.0.0"),
            ["versions"] = new OpenApiArray {
              new OpenApiObject {
                ["version"] = new OpenApiString("1.2.0"),
                ["changelog"] = new OpenApiString("Fix the bank step."),
                ["installed"] = new OpenApiBoolean(false),
                ["updateAvailable"] = new OpenApiBoolean(true)
              }
            }
          }
        }
      }, context, typeof(GameBot.Service.Endpoints.Dto.GamepackCatalogListResponse));
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.GamepackCatalog + "/install")) {
      SetRequestExample(operation, new OpenApiObject {
        ["name"] = new OpenApiString("demo-pack"),
        ["version"] = new OpenApiString("1.2.0"),
        ["dryRun"] = new OpenApiBoolean(false)
      }, context, typeof(GameBot.Service.Endpoints.Dto.GamepackCatalogInstallRequest));
      var installed = new OpenApiObject {
        ["dryRun"] = new OpenApiBoolean(false),
        ["valid"] = new OpenApiBoolean(true),
        ["problems"] = new OpenApiArray(),
        ["gamepack"] = new OpenApiObject { ["name"] = new OpenApiString("demo-pack"), ["version"] = new OpenApiString("1.2.0") },
        ["created"] = new OpenApiInteger(1),
        ["updated"] = new OpenApiInteger(2),
        ["removed"] = new OpenApiInteger(0)
      };
      SetResponseExample(operation, "200", installed, context, typeof(GameBot.Service.Endpoints.Dto.GamepackInstallResponse));
      SetResponseExample(operation, "422", new OpenApiObject {
        ["dryRun"] = new OpenApiBoolean(false),
        ["valid"] = new OpenApiBoolean(false),
        ["summary"] = new OpenApiObject {
          ["headline"] = new OpenApiString("1 conflict."),
          ["entries"] = new OpenApiArray {
            new OpenApiObject {
              ["category"] = new OpenApiString("conflict"),
              ["count"] = new OpenApiInteger(1),
              ["label"] = new OpenApiString("conflict: objects owned by the user"),
              ["remedy"] = new OpenApiString("Install with take-over to replace them, or rename or delete them."),
              ["resolvedByTakeOver"] = new OpenApiBoolean(true)
            }
          }
        },
        ["wouldInstallWithTakeOver"] = new OpenApiBoolean(true),
        ["problems"] = new OpenApiArray { GamepackProblemExample() },
        ["created"] = new OpenApiInteger(0),
        ["updated"] = new OpenApiInteger(0),
        ["removed"] = new OpenApiInteger(0)
      }, context, typeof(GameBot.Service.Endpoints.Dto.GamepackInstallResponse));
    }
  }

  // ── Feature 148: managed gamepack update ────────────────────────────────────────────────────

  private static OpenApiObject ManagedReportExample(string result, string? reason) {
    var queue = new OpenApiObject {
      ["id"] = new OpenApiString("q1"),
      ["name"] = new OpenApiString("PNS Daily"),
      ["templateName"] = new OpenApiString("pns-daily"),
      ["error"] = new OpenApiNull()
    };
    return new OpenApiObject {
      ["result"] = new OpenApiString(result),
      ["reason"] = reason is null ? new OpenApiNull() : new OpenApiString(reason),
      ["detail"] = new OpenApiNull(),
      ["dryRun"] = new OpenApiBoolean(result == "planned"),
      ["gamepack"] = new OpenApiObject { ["name"] = new OpenApiString("demo-pack"), ["version"] = new OpenApiString("2.0.0") },
      ["previousVersion"] = new OpenApiString("1.0.0"),
      ["stoppedQueues"] = new OpenApiArray { queue },
      ["restartedQueues"] = new OpenApiArray { queue },
      ["notRestartedQueues"] = new OpenApiArray(),
      ["backupId"] = new OpenApiString("20261016T101500123-demo-pack"),
      ["created"] = new OpenApiInteger(1),
      ["updated"] = new OpenApiInteger(3),
      ["removed"] = new OpenApiInteger(0),
      ["newEntries"] = new OpenApiArray {
        new OpenApiObject { ["templateName"] = new OpenApiString("pns-daily"), ["sequenceName"] = new OpenApiString("new-task"), ["position"] = new OpenApiInteger(7) }
      },
      ["removedSequenceEntries"] = new OpenApiArray(),
      ["notAffectedTemplates"] = new OpenApiArray(),
      ["problems"] = new OpenApiArray(),
      ["signature"] = new OpenApiObject {
        ["status"] = new OpenApiString("not_checked"),
        ["policy"] = new OpenApiString("off"),
        ["wouldReject"] = new OpenApiBoolean(false)
      },
      ["restore"] = new OpenApiObject {
        ["happened"] = new OpenApiBoolean(false),
        ["restored"] = new OpenApiBoolean(false),
        ["steps"] = new OpenApiArray(),
        ["failedObjects"] = new OpenApiArray()
      }
    };
  }

  private static void ApplyManagedUpdateExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (!IsMethod(method, HttpMethods.Post)) return;
    var isFile = IsPath(path, ApiRoutes.Gamepacks + "/update");
    var isCatalog = IsPath(path, ApiRoutes.GamepackCatalog + "/update");
    if (!isFile && !isCatalog) return;

    if (isFile) {
      SetRequestExample(operation, new OpenApiObject {
        ["manifest"] = new OpenApiObject {
          ["name"] = new OpenApiString("demo-pack"),
          ["version"] = new OpenApiString("2.0.0"),
          ["changelog"] = new OpenApiString("Add a task.")
        },
        ["sequences"] = new OpenApiArray(),
        ["commands"] = new OpenApiArray(),
        ["images"] = new OpenApiArray(),
        // Feature 230: the trusted signing certificates of the games of the gamepack. Optional.
        ["games"] = new OpenApiArray {
          new OpenApiObject {
            ["packageName"] = new OpenApiString("com.example.game"),
            ["trustedCertificateSha256"] = new OpenApiArray { new OpenApiString(ExampleFingerprint) }
          }
        }
      }, context, typeof(GameBot.Service.Endpoints.GamepacksEndpoints.GamepackInstallRequestBody));
    }
    else {
      SetRequestExample(operation, new OpenApiObject {
        ["name"] = new OpenApiString("demo-pack"),
        ["version"] = new OpenApiString("2.0.0"),
        ["dryRun"] = new OpenApiBoolean(false),
        ["templates"] = new OpenApiArray { new OpenApiString("pns-daily") }
      }, context, typeof(GameBot.Service.Endpoints.Dto.GamepackCatalogUpdateRequest));
    }

    var report = typeof(GameBot.Service.Endpoints.Dto.ManagedUpdateReportDto);
    SetResponseExample(operation, "200", ManagedReportExample("done", null), context, report);
    SetResponseExample(operation, "400", ManagedReportExample("rejected", "template_not_found"), context, report);
    SetResponseExample(operation, "422", ManagedReportExample("rejected", "validation_failed"), context, report);
    SetResponseExample(operation, "500", ManagedReportExample("failed", "install_failed"), context, report);
    var error = new OpenApiObject { ["reason"] = new OpenApiString("update_in_progress"), ["message"] = new OpenApiString("A managed call runs on this instance.") };
    var errorType = typeof(GameBot.Service.Endpoints.Dto.ManagedErrorDto);
    SetResponseExample(operation, "409", error, context, errorType);
    if (isCatalog) {
      SetResponseExample(operation, "404", new OpenApiObject { ["reason"] = new OpenApiString("entry_not_listed"), ["message"] = new OpenApiString("The catalog does not list this gamepack version.") }, context, errorType);
      SetResponseExample(operation, "502", new OpenApiObject { ["reason"] = new OpenApiString("catalog_error"), ["message"] = new OpenApiString("The catalog cannot be reached.") }, context, errorType);
      SetResponseExample(operation, "504", new OpenApiObject { ["reason"] = new OpenApiString("catalog_error"), ["message"] = new OpenApiString("The catalog did not answer in time.") }, context, errorType);
    }
  }

  // ── Feature 145: queue settings export and import ───────────────────────────────────────────

  private static OpenApiObject QueueSettingsDocumentExample() => new() {
    ["formatVersion"] = new OpenApiInteger(1),
    ["queues"] = new OpenApiArray {
      new OpenApiObject {
        ["name"] = new OpenApiString("PNS Daily"),
        ["emulatorSerial"] = new OpenApiString("emulator-5554"),
        ["linkedTemplate"] = new OpenApiString("Daily"),
        ["entries"] = new OpenApiArray { new OpenApiString("My Sequence") }
      }
    },
    ["queueTemplates"] = new OpenApiArray {
      new OpenApiObject {
        ["name"] = new OpenApiString("Daily"),
        ["entries"] = new OpenApiArray {
          new OpenApiObject { ["sequence"] = new OpenApiString("My Sequence"), ["enabled"] = new OpenApiBoolean(true), ["scheduleType"] = new OpenApiString("OncePerRun") }
        }
      }
    },
    ["sequences"] = new OpenApiArray(),
    ["commands"] = new OpenApiArray(),
    ["references"] = new OpenApiArray {
      new OpenApiObject {
        ["type"] = new OpenApiString("sequence"),
        ["name"] = new OpenApiString("Pit Mining"),
        ["gamepack"] = new OpenApiString("pns"),
        ["version"] = new OpenApiString("1.4.0"),
        ["usedBy"] = new OpenApiString("queueTemplate:Daily")
      }
    }
  };

  private static void ApplyQueueSettingsExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (IsMethod(method, HttpMethods.Get) && IsPath(path, ApiRoutes.QueueSettings + "/export")) {
      SetResponseExample(operation, "200", QueueSettingsDocumentExample(), context, typeof(GameBot.Domain.QueueSettings.SettingsDocument));
    }
    else if (IsMethod(method, HttpMethods.Post) && IsPath(path, ApiRoutes.QueueSettings + "/import")) {
      SetRequestExample(operation, QueueSettingsDocumentExample(), context, typeof(GameBot.Service.Endpoints.QueueSettingsEndpoints.QueueSettingsImportRequestBody));
      SetResponseExample(operation, "200", new OpenApiObject {
        ["items"] = new OpenApiArray {
          new OpenApiObject {
            ["type"] = new OpenApiString("queue"),
            ["name"] = new OpenApiString("PNS Daily"),
            ["outcome"] = new OpenApiString("updated"),
            ["reason"] = new OpenApiNull(),
            ["restartRequired"] = new OpenApiBoolean(true)
          }
        },
        ["unresolvedReferences"] = new OpenApiArray {
          new OpenApiObject {
            ["type"] = new OpenApiString("sequence"),
            ["name"] = new OpenApiString("Pit Mining"),
            ["usedBy"] = new OpenApiString("queueTemplate:Daily"),
            ["gamepack"] = new OpenApiString("pns"),
            ["version"] = new OpenApiString("1.4.0")
          }
        },
        ["summary"] = new OpenApiObject {
          ["created"] = new OpenApiInteger(0),
          ["updated"] = new OpenApiInteger(1),
          ["unchanged"] = new OpenApiInteger(0),
          ["skipped"] = new OpenApiInteger(0)
        },
        ["notApplied"] = new OpenApiArray()
      }, context, typeof(GameBot.Domain.QueueSettings.ImportReport));
    }
  }

  private static OpenApiObject GamepackProblemExample() => new() {
    ["category"] = new OpenApiString("conflict"),
    ["objectType"] = new OpenApiString("sequence"),
    ["name"] = new OpenApiString("daily-run"),
    ["owner"] = new OpenApiString("user"),
    ["message"] = new OpenApiString("The sequence daily-run belongs to user. A gamepack does not overwrite it."),
    ["takeOverResolves"] = new OpenApiBoolean(true),
    ["remedy"] = new OpenApiString("Install with take-over to replace it, or rename or delete it.")
  };

  private static void ApplyQuizExamples(OpenApiOperation operation, string path, string method, OperationFilterContext context) {
    if (!IsMethod(method, HttpMethods.Get)) return;

    if (IsPath(path, ApiRoutes.QuizRecords)) {
      SetResponseExample(operation, "200", new OpenApiArray { QuizRecordExample() }, context,
        typeof(List<GameBot.Domain.Quiz.QuizRecord>));
    }
    else if (IsPath(path, ApiRoutes.QuizRecords + "/{id}")) {
      SetResponseExample(operation, "200", QuizRecordExample(), context, typeof(GameBot.Domain.Quiz.QuizRecord));
    }
  }

  private static OpenApiObject QuizRecordExample() => new OpenApiObject {
    ["id"] = new OpenApiString("3f2a9c1e5b7d4a608c2e1f0a9b8c7d6e"),
    ["store"] = new OpenApiString("pns-quiz"),
    ["game"] = new OpenApiString("pns"),
    ["category"] = new OpenApiString("radio"),
    ["question"] = new OpenApiString("which planet is red"),
    ["answer"] = new OpenApiString("mars"),
    ["createdAt"] = new OpenApiString("2026-10-14T10:00:00Z"),
    ["updatedAt"] = new OpenApiString("2026-10-14T10:00:00Z")
  };

  private static OpenApiObject RestartRecordExample(string state, string step) => new OpenApiObject {
    ["sessionId"] = new OpenApiString("a1b2"),
    ["state"] = new OpenApiString(state),
    ["step"] = new OpenApiString(step),
    ["startedAtUtc"] = new OpenApiString("2026-10-13T08:10:00Z"),
    ["endedAtUtc"] = state == "restarting" ? new OpenApiNull() : new OpenApiString("2026-10-13T08:11:00Z"),
    ["reason"] = new OpenApiNull()
  };

  private static OpenApiObject MonitoringError(string code, string message) => new OpenApiObject {
    ["error"] = new OpenApiObject {
      ["code"] = new OpenApiString(code),
      ["message"] = new OpenApiString(message),
      ["hint"] = new OpenApiNull()
    }
  };

  private static bool IsPath(string actual, string expected) {
    static string Normalize(string path) => path.EndsWith('/') ? path.TrimEnd('/') : path;
    return string.Equals(Normalize(actual), Normalize(expected), StringComparison.OrdinalIgnoreCase);
  }

  private static bool IsMethod(string method, string expected) => string.Equals(method, expected, StringComparison.OrdinalIgnoreCase);

  private static void SetRequestExample(OpenApiOperation operation, IOpenApiAny example, OperationFilterContext context, Type? schemaType = null) {
    operation.RequestBody ??= new OpenApiRequestBody { Content = new Dictionary<string, OpenApiMediaType>() };
    if (!operation.RequestBody.Content.TryGetValue("application/json", out var media)) {
      media = new OpenApiMediaType();
      operation.RequestBody.Content["application/json"] = media;
    }
    media.Example = example;
    media.Schema ??= GenerateSchema(context, schemaType);
  }

  private static void SetResponseExample(OpenApiOperation operation, string statusCode, IOpenApiAny example, OperationFilterContext context, Type? schemaType = null) {
    if (!operation.Responses.TryGetValue(statusCode, out var response)) {
      response = new OpenApiResponse { Description = statusCode.Length > 0 && statusCode[0] == '2' ? "Success" : "Response" };
      operation.Responses[statusCode] = response;
    }

    response.Content ??= new Dictionary<string, OpenApiMediaType>();
    if (!response.Content.TryGetValue("application/json", out var media)) {
      media = new OpenApiMediaType();
      response.Content["application/json"] = media;
    }
    media.Example = example;
    media.Schema ??= GenerateSchema(context, schemaType);
  }

  private static OpenApiSchema GenerateSchema(OperationFilterContext context, Type? schemaType) {
    var type = schemaType ?? typeof(object);
    return context.SchemaGenerator.GenerateSchema(type, context.SchemaRepository);
  }

  private static OpenApiObject InstallerCompareRequest() => new OpenApiObject {
    ["installedVersion"] = new OpenApiObject {
      ["major"] = new OpenApiInteger(1),
      ["minor"] = new OpenApiInteger(0),
      ["patch"] = new OpenApiInteger(0),
      ["build"] = new OpenApiInteger(9)
    },
    ["candidateVersion"] = new OpenApiObject {
      ["major"] = new OpenApiInteger(1),
      ["minor"] = new OpenApiInteger(0),
      ["patch"] = new OpenApiInteger(0),
      ["build"] = new OpenApiInteger(10)
    }
  };

  private static OpenApiObject InstallerCompareResponse() => new OpenApiObject {
    ["outcome"] = new OpenApiString("upgrade"),
    ["reason"] = new OpenApiString("Candidate version is higher than installed version."),
    ["preserveProperties"] = new OpenApiBoolean(true)
  };

  private static OpenApiObject SameBuildDecisionRequest() => new OpenApiObject {
    ["mode"] = new OpenApiString("interactive"),
    ["interactiveChoice"] = new OpenApiString("reinstall")
  };

  private static OpenApiObject SameBuildDecisionResponse() => new OpenApiObject {
    ["action"] = new OpenApiString("reinstall"),
    ["mutatesState"] = new OpenApiBoolean(true),
    ["statusCode"] = new OpenApiInteger(0)
  };

  private static OpenApiObject VersionResolveRequest() => new OpenApiObject {
    ["buildContext"] = new OpenApiString("ci"),
    ["override"] = new OpenApiObject {
      ["major"] = new OpenApiInteger(1),
      ["minor"] = new OpenApiInteger(2)
    },
    ["ciBuildCounter"] = new OpenApiObject {
      ["lastBuild"] = new OpenApiInteger(18)
    }
  };

  private static OpenApiObject VersionResolveResponse() => new OpenApiObject {
    ["version"] = new OpenApiObject {
      ["major"] = new OpenApiInteger(1),
      ["minor"] = new OpenApiInteger(2),
      ["patch"] = new OpenApiInteger(0),
      ["build"] = new OpenApiInteger(19)
    },
    ["source"] = new OpenApiString("ci"),
    ["persisted"] = new OpenApiBoolean(true),
    ["authoritative"] = new OpenApiBoolean(true),
    ["notes"] = new OpenApiArray
    {
      new OpenApiString("minor:override"),
      new OpenApiString("build:ci-authoritative")
    }
  };

  private static OpenApiObject ExecutionLogSettingsResponse() => new OpenApiObject {
    ["verboseEnabled"] = new OpenApiBoolean(true),
    ["updatedAtUtc"] = new OpenApiString("2026-01-01T00:00:00Z")
  };

  private static OpenApiObject StandardLogListResponse() => new OpenApiObject {
    ["items"] = new OpenApiArray {
      new OpenApiObject {
        ["id"] = new OpenApiString("exec-1"),
        ["queueId"] = new OpenApiString("queue-1"),
        ["queueName"] = new OpenApiString("Daily queue"),
        ["sequenceId"] = new OpenApiString("seq-1"),
        ["sequenceName"] = new OpenApiString("Collect rewards"),
        ["startedAtUtc"] = new OpenApiString("2026-01-01T00:00:00Z"),
        ["endedAtUtc"] = new OpenApiString("2026-01-01T00:00:12Z"),
        ["result"] = new OpenApiString("failure"),
        ["goalReached"] = new OpenApiBoolean(false),
        ["message"] = new OpenApiString("Step 3 failed: the image was not found."),
        ["origin"] = new OpenApiNull(),
        ["hasVerboseEntry"] = new OpenApiBoolean(true),
        ["verboseRootId"] = new OpenApiString("root-1")
      }
    },
    ["nextCursor"] = new OpenApiNull()
  };

  private static OpenApiObject ExecutionLogRetentionUpdateRequest() => new OpenApiObject {
    ["enabled"] = new OpenApiBoolean(true),
    ["retentionDays"] = new OpenApiInteger(30),
    ["cleanupIntervalMinutes"] = new OpenApiInteger(60)
  };

  private static OpenApiObject ExecutionLogRetentionResponse() => new OpenApiObject {
    ["enabled"] = new OpenApiBoolean(true),
    ["retentionDays"] = new OpenApiInteger(30),
    ["cleanupIntervalMinutes"] = new OpenApiInteger(60),
    ["updatedAtUtc"] = new OpenApiString("2026-01-01T00:00:00Z")
  };

  private static OpenApiObject ExecutionLogListResponse() => new OpenApiObject {
    ["items"] = new OpenApiArray
    {
      ExecutionLogEntryResponse()
    },
    ["nextCursor"] = new OpenApiString("2026-01-01T00:00:00.0000000+00:00|exe_0001")
  };

  private static OpenApiObject ExecutionLogEntryResponse() => new OpenApiObject {
    ["id"] = new OpenApiString("exe_0001"),
    ["timestampUtc"] = new OpenApiString("2026-01-01T00:00:00Z"),
    ["executionType"] = new OpenApiString("command"),
    ["finalStatus"] = new OpenApiString("success"),
    ["objectRef"] = new OpenApiObject {
      ["objectType"] = new OpenApiString("command"),
      ["objectId"] = new OpenApiString("cmd-farm"),
      ["displayNameSnapshot"] = new OpenApiString("Farm Run"),
      ["versionSnapshot"] = new OpenApiString("2026.01")
    },
    ["navigation"] = new OpenApiObject {
      ["directPath"] = new OpenApiString("/api/commands/cmd-farm"),
      ["parentPath"] = new OpenApiString("/api/sequences/seq-daily"),
      ["pathKind"] = new OpenApiString("command")
    },
    ["hierarchy"] = new OpenApiObject {
      ["rootExecutionId"] = new OpenApiString("exe_root_0001"),
      ["parentExecutionId"] = new OpenApiString("exe_parent_0001"),
      ["depth"] = new OpenApiInteger(1),
      ["sequenceIndex"] = new OpenApiInteger(2)
    },
    ["summary"] = new OpenApiString("Command executed successfully"),
    ["details"] = new OpenApiArray
    {
      new OpenApiObject
      {
        ["kind"] = new OpenApiString("execution"),
        ["message"] = new OpenApiString("Trigger matched and command dispatched."),
        ["attributes"] = new OpenApiObject
        {
          ["triggerMatched"] = new OpenApiBoolean(true),
          ["durationMs"] = new OpenApiInteger(812)
        },
        ["sensitivity"] = new OpenApiString("public")
      }
    },
    ["stepOutcomes"] = new OpenApiArray
    {
      new OpenApiObject
      {
        ["stepOrder"] = new OpenApiInteger(1),
        ["stepType"] = new OpenApiString("tap"),
        ["outcome"] = new OpenApiString("executed"),
        ["reasonCode"] = new OpenApiString("none"),
        ["reasonText"] = new OpenApiString("Step executed normally")
      }
    }
  };

  private static OpenApiObject ActionCreateRequest() => new OpenApiObject {
    ["name"] = new OpenApiString("Collect coins"),
    ["gameId"] = new OpenApiString("game-123"),
    ["steps"] = new OpenApiArray
    {
      new OpenApiObject
      {
        ["type"] = new OpenApiString("tap"),
        ["args"] = new OpenApiObject
        {
          ["x"] = new OpenApiDouble(120),
          ["y"] = new OpenApiDouble(240)
        },
        ["delayMs"] = new OpenApiInteger(0),
        ["durationMs"] = new OpenApiInteger(0)
      }
    },
    ["checkpoints"] = new OpenApiArray { new OpenApiString("after-start"), new OpenApiString("before-exit") }
  };

  private static OpenApiObject ActionCreateResponse() => new OpenApiObject {
    ["id"] = new OpenApiString("action-abc"),
    ["name"] = new OpenApiString("Collect coins"),
    ["gameId"] = new OpenApiString("game-123"),
    ["steps"] = new OpenApiArray
    {
      new OpenApiObject
      {
        ["type"] = new OpenApiString("tap"),
        ["args"] = new OpenApiObject
        {
          ["x"] = new OpenApiDouble(120),
          ["y"] = new OpenApiDouble(240)
        },
        ["delayMs"] = new OpenApiInteger(0),
        ["durationMs"] = new OpenApiInteger(0)
      }
    },
    ["checkpoints"] = new OpenApiArray { new OpenApiString("after-start"), new OpenApiString("before-exit") }
  };

  private static OpenApiArray ActionListResponse() => new OpenApiArray
  {
    ActionCreateResponse()
  };

  private static OpenApiObject SequenceCreateRequest() => new OpenApiObject {
    ["name"] = new OpenApiString("Wait for image sequence"),
    ["steps"] = new OpenApiArray
    {
      new OpenApiObject {
        ["stepId"] = new OpenApiString("wait-home-banner"),
        ["primitiveAction"] = new OpenApiObject {
          ["type"] = new OpenApiString("WaitForImage"),
          ["schemaVersion"] = new OpenApiString("v1"),
          ["payload"] = new OpenApiObject {
            ["timeoutMs"] = new OpenApiInteger(1500),
            ["detectionTarget"] = new OpenApiObject {
              ["referenceImageId"] = new OpenApiString("home-banner"),
              ["confidence"] = new OpenApiDouble(0.88)
            }
          }
        }
      },
      RescheduleSelfExampleStep()
    }
  };

  // Feature 102 (issue #201): shows a reschedule-self step, which the document never mentioned.
  private static OpenApiObject RescheduleSelfExampleStep() => new OpenApiObject {
    ["stepId"] = new OpenApiString("reschedule-in-30m"),
    ["primitiveAction"] = new OpenApiObject {
      ["type"] = new OpenApiString("reschedule-self"),
      ["schemaVersion"] = new OpenApiString("v1"),
      ["payload"] = new OpenApiObject {
        ["option"] = new OpenApiString("Timer"),
        ["timerRelativeOffset"] = new OpenApiString("00:30:00")
      }
    }
  };

  private static OpenApiObject ActionTypesResponse() => new OpenApiObject {
    ["version"] = new OpenApiString("v1"),
    ["items"] = new OpenApiArray
    {
      new OpenApiObject
      {
        ["key"] = new OpenApiString("tap"),
        ["displayName"] = new OpenApiString("Tap"),
        ["description"] = new OpenApiString("Tap at coordinates"),
        ["attributeDefinitions"] = new OpenApiArray
        {
          new OpenApiObject
          {
            ["key"] = new OpenApiString("x"),
            ["label"] = new OpenApiString("X"),
            ["dataType"] = new OpenApiString("number"),
            ["required"] = new OpenApiBoolean(true),
            ["constraints"] = new OpenApiObject { ["min"] = new OpenApiDouble(0), ["max"] = new OpenApiDouble(5000) },
            ["helpText"] = new OpenApiString("X coordinate")
          },
          new OpenApiObject
          {
            ["key"] = new OpenApiString("y"),
            ["label"] = new OpenApiString("Y"),
            ["dataType"] = new OpenApiString("number"),
            ["required"] = new OpenApiBoolean(true),
            ["constraints"] = new OpenApiObject { ["min"] = new OpenApiDouble(0), ["max"] = new OpenApiDouble(5000) },
            ["helpText"] = new OpenApiString("Y coordinate")
          }
        }
      },
      new OpenApiObject
      {
        ["key"] = new OpenApiString("key"),
        ["displayName"] = new OpenApiString("Key Event"),
        ["description"] = new OpenApiString("Send an Android key event"),
        ["attributeDefinitions"] = new OpenApiArray
        {
          new OpenApiObject
          {
            ["key"] = new OpenApiString("key"),
            ["label"] = new OpenApiString("Key name"),
            ["dataType"] = new OpenApiString("string"),
            ["required"] = new OpenApiBoolean(true),
            ["helpText"] = new OpenApiString(KeyInputSchemaFilter.RuleSummary)
          },
          new OpenApiObject
          {
            ["key"] = new OpenApiString("keyCode"),
            ["label"] = new OpenApiString("Key code"),
            ["dataType"] = new OpenApiString("number"),
            ["required"] = new OpenApiBoolean(false),
            ["constraints"] = new OpenApiObject { ["min"] = new OpenApiDouble(0), ["max"] = new OpenApiDouble(300) },
            ["helpText"] = new OpenApiString("Optional numeric Android key code")
          }
        }
      }
    }
  };

  private static OpenApiObject SequenceCreateResponse() => new OpenApiObject {
    ["id"] = new OpenApiString("sequence-wait-home"),
    ["name"] = new OpenApiString("Wait for image sequence"),
    ["steps"] = new OpenApiArray
    {
      new OpenApiObject {
        ["stepId"] = new OpenApiString("wait-home-banner"),
        ["primitiveAction"] = new OpenApiObject {
          ["type"] = new OpenApiString("WaitForImage"),
          ["schemaVersion"] = new OpenApiString("v1"),
          ["payload"] = new OpenApiObject {
            ["timeoutMs"] = new OpenApiInteger(1500),
            ["detectionTarget"] = new OpenApiObject {
              ["referenceImageId"] = new OpenApiString("home-banner"),
              ["confidence"] = new OpenApiDouble(0.88)
            }
          }
        }
      },
      RescheduleSelfExampleStep()
    }
  };

  private static OpenApiArray SequenceListResponse() => new OpenApiArray
  {
    SequenceCreateResponse()
  };

  private static OpenApiObject SequenceFlowValidateRequest() => new OpenApiObject {
    ["name"] = new OpenApiString("Collect reward if found"),
    ["version"] = new OpenApiInteger(3),
    ["entryStepId"] = new OpenApiString("start"),
    ["steps"] = new OpenApiArray {
      new OpenApiObject {
        ["stepId"] = new OpenApiString("start"),
        ["label"] = new OpenApiString("Run detector"),
        ["stepType"] = new OpenApiString("command"),
        ["payloadRef"] = new OpenApiString("cmd-001")
      },
      new OpenApiObject {
        ["stepId"] = new OpenApiString("decision"),
        ["label"] = new OpenApiString("Check result"),
        ["stepType"] = new OpenApiString("condition"),
        ["condition"] = new OpenApiObject {
          ["nodeType"] = new OpenApiString("operand"),
          ["operand"] = new OpenApiObject {
            ["operandType"] = new OpenApiString("command-outcome"),
            ["targetRef"] = new OpenApiString("cmd-001"),
            ["expectedState"] = new OpenApiString("success")
          }
        }
      }
    },
    ["links"] = new OpenApiArray {
      new OpenApiObject {
        ["linkId"] = new OpenApiString("l1"),
        ["sourceStepId"] = new OpenApiString("start"),
        ["targetStepId"] = new OpenApiString("decision"),
        ["branchType"] = new OpenApiString("next")
      }
    }
  };

  private static OpenApiObject SequenceFlowValidateResponse() => new OpenApiObject {
    ["valid"] = new OpenApiBoolean(true),
    ["errors"] = new OpenApiArray()
  };

  private static OpenApiObject SequenceFlowValidateErrorResponse() => new OpenApiObject {
    ["valid"] = new OpenApiBoolean(false),
    ["errors"] = new OpenApiArray {
      new OpenApiString("Condition step 'decision' must have exactly one True and one False branch.")
    }
  };

  private static OpenApiObject SessionCreateRequest() => new OpenApiObject {
    ["gameId"] = new OpenApiString("game-123"),
    ["adbSerial"] = new OpenApiString("emulator-5554")
  };

  private static OpenApiObject SessionCreateResponse() => new OpenApiObject {
    ["id"] = new OpenApiString("session-123"),
    ["status"] = new OpenApiString("PENDING"),
    ["gameId"] = new OpenApiString("game-123")
  };

  private static OpenApiObject SessionStartRequest() => new OpenApiObject {
    ["primitiveAction"] = new OpenApiObject {
      ["type"] = new OpenApiString("connect-to-game"),
      ["schemaVersion"] = new OpenApiString("v1"),
      ["payload"] = new OpenApiObject {
        ["gameId"] = new OpenApiString("game-123"),
        ["adbSerial"] = new OpenApiString("emulator-5554")
      }
    }
  };

  private static OpenApiObject RunningSessionExample() => new OpenApiObject {
    ["sessionId"] = new OpenApiString("session-abc"),
    ["gameId"] = new OpenApiString("game-123"),
    ["emulatorId"] = new OpenApiString("emulator-5554"),
    ["startedAtUtc"] = new OpenApiString("2026-01-28T10:00:00Z"),
    ["lastHeartbeatUtc"] = new OpenApiString("2026-01-28T10:02:00Z"),
    ["status"] = new OpenApiString("running")
  };

  private static OpenApiObject SessionStartResponse() => new OpenApiObject {
    ["sessionId"] = new OpenApiString("session-abc"),
    ["runningSessions"] = new OpenApiArray
    {
      RunningSessionExample(),
      new OpenApiObject
      {
        ["sessionId"] = new OpenApiString("session-def"),
        ["gameId"] = new OpenApiString("game-456"),
        ["emulatorId"] = new OpenApiString("emulator-9999"),
        ["startedAtUtc"] = new OpenApiString("2026-01-28T09:58:00Z"),
        ["lastHeartbeatUtc"] = new OpenApiString("2026-01-28T10:01:30Z"),
        ["status"] = new OpenApiString("running")
      }
    }
  };

  private static OpenApiObject RunningSessionsResponse() => new OpenApiObject {
    ["sessions"] = new OpenApiArray
    {
      RunningSessionExample()
    }
  };

  private static OpenApiObject SessionStopRequest() => new OpenApiObject {
    ["sessionId"] = new OpenApiString("session-abc")
  };

  private static OpenApiObject SessionInputsRequest() => new OpenApiObject {
    ["actions"] = new OpenApiArray
    {
      new OpenApiObject
      {
        ["type"] = new OpenApiString("tap"),
        ["args"] = new OpenApiObject
        {
          ["x"] = new OpenApiDouble(50),
          ["y"] = new OpenApiDouble(75)
        },
        ["delayMs"] = new OpenApiInteger(0),
        ["durationMs"] = new OpenApiInteger(0)
      }
    }
  };

  private static OpenApiObject SessionInputsResponse() => new OpenApiObject {
    ["accepted"] = new OpenApiInteger(1)
  };

  private static OpenApiObject ConfigurationSnapshotResponse() => new OpenApiObject {
    ["generatedAtUtc"] = new OpenApiString("2025-12-28T12:00:00Z"),
    ["serviceVersion"] = new OpenApiString("1.0.0"),
    ["refreshCount"] = new OpenApiInteger(1),
    ["parameters"] = new OpenApiObject {
      ["GAMEBOT_DATA_DIR"] = new OpenApiObject { ["name"] = new OpenApiString("GAMEBOT_DATA_DIR"), ["source"] = new OpenApiString("Default"), ["value"] = new OpenApiString("C:/data"), ["isSecret"] = new OpenApiBoolean(false) },
      ["Service__Auth__Token"] = new OpenApiObject { ["name"] = new OpenApiString("Service__Auth__Token"), ["source"] = new OpenApiString("File"), ["value"] = new OpenApiString("***"), ["isSecret"] = new OpenApiBoolean(true) }
    }
  };

  private static OpenApiObject ConfigUpdateRequestExample() => new OpenApiObject {
    ["updates"] = new OpenApiObject {
      ["GAMEBOT_TESSERACT_LANG"] = new OpenApiString("deu"),
      ["Service__Sessions__IdleTimeoutSeconds"] = new OpenApiString("3600")
    }
  };

  private static OpenApiObject ConfigReorderRequestExample() => new OpenApiObject {
    ["orderedKeys"] = new OpenApiArray {
      new OpenApiString("Service__Auth__Token"),
      new OpenApiString("GAMEBOT_DATA_DIR"),
      new OpenApiString("GAMEBOT_TESSERACT_LANG")
    }
  };

  private static OpenApiObject ConfigFileUpdateRequestExample() => new OpenApiObject {
    ["updates"] = new OpenApiObject {
      ["enabled"] = new OpenApiString("true"),
      ["retentionDays"] = new OpenApiString("30")
    }
  };

  private static OpenApiObject ConfigFileSnapshotResponse() => new OpenApiObject {
    ["fileName"] = new OpenApiString("execution-log-policy.json"),
    ["parameters"] = new OpenApiObject {
      ["enabled"] = new OpenApiObject {
        ["name"] = new OpenApiString("enabled"),
        ["source"] = new OpenApiString("File"),
        ["value"] = new OpenApiBoolean(true),
        ["isSecret"] = new OpenApiBoolean(false)
      }
    }
  };

  private static OpenApiObject LoggingPolicyResponse() => new OpenApiObject {
    ["updatedAtUtc"] = new OpenApiString("2025-12-28T12:00:00Z"),
    ["components"] = new OpenApiArray
    {
      new OpenApiObject
      {
        ["name"] = new OpenApiString("GameBot.Service"),
        ["level"] = new OpenApiString("Warning"),
        ["enabled"] = new OpenApiBoolean(true),
        ["notes"] = new OpenApiString("default policy")
      }
    }
  };

  private static OpenApiObject LoggingPolicyUpdateRequest() => new OpenApiObject {
    ["level"] = new OpenApiString("Information"),
    ["enabled"] = new OpenApiBoolean(true),
    ["notes"] = new OpenApiString("Temporary override for debugging")
  };

  private static OpenApiObject LoggingPolicyResetRequest() => new OpenApiObject {
    ["reason"] = new OpenApiString("Revert to defaults")
  };

  private static OpenApiObject TriggerCreateRequest() => new OpenApiObject {
    ["name"] = new OpenApiString("Start screen ready"),
    ["criteria"] = new OpenApiObject {
      ["type"] = new OpenApiString("image-match"),
      ["referenceImageId"] = new OpenApiString("start-screen"),
      ["region"] = new OpenApiObject { ["x"] = new OpenApiDouble(0.1), ["y"] = new OpenApiDouble(0.1), ["width"] = new OpenApiDouble(0.5), ["height"] = new OpenApiDouble(0.5) },
      ["similarityThreshold"] = new OpenApiDouble(0.9)
    }
  };

  private static OpenApiObject TriggerCreateResponse() => new OpenApiObject {
    ["id"] = new OpenApiString("trigger-123"),
    ["name"] = new OpenApiString("Start screen ready"),
    ["criteria"] = new OpenApiObject {
      ["type"] = new OpenApiString("image-match"),
      ["referenceImageId"] = new OpenApiString("start-screen"),
      ["region"] = new OpenApiObject { ["x"] = new OpenApiDouble(0.1), ["y"] = new OpenApiDouble(0.1), ["width"] = new OpenApiDouble(0.5), ["height"] = new OpenApiDouble(0.5) },
      ["similarityThreshold"] = new OpenApiDouble(0.9)
    },
    ["commands"] = new OpenApiArray(),
    ["sequence"] = new OpenApiString("sequence-xyz")
  };

  private static OpenApiArray TriggerListResponse() => new OpenApiArray
  {
    TriggerCreateResponse()
  };

  private static OpenApiObject TriggerTestResponse() => new OpenApiObject {
    ["status"] = new OpenApiString("Satisfied"),
    ["evaluatedAt"] = new OpenApiString("2025-12-28T12:00:00Z"),
    ["reason"] = new OpenApiString("Image match exceeded threshold")
  };

  // Shared by the two detect branches (ApplyTriggerExamples and ApplyImageExamples) so they cannot drift;
  // the earlier branch wins because descriptions are set with ??=.
  private const string ImageDetectDescription =
    "Measures one reference image against one device's screen. Name the screen with captureId " +
    "or sessionId (mutually exclusive); with neither, the screen is inferred from the ambient " +
    "run context or the single running session. A 200 always means a measurement was taken, so " +
    "an empty matches array is a real absence — when no screen can be determined the call fails " +
    "explicitly instead (feature 085). If the reference image carries a transparency mask, only " +
    "its retained pixels are compared and the response reports masked/retainedPixelCount " +
    "(feature 089). If the image has alternates (PUT /api/images/{id}/alternates), each alternate " +
    "is scored too and every match reports the reference that produced it in matchedReferenceId " +
    "(feature 097). Match x/y/width/height (and bbox) are fractions 0..1 of the capture frame's " +
    "width/height, not pixels: multiply by the capture size for pixels. POST /api/images/detect-all " +
    "reports the same box in pixels under the same field names (feature 101). The call has a time " +
    "limit of Service:Detections:TimeoutMs for each reference: the image and each alternate. When the " +
    "limit expires, the call fails with 504 detection_timeout, and no matches are reported (issue #223). " +
    "In a 200, limitsHit is true only when maxResults cut the list of matches.";

  private const string ImageDetectAllDescription =
    "Scores every stored reference image against one capture, named by captureId. Match " +
    "x/y/width/height are pixels of that capture, not fractions, while POST /api/images/detect reports " +
    "the same box as fractions 0..1 of the frame under the same field names — never compare values " +
    "from the two routes directly (feature 101).";

  private static OpenApiObject ImageDetectRequest() => new OpenApiObject {
    ["referenceImageId"] = new OpenApiString("start-screen"),
    ["threshold"] = new OpenApiDouble(0.85),
    ["maxResults"] = new OpenApiInteger(3),
    ["overlap"] = new OpenApiDouble(0.1),
    ["captureId"] = new OpenApiString("cap_abc123")
  };

  /// <summary>
  /// Documents the failure modes of <c>POST /api/images/detect</c> (feature 085, issue #176). The
  /// route used to answer an unresolvable screen with an empty 200, so these responses are the
  /// user-visible half of the fix and need to be discoverable from the API docs.
  /// </summary>
  private static void SetImageDetectErrorExamples(OpenApiOperation operation, OperationFilterContext context) {
    SetResponseExample(operation, "400",
      ImageDetectError("invalid_request", "invalid_request: captureId and sessionId are mutually exclusive"), context);
    SetResponseExample(operation, "404",
      ImageDetectError("capture_not_found", "capture not found or expired"), context);
    SetResponseExample(operation, "409",
      ImageDetectError("ambiguous_session", "2 device sessions are active; specify sessionId or captureId."), context);
    SetResponseExample(operation, "503",
      ImageDetectError("emulator_unavailable", "No running emulator session found. Start the emulator and retry."), context);
    // Issue #223: an expired time limit is an explicit failure, not an empty match list.
    SetResponseExample(operation, "504",
      ImageDetectError(GameBot.Service.Endpoints.ImageDetectionsEndpoints.DetectionTimeoutCode,
        GameBot.Service.Endpoints.ImageDetectionsEndpoints.DetectionTimeoutMessage), context);
  }

  private static OpenApiObject ImageDetectError(string code, string message) => new OpenApiObject {
    ["code"] = new OpenApiString(code),
    ["message"] = new OpenApiString(message)
  };

  private static OpenApiObject ImageDetectAllRequest() => new OpenApiObject {
    ["captureId"] = new OpenApiString("cap_abc123")
  };

  private static OpenApiObject ImageDetectAllResponse() => new OpenApiObject {
    ["matches"] = new OpenApiArray {
      new OpenApiObject {
        ["imageId"] = new OpenApiString("start-button"),
        ["imageName"] = new OpenApiString("start-button"),
        ["x"] = new OpenApiInteger(120),
        ["y"] = new OpenApiInteger(45),
        ["width"] = new OpenApiInteger(80),
        ["height"] = new OpenApiInteger(32),
        ["confidence"] = new OpenApiDouble(0.94)
      }
    }
  };

  private static OpenApiObject ImageDetectResponse() => new OpenApiObject {
    ["limitsHit"] = new OpenApiBoolean(false),
    // Feature 089: the count is of pixels KEPT by the reference image's transparency mask, not of
    // pixels masked out. Zero when the image carries no mask.
    ["masked"] = new OpenApiBoolean(true),
    ["retainedPixelCount"] = new OpenApiInteger(1421),
    ["matches"] = new OpenApiArray
    {
      new OpenApiObject
      {
        ["confidence"] = new OpenApiDouble(0.93),
        ["templateId"] = new OpenApiString("start-screen"),
        ["matchedReferenceId"] = new OpenApiString("start-screen-night"),
        // Feature 101: fractions of the capture frame, repeated under bbox — not pixels.
        ["x"] = new OpenApiDouble(0.15),
        ["y"] = new OpenApiDouble(0.22),
        ["width"] = new OpenApiDouble(0.3),
        ["height"] = new OpenApiDouble(0.18),
        ["bbox"] = new OpenApiObject
        {
          ["x"] = new OpenApiDouble(0.15),
          ["y"] = new OpenApiDouble(0.22),
          ["width"] = new OpenApiDouble(0.3),
          ["height"] = new OpenApiDouble(0.18)
        }
      }
    }
  };

  private static OpenApiObject ImageCropRequest() => new OpenApiObject {
    ["name"] = new OpenApiString("battle-start"),
    ["overwrite"] = new OpenApiBoolean(false),
    ["sourceCaptureId"] = new OpenApiString("cap_123"),
    ["bounds"] = new OpenApiObject {
      ["x"] = new OpenApiInteger(120),
      ["y"] = new OpenApiInteger(200),
      ["width"] = new OpenApiInteger(64),
      ["height"] = new OpenApiInteger(64)
    }
  };

  private static OpenApiObject ImageCropResponse() => new OpenApiObject {
    ["name"] = new OpenApiString("battle-start"),
    ["fileName"] = new OpenApiString("battle-start.png"),
    ["storagePath"] = new OpenApiString("data/images/battle-start.png"),
    ["bounds"] = new OpenApiObject {
      ["x"] = new OpenApiInteger(120),
      ["y"] = new OpenApiInteger(200),
      ["width"] = new OpenApiInteger(64),
      ["height"] = new OpenApiInteger(64)
    }
  };

  private static OpenApiObject ActionUpdateRequest() => new OpenApiObject {
    ["name"] = new OpenApiString("Collect coins v2"),
    ["gameId"] = new OpenApiString("game-123"),
    ["steps"] = new OpenApiArray
    {
      new OpenApiObject
      {
        ["type"] = new OpenApiString("swipe"),
        ["args"] = new OpenApiObject { ["x1"] = new OpenApiDouble(10), ["y1"] = new OpenApiDouble(20), ["x2"] = new OpenApiDouble(200), ["y2"] = new OpenApiDouble(220) },
        ["delayMs"] = new OpenApiInteger(0),
        ["durationMs"] = new OpenApiInteger(120)
      }
    },
    ["checkpoints"] = new OpenApiArray { new OpenApiString("after-start") }
  };

  private static OpenApiObject CommandCreateRequest() => new OpenApiObject {
    ["name"] = new OpenApiString("Wait for home banner"),
    ["parameters"] = new OpenApiArray
    {
      new OpenApiObject
      {
        ["name"] = new OpenApiString("banner"),
        ["type"] = new OpenApiString("text")
      }
    },
    ["steps"] = new OpenApiArray
    {
      new OpenApiObject
      {
        ["type"] = new OpenApiString("WaitForImage"),
        ["order"] = new OpenApiInteger(0),
        ["fieldTemplates"] = new OpenApiObject
        {
          ["waitForImage.detectionTarget.referenceImageId"] = new OpenApiString("{{banner}}")
        },
        ["waitForImage"] = new OpenApiObject
        {
          ["detectionTarget"] = new OpenApiObject
          {
            ["referenceImageId"] = new OpenApiString("home-banner"),
            ["confidence"] = new OpenApiDouble(0.88)
          },
          ["timeoutMs"] = new OpenApiInteger(1500)
        }
      }
    }
  };

  private static OpenApiObject CommandUpdateRequest() => new OpenApiObject {
    ["name"] = new OpenApiString("Warmup v2"),
    ["triggerId"] = new OpenApiString("trigger-1"),
    ["steps"] = new OpenApiArray
    {
      new OpenApiObject { ["type"] = new OpenApiString("Command"), ["targetId"] = new OpenApiString("cmd-next"), ["order"] = new OpenApiInteger(0) }
    }
  };

  private static OpenApiObject CommandCreateResponse() => new OpenApiObject {
    ["id"] = new OpenApiString("command-wait-home"),
    ["name"] = new OpenApiString("Wait for home banner"),
    ["triggerId"] = new OpenApiNull(),
    ["steps"] = new OpenApiArray
    {
      new OpenApiObject {
        ["type"] = new OpenApiString("WaitForImage"),
        ["order"] = new OpenApiInteger(0),
        ["waitForImage"] = new OpenApiObject {
          ["timeoutMs"] = new OpenApiInteger(1500),
          ["detectionTarget"] = new OpenApiObject {
            ["referenceImageId"] = new OpenApiString("home-banner"),
            ["confidence"] = new OpenApiDouble(0.88)
          }
        }
      }
    }
  };

  private static OpenApiArray CommandListResponse() => new OpenApiArray { CommandCreateResponse() };

  private static OpenApiObject CommandEvaluateResponse() => new OpenApiObject {
    ["accepted"] = new OpenApiInteger(1),
    ["triggerStatus"] = new OpenApiString("Satisfied"),
    ["message"] = new OpenApiString("Trigger satisfied; executed"),
    ["stepOutcomes"] = CommandExecuteStepOutcomes()
  };

  private static OpenApiObject CommandForceExecuteResponse() => new OpenApiObject {
    ["accepted"] = new OpenApiInteger(1),
    ["stepOutcomes"] = CommandExecuteStepOutcomes()
  };

  private static OpenApiArray CommandExecuteStepOutcomes() => new OpenApiArray {
    new OpenApiObject {
      ["stepOrder"] = new OpenApiInteger(0),
      ["stepType"] = new OpenApiString("waitForImage"),
      ["status"] = new OpenApiString("executed"),
      ["reason"] = new OpenApiString("image_detected"),
      ["detectionConfidence"] = new OpenApiDouble(0.91),
      ["timeoutMs"] = new OpenApiInteger(1500),
      ["effectiveTimeoutMs"] = new OpenApiInteger(1500),
      ["referenceImageId"] = new OpenApiString("home-banner"),
      ["imageLoadStatus"] = new OpenApiString("loaded")
    },
    new OpenApiObject {
      ["stepOrder"] = new OpenApiInteger(1),
      ["stepType"] = new OpenApiString("primitiveTap"),
      ["status"] = new OpenApiString("executed"),
      ["resolvedPoint"] = new OpenApiObject {
        ["x"] = new OpenApiInteger(0),
        ["y"] = new OpenApiInteger(0)
      },
      ["detectionConfidence"] = new OpenApiDouble(0.99)
    }
  };

  private static OpenApiObject SequenceExecuteResponse() => new OpenApiObject {
    ["sequenceId"] = new OpenApiString("sequence-xyz"),
    ["status"] = new OpenApiString("Succeeded"),
    ["startedAt"] = new OpenApiString("2025-12-28T12:00:00Z"),
    ["endedAt"] = new OpenApiString("2025-12-28T12:00:02Z"),
    ["steps"] = new OpenApiArray
    {
      new OpenApiObject
      {
        ["order"] = new OpenApiInteger(0),
        ["commandId"] = new OpenApiString("command-start"),
        ["status"] = new OpenApiString("Succeeded"),
        ["attempts"] = new OpenApiInteger(1),
        ["durationMs"] = new OpenApiInteger(120),
        ["appliedDelayMs"] = new OpenApiInteger(0)
      }
    }
  };

  private static OpenApiObject SessionGetResponse() => new OpenApiObject {
    ["id"] = new OpenApiString("session-123"),
    ["status"] = new OpenApiString("RUNNING"),
    ["uptime"] = new OpenApiInteger(42),
    ["health"] = new OpenApiString("HEALTHY"),
    ["gameId"] = new OpenApiString("game-123")
  };

  private static OpenApiObject SessionDeviceResponse() => new OpenApiObject {
    ["id"] = new OpenApiString("session-123"),
    ["deviceSerial"] = new OpenApiString("emulator-5554"),
    ["mode"] = new OpenApiString("ADB")
  };

  private static OpenApiObject SessionHealthResponse() => new OpenApiObject {
    ["id"] = new OpenApiString("session-123"),
    ["mode"] = new OpenApiString("ADB"),
    ["deviceSerial"] = new OpenApiString("emulator-5554"),
    ["adb"] = new OpenApiObject {
      ["ok"] = new OpenApiBoolean(true),
      ["stdout"] = new OpenApiString("device"),
      ["stderr"] = new OpenApiString(string.Empty)
    },
    // Feature 106: the device answers adb, but its screen does not change after the inputs.
    ["liveness"] = new OpenApiObject {
      ["state"] = new OpenApiString("not_live"),
      ["reason"] = new OpenApiString("no_change_after_input"),
      ["frameAgeMs"] = new OpenApiInteger(480),
      ["unchangedMs"] = new OpenApiInteger(412000),
      ["stale"] = new OpenApiBoolean(true),
      ["lastInputAt"] = new OpenApiString("2026-09-25T09:41:07.113+00:00"),
      ["lastInputOutcome"] = new OpenApiString("completed")
    }
  };

  private static OpenApiObject SessionStopResponse() => new OpenApiObject {
    ["stopped"] = new OpenApiBoolean(true)
  };

  private static OpenApiObject GameCreateRequest() => new OpenApiObject {
    ["name"] = new OpenApiString("Awesome Game"),
    ["metadata"] = new OpenApiObject { ["genre"] = new OpenApiString("arcade"), ["version"] = new OpenApiString("1.0.0") }
  };

  private static OpenApiObject GameCreateResponse() => new OpenApiObject {
    ["id"] = new OpenApiString("game-123"),
    ["name"] = new OpenApiString("Awesome Game"),
    ["metadata"] = new OpenApiObject { ["genre"] = new OpenApiString("arcade"), ["version"] = new OpenApiString("1.0.0") }
  };

  private static OpenApiArray GameListResponse() => new OpenApiArray { GameCreateResponse() };

  private static OpenApiObject GameUpdateRequest() => new OpenApiObject {
    ["name"] = new OpenApiString("Awesome Game v2"),
    ["description"] = new OpenApiString("Updated description")
  };

  private static OpenApiObject ImageUploadRequest() => new OpenApiObject {
    ["id"] = new OpenApiString("start-screen"),
    ["data"] = new OpenApiString("iVBORw0KGgoAAAANSUhEUgAAAAUA")
  };

  private static OpenApiObject ImageUploadResponse() => new OpenApiObject {
    ["id"] = new OpenApiString("start-screen"),
    ["overwrite"] = new OpenApiBoolean(false)
  };

  private static OpenApiObject ImageOverwriteRequest() => new OpenApiObject {
    ["data"] = new OpenApiString("iVBORw0KGgoAAAANSUhEUgAAAAUA")
  };

  private static OpenApiObject ImageOverwriteResponse() => new OpenApiObject {
    ["id"] = new OpenApiString("start-screen"),
    ["contentType"] = new OpenApiString("image/png"),
    ["sizeBytes"] = new OpenApiInteger(12345),
    ["updatedAtUtc"] = new OpenApiString("2025-01-01T00:00:00Z")
  };

  private static OpenApiArray ImageReferenceListResponse() => new OpenApiArray
  {
    new OpenApiObject { ["id"] = new OpenApiString("start-screen") },
    new OpenApiObject { ["id"] = new OpenApiString("pause-screen") }
  };

  private static OpenApiObject ImageReferenceResponse() => new OpenApiObject {
    ["id"] = new OpenApiString("start-screen")
  };
}

internal sealed class ActionUpdateSchema {
  public string? Name { get; set; }
  public string? GameId { get; set; }
  public ICollection<GameBot.Service.Models.InputActionDto>? Steps { get; set; }
  public ICollection<string>? Checkpoints { get; set; }
}

internal sealed class SequenceRequestSchema {
  public string? Name { get; set; }
  public ICollection<string>? Steps { get; set; }

  /// <summary>Validate only; never persist. Recognised on create (per-step body), update and patch.</summary>
  public bool? DryRun { get; set; }

  /// <summary>If true, queues send no success message for this sequence (feature 122).</summary>
  public bool? ExcludeFromSuccessNotifications { get; set; }

  /// <summary>If true, the bookings of this sequence always keep the requested time (feature 189).</summary>
  public bool? IgnoreSmartScheduling { get; set; }

  /// <summary>What a queue run does at its time limit (feature 170): fail (default) or end.</summary>
  public string? OnTimeLimit { get; set; }
}

internal sealed class SequenceResponseSchema {
  public required string Id { get; set; }
  public required string Name { get; set; }
  public ICollection<string> Steps { get; set; } = new List<string>();

  /// <summary>Stored per-sequence time bound for queue firings, in ms; null when none is set.</summary>
  public int? WatchdogTimeoutMs { get; set; }

  /// <summary>Read-only: the bound that applies — the override when set, otherwise 240000 ms (feature 094).</summary>
  public int EffectiveWatchdogTimeoutMs { get; set; }

  /// <summary>If true, queues send no success message for this sequence (feature 122).</summary>
  public bool ExcludeFromSuccessNotifications { get; set; }

  /// <summary>If true, the bookings of this sequence always keep the requested time (feature 189).</summary>
  public bool IgnoreSmartScheduling { get; set; }

  /// <summary>What a queue run does at its time limit (feature 170): fail or end.</summary>
  public string OnTimeLimit { get; set; } = "fail";
}

internal sealed class SequenceValidateResponseSchema {
  public bool Valid { get; set; }
  public ICollection<string> Errors { get; set; } = new List<string>();
}

internal sealed class SessionAcceptedSchema {
  public int Accepted { get; set; }
}

internal sealed class SessionDetailSchema {
  public required string Id { get; set; }
  public required string Status { get; set; }
  public long Uptime { get; set; }
  public string? Health { get; set; }
  public string? GameId { get; set; }
}

internal sealed class SessionDeviceSchema {
  public required string Id { get; set; }
  public string? DeviceSerial { get; set; }
  public string? Mode { get; set; }
}

internal sealed class SessionHealthSchema {
  public required string Id { get; set; }
  public string? Mode { get; set; }
  public string? DeviceSerial { get; set; }
  public SessionHealthAdbSchema? Adb { get; set; }

  /// <summary>Feature 106: the device liveness of the session.</summary>
  public SessionLivenessSchema? Liveness { get; set; }
}

/// <summary>
/// Feature 106 (FR-007, FR-020): the <c>liveness</c> block of the session health response.
/// <see cref="DeviceLivenessSchemaFilter"/> adds the descriptions and the enum values.
/// </summary>
internal sealed class SessionLivenessSchema {
  public required string State { get; set; }
  public string? Reason { get; set; }
  public long? FrameAgeMs { get; set; }
  public long? UnchangedMs { get; set; }
  public bool Stale { get; set; }
  public DateTimeOffset? LastInputAt { get; set; }
  public string? LastInputOutcome { get; set; }
}

internal sealed class SessionHealthAdbSchema {
  public bool Ok { get; set; }
  public string? Stdout { get; set; }
  public string? Stderr { get; set; }
}

internal sealed class SessionStopSchema {
  public string? Status { get; set; }
}

internal sealed class ConfigurationSnapshotSchema {
  public DateTimeOffset GeneratedAtUtc { get; set; }
  public string? ServiceVersion { get; set; }
  public int RefreshCount { get; set; }
  public IDictionary<string, ConfigParameterSchema>? Parameters { get; set; }
}

internal sealed class ConfigParameterSchema {
  public string? Name { get; set; }
  public string? Source { get; set; }
  public string? Value { get; set; }
  public bool IsSecret { get; set; }
}

internal sealed class ConfigFileSnapshotSchema {
  public string? FileName { get; set; }
  public IDictionary<string, ConfigParameterSchema>? Parameters { get; set; }
}

internal sealed class LoggingPolicySchema {
  public DateTimeOffset UpdatedAtUtc { get; set; }
  public ICollection<LoggingComponentSchema> Components { get; set; } = new List<LoggingComponentSchema>();
}

internal sealed class LoggingComponentSchema {
  public string? Name { get; set; }
  public string? Level { get; set; }
  public bool Enabled { get; set; }
  public string? Notes { get; set; }
}

internal sealed class LoggingPolicyResetRequestSchema {
  public string? Reason { get; set; }
}

internal sealed class TriggerAuthoringSchema {
  public string? Name { get; set; }
  public TriggerCriteriaSchema? Criteria { get; set; }
  public ICollection<string>? Commands { get; set; }
  public string? Sequence { get; set; }
}

internal sealed class TriggerCriteriaSchema {
  public string? Type { get; set; }
  public string? ReferenceImageId { get; set; }
  public RegionSchema? Region { get; set; }
  public double? SimilarityThreshold { get; set; }
}

internal sealed class RegionSchema {
  public double X { get; set; }
  public double Y { get; set; }
  public double Width { get; set; }
  public double Height { get; set; }
}

internal sealed class TriggerResponseSchema {
  public required string Id { get; set; }
  public string? Name { get; set; }
  public TriggerCriteriaSchema? Criteria { get; set; }
  public ICollection<string>? Commands { get; set; }
  public string? Sequence { get; set; }
}

internal sealed class TriggerTestResponseSchema {
  public string? Status { get; set; }
  public DateTimeOffset EvaluatedAt { get; set; }
  public string? Reason { get; set; }
}

internal sealed class CommandCreateSchema {
  public required string Name { get; set; }
  public string? TriggerId { get; set; }
  public ICollection<GameBot.Service.Models.CommandStepDto>? Steps { get; set; }
  public ICollection<GameBot.Service.Models.ParameterDeclarationDto>? Parameters { get; set; }

  /// <summary>Feature 192: true runs all save checks and stores nothing.</summary>
  public bool? DryRun { get; set; }
}

internal sealed class CommandEvaluateResponseSchema {
  public int Accepted { get; set; }
  public string? TriggerStatus { get; set; }
  public string? Message { get; set; }
}

internal sealed class CommandExecuteResponseSchema {
  public int Accepted { get; set; }
  public string? TriggerStatus { get; set; }
  public string? Message { get; set; }
  public ICollection<GameBot.Service.Models.StepExecutionOutcomeDto>? StepOutcomes { get; set; }
}

internal sealed class GameCreateSchema {
  public required string Name { get; set; }
  public object? Metadata { get; set; }
  public string? Description { get; set; }
}

internal sealed class GameResponseSchema {
  public required string Id { get; set; }
  public required string Name { get; set; }
  public object? Metadata { get; set; }
  public string? Description { get; set; }
}

internal sealed class ImageUploadResponseSchema {
  public string? Id { get; set; }
  public bool Overwrite { get; set; }
}

internal sealed class ImageOverwriteResponseSchema {
  public string? Id { get; set; }
  public string? ContentType { get; set; }
  public long SizeBytes { get; set; }
  public DateTimeOffset UpdatedAtUtc { get; set; }
}

internal sealed class ImageReferenceListItemSchema {
  public string? Id { get; set; }
}

internal sealed class ImageReferenceSchema {
  public string? Id { get; set; }
  public bool? Fallback { get; set; }
}
