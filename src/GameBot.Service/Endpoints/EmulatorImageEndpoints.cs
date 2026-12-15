using GameBot.Emulator.Session;
using GameBot.Service.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using GameBot.Service.Services.Liveness;
using System.IO;
using System.Linq;
using GameBot.Domain.Images;
namespace GameBot.Service.Endpoints;

[SupportedOSPlatform("windows")]
internal static class EmulatorImageEndpoints {
  private const int MinBounds = 16;

  public static IEndpointRouteBuilder MapEmulatorImageEndpoints(this IEndpointRouteBuilder app) {
    // Capture emulator screenshot (served from background capture service cache)
    app.MapGet(ApiRoutes.EmulatorScreenshot, async (HttpContext ctx, ISessionManager sessions, CaptureSessionStore captures, ISessionLivenessService liveness, ILogger<EmulatorImageLoggingTag> logger, string? sessionId = null, string? serial = null) => {
      var captureService = ctx.RequestServices.GetService<BackgroundScreenCaptureService>();
      // Feature 079 (FR-022..FR-024): resolve the device explicitly. Before this, an unqualified
      // request with several sessions open returned an arbitrary one, so an operator could crop a
      // reference image from the wrong emulator without noticing.
      GameBot.Domain.Sessions.EmulatorSession? session;
      if (!string.IsNullOrWhiteSpace(sessionId)) {
        session = sessions.GetSession(sessionId);
      }
      else if (!string.IsNullOrWhiteSpace(serial)) {
        session = FindSessionBySerial(sessions, serial);
        if (session is null) {
          return Results.Json(new { error = "session_not_found", message = $"No running session is bound to device '{serial}'. Start a session (POST /api/sessions/start) or a queue on that device to bind one." }, statusCode: StatusCodes.Status404NotFound);
        }
      }
      else {
        var running = RunningSessions(sessions);
        if (running.Count > 1) {
          return Results.Json(new { error = "ambiguous_session", message = $"{running.Count} device sessions are active; specify sessionId or serial." }, statusCode: StatusCodes.Status409Conflict);
        }
        session = running.Count == 1 ? running[0] : null;
      }

      if (session is null) {
        return Results.Json(new { error = "emulator_unavailable", hint = "No running emulator session found. Start the emulator and retry." }, statusCode: StatusCodes.Status503ServiceUnavailable);
      }

      // Try background capture cache first
      var frame = captureService?.GetCachedFrame(session.Id);
      // Feature 232: the loop discards a fully transparent capture, so a new session can have no frame while the device
      // returns only transparent captures. Wait for a normal frame up to TransparentWaitMs.
      if (frame is null && captureService is not null && captureService.GetTransparentState(session.Id) is { CountSinceFrame: > 0 }) {
        frame = await WaitForNormalFrameAsync(ctx, captureService, liveness, session.Id).ConfigureAwait(false);
        if (frame is null && captureService.GetTransparentState(session.Id) is { CountSinceFrame: > 0 }) {
          return TransparentUnavailable();
        }
      }

      if (frame is not null) {
        // Feature 197 (FR-009): the frame id is the capture id, so each read of the same frame gives the same id.
        var capture = captures.GetOrAdd(frame.FrameId, frame.PngBytes);
        ctx.Response.Headers[CaptureHeaders.CaptureId] = capture.Id;
        var captureIntervalMs = ctx.RequestServices.GetService<GameBot.Domain.Config.AppConfig>()?.CaptureIntervalMs ?? 500;
        var limitMs = GameBot.Domain.Sessions.FrameFreshness.EffectiveLimitMs(liveness.Options.FrameMaxAgeMs, captureIntervalMs);
        ApplyCachedFrameHeaders(ctx.Response, frame, liveness.Evaluate(session), limitMs);
        CaptureHeaders.ApplyTransparent(ctx.Response, captureService?.GetTransparentState(session.Id)?.IsNewerThan(frame) == true);
        EmulatorImageLog.CaptureSucceeded(logger, capture.Id, capture.Width, capture.Height);
        return Results.File(frame.PngBytes, "image/png");
      }

      // Fallback: direct ADB capture (before background loop starts, or when service unavailable)
      return await DirectScreenshotAsync(ctx, sessions, captures, liveness, logger, session).ConfigureAwait(false);
    }).WithName("GetEmulatorScreenshot").WithTags("Emulators");

    // Crop and save image
    app.MapPost(ApiRoutes.ImageCrop, async (CropRequest req, CaptureSessionStore captures, ImageCropper cropper, IImageRepository repo, ImageStorageOptions storageOptions, IImageCaptureMetrics metrics, ILogger<EmulatorImageLoggingTag> logger, CancellationToken ct) => {
      if (req.Bounds is null) {
        return Results.BadRequest(new { error = "bounds_required" });
      }
      if (string.IsNullOrWhiteSpace(req.Name)) {
        return Results.BadRequest(new { error = "name_required" });
      }
      if (req.Bounds.Width < MinBounds || req.Bounds.Height < MinBounds) {
        return Results.BadRequest(new { error = "bounds_too_small", hint = $"Minimum size is {MinBounds}x{MinBounds}" });
      }
      if (req.SourceCaptureId is null || !captures.TryGet(req.SourceCaptureId, out var capture)) {
        return Results.NotFound(new { error = "capture_missing", hint = "Capture expired or not found. Capture a new screenshot and retry." });
      }

      var sw = Stopwatch.StartNew();
      try {
        var (png, withinOnePixel) = ImageCropper.Crop(capture!, new CropBounds(req.Bounds.X, req.Bounds.Y, req.Bounds.Width, req.Bounds.Height));
        var filename = req.Name + ".png";
        await repo.SaveAsync(req.Name, new MemoryStream(png, writable: false), "image/png", filename, req.Overwrite, ct).ConfigureAwait(false);
        sw.Stop();
        metrics.RecordCaptureResult((long)sw.Elapsed.TotalMilliseconds, success: true, withinOnePixel: withinOnePixel);
        var storagePath = Path.Combine(storageOptions.Root, filename);
        EmulatorImageLog.CropSaved(logger, req.Name, filename, storagePath, req.Bounds.X, req.Bounds.Y, req.Bounds.Width, req.Bounds.Height, withinOnePixel, sw.ElapsedMilliseconds);
        return Results.Created(ApiRoutes.ImageCrop, new { name = req.Name, fileName = filename, storagePath, bounds = req.Bounds });
      }
      catch (ArgumentOutOfRangeException ex) {
        sw.Stop();
        metrics.RecordCaptureResult((long)sw.Elapsed.TotalMilliseconds, success: false, withinOnePixel: false);
        EmulatorImageLog.CropInvalid(logger, ex.Message);
        return Results.BadRequest(new { error = "bounds_out_of_range", hint = "Selection must stay within the captured image.", captureSize = new { width = capture!.Width, height = capture!.Height } });
      }
      catch (InvalidOperationException ex) {
        sw.Stop();
        metrics.RecordCaptureResult((long)sw.Elapsed.TotalMilliseconds, success: false, withinOnePixel: false);
        EmulatorImageLog.CropConflict(logger, ex.Message);
        return Results.Conflict(new { error = "conflict", message = ex.Message });
      }
      catch (ArgumentException ex) {
        sw.Stop();
        metrics.RecordCaptureResult((long)sw.Elapsed.TotalMilliseconds, success: false, withinOnePixel: false);
        EmulatorImageLog.CropInvalid(logger, ex.Message);
        return Results.BadRequest(new { error = "invalid_request", message = ex.Message });
      }
    }).WithName("CropImage").WithTags("Images");

    return app;
  }

  /// <summary>
  /// Feature 106 (FR-010): the staleness headers of a cached frame. The age comes from the frame itself;
  /// the unchanged time comes from the liveness report of the session. Feature 197 (FR-010): the frame is
  /// also stale when it is older than the effective limit, or when it is a stale repeat.
  /// </summary>
  private static void ApplyCachedFrameHeaders(HttpResponse response, GameBot.Domain.Sessions.CachedFrame frame, GameBot.Domain.Sessions.DeviceLivenessReport report, int limitMs) {
    var fromReport = CaptureHeaders.FromReport(report, directCapture: false);
    var now = DateTimeOffset.UtcNow;
    var ageMs = GameBot.Domain.Sessions.FrameFreshness.AgeMs(frame, now);
    var stale = fromReport.Stale || GameBot.Domain.Sessions.FrameFreshness.IsStale(frame, now, limitMs);
    CaptureHeaders.Apply(response, fromReport with { AgeMs = ageMs, Stale = stale });
  }

  /// <summary>
  /// Feature 232: reads the frame of the capture loop at each capture interval until a normal frame comes or
  /// <c>TransparentWaitMs</c> passed. Returns null when no normal frame came.
  /// </summary>
  private static async Task<GameBot.Domain.Sessions.CachedFrame?> WaitForNormalFrameAsync(
      HttpContext ctx,
      BackgroundScreenCaptureService captureService,
      ISessionLivenessService liveness,
      string sessionId) {
    var waitMs = liveness.Options.TransparentWaitMs;
    var intervalMs = Math.Max(50, ctx.RequestServices.GetService<GameBot.Domain.Config.AppConfig>()?.CaptureIntervalMs ?? 500);
    var sw = Stopwatch.StartNew();
    while (sw.ElapsedMilliseconds < waitMs) {
      await Task.Delay(intervalMs, ctx.RequestAborted).ConfigureAwait(false);
      var frame = captureService.GetCachedFrame(sessionId);
      if (frame is not null) return frame;
    }

    return null;
  }

  /// <summary>Feature 232 (contract section 1.2): the answer when the device returns only fully transparent screenshots.</summary>
  private static IResult TransparentUnavailable() =>
    Results.Json(new {
      error = "capture_transparent",
      hint = "The emulator returns only fully transparent screenshots. Wait some seconds and retry, or restart the emulator."
    }, statusCode: StatusCodes.Status503ServiceUnavailable);

  /// <summary>
  /// A direct capture with the limit <c>CaptureTimeoutMs</c> (feature 106, FR-011). A time-out of the limit
  /// gives <c>504 capture_timeout</c>; each other failure keeps the <c>503 emulator_unavailable</c> answer.
  /// Feature 232: a fully transparent capture is discarded and captured again up to <c>TransparentWaitMs</c>.
  /// When all captures stay transparent, the answer is <c>503 capture_transparent</c>.
  /// </summary>
  private static async Task<IResult> DirectScreenshotAsync(
      HttpContext ctx,
      ISessionManager sessions,
      CaptureSessionStore captures,
      ISessionLivenessService liveness,
      ILogger logger,
      GameBot.Domain.Sessions.EmulatorSession session) {
    var limitMs = liveness.Options.CaptureTimeoutMs;
    var intervalMs = ctx.RequestServices.GetService<GameBot.Domain.Config.AppConfig>()?.CaptureIntervalMs ?? 500;
    try {
      var result = await TransparentCaptureRetry.CaptureAsync(
        token => sessions.GetSnapshotAsync(session.Id, token),
        liveness.Options.TransparentWaitMs,
        intervalMs,
        limitMs,
        TimeProvider.System,
        ctx.RequestAborted).ConfigureAwait(false);
      if (result.Png is null) return TransparentUnavailable();
      var pngBytes = result.Png;
      var capture = captures.Add(pngBytes);
      ctx.Response.Headers[CaptureHeaders.CaptureId] = capture.Id;
      CaptureHeaders.Apply(ctx.Response, CaptureHeaders.FromReport(liveness.Evaluate(session), directCapture: true));
      CaptureHeaders.ApplyTransparent(ctx.Response, false);
      EmulatorImageLog.CaptureSucceeded(logger, capture.Id, capture.Width, capture.Height);
      return Results.File(pngBytes, "image/png");
    }
    catch (OperationCanceledException) when (!ctx.RequestAborted.IsCancellationRequested) {
      return Results.Json(new {
        error = "capture_timeout",
        message = string.Format(CultureInfo.InvariantCulture,
          "The device did not return a screenshot in {0} ms. Check the emulator, or restart it.", limitMs)
      }, statusCode: StatusCodes.Status504GatewayTimeout);
    }
    catch {
      return Results.Json(new { error = "emulator_unavailable", hint = "No cached screenshot available and direct capture failed." }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
  }

  /// <summary>
  /// Every running session, in listing order (feature 079). Replaces the old <c>PickSession</c>, whose
  /// <c>FirstOrDefault</c> chain silently chose an arbitrary emulator once more than one queue was
  /// running. Sessions with no bound serial are included: in stub/non-ADB mode that is every session,
  /// and excluding them would break single-session capture there.
  /// </summary>
  private static List<GameBot.Domain.Sessions.EmulatorSession> RunningSessions(ISessionManager sessions) =>
    sessions.ListSessions()
      .Where(s => s.Status == GameBot.Domain.Sessions.SessionStatus.Running)
      .ToList();

  /// <summary>The running session bound to <paramref name="serial"/>, or null when there is none.</summary>
  private static GameBot.Domain.Sessions.EmulatorSession? FindSessionBySerial(ISessionManager sessions, string serial) =>
    RunningSessions(sessions)
      .Find(s => !string.IsNullOrWhiteSpace(s.DeviceSerial)
                 && string.Equals(s.DeviceSerial, serial.Trim(), StringComparison.OrdinalIgnoreCase));
}

internal sealed class CropRequest {
  public string Name { get; set; } = string.Empty;
  public bool Overwrite { get; set; }
  public CropRequestBounds? Bounds { get; set; }
  public string? SourceCaptureId { get; set; }
}

internal sealed class CropRequestBounds {
  public int X { get; set; }
  public int Y { get; set; }
  public int Width { get; set; }
  public int Height { get; set; }
}

internal sealed class EmulatorImageLoggingTag { }

internal static partial class EmulatorImageLog {
  [LoggerMessage(EventId = 52020, Level = LogLevel.Warning, Message = "Failed to capture emulator screenshot")]
  public static partial void CaptureFailed(ILogger logger, Exception ex);

  [LoggerMessage(EventId = 52023, Level = LogLevel.Information, Message = "Capture stored with id {CaptureId} size {Width}x{Height}")]
  public static partial void CaptureSucceeded(ILogger logger, string CaptureId, int Width, int Height);

  [LoggerMessage(EventId = 52024, Level = LogLevel.Information, Message = "Crop saved name {Name} file {FileName} at {Path} bounds {X},{Y} {Width}x{Height} withinOnePixel={WithinOnePixel} durationMs={DurationMs}")]
  public static partial void CropSaved(ILogger logger, string Name, string FileName, string Path, int X, int Y, int Width, int Height, bool WithinOnePixel, long DurationMs);

  [LoggerMessage(EventId = 52021, Level = LogLevel.Warning, Message = "Failed to crop or save image: {Message}")]
  public static partial void CropConflict(ILogger logger, string Message);

  [LoggerMessage(EventId = 52022, Level = LogLevel.Warning, Message = "Invalid crop request: {Message}")]
  public static partial void CropInvalid(ILogger logger, string Message);
}
