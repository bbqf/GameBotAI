using GameBot.Service.Security;
using GameBot.Service.Middleware;
using GameBot.Service.Endpoints;
using GameBot.Service.Logging;
using System.Runtime.InteropServices;
using GameBot.Domain.Vision;
using GameBot.Service.Swagger;
using GameBot.Service;
using Microsoft.Extensions.FileProviders;

// Local command mode (feature 187): `GameBot.Service.exe auth <command>` does not start the web server.
if (AuthCommand.IsCommand(args)) {
  var commandConfig = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: true)
    .AddEnvironmentVariables()
    .Build();
  return AuthCommand.Run(args, Console.Out, Console.Error, commandConfig);
}

var builder = WebApplication.CreateBuilder(args);

// All service registrations, logging setup, and URL binding live in
// GameBotServiceSetup so the top-level Main stays small (huge top-level
// method bodies make Roslyn dataflow analyzers pathologically slow).
var storageRoot = GameBotServiceSetup.ConfigureServices(builder);

var app = builder.Build();
GameBotServiceSetup.LogAuthStartup(app);
var installedWebUiRoot = Path.Combine(AppContext.BaseDirectory, "web-ui");
var hasInstalledWebUi = Directory.Exists(installedWebUiRoot) && File.Exists(Path.Combine(installedWebUiRoot, "index.html"));

// Log basic runtime and OpenCV information at startup for diagnostics
{
  var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(GameBot.Service.Logging.DetectionsLogging.Category);
  var is64 = Environment.Is64BitProcess;
  var arch = RuntimeInformation.ProcessArchitecture.ToString();
  var buildInfo = CvRuntime.GetOpenCvBuildInformation();
  string firstLine;
  if (string.IsNullOrEmpty(buildInfo)) {
    firstLine = "unavailable";
  }
  else {
    var span = buildInfo.AsSpan();
    var idx = span.IndexOfAny('\r', '\n');
    firstLine = idx >= 0 ? new string(span.Slice(0, idx)) : buildInfo;
  }
  logger.LogDetectionRuntimeInfo(is64, arch, firstLine);
}

// Global error handling
app.UseMiddleware<ErrorHandlingMiddleware>();

// Correlation IDs & scopes (added before auth so all logs include it)
app.UseCorrelationIds();

// CORS must run before auth to ensure preflight requests succeed
app.UseCors("WebUiCors");

if (hasInstalledWebUi) {
  var fileProvider = new PhysicalFileProvider(installedWebUiRoot);
  app.UseDefaultFiles(new DefaultFilesOptions {
    FileProvider = fileProvider,
    RequestPath = string.Empty
  });
  app.UseStaticFiles(new StaticFileOptions {
    FileProvider = fileProvider,
    RequestPath = string.Empty
  });
}

// Access gate (feature 187): the sign-in function, the access token, and the refusal of the internet.
// Static files are before the gate because the sign-in page needs them. Swagger is behind the gate.
app.UseMiddleware<AccessGateMiddleware>();

// Enable Swagger in all environments for contract tests & debugging (behind the access gate)
app.UseSwaggerDocs();

// Health endpoint (anonymous)
app.MapGet("/health", () => Results.Ok(new { status = "ok" }))
  .WithName("Health")
  .ExcludeFromDescription();

if (!hasInstalledWebUi) {
  app.MapGet("/", () => Results.Ok(new { name = "GameBot Service", status = "ok" }))
    .WithName("Root")
    .ExcludeFromDescription();
}

// Sign-in endpoints (feature 187)
app.MapAuthEndpoints();

// Sessions endpoints (protected if token set)
app.MapSessionEndpoints();
// Emulator monitoring: session list with state, emulator restart (feature 141)
app.MapSessionMonitoringEndpoints();

// Games endpoints (protected if token set)
app.MapGameEndpoints();
// Commands endpoints (protected if token set)
app.MapCommandEndpoints();
app.MapStepEndpoints();
// Step-through of a saved sequence (feature 127)
app.MapStepThroughEndpoints();
app.MapQueueEndpoints();
app.MapQueueTemplateEndpoints();
// Notification targets and queue levels (feature 120)
app.MapNotificationsEndpoints();
// Triggers endpoints (re-added after refactor to support direct CRUD)
app.MapTriggerEndpoints();
// ADB diagnostics endpoints (protected if token set)
app.MapAdbEndpoints();
// Image references endpoints for image-match triggers
if (OperatingSystem.IsWindows()) {
  app.MapImageReferenceEndpoints();
  app.MapImageAlternatesEndpoints();
  app.MapImageDetectionsEndpoints();
  app.MapEmulatorImageEndpoints();
}

// Metrics endpoints (protected if token set)
app.MapMetricsEndpoints();

// Config endpoints (protected if token set)
app.MapConfigEndpoints();
app.MapConfigLoggingEndpoints();
app.MapConfigFilesEndpoints(storageRoot);
app.MapCoverageEndpoints();
app.MapOcrReadEndpoints();
app.MapExecutionLogEndpoints();
// Alert event table (feature 215)
app.MapAlertEventEndpoints();
// Quiz answer store: list, read, delete (feature 142)
app.MapQuizEndpoints();
// Gamepack install, list, and rollback (feature 143)
app.MapGamepackEndpoints();
// Game install in the emulator (feature 230)
app.MapGameInstallEndpoints();
// Backup and restore of game accounts (feature 231)
app.MapAccountBackupEndpoints();
app.MapEmulatorEndpoints();
// Queue settings export and import by name (feature 145)
app.MapQueueSettingsEndpoints();
app.MapVersionEndpoints();
app.MapBackupRestoreEndpoints();

// Versioning + installer endpoints
app.MapVersioningEndpoints();

// Auto-update endpoints (feature 131)
app.MapUpdateEndpoints();

// Sequences endpoints
app.MapSequenceEndpoints();

// Legacy guard rails: respond with guidance instead of serving old roots
app.MapLegacyGuardEndpoints();

app.MapControllers();

if (hasInstalledWebUi) {
  app.MapFallback(async context => {
    if (context.Request.Path.StartsWithSegments("/swagger", StringComparison.OrdinalIgnoreCase) ||
        context.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase)) {
      context.Response.StatusCode = StatusCodes.Status404NotFound;
      return;
    }

    context.Response.ContentType = "text/html; charset=utf-8";
    await context.Response.SendFileAsync(Path.Combine(installedWebUiRoot, "index.html")).ConfigureAwait(false);
  }).ExcludeFromDescription();
}

// Start and run the web server in two steps. A bind failure is written to the log with the host, the port,
// and their sources. Then the bot ends with a non-zero exit code (feature 162).
try {
  await app.StartAsync().ConfigureAwait(false);
}
catch (Exception ex) when (NetworkBindFailure.IsAddressInUse(ex)) {
  var listenAddress = app.Services.GetService<GameBotServiceSetup.ListenAddress>();
  var message = listenAddress is null
    ? "The bot cannot listen on its address because the address is in use."
    : NetworkBindFailure.Describe(listenAddress);
  NetworkBindFailure.Log(app.Logger, ex, message);
  await Console.Error.WriteLineAsync(message).ConfigureAwait(false);
  await app.DisposeAsync().ConfigureAwait(false);
  return NetworkBindFailure.ExitCode;
}

try {
  await app.WaitForShutdownAsync().ConfigureAwait(false);
}
finally {
  await app.DisposeAsync().ConfigureAwait(false);
}

return 0;

// For WebApplicationFactory discovery in tests
internal partial class Program { }
