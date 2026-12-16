using GameBot.Domain.Config;
using GameBot.Service.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GameBot.Service.Services;

internal interface IConfigApplier {
  void Apply(ConfigurationSnapshot snapshot);
}

internal sealed class ConfigApplier : IConfigApplier {
  private readonly IOptionsMonitorCache<GameBot.Service.Hosted.TriggerWorkerOptions> _triggerOptionsCache;
  private readonly AppConfig _appConfig;
  private readonly GameBot.Emulator.Session.BackgroundScreenCaptureService? _captureService;

  public ConfigApplier(
      IOptionsMonitorCache<GameBot.Service.Hosted.TriggerWorkerOptions> triggerOptionsCache,
      AppConfig appConfig,
      GameBot.Emulator.Session.BackgroundScreenCaptureService? captureService = null) {
    _triggerOptionsCache = triggerOptionsCache;
    _appConfig = appConfig;
    _captureService = captureService;
  }

  private static LogLevel ParseLogLevel(string? v, LogLevel @default) {
    return v?.Trim().ToLowerInvariant() switch {
      "trace" => LogLevel.Trace,
      "debug" => LogLevel.Debug,
      "information" => LogLevel.Information,
      "info" => LogLevel.Information,
      "warning" => LogLevel.Warning,
      "warn" => LogLevel.Warning,
      "error" => LogLevel.Error,
      "critical" => LogLevel.Critical,
      _ => @default
    };
  }

  public void Apply(ConfigurationSnapshot snapshot) {
    // Apply dynamic HTTP logging minimum level
    if (snapshot.Parameters.TryGetValue("GAMEBOT_HTTP_LOG_LEVEL_MINIMUM", out var lvlParam)) {
      var val = lvlParam.Value?.ToString();
      DynamicLogFilters.HttpMinLevel = ParseLogLevel(val, LogLevel.Warning);
    }

    // Apply debug options
    DynamicDebugOptions.DumpImages = GetBool(snapshot, "GAMEBOT_DEBUG_DUMP_IMAGES", false);

    // Apply AppConfig runtime-mutable properties
    _appConfig.LoopMaxIterations = Math.Max(1, GetInt(snapshot, "GAMEBOT_LOOP_MAX_ITERATIONS", 1000));
    _appConfig.CaptureIntervalMs = Math.Max(50, GetInt(snapshot, "GAMEBOT_CAPTURE_INTERVAL_MS", 500));
    _appConfig.TapRetryCount = Math.Max(0, GetInt(snapshot, "GAMEBOT_TAP_RETRY_COUNT", 3));
    _appConfig.TapRetryProgression = GetDouble(snapshot, "GAMEBOT_TAP_RETRY_PROGRESSION", 1.0) is var prog && prog > 0 ? prog : 1.0;
    _appConfig.TapJitterRadiusPx = GetInt(snapshot, "GAMEBOT_TAP_JITTER_RADIUS_PX", 5) is var jitter && jitter >= 0 ? jitter : 5;
    _appConfig.AdbRetries = Math.Max(0, GetInt(snapshot, "GAMEBOT_ADB_RETRIES", 2));
    _appConfig.AdbRetryDelayMs = Math.Max(0, GetInt(snapshot, "GAMEBOT_ADB_RETRY_DELAY_MS", 100));
    _appConfig.TextInputCharDelayMs = AppConfig.NormalizeTextInputCharDelayMs(GetNullableInt(snapshot, "GAMEBOT_TEXT_INPUT_CHAR_DELAY_MS"));
    _appConfig.EmulatorProbeTimeoutMs = Math.Max(1, GetInt(snapshot, "GAMEBOT_EMULATOR_PROBE_TIMEOUT_MS", 10000));
    _appConfig.EmulatorBootWaitMs = Math.Max(_appConfig.EmulatorProbeTimeoutMs, GetInt(snapshot, "GAMEBOT_EMULATOR_BOOT_WAIT_MS", 300000));
    _appConfig.EmulatorPollIntervalMs = Math.Max(100, GetInt(snapshot, "GAMEBOT_EMULATOR_POLL_INTERVAL_MS", 3000));
    // 0 is meaningful here: it turns the queue device watchdog off, so this one is not clamped up.
    _appConfig.QueueDeviceWatchdogIntervalMs = Math.Max(0, GetInt(snapshot, "GAMEBOT_QUEUE_DEVICE_WATCHDOG_INTERVAL_MS", 60000));
    _appConfig.QueueDeviceWatchdogStrikes = Math.Max(1, GetInt(snapshot, "GAMEBOT_QUEUE_DEVICE_WATCHDOG_STRIKES", 3));
    _appConfig.QueueDeviceWatchdogCooldownMs = Math.Max(0, GetInt(snapshot, "GAMEBOT_QUEUE_DEVICE_WATCHDOG_COOLDOWN_MS", 600000));
    _appConfig.QueueDeviceWatchdogStartAttempts = AppConfig.NormalizeQueueDeviceWatchdogStartAttempts(GetNullableInt(snapshot, "GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_ATTEMPTS"));
    _appConfig.QueueDeviceWatchdogStartRetryDelayMs = AppConfig.NormalizeQueueDeviceWatchdogStartRetryDelayMs(GetNullableInt(snapshot, "GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_RETRY_DELAY_MS"));
    _appConfig.QueueDailyRetryDelayMs = Math.Max(1, GetInt(snapshot, "GAMEBOT_QUEUE_DAILY_RETRY_DELAY_MS", 1800000));
    // 0 is meaningful here too: it turns the daily retry off, so this one is not clamped up.
    _appConfig.QueueDailyRetryMaxAttempts = Math.Max(0, GetInt(snapshot, "GAMEBOT_QUEUE_DAILY_RETRY_MAX_ATTEMPTS", 3));

    // Feature 229: the idle time before a capture loop pauses. 0 is meaningful: it turns the pause off.
    _appConfig.CaptureIdleStopSeconds = AppConfig.NormalizeCaptureIdleStopSeconds(GetNullableInt(snapshot, "GAMEBOT_CAPTURE_IDLE_STOP_SECONDS"));

    // Propagate capture interval to active background capture loops
    _captureService?.UpdateCaptureInterval(_appConfig.CaptureIntervalMs);
    _captureService?.UpdateIdleStopSeconds(_appConfig.CaptureIdleStopSeconds);

    // Apply Trigger worker options (OptionsMonitor will observe cache changes)
    var opts = new GameBot.Service.Hosted.TriggerWorkerOptions();
    opts.IntervalSeconds = GetInt(snapshot, "Service__Triggers__Worker__IntervalSeconds", 2);
    opts.GameFilter = GetString(snapshot, "Service__Triggers__Worker__GameFilter", null);
    opts.SkipWhenNoSessions = GetBool(snapshot, "Service__Triggers__Worker__SkipWhenNoSessions", true);
    opts.IdleBackoffSeconds = GetInt(snapshot, "Service__Triggers__Worker__IdleBackoffSeconds", 5);

    _triggerOptionsCache.TryRemove(Options.DefaultName);
    _triggerOptionsCache.TryAdd(Options.DefaultName, opts);
  }

  private static int GetInt(ConfigurationSnapshot snap, string key, int @default) {
    return snap.Parameters.TryGetValue(key, out var p) && p.Value is not null && int.TryParse(p.Value.ToString(), out var v)
        ? v : @default;
  }
  /// <summary>The integer value of <paramref name="key"/>, or null when the key is absent or is not an integer.</summary>
  private static int? GetNullableInt(ConfigurationSnapshot snap, string key) {
    return snap.Parameters.TryGetValue(key, out var p) && p.Value is not null && int.TryParse(p.Value.ToString(), out var v)
        ? v : null;
  }
  private static double GetDouble(ConfigurationSnapshot snap, string key, double @default) {
    return snap.Parameters.TryGetValue(key, out var p) && p.Value is not null &&
        double.TryParse(p.Value.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
        ? v : @default;
  }
  private static bool GetBool(ConfigurationSnapshot snap, string key, bool @default) {
    if (!snap.Parameters.TryGetValue(key, out var p) || p.Value is null) return @default;
    var s = p.Value.ToString();
    if (bool.TryParse(s, out var b)) return b;
    // Accept 0/1
    if (int.TryParse(s, out var i)) return i != 0;
    return @default;
  }
  private static string? GetString(ConfigurationSnapshot snap, string key, string? @default) {
    return snap.Parameters.TryGetValue(key, out var p) && p.Value is not null ? p.Value.ToString() : @default;
  }
}

internal sealed class NoopConfigApplier : IConfigApplier {
  public void Apply(ConfigurationSnapshot snapshot) { }
}
