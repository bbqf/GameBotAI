using GameBot.Emulator.Session;
using GameBot.Service.Middleware;
using GameBot.Domain.Games;
using GameBot.Domain.Triggers;
using GameBot.Domain.Commands;
using GameBot.Domain.Services;
using GameBot.Domain.Logging;
using GameBot.Domain.Services.Logging;
using GameBot.Service.Hosted;
using GameBot.Service.Logging;
using GameBot.Service.Services.Ocr;
using GameBot.Service.Services;
using System.Text.Json.Serialization;
using GameBot.Service.Services.Detections;
using GameBot.Service.Swagger;
using GameBot.Domain.Images;
using GameBot.Domain.Versioning;
using GameBot.Service.Services.Conditions;
using GameBot.Service.Services.Updates;
using GameBot.Service.Endpoints;
using GameBot.Service.Security;

namespace GameBot.Service;

// Startup composition: service registrations and web-host URL binding extracted
// from Program.cs so the implicit top-level Main stays small (huge top-level
// method bodies make Roslyn dataflow analyzers pathologically slow). The same
// applies to registration factory lambdas, so the bigger ones are named methods.
internal static partial class AuthStartupLog {
  [LoggerMessage(EventId = 18710, Level = LogLevel.Information,
    Message = "Sign-in function enabled={Enabled}, public origin={PublicOrigin}, trusted proxies=[{TrustedProxies}].")]
  public static partial void Started(ILogger logger, bool enabled, string publicOrigin, string trustedProxies);

  [LoggerMessage(EventId = 18711, Level = LogLevel.Error, Message = "Sign-in setting problem: {Problem}")]
  public static partial void Problem(ILogger logger, string problem);

  [LoggerMessage(EventId = 18712, Level = LogLevel.Critical,
    Message = "The sign-in function is on and no trusted proxy is set. The service treats each request that does not come from the service machine as an internet request. The access token works only on the service machine. Set GAMEBOT_AUTH_TRUSTED_PROXIES to the address of the reverse proxy.")]
  public static partial void NoTrustedProxies(ILogger logger);
}

internal static class GameBotServiceSetup {
  // Registers all GameBot services and configures logging and Kestrel URLs.
  // Returns the resolved data storage root, which endpoint mapping needs later.
  public static string ConfigureServices(WebApplicationBuilder builder) {
    var loggingComponentCatalog = new[]
    {
      "GameBot.Service",
      "GameBot.Domain.Triggers",
      "GameBot.Domain.Triggers.Evaluators.TextMatchEvaluator",
      "GameBot.Domain.Actions",
      "GameBot.Domain.Commands",
      "GameBot.Emulator.Adb.AdbClient",
      "Microsoft.AspNetCore",
      "Microsoft.AspNetCore.Server.Kestrel.Connections"
    };

    var loggingGate = new LoggingPolicyGate();

    // Data storage configuration (env: GAMEBOT_DATA_DIR or config Service:Storage:Root)
    var storageRoot = ResolveStorageRoot(builder.Configuration);
    Directory.CreateDirectory(storageRoot);

    ConfigureLogging(builder, loggingGate);
    RegisterAuthServices(builder, storageRoot);
    RegisterWebPipelineServices(builder);
    RegisterSessionServices(builder);
    RegisterRepositories(builder, storageRoot);
    RegisterNotificationServices(builder, storageRoot);
    RegisterQuizServices(builder, storageRoot);
    builder.Services.AddGamepacks(storageRoot);
 builder.Services.AddQueueSettings();
    RegisterSequenceAndQueueServices(builder);
    RegisterLoggingPolicyServices(builder, storageRoot, loggingGate, loggingComponentCatalog);
    RegisterTriggerAndImageServices(builder, storageRoot);
    RegisterHostedServices(builder);
    builder.Services.AddUpdateServices(builder.Configuration, storageRoot);
    // Feature 230: the game install in the emulator.
    GameBot.Service.Services.GameInstall.GameInstallRegistration.AddGameInstall(builder.Services, storageRoot);
    // Feature 231: the backup and restore of game accounts.
    GameBot.Service.Services.AccountBackups.AccountBackupRegistration.AddAccountBackups(builder.Services, storageRoot);
    GameBot.Service.Services.Emulators.EmulatorRegistration.AddEmulatorManagement(builder.Services, storageRoot);
    ConfigureWebHostUrls(builder, storageRoot);

    return storageRoot;
  }

  // The one storage root rule. The service and the local auth command (feature 187) both use it.
  internal static string ResolveStorageRoot(IConfiguration configuration) =>
    configuration["Service:Storage:Root"]
    ?? Environment.GetEnvironmentVariable("GAMEBOT_DATA_DIR")
    ?? Path.Combine(AppContext.BaseDirectory, "data");

  // Sign-in function (feature 187): settings, stores, and checks. The files are in <storage root>/auth.
  private static void RegisterAuthServices(WebApplicationBuilder builder, string storageRoot) {
    var authDir = Path.Combine(storageRoot, "auth");
    var services = builder.Services;
    services.AddSingleton(sp => AuthOptions.Load(sp.GetRequiredService<IConfiguration>()));
    services.AddSingleton<RequestOriginClassifier>();
    services.AddSingleton(sp => new SignInRecorder(
      authDir, sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILoggerFactory>().CreateLogger(SignInRecorder.LogCategory)));
    services.AddSingleton<ClientAddressResolver>();
    services.AddSingleton(sp => new FailedAttemptLimiter(sp.GetRequiredService<TimeProvider>()));
    services.AddSingleton(sp => new PasskeyStore(authDir, sp.GetRequiredService<TimeProvider>()));
    services.AddSingleton(sp => new SessionStore(authDir, sp.GetRequiredService<PasskeyStore>(), sp.GetRequiredService<TimeProvider>()));
    services.AddSingleton<ISessionValidator>(sp => sp.GetRequiredService<SessionStore>());
    services.AddSingleton(sp => new RegistrationCodeStore(authDir, sp.GetRequiredService<TimeProvider>()));
    services.AddSingleton(sp => new PendingCeremonyCache(sp.GetRequiredService<TimeProvider>()));
    services.AddSingleton<IPasskeyVerifier>(sp => new Fido2PasskeyVerifier(sp.GetRequiredService<AuthOptions>()));
  }

  // Writes the sign-in state at startup (feature 187). The log has no token.
  internal static void LogAuthStartup(WebApplication app) {
    var options = app.Services.GetRequiredService<AuthOptions>();
    var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(SignInRecorder.LogCategory);
    var originText = options.PublicOrigin?.AbsoluteUri ?? "none";
    var proxyText = string.Join(", ", options.TrustedProxyEntries);
    AuthStartupLog.Started(logger, options.Enabled, originText, proxyText);
    foreach (var problem in options.Problems) {
      AuthStartupLog.Problem(logger, problem);
    }

    if (options.Enabled && options.TrustedProxyCount == 0) {
      AuthStartupLog.NoTrustedProxies(logger);
    }
  }

  private static void ConfigureLogging(WebApplicationBuilder builder, LoggingPolicyGate loggingGate) {
    // Console logging with timestamps + scopes; ensure no duplicate console providers
    builder.Logging.ClearProviders();
    builder.Logging.SetMinimumLevel(LogLevel.Trace);
    builder.Services.Configure<LoggerFilterOptions>(options => {
      options.Rules.Clear();
      options.MinLevel = LogLevel.Trace;
    });
    builder.Logging.AddSimpleConsole(o => {
      o.IncludeScopes = true;
      o.SingleLine = true;
      o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fff zzz ";
    });
    builder.Logging.AddRuntimeLoggingGate(loggingGate);

    // Reduce chatty HTTP logs by default; allow dynamic override via GAMEBOT_HTTP_LOG_LEVEL_MINIMUM applied on refresh
    var httpMinLevelEnv = Environment.GetEnvironmentVariable("GAMEBOT_HTTP_LOG_LEVEL_MINIMUM");
    GameBot.Service.Services.DynamicLogFilters.HttpMinLevel = httpMinLevelEnv?.Trim().ToLowerInvariant() switch {
      "trace" => LogLevel.Trace,
      "debug" => LogLevel.Debug,
      "information" => LogLevel.Information,
      "info" => LogLevel.Information,
      "warning" => LogLevel.Warning,
      "warn" => LogLevel.Warning,
      "error" => LogLevel.Error,
      "critical" => LogLevel.Critical,
      _ => LogLevel.Warning
    };
  }

  private static void RegisterWebPipelineServices(WebApplicationBuilder builder) {
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerDocs();
    builder.Services.AddSwaggerGen(options => {
      options.DocumentFilter<ConditionalFlowSchemaDocumentFilter>();
      options.SchemaFilter<SequenceTimeLimitSchemaFilter>();
      options.SchemaFilter<QueueHealthSchemaFilter>();
      options.SchemaFilter<IdleCloseSchemaFilter>();
      options.SchemaFilter<DeviceLivenessSchemaFilter>();
      options.SchemaFilter<QueueDeviceRecoverySchemaFilter>();
      options.SchemaFilter<QueueSequenceStatsSchemaFilter>();
      options.SchemaFilter<GamepackSchemaFilter>();
      options.SchemaFilter<ManagedUpdateSchemaFilter>();
 options.SchemaFilter<QueueSettingsSchemaFilter>();
      options.SchemaFilter<ApiVersionSchemaFilter>();
      options.SchemaFilter<ImageAlternatesSchemaFilter>();
      options.SchemaFilter<SequenceNestingRulesSchemaFilter>();
      options.SchemaFilter<QueueRosterSchemaFilter>();
    options.SchemaFilter<SmartSchedulingSchemaFilter>();
      options.SchemaFilter<ImageDetectCoordinatesSchemaFilter>();
      options.SchemaFilter<PrimitiveActionSchemaFilter>();
      options.SchemaFilter<ConditionReferenceScopeSchemaFilter>();
      options.SchemaFilter<PrimitiveTapHoldSchemaFilter>();
      options.SchemaFilter<KeyInputSchemaFilter>();
      options.SchemaFilter<TextInputSchemaFilter>();
      options.SchemaFilter<ParametrizedReferenceImageSchemaFilter>();
      options.SchemaFilter<LastRunConditionSchemaFilter>();
      options.SchemaFilter<OcrTextConditionSchemaFilter>();
      options.SchemaFilter<CommandStepOutcomeConditionSchemaFilter>();
      options.SchemaFilter<MatchedImageConditionSchemaFilter>();
      // Feature 193: the parameter condition, its operator enum, and value as a string or an integer.
      options.SchemaFilter<ParameterConditionSchemaFilter>();
      options.SchemaFilter<TemplateTimerTimeOfDaySchemaFilter>();
      options.SchemaFilter<StepThroughSchemaFilter>();
      options.SchemaFilter<OcrReadSchemaFilter>();
      options.SchemaFilter<SessionMonitoringSchemaFilter>();
      options.SchemaFilter<AuthSchemaFilter>();
      options.SchemaFilter<AlertEventsSchemaFilter>();
      options.OperationFilter<AlertEventsSchemaFilter>();
    });
    builder.Services.AddControllers().AddJsonOptions(o => {
      o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });
    // CORS for local web UI development (default: allow http://localhost:5173)
    var corsOrigins = (builder.Configuration["Service:Cors:Origins"]
                      ?? Environment.GetEnvironmentVariable("GAMEBOT_CORS_ORIGINS")
                      ?? "http://localhost:5173")
                      .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    builder.Services.AddCors(options => {
      options.AddPolicy("WebUiCors", policy => {
        // Feature 106: the staleness headers are exposed next to X-Capture-Id.
        if (corsOrigins.Length > 0)
          policy.WithOrigins(corsOrigins).AllowAnyHeader().AllowAnyMethod().WithExposedHeaders(GameBot.Service.Services.Liveness.CaptureHeaders.ExposedHeaders);
        else
          policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod().WithExposedHeaders(GameBot.Service.Services.Liveness.CaptureHeaders.ExposedHeaders);
      });
    });
    // Serialize enums as strings for API responses to match tests and readability
    builder.Services.ConfigureHttpJsonOptions(options => {
      options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });
    builder.Services.AddTransient<ErrorHandlingMiddleware>();
    builder.Services.AddTransient<CorrelationIdMiddleware>();
  }

  private static void RegisterSessionServices(WebApplicationBuilder builder) {
    builder.Services.Configure<GameBot.Emulator.Session.SessionOptions>(builder.Configuration.GetSection("Service:Sessions"));
    builder.Services.Configure<GameBot.Service.Models.SessionCreationOptions>(options => {
      var envTimeout = Environment.GetEnvironmentVariable("GAMEBOT_SESSION_CREATE_TIMEOUT_SECONDS");
      var cfgTimeout = builder.Configuration["Service:Sessions:CreationTimeoutSeconds"];
      var raw = envTimeout ?? cfgTimeout;
      options.TimeoutSeconds = int.TryParse(raw, out var seconds) ? Math.Max(1, seconds) : 30;
    });
    RegisterDeviceLivenessServices(builder);
    builder.Services.AddSingleton<ISessionManager, SessionManager>();
    builder.Services.AddSingleton<ISessionContextCache, SessionContextCache>();
    // Feature 079: ambient "which device is this execution flow acting on" context. A queue run pushes
    // it around each firing so the singleton IScreenSource — used by trigger evaluators and condition
    // adapters that take no session id — observes that run's own device instead of the first session.
    builder.Services.AddSingleton<GameBot.Domain.Sessions.IDeviceContextAccessor,
      GameBot.Domain.Sessions.AsyncLocalDeviceContextAccessor>();
    // SessionService: optionally inject BackgroundScreenCaptureService when ADB capture is enabled
    builder.Services.AddSingleton<ISessionService>(sp => {
      var sessions = sp.GetRequiredService<ISessionManager>();
      var cache = sp.GetRequiredService<ISessionContextCache>();
      var captureService = sp.GetService<GameBot.Emulator.Session.BackgroundScreenCaptureService>();
      return new SessionService(sessions, cache, captureService);
    });
    builder.Services.AddSingleton<GameBot.Service.Services.EnsureGameRunning.IAdbGameOperations, GameBot.Service.Services.EnsureGameRunning.AdbGameOperations>();
    // The handler takes an optional EnsureGameRunningRestartOptions (feature 129). It is not registered, so the defaults apply.
    builder.Services.AddSingleton<GameBot.Service.Services.EnsureGameRunning.IEnsureGameRunningActionHandler,GameBot.Service.Services.EnsureGameRunning.EnsureGameRunningActionHandler>();
    // Keeps the game in front across a long queue run, so a game pushed out of the foreground mid-run
    // is recovered at the next firing instead of leaving the queue running but achieving nothing.
    builder.Services.AddSingleton<GameBot.Service.Services.EnsureGameRunning.IGameForegroundGuard>(sp =>
      new GameBot.Service.Services.EnsureGameRunning.GameForegroundGuard(
        sp.GetRequiredService<GameBot.Service.Services.EnsureGameRunning.IEnsureGameRunningActionHandler>()));
    // Readiness probe needs the vision stack (IScreenSource is Windows-only). Off Windows it stays
    // unregistered and the ensure-game-running step falls back to its foreground-only behavior.
    if (OperatingSystem.IsWindows()) {
      builder.Services.AddSingleton<GameBot.Service.Services.EnsureGameRunning.IGameReadinessProbe>(sp =>
        new GameBot.Service.Services.EnsureGameRunning.GameReadinessProbe(
          sp.GetRequiredService<GameBot.Domain.Triggers.Evaluators.IScreenSource>(),
          sp.GetRequiredService<GameBot.Domain.Triggers.Evaluators.IReferenceImageStore>(),
          sp.GetRequiredService<GameBot.Domain.Vision.ITemplateMatcher>(),
          sp.GetRequiredService<GameBot.Domain.Config.AppConfig>(),
          sp.GetService<GameBot.Domain.Triggers.Evaluators.IScreenSourceFactory>(),
          sp.GetService<GameBot.Domain.Images.IImageAlternatesRepository>()));
    }
    builder.Services.AddSingleton<GameBot.Service.Services.EnsureEmulatorRunning.IEmulatorControl, GameBot.Service.Services.EnsureEmulatorRunning.ProviderEmulatorControl>();
    builder.Services.AddSingleton<GameBot.Service.Services.EnsureEmulatorRunning.IEmulatorDeviceProbe, GameBot.Service.Services.EnsureEmulatorRunning.AdbEmulatorDeviceProbe>();
    builder.Services.AddSingleton<GameBot.Service.Services.EnsureEmulatorRunning.IEnsureEmulatorRunningActionHandler, GameBot.Service.Services.EnsureEmulatorRunning.EnsureEmulatorRunningActionHandler>();
    RegisterMonitoringServices(builder);
    builder.Services.AddSingleton<GameBot.Service.Services.ICommandExecutor, GameBot.Service.Services.CommandExecutor>();
    builder.Services.AddSingleton<GameBot.Service.Services.BackupService>();
  }

  /// <summary>Feature 141: the options, the reconnector and the restart service of the emulator monitoring.</summary>
  private static void RegisterMonitoringServices(WebApplicationBuilder builder) {
    builder.Services.Configure<GameBot.Service.Services.Monitoring.SessionMonitoringOptions>(
      builder.Configuration.GetSection(GameBot.Service.Services.Monitoring.SessionMonitoringOptions.SectionName));
    builder.Services.AddSingleton<GameBot.Service.Services.Monitoring.ISessionReconnector, GameBot.Service.Services.Monitoring.SessionReconnector>();
    builder.Services.AddSingleton<GameBot.Service.Services.Monitoring.ISessionRestartService, GameBot.Service.Services.Monitoring.SessionRestartService>();
  }

  /// <summary>
  /// Feature 106: the liveness options, the tracker (always, also in stub mode), and the liveness service
  /// with its transport check and direct capture.
  /// </summary>
  private static void RegisterDeviceLivenessServices(WebApplicationBuilder builder) {
    builder.Services.Configure<GameBot.Domain.Sessions.DeviceLivenessOptions>(
      builder.Configuration.GetSection(GameBot.Domain.Sessions.DeviceLivenessOptions.SectionName));
    builder.Services.AddSingleton<GameBot.Domain.Sessions.IDeviceLivenessTracker>(sp =>
      new GameBot.Domain.Sessions.DeviceLivenessTracker(sp.GetService<TimeProvider>()));
    builder.Services.AddSingleton<GameBot.Service.Services.Liveness.ISessionTransportCheck, GameBot.Service.Services.Liveness.AdbSessionTransportCheck>();
    builder.Services.AddSingleton<GameBot.Service.Services.Liveness.ISessionDirectCapture, GameBot.Service.Services.Liveness.AdbSessionDirectCapture>();
    builder.Services.AddSingleton<GameBot.Service.Services.Liveness.ISessionLivenessService, GameBot.Service.Services.Liveness.SessionLivenessService>();
    // Feature 121: one capture gate for the capture loops and the liveness probe, the one recovery slot
    // of the service, and the per-queue recovery runner.
    builder.Services.AddSingleton<GameBot.Emulator.DeviceCaptureGate>(sp =>
      new GameBot.Emulator.DeviceCaptureGate(sp.GetService<TimeProvider>()));
    builder.Services.AddSingleton<GameBot.Service.Services.QueueExecution.IDeviceRecoveryCoordinator, GameBot.Service.Services.QueueExecution.DeviceRecoveryCoordinator>();
    builder.Services.AddSingleton<GameBot.Service.Services.QueueExecution.QueueDeviceRecoveryRunner>();
  }

  private static void RegisterRepositories(WebApplicationBuilder builder, string storageRoot) {
    builder.Services.AddSingleton<IGameRepository>(_ => new FileGameRepository(storageRoot));
    builder.Services.AddSingleton<ITriggerRepository>(_ => new FileTriggerRepository(storageRoot));
    builder.Services.AddSingleton<ICommandRepository>(_ => new FileCommandRepository(storageRoot));
    builder.Services.AddSingleton<ISequenceRepository>(_ => new FileSequenceRepository(storageRoot));
    builder.Services.AddSingleton<GameBot.Domain.Queues.IQueueRepository>(_ => new GameBot.Domain.Queues.FileQueueRepository(storageRoot));
    builder.Services.AddSingleton<GameBot.Domain.Queues.IQueueRuntimeStore, GameBot.Domain.Queues.QueueRuntimeStore>();
    builder.Services.AddSingleton<GameBot.Domain.Queues.IQueueRunStateStore>(_ => new GameBot.Domain.Queues.FileQueueRunStateStore(storageRoot));
    // Feature 226: the saved schedule state of each running queue, one file for each queue.
    builder.Services.AddSingleton<GameBot.Domain.Queues.IQueueResumeStateStore>(_ => new GameBot.Domain.Queues.FileQueueResumeStateStore(storageRoot));
    // Feature 105: run statistics of each sequence in each queue, one file for each queue.
    builder.Services.AddSingleton<GameBot.Domain.Queues.ISequenceRunStatisticsStore>(sp => new GameBot.Domain.Queues.FileSequenceRunStatisticsStore(
      storageRoot, sp.GetService<ILogger<GameBot.Domain.Queues.FileSequenceRunStatisticsStore>>()));
    // Feature 137: records of delivered notify alerts, for the dedupe window of a notify step.
    builder.Services.AddSingleton<GameBot.Domain.Queues.ISentAlertStore>(sp => new GameBot.Domain.Queues.FileSentAlertStore(
      storageRoot, sp.GetService<ILogger<GameBot.Domain.Queues.FileSentAlertStore>>()));
    builder.Services.AddSingleton<GameBot.Domain.QueueTemplates.IQueueTemplateRepository>(_ => new GameBot.Domain.QueueTemplates.FileQueueTemplateRepository(storageRoot));
    builder.Services.AddSingleton<IExecutionLogRepository>(_ => new FileExecutionLogRepository(storageRoot));
    builder.Services.AddSingleton<IExecutionLogRetentionPolicyRepository>(_ => new ExecutionLogRetentionPolicyRepository(storageRoot));
    // Feature 228: the standard log (always on) and the setting of the verbose log (default off).
    builder.Services.AddSingleton<IStandardLogRepository>(_ => new FileStandardLogRepository(storageRoot));
    builder.Services.AddSingleton<IExecutionLogSettingsRepository>(_ => new ExecutionLogSettingsRepository(
      storageRoot, builder.Configuration.GetValue<bool>("Service:ExecutionLogs:VerboseDefault")));
    builder.Services.AddSingleton<GameBot.Service.Services.IConfigSnapshotService>(sp => new GameBot.Service.Services.ConfigSnapshotService(storageRoot, sp.GetRequiredService<GameBot.Service.Services.IConfigApplier>(), sp.GetRequiredService<IConfiguration>()));
    builder.Services.AddSingleton<ICoverageSummaryService>(sp => new CoverageSummaryService(storageRoot, sp.GetRequiredService<ILogger<CoverageSummaryService>>()));
  }

  // Feature 120: queue sequence notifications. One dispatcher instance serves the queue engine and
  // the queue endpoints. The worker is the one reader of its channel.
  private static void RegisterNotificationServices(WebApplicationBuilder builder, string storageRoot) {
    builder.Services.Configure<GameBot.Service.Services.Notifications.NotificationOptions>(
      builder.Configuration.GetSection(GameBot.Service.Services.Notifications.NotificationOptions.SectionName));
    builder.Services.AddHttpClient(GameBot.Service.Services.Notifications.TelegramChannel.HttpClientName);
    builder.Services.AddSingleton<GameBot.Domain.Notifications.INotificationTargetStore>(sp => new GameBot.Domain.Notifications.FileNotificationTargetStore(
      storageRoot, sp.GetService<ILogger<GameBot.Domain.Notifications.FileNotificationTargetStore>>()));
    builder.Services.AddSingleton<GameBot.Service.Services.Notifications.INotificationChannel, GameBot.Service.Services.Notifications.TelegramChannel>();
    builder.Services.AddSingleton<GameBot.Service.Services.Notifications.QueueNotificationDispatcher>();
    builder.Services.AddSingleton<GameBot.Service.Services.Notifications.INotificationDispatcher>(
      sp => sp.GetRequiredService<GameBot.Service.Services.Notifications.QueueNotificationDispatcher>());
    builder.Services.AddHostedService<GameBot.Service.Services.Notifications.QueueNotificationWorker>();
    // Feature 215: the store of the alert events and the writer that puts them on the disk.
    builder.Services.AddSingleton<GameBot.Domain.Alerts.IAlertEventStore>(_ => new GameBot.Domain.Alerts.FileAlertEventStore(storageRoot));
    builder.Services.AddHostedService<GameBot.Service.Hosted.AlertEventWriter>();
  }

  // Feature 142: the quiz answer store, the random pick, the per-run lookup results, and the two step handlers.
  // The screen reader is registered with the screen capture services (RegisterTriggerAndImageServices).
  private static void RegisterQuizServices(WebApplicationBuilder builder, string storageRoot) {
    builder.Services.AddSingleton<GameBot.Domain.Quiz.IQuizAnswerRepository>(sp => new GameBot.Domain.Quiz.FileQuizAnswerRepository(
      storageRoot, sp.GetService<ILogger<GameBot.Domain.Quiz.FileQuizAnswerRepository>>(), sp.GetService<TimeProvider>()));
    builder.Services.AddSingleton<GameBot.Domain.Quiz.IQuizRandom, GameBot.Domain.Quiz.SystemQuizRandom>();
    builder.Services.AddSingleton<GameBot.Service.Services.Quiz.QuizLookupResultKeeper>(sp =>
      new GameBot.Service.Services.Quiz.QuizLookupResultKeeper(sp.GetService<TimeProvider>()));
    builder.Services.AddSingleton<GameBot.Service.Services.Quiz.QuizLookupHandler>();
    builder.Services.AddSingleton<GameBot.Service.Services.Quiz.QuizLearnHandler>();
    // Feature 174: the WaitForStill step. It needs the frame source, which only some hosts have (it is optional).
    builder.Services.AddSingleton<GameBot.Service.Services.WaitForStill.WaitForStillHandler>();
  }

  private static void RegisterSequenceAndQueueServices(WebApplicationBuilder builder) {
    builder.Services.AddSingleton<GameBot.Service.Services.ExecutionLog.IExecutionLogService, GameBot.Service.Services.ExecutionLog.ExecutionLogService>();
    builder.Services.AddSingleton<GameBot.Service.Services.SequenceExecution.ISequenceExecutionService, GameBot.Service.Services.SequenceExecution.SequenceExecutionService>();
    builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
    // Feature 105: answers a lastRun condition in a queue run, from the run statistics of the queue.
    builder.Services.AddSingleton<GameBot.Domain.Services.LastRunConditionEvaluator>();
    // Self-reschedule (feature 065): the run registry breaks the SequenceExecutionService ↔
    // QueueExecutionService DI cycle; the coordinator injects ephemeral run-scoped firings.
    builder.Services.AddSingleton<GameBot.Service.Services.QueueExecution.IQueueRunRegistry, GameBot.Service.Services.QueueExecution.QueueRunRegistry>();
    // Feature 079: exclusive per-emulator ownership, so two queues can never drive one screen.
    builder.Services.AddSingleton<GameBot.Service.Services.QueueExecution.IDeviceClaimRegistry, GameBot.Service.Services.QueueExecution.DeviceClaimRegistry>();
    builder.Services.AddSingleton<GameBot.Service.Services.QueueExecution.ISelfRescheduleCoordinator, GameBot.Service.Services.QueueExecution.SelfRescheduleCoordinator>();
    // Feature 087 (issue #181): outbound failure notification, and the evaluator that acts on the
    // consecutive-failed-cycle count feature 086 publishes. Registered before the execution service
    // so the engine can take the evaluator as a dependency.
    builder.Services.Configure<GameBot.Service.Services.Notifications.FailureNotificationOptions>(
      builder.Configuration.GetSection(GameBot.Service.Services.Notifications.FailureNotificationOptions.SectionName));
    builder.Services.AddHttpClient<GameBot.Service.Services.Notifications.IFailureNotifier,
      GameBot.Service.Services.Notifications.HttpFailureNotifier>();
    builder.Services.AddSingleton<GameBot.Service.Services.QueueExecution.QueueFailurePolicyEvaluator>();
    builder.Services.AddSingleton<GameBot.Service.Services.QueueExecution.IQueueExecutionService, GameBot.Service.Services.QueueExecution.QueueExecutionService>();
    // Feature 171: reads the differences between a running queue and its template, and applies selected ones while paused.
    builder.Services.AddSingleton<GameBot.Service.Services.QueueExecution.QueueLiveApplyService>();
    // Feature 217: applies template changes to running queues with no operator action.
    builder.Services.AddSingleton<GameBot.Service.Services.QueueExecution.QueueAutoApplyService>();
    // Read-only live monitor projection (feature 072): pure fold of run handle + linked template + now.
    builder.Services.AddSingleton<GameBot.Service.Services.QueueExecution.IQueueMonitorService, GameBot.Service.Services.QueueExecution.QueueMonitorService>();
    builder.Services.AddSingleton<SemanticVersionComparer>();
    builder.Services.AddSingleton<VersionSourceLoader>();
    builder.Services.AddSingleton<VersionResolutionService>();
    builder.Services.AddSingleton<ISequenceFlowValidator, SequenceFlowValidator>();
    builder.Services.AddSingleton<SequenceStepValidationService>();
    builder.Services.AddSingleton<ActionPayloadValidationService>();
    builder.Services.AddSingleton<CycleIterationLimiter>();
    builder.Services.AddSingleton<IConditionEvaluator, ConditionEvaluator>();
    builder.Services.AddSingleton<ICommandOutcomeConditionAdapter, CommandOutcomeConditionAdapter>();
    builder.Services.AddSingleton<IImageDetectionConditionAdapter, ImageDetectionConditionAdapter>();
    builder.Services.AddSingleton<IImageVisibleConditionAdapter, ImageVisibleConditionAdapter>();
    builder.Services.AddSingleton(_ => BuildAppConfigFromEnvironment());
    builder.Services.AddSingleton<GameBot.Domain.Services.SequenceRunner>();
    // Feature 127: step-through of a saved sequence. The wiring is the sequence execution service itself, so a
    // step reaches the device in the same way as a step of a real run.
    builder.Services.AddSingleton<GameBot.Service.Services.SequenceExecution.IStepThroughWiring>(sp =>
      sp.GetRequiredService<GameBot.Service.Services.SequenceExecution.ISequenceExecutionService>() as GameBot.Service.Services.SequenceExecution.IStepThroughWiring
        ?? throw new InvalidOperationException("The sequence execution service does not support the step-through."));
    builder.Services.AddSingleton<GameBot.Service.Services.StepThrough.IStepThroughSessionGuard, GameBot.Service.Services.StepThrough.StepThroughSessionGuard>();
    builder.Services.AddSingleton<GameBot.Service.Services.StepThrough.IStepThroughService, GameBot.Service.Services.StepThrough.StepThroughService>();
    builder.Services.AddHostedService<GameBot.Service.Services.StepThrough.StepThroughLeaseSweeper>();
    // Config snapshot service (for /config endpoints and persisted snapshot generation)
    builder.Services.AddSingleton<GameBot.Service.Services.IConfigApplier>(sp =>
        new GameBot.Service.Services.ConfigApplier(
            sp.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitorCache<GameBot.Service.Hosted.TriggerWorkerOptions>>(),
            sp.GetRequiredService<GameBot.Domain.Config.AppConfig>(),
            sp.GetService<GameBot.Emulator.Session.BackgroundScreenCaptureService>()));
  }

  private static GameBot.Domain.Config.AppConfig BuildAppConfigFromEnvironment() {
    var loopMaxEnv = Environment.GetEnvironmentVariable("GAMEBOT_LOOP_MAX_ITERATIONS");
    var loopMax = int.TryParse(loopMaxEnv, out var parsed) && parsed > 0 ? parsed : 1000;

    var captureIntervalEnv = Environment.GetEnvironmentVariable("GAMEBOT_CAPTURE_INTERVAL_MS");
    var captureInterval = int.TryParse(captureIntervalEnv, out var ciParsed) && ciParsed > 0 ? Math.Max(ciParsed, 50) : 500;

    var retryCountEnv = Environment.GetEnvironmentVariable("GAMEBOT_TAP_RETRY_COUNT");
    var retryCount = int.TryParse(retryCountEnv, out var rcParsed) && rcParsed >= 0 ? rcParsed : 3;

    var retryProgressionEnv = Environment.GetEnvironmentVariable("GAMEBOT_TAP_RETRY_PROGRESSION");
    var retryProgression = double.TryParse(retryProgressionEnv, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var rpParsed) && rpParsed > 0 ? rpParsed : 1.0;

    var tapJitterEnv = Environment.GetEnvironmentVariable("GAMEBOT_TAP_JITTER_RADIUS_PX");
    var tapJitterRadius = int.TryParse(tapJitterEnv, out var tjParsed) && tjParsed >= 0 ? tjParsed : 5;

    var adbRetriesEnv = Environment.GetEnvironmentVariable("GAMEBOT_ADB_RETRIES");
    var adbRetries = int.TryParse(adbRetriesEnv, out var arParsed) && arParsed >= 0 ? arParsed : 2;

    var adbRetryDelayEnv = Environment.GetEnvironmentVariable("GAMEBOT_ADB_RETRY_DELAY_MS");
    var adbRetryDelay = int.TryParse(adbRetryDelayEnv, out var ardParsed) && ardParsed >= 0 ? ardParsed : 100;

    var probeTimeoutEnv = Environment.GetEnvironmentVariable("GAMEBOT_EMULATOR_PROBE_TIMEOUT_MS");
    var probeTimeout = int.TryParse(probeTimeoutEnv, out var ptParsed) && ptParsed > 0 ? ptParsed : 10000;

    var bootWaitEnv = Environment.GetEnvironmentVariable("GAMEBOT_EMULATOR_BOOT_WAIT_MS");
    var bootWait = int.TryParse(bootWaitEnv, out var bwParsed) && bwParsed > 0 ? Math.Max(bwParsed, probeTimeout) : 300000;

    var pollIntervalEnv = Environment.GetEnvironmentVariable("GAMEBOT_EMULATOR_POLL_INTERVAL_MS");
    var pollInterval = int.TryParse(pollIntervalEnv, out var piParsed) && piParsed >= 100 ? piParsed : 3000;

    // 0 is meaningful: it disables the queue device watchdog, so this one accepts zero.
    var watchdogIntervalEnv = Environment.GetEnvironmentVariable("GAMEBOT_QUEUE_DEVICE_WATCHDOG_INTERVAL_MS");
    var watchdogInterval = int.TryParse(watchdogIntervalEnv, out var wiParsed) && wiParsed >= 0 ? wiParsed : 60000;

    var watchdogStrikesEnv = Environment.GetEnvironmentVariable("GAMEBOT_QUEUE_DEVICE_WATCHDOG_STRIKES");
    var watchdogStrikes = int.TryParse(watchdogStrikesEnv, out var wsParsed) && wsParsed > 0 ? wsParsed : 3;

    var watchdogCooldownEnv = Environment.GetEnvironmentVariable("GAMEBOT_QUEUE_DEVICE_WATCHDOG_COOLDOWN_MS");
    var watchdogCooldown = int.TryParse(watchdogCooldownEnv, out var wcParsed) && wcParsed >= 0 ? wcParsed : 600000;

    var watchdogStartAttemptsEnv = Environment.GetEnvironmentVariable("GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_ATTEMPTS");
    var watchdogStartAttempts = GameBot.Domain.Config.AppConfig.NormalizeQueueDeviceWatchdogStartAttempts(
      int.TryParse(watchdogStartAttemptsEnv, out var wsaParsed) ? wsaParsed : null);
    var watchdogStartDelayEnv = Environment.GetEnvironmentVariable("GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_RETRY_DELAY_MS");
    var watchdogStartDelay = GameBot.Domain.Config.AppConfig.NormalizeQueueDeviceWatchdogStartRetryDelayMs(
      int.TryParse(watchdogStartDelayEnv, out var wsdParsed) ? wsdParsed : null);

    var dailyRetryDelayEnv = Environment.GetEnvironmentVariable("GAMEBOT_QUEUE_DAILY_RETRY_DELAY_MS");
    var dailyRetryDelay = int.TryParse(dailyRetryDelayEnv, out var drdParsed) && drdParsed > 0 ? drdParsed : 1800000;

    // 0 is meaningful: it disables the daily retry, so this one accepts zero.
    var dailyRetryAttemptsEnv = Environment.GetEnvironmentVariable("GAMEBOT_QUEUE_DAILY_RETRY_MAX_ATTEMPTS");
    var dailyRetryAttempts = int.TryParse(dailyRetryAttemptsEnv, out var draParsed) && draParsed >= 0 ? draParsed : 3;

    // Feature 226: the fallback window of a resume after a service restart (0 to 1440, default 60).
    var resumeWindowEnv = Environment.GetEnvironmentVariable("GAMEBOT_QUEUE_RESUME_FALLBACK_WINDOW_MINUTES");
    var resumeWindow = GameBot.Domain.Config.AppConfig.NormalizeQueueResumeFallbackWindowMinutes(
      int.TryParse(resumeWindowEnv, out var rwParsed) ? rwParsed : null);

    // Feature 195: the pause between two characters of a TextInput step (0 to 2000, default 100).
    var charDelayEnv = Environment.GetEnvironmentVariable("GAMEBOT_TEXT_INPUT_CHAR_DELAY_MS");
    var charDelay = GameBot.Domain.Config.AppConfig.NormalizeTextInputCharDelayMs(
      int.TryParse(charDelayEnv, out var cdParsed) ? cdParsed : null);

    // Feature 229: the idle time before a capture loop pauses (default 60 s, 0 turns off the pause).
    var idleStopEnv = Environment.GetEnvironmentVariable("GAMEBOT_CAPTURE_IDLE_STOP_SECONDS");
    var idleStop = GameBot.Domain.Config.AppConfig.NormalizeCaptureIdleStopSeconds(
      int.TryParse(idleStopEnv, out var isParsed) ? isParsed : null);

    return new GameBot.Domain.Config.AppConfig {
      LoopMaxIterations = loopMax,
      CaptureIntervalMs = captureInterval,
      CaptureIdleStopSeconds = idleStop,
      TapRetryCount = retryCount,
      TapRetryProgression = retryProgression,
      TapJitterRadiusPx = tapJitterRadius,
      AdbRetries = adbRetries,
      AdbRetryDelayMs = adbRetryDelay,
      TextInputCharDelayMs = charDelay,
      EmulatorProbeTimeoutMs = probeTimeout,
      EmulatorBootWaitMs = bootWait,
      EmulatorPollIntervalMs = pollInterval,
      QueueDeviceWatchdogIntervalMs = watchdogInterval,
      QueueDeviceWatchdogStrikes = watchdogStrikes,
      QueueDeviceWatchdogCooldownMs = watchdogCooldown,
      QueueDeviceWatchdogStartAttempts = watchdogStartAttempts,
      QueueDeviceWatchdogStartRetryDelayMs = watchdogStartDelay,
      QueueDailyRetryDelayMs = dailyRetryDelay,
      QueueDailyRetryMaxAttempts = dailyRetryAttempts,
      QueueResumeFallbackWindowMinutes = resumeWindow,
    };
  }

  private static void RegisterLoggingPolicyServices(WebApplicationBuilder builder, string storageRoot, LoggingPolicyGate loggingGate, string[] loggingComponentCatalog) {
    builder.Services.AddSingleton(loggingGate);
    builder.Services.AddSingleton<ILoggingPolicyApplier>(sp => sp.GetRequiredService<LoggingPolicyGate>());
    builder.Services.AddSingleton<ILoggingPolicyRepository>(sp => {
      var logger = sp.GetRequiredService<ILogger<LoggingPolicyRepository>>();
      return new LoggingPolicyRepository(storageRoot, () => LoggingPolicySnapshot.CreateDefault(loggingComponentCatalog, LogLevel.Warning, "system-seed"), logger);
    });
    builder.Services.AddSingleton(sp => {
      var repo = sp.GetRequiredService<ILoggingPolicyRepository>();
      var logger = sp.GetRequiredService<ILogger<RuntimeLoggingPolicyService>>();
      var applier = sp.GetRequiredService<ILoggingPolicyApplier>();
      return new RuntimeLoggingPolicyService(repo, loggingComponentCatalog, logger, applier);
    });
    builder.Services.AddSingleton<IRuntimeLoggingPolicyService>(sp => sp.GetRequiredService<RuntimeLoggingPolicyService>());
  }

  private static void RegisterTriggerAndImageServices(WebApplicationBuilder builder, string storageRoot) {
    builder.Services.AddSingleton<TriggerEvaluationService>();
    builder.Services.AddSingleton<ITriggerEvaluationCoordinator, TriggerEvaluationCoordinator>();
    builder.Services.AddSingleton<ITriggerEvaluator, GameBot.Domain.Triggers.Evaluators.DelayTriggerEvaluator>();
    builder.Services.AddSingleton<ITriggerEvaluator, GameBot.Domain.Triggers.Evaluators.ScheduleTriggerEvaluator>();
    builder.Services.AddSingleton<GameBot.Domain.Triggers.Evaluators.ITesseractInvocationLogger, TesseractInvocationLogger>();
    // Image match evaluator dependencies (disk-backed store + screen source placeholder)
    var imagesRoot = builder.Configuration["Service:Storage:Images"]
                      ?? Environment.GetEnvironmentVariable("GAMEBOT_IMAGES_DIR")
                      ?? Path.Combine(storageRoot, ImageStorageOptions.DefaultFolderName);
    Directory.CreateDirectory(imagesRoot);
    builder.Services.AddSingleton(new ImageStorageOptions(imagesRoot));
    builder.Services.AddSingleton<GameBot.Domain.Triggers.Evaluators.IReferenceImageStore>(sp =>
      new GameBot.Domain.Triggers.Evaluators.ReferenceImageStore(sp.GetRequiredService<ImageStorageOptions>().Root));
    builder.Services.AddSingleton<IImageRepository>(sp => new FileImageRepository(sp.GetRequiredService<ImageStorageOptions>().Root));
    builder.Services.AddSingleton<IImageAlternatesRepository>(sp => new FileImageAlternatesRepository(sp.GetRequiredService<ImageStorageOptions>().Root));
    builder.Services.AddSingleton<IImageCaptureMetrics, ImageCaptureMetrics>();
    builder.Services.AddSingleton<CaptureSessionStore>();
    builder.Services.AddSingleton<ImageCropper>();
    builder.Services.AddSingleton<IImageReferenceRepository>(sp => new TriggerImageReferenceRepository(sp.GetRequiredService<ITriggerRepository>()));
    var useAdbForOcrOffset =
      !string.Equals(Environment.GetEnvironmentVariable("GAMEBOT_USE_ADB"), "false", StringComparison.OrdinalIgnoreCase);
    if (OperatingSystem.IsWindows()) {
      RegisterWindowsScreenCapture(builder);
      builder.Services.AddSingleton<ITriggerEvaluator, GameBot.Domain.Triggers.Evaluators.ImageMatchEvaluator>();
      // Text match evaluator (OCR): dynamic backend selection based on refreshed configuration
      builder.Services.AddSingleton<GameBot.Domain.Triggers.Evaluators.ITextOcr, GameBot.Service.Services.DynamicTextOcr>();
      builder.Services.AddSingleton<ITriggerEvaluator, GameBot.Domain.Triggers.Evaluators.TextMatchEvaluator>();
      // POST /api/ocr/read (feature 128): optional parts (frame source, OCR engine) resolve to null when absent.
      builder.Services.AddSingleton<GameBot.Service.Services.Ocr.OcrReadService>();
      // Issue #338: reads the region of an ocrText condition. The frame source is optional, as above.
      builder.Services.AddSingleton<GameBot.Service.Services.Ocr.IOcrTextConditionReader,
        GameBot.Service.Services.Ocr.OcrTextConditionReader>();
    }
    // feature 068: OCR-offset resolver for reschedule-self. The real resolver needs the background
    // capture service (ADB) + OCR; when either is unavailable (non-Windows or ADB-disabled test
    // hosts) fall back to a static resolver so a self-rescheduling sequence still reschedules.
    if (OperatingSystem.IsWindows() && useAdbForOcrOffset) {
      builder.Services.AddSingleton<GameBot.Service.Services.SequenceExecution.ISessionFrameSource,
        GameBot.Service.Services.SequenceExecution.BackgroundCaptureSessionFrameSource>();
      builder.Services.AddSingleton<GameBot.Service.Services.SequenceExecution.IOcrOffsetResolver,
        GameBot.Service.Services.SequenceExecution.OcrOffsetResolver>();
      // Feature 142: the quiz steps read the screen through the same frame source and OCR engine.
      builder.Services.AddSingleton<GameBot.Service.Services.Quiz.IQuizScreenReader,
        GameBot.Service.Services.Quiz.QuizScreenReader>();
    }
    else {
      builder.Services.AddSingleton<GameBot.Service.Services.SequenceExecution.IOcrOffsetResolver,
        GameBot.Service.Services.SequenceExecution.StaticFallbackOcrOffsetResolver>();
      // Feature 142: no screen capture or no OCR on this host, so a quiz lookup gives unreadable.
      builder.Services.AddSingleton<GameBot.Service.Services.Quiz.IQuizScreenReader,
        GameBot.Service.Services.Quiz.NullQuizScreenReader>();
    }
    // Register template matcher (no endpoint yet; foundational only in Phase 2)
    builder.Services.AddSingleton<GameBot.Domain.Vision.ITemplateMatcher, GameBot.Domain.Vision.TemplateMatcher>();
    // Bind detection options (threshold, max results, timeout, overlap)
    builder.Services.Configure<DetectionOptions>(builder.Configuration.GetSection(DetectionOptions.SectionName));
  }

  private static void RegisterWindowsScreenCapture(WebApplicationBuilder builder) {
    var useAdbEnv = Environment.GetEnvironmentVariable("GAMEBOT_USE_ADB");
    var useAdb = !string.Equals(useAdbEnv, "false", StringComparison.OrdinalIgnoreCase);
    if (useAdb) {
      // Background capture service: per-session ADB capture loops with configurable interval
      builder.Services.AddSingleton<GameBot.Emulator.Session.BackgroundScreenCaptureService>(sp => {
        var appConfig = sp.GetRequiredService<GameBot.Domain.Config.AppConfig>();
        var adbLogger = sp.GetRequiredService<ILogger<GameBot.Emulator.Adb.AdbClient>>();
        Func<string, GameBot.Emulator.Session.IAdbScreenCaptureProvider> factory = serial =>
          new GameBot.Emulator.Session.AdbScreenCaptureProvider(serial, adbLogger);
        // Feature 106: the loops write their capture data to the tracker, with the capture time limit.
        var livenessOptions = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<GameBot.Domain.Sessions.DeviceLivenessOptions>>().Value.Normalized();
        var service = new GameBot.Emulator.Session.BackgroundScreenCaptureService(
          factory, appConfig.CaptureIntervalMs, sp.GetRequiredService<ILogger<GameBot.Emulator.Session.BackgroundScreenCaptureService>>(),
          sp.GetRequiredService<GameBot.Domain.Sessions.IDeviceLivenessTracker>(), livenessOptions,
          sp.GetRequiredService<GameBot.Emulator.DeviceCaptureGate>(),
          // Feature 229: a loop pauses after this idle time with no frame request and no sequence run.
          appConfig.CaptureIdleStopSeconds);
        // Feature 166 (FR-013): each removal of a session (a stop or the idle sweep) stops its capture loop.
        GameBot.Emulator.Session.SessionCaptureCleanup.Attach(sp.GetRequiredService<ISessionManager>(), service);
        return service;
      });
      // IScreenSource backed by background capture cache (replaces direct ADB + TTL cache chain).
      // Feature 079: the ambient device context decides which session it observes, so concurrent
      // queue runs never read one another's screen.
      builder.Services.AddSingleton<GameBot.Domain.Triggers.Evaluators.IScreenSource>(sp => {
        var captureService = sp.GetRequiredService<GameBot.Emulator.Session.BackgroundScreenCaptureService>();
        var sessions = sp.GetRequiredService<ISessionManager>();
        var deviceContext = sp.GetRequiredService<GameBot.Domain.Sessions.IDeviceContextAccessor>();
        return new GameBot.Emulator.Session.BackgroundCaptureScreenSource(captureService, sessions, deviceContext);
      });
      // Feature 079: explicit per-session screen sources for call sites that already know their session.
      builder.Services.AddSingleton<GameBot.Domain.Triggers.Evaluators.IScreenSourceFactory>(sp =>
        new GameBot.Emulator.Session.BackgroundCaptureScreenSourceFactory(
          sp.GetRequiredService<GameBot.Emulator.Session.BackgroundScreenCaptureService>()));
      // Keep AdbScreenSource registered for any legacy/direct consumers
      builder.Services.AddSingleton<GameBot.Emulator.Session.AdbScreenSource>();
    }
    else {
      // Test/stub mode: optional fixed bitmap via env variable. There is no real device, so the
      // per-session factory hands the same stub source to every caller (feature 079).
      builder.Services.AddSingleton<GameBot.Domain.Triggers.Evaluators.IScreenSource>(_ => CreateTestScreenSource());
      builder.Services.AddSingleton<GameBot.Domain.Triggers.Evaluators.IScreenSourceFactory>(sp =>
        new GameBot.Domain.Triggers.Evaluators.FixedScreenSourceFactory(
          sp.GetRequiredService<GameBot.Domain.Triggers.Evaluators.IScreenSource>()));
    }
  }

  private static GameBot.Domain.Triggers.Evaluators.SingleBitmapScreenSource CreateTestScreenSource() {
    var b64 = Environment.GetEnvironmentVariable("GAMEBOT_TEST_SCREEN_IMAGE_B64");
    if (!string.IsNullOrWhiteSpace(b64)) {
      try {
        var data = b64;
        var comma = data.IndexOf(',', System.StringComparison.Ordinal);
        if (comma >= 0) data = data[(comma + 1)..];
        var bytes = Convert.FromBase64String(data);
        return new GameBot.Domain.Triggers.Evaluators.SingleBitmapScreenSource(() => {
          // Important: detach bitmap from stream to avoid disposed-stream issues
          using var ms = new MemoryStream(bytes, writable: false);
          using var tmp = new System.Drawing.Bitmap(ms);
          return new System.Drawing.Bitmap(tmp);
        });
      }
      catch { }
    }
    return new GameBot.Domain.Triggers.Evaluators.SingleBitmapScreenSource(() => null);
  }

  private static void RegisterHostedServices(WebApplicationBuilder builder) {
    // Expose trigger evaluation metrics (no background evaluation in refactor)
    builder.Services.AddSingleton<GameBot.Service.Hosted.ITriggerEvaluationMetrics, GameBot.Service.Hosted.TriggerEvaluationMetrics>();
    builder.Services.AddHostedService<GameBot.Service.Hosted.ConfigSnapshotStartupInitializer>();
    builder.Services.AddHostedService<LoggingPolicyStartupInitializer>();
    builder.Services.AddHostedService<GameBot.Service.Hosted.ExecutionLogRetentionCleanupService>();
    // Brings a queue back when its emulator dies mid-run; nothing else notices that case.
    builder.Services.AddHostedService<GameBot.Service.Hosted.QueueDeviceWatchdogService>();
    // Starts opted-in queues that were Running when the service last stopped (feature 098).
    builder.Services.AddHostedService<GameBot.Service.Hosted.QueueResumeOnStartupService>();
    // Feature 237: the host stops hosted services in reverse order, so this one stops before the notification worker, the
    // alert writer, and the watchdog. It waits for the queue runs to end, so the run end steps still have their services.
    builder.Services.AddHostedService<GameBot.Service.Hosted.QueueShutdownService>();
  }

  // In CI/tests (or when explicitly requested), avoid fixed ports to prevent socket bind conflicts
  private static void ConfigureWebHostUrls(WebApplicationBuilder builder, string storageRoot) {
    var dynPort = Environment.GetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT");
    var explicitUrlsEnv = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
    var hasUrlsArgument = Environment.GetCommandLineArgs().Any(arg =>
      arg.Equals("--urls", StringComparison.OrdinalIgnoreCase) ||
      arg.StartsWith("--urls=", StringComparison.OrdinalIgnoreCase));

    if (string.Equals(dynPort, "true", StringComparison.OrdinalIgnoreCase)) {
      builder.WebHost.UseUrls("http://127.0.0.1:0");
    }
    else if (string.IsNullOrWhiteSpace(explicitUrlsEnv) && !hasUrlsArgument) {
      var address = ResolveListenAddress(builder.Configuration, Environment.GetEnvironmentVariable, storageRoot);
      builder.WebHost.UseUrls($"http://{address.Host}:{address.Port}");
      // Program uses this value to name the host, the port, and their sources if the bind fails.
      builder.Services.AddSingleton(address);
      if (address.Problems.Count > 0) {
        builder.Services.AddHostedService(sp => new GameBot.Service.Hosted.NetworkSettingsProblemLogger(
          address.Problems, sp.GetRequiredService<ILogger<GameBot.Service.Hosted.NetworkSettingsProblemLogger>>()));
      }
    }
  }

  /// <summary>The active listen host and port, where each value came from, and warnings for values that are not valid.</summary>
  internal sealed record ListenAddress(
    string Host, int Port, string HostSource, string PortSource, IReadOnlyList<string> Problems);

  internal const string SourceConfiguration = "Configuration";
  internal const string SourceEnvironment = "Environment";
  internal const string SourceNetworkFile = "NetworkFile";
  internal const string SourceDefault = "Default";

  internal const string DefaultBindHost = "127.0.0.1";
  internal const int DefaultPort = 8080;

  internal static ListenAddress ResolveListenAddress(
      IConfiguration configuration,
      Func<string, string?> getEnvironmentVariable,
      string storageRoot) {
    // Priority for each value on its own: configuration alias (Service:Network:*), environment variable
    // (GAMEBOT_*), network.json, default (features 132 and 162). The bot does not read the registry.
    var persisted = PersistedNetworkSettings.Read(storageRoot);
    var problems = new List<string>(persisted.Problems);

    var configHost = Clean(configuration["Service:Network:BindHost"]);
    var environmentHost = Clean(getEnvironmentVariable("GAMEBOT_BIND_HOST"));
    string host;
    string hostSource;
    if (configHost is not null) {
      (host, hostSource) = (configHost, SourceConfiguration);
    }
    else if (environmentHost is not null) {
      (host, hostSource) = (environmentHost, SourceEnvironment);
    }
    else if (persisted.BindHost is not null) {
      (host, hostSource) = (persisted.BindHost, SourceNetworkFile);
    }
    else {
      (host, hostSource) = (DefaultBindHost, SourceDefault);
    }

    var configPort = Clean(configuration["Service:Network:Port"]);
    var environmentPort = Clean(getEnvironmentVariable("GAMEBOT_PORT"));
    var (givenPort, givenPortSource, givenPortName) = configPort is not null
      ? (configPort, SourceConfiguration, "Service:Network:Port")
      : (environmentPort, SourceEnvironment, "GAMEBOT_PORT");

    int port;
    string portSource;
    if (givenPort is not null) {
      if (PersistedNetworkSettings.TryParsePort(givenPort, out var parsed)) {
        (port, portSource) = (parsed, givenPortSource);
      }
      else {
        // A port from configuration or environment that is not valid becomes the default.
        problems.Add($"The value '{givenPort}' of {givenPortName} is not a port number from 1 to 65535. The default port {DefaultPort} is used.");
        (port, portSource) = (DefaultPort, SourceDefault);
      }
    }
    else if (persisted.Port is not null) {
      (port, portSource) = (persisted.Port.Value, SourceNetworkFile);
    }
    else {
      (port, portSource) = (DefaultPort, SourceDefault);
    }

    return new ListenAddress(host, port, hostSource, portSource, problems);
  }

  private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
