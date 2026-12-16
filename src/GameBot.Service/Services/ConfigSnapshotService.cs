using System.Text.Json;
using GameBot.Service.Models;
using Microsoft.Extensions.Configuration;

namespace GameBot.Service.Services;

internal interface IConfigSnapshotService {
  ConfigurationSnapshot? Current { get; }
  Task<ConfigurationSnapshot> RefreshAsync(CancellationToken ct = default);
  Task<ConfigurationSnapshot> UpdateParametersAsync(Dictionary<string, string?> updates, CancellationToken ct = default);
  Task<ConfigurationSnapshot> ReorderParametersAsync(string[] orderedKeys, CancellationToken ct = default);
}

internal sealed class ConfigSnapshotService : IConfigSnapshotService, IDisposable {
  private readonly string _storageRoot;
  private readonly string _configDir;
  private readonly string _configFile;
  private readonly SemaphoreSlim _gate = new(1, 1);
  private int _refreshCount;
  private readonly IConfigApplier _applier;
  private readonly IConfiguration? _configuration;
  private readonly Func<string, string?> _getEnvironmentVariable;

  /// <summary>The names of the two rows that show the active host and port. They are read-only (feature 162).</summary>
  internal static readonly string[] NetworkKeys = { "GAMEBOT_BIND_HOST", "GAMEBOT_PORT" };

  private static readonly string[] s_obsoleteNetworkKeys = { "GAMEBOT_BIND_HOST", "GAMEBOT_PORT", "Service__Network__BindHost", "Service__Network__Port" };

  /// <summary>The rows of the sign-in settings (feature 187). They are read-only and come from the service configuration and the environment.</summary>
  internal static readonly string[] AuthKeys = { "GAMEBOT_AUTH_ENABLED", "GAMEBOT_AUTH_PUBLIC_ORIGIN", "GAMEBOT_AUTH_TRUSTED_PROXIES" };

  internal const string AuthUpdateRejectedMessage = "The sign-in settings come only from the service configuration and the environment.";

  internal const string NetworkUpdateRejectedMessage = "The host and port come from the installer. Change them with the installer or in network.json.";

  public ConfigurationSnapshot? Current { get; private set; }

  public ConfigSnapshotService(
      string storageRoot,
      IConfigApplier applier,
      IConfiguration? configuration = null,
      Func<string, string?>? getEnvironmentVariable = null) {
    _configuration = configuration;
    _getEnvironmentVariable = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;
    _storageRoot = storageRoot;
    _configDir = Path.Combine(_storageRoot, "config");
    _configFile = Path.Combine(_configDir, "config.json");
    _applier = applier;
  }

  public ConfigSnapshotService(string storageRoot)
      : this(storageRoot, new NoopConfigApplier()) {
  }

  public async Task<ConfigurationSnapshot> RefreshAsync(CancellationToken ct = default) {
    await _gate.WaitAsync(ct).ConfigureAwait(false);
    try {
      var baseline = await LoadSavedConfigAsync(ct).ConfigureAwait(false);
      var envInfo = LoadEnvironmentFiltered();
      var env = envInfo.env;
      var listen = ResolveListen();
      var defaults = BuildDefaultRelevantKeys(listen);
      var merged = MergeWithPrecedence(
          defaults: defaults,
          otherFiles: new Dictionary<string, object?>(),
          saved: baseline,
          env: env);

      // Reinforce precedence: if a key exists in saved config, ensure it wins over defaults
      // (guards against any edge cases where defaults might leak through)
      foreach (var kv in baseline) {
        if (!env.ContainsKey(kv.Key)) {
          merged[kv.Key] = kv.Value;
        }
      }

      // Reorder merged dictionary to respect saved config key order (for drag-and-drop persistence)
      if (baseline.Count > 0) {
        var ordered = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in baseline.Keys) {
          if (merged.TryGetValue(key, out var val))
            ordered[key] = val;
        }
        foreach (var kvp in merged) {
          ordered.TryAdd(kvp.Key, kvp.Value);
        }
        merged = ordered;
      }

      // Apply masking and special rules
      var parameters = new Dictionary<string, ConfigurationParameter>(StringComparer.OrdinalIgnoreCase);
      foreach (var kvp in merged) {
        var name = kvp.Key;
        var value = kvp.Value;
        var isSecret = ConfigurationMasking.IsSecretKey(name);
        object? masked = ConfigurationMasking.MaskIfSecret(name, value);
        var source = DetermineSource(name, env, baseline);

        // The host and port rows show the value that the bot uses and where it came from (feature 162).
        if (name.Equals("GAMEBOT_BIND_HOST", StringComparison.OrdinalIgnoreCase)) {
          masked = listen.Host;
          source = listen.HostSource;
        }
        else if (name.Equals("GAMEBOT_PORT", StringComparison.OrdinalIgnoreCase)) {
          masked = listen.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
          source = listen.PortSource;
        }
        else if (AuthKeys.Contains(name, StringComparer.OrdinalIgnoreCase)) {
          (masked, source) = DescribeAuthSetting(name);
        }

        parameters[name] = new ConfigurationParameter {
          Name = name,
          Source = source,
          Value = masked,
          IsSecret = isSecret
        };
      }

      var snapshot = new ConfigurationSnapshot {
        GeneratedAtUtc = DateTimeOffset.UtcNow,
        ServiceVersion = typeof(ConfigSnapshotService).Assembly.GetName().Version?.ToString(),
        DynamicPort = null,
        RefreshCount = _refreshCount++,
        EnvScanned = envInfo.scanned,
        EnvIncluded = envInfo.included,
        EnvExcluded = envInfo.excluded,
        Parameters = parameters
      };

      // Apply configuration to the running service before persisting
      _applier.Apply(snapshot);
      await PersistSnapshotAsync(snapshot, ct).ConfigureAwait(false);
      Current = snapshot;
      return snapshot;
    }
    finally {
      _gate.Release();
    }
  }

  public async Task<ConfigurationSnapshot> UpdateParametersAsync(Dictionary<string, string?> updates, CancellationToken ct = default) {
    foreach (var key in updates.Keys) {
      if (NetworkKeys.Contains(key, StringComparer.OrdinalIgnoreCase)) {
        throw new InvalidOperationException(NetworkUpdateRejectedMessage);
      }

      if (AuthKeys.Contains(key, StringComparer.OrdinalIgnoreCase)) {
        throw new InvalidOperationException(AuthUpdateRejectedMessage);
      }
    }

    await _gate.WaitAsync(ct).ConfigureAwait(false);
    try {
      var envInfo = LoadEnvironmentFiltered();
      foreach (var key in updates.Keys) {
        if (envInfo.env.ContainsKey(key))
          throw new InvalidOperationException($"Cannot update Environment-sourced parameter '{key}'.");
      }

      var saved = await LoadSavedConfigAsync(ct).ConfigureAwait(false);
      foreach (var kvp in updates) {
        saved[kvp.Key] = kvp.Value;
      }
      await PersistSavedParametersAsync(saved, ct).ConfigureAwait(false);
    }
    finally {
      _gate.Release();
    }

    return await RefreshAsync(ct).ConfigureAwait(false);
  }

  public async Task<ConfigurationSnapshot> ReorderParametersAsync(string[] orderedKeys, CancellationToken ct = default) {
    await _gate.WaitAsync(ct).ConfigureAwait(false);
    try {
      var saved = await LoadSavedConfigAsync(ct).ConfigureAwait(false);
      var defaults = BuildDefaultRelevantKeys(ResolveListen());
      var envInfo = LoadEnvironmentFiltered();
      var allKeys = MergeWithPrecedence(defaults, new Dictionary<string, object?>(), saved, envInfo.env);

      var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      var reordered = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

      // First: add keys in the requested order (dedup, skip unknown)
      foreach (var key in orderedKeys) {
        if (seen.Add(key) && allKeys.ContainsKey(key)) {
          reordered[key] = saved.TryGetValue(key, out var v) ? v : null;
        }
      }

      // Then: append any remaining keys in their previous order
      foreach (var kvp in allKeys) {
        if (seen.Add(kvp.Key)) {
          reordered[kvp.Key] = saved.TryGetValue(kvp.Key, out var v) ? v : null;
        }
      }

      await PersistSavedParametersAsync(reordered, ct).ConfigureAwait(false);
    }
    finally {
      _gate.Release();
    }

    return await RefreshAsync(ct).ConfigureAwait(false);
  }

  private async Task PersistSavedParametersAsync(Dictionary<string, object?> parameters, CancellationToken ct) {
    Directory.CreateDirectory(_configDir);
    var tmp = _configFile + ".tmp";
    var wrapper = new Dictionary<string, object?> { ["parameters"] = parameters };
    var json = JsonSerializer.Serialize(wrapper, s_jsonOptions);
    await File.WriteAllTextAsync(tmp, json, ct).ConfigureAwait(false);
    if (File.Exists(_configFile)) {
      File.Delete(_configFile);
    }
    File.Move(tmp, _configFile, true);
  }

  private async Task<Dictionary<string, object?>> LoadSavedConfigAsync(CancellationToken ct) {
    try {
      if (!File.Exists(_configFile)) return new Dictionary<string, object?>();
      using var fs = File.OpenRead(_configFile);
      var doc = await JsonDocument.ParseAsync(fs, cancellationToken: ct).ConfigureAwait(false);
      var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
      if (doc.RootElement.TryGetProperty("parameters", out var parametersEl) && parametersEl.ValueKind == JsonValueKind.Object) {
        foreach (var prop in parametersEl.EnumerateObject()) {
          var name = prop.Name;
          var valEl = prop.Value;
          object? value = null;
          if (valEl.ValueKind == JsonValueKind.Object && valEl.TryGetProperty("value", out var v2)) {
            value = ExtractJsonValue(v2);
          }
          else {
            value = ExtractJsonValue(valEl);
          }
          dict[name] = value;
        }
      }

      // The host and port come from the installer. A saved copy here has no effect, so it is dropped.
      foreach (var obsolete in s_obsoleteNetworkKeys) {
        dict.Remove(obsolete);
      }

      return dict;
    }
    catch {
      // Malformed or unreadable file: ignore per FR-013
      return new Dictionary<string, object?>();
    }
  }

  private static object? ExtractJsonValue(JsonElement el) {
    return el.ValueKind switch {
      JsonValueKind.String => el.GetString(),
      JsonValueKind.Number => el.TryGetInt64(out var l) ? l : el.GetDouble(),
      JsonValueKind.True => true,
      JsonValueKind.False => false,
      JsonValueKind.Null => null,
      _ => el.ToString()
    };
  }

  private static (Dictionary<string, object?> env, int scanned, int included, int excluded) LoadEnvironmentFiltered() {
    var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
    int scanned = 0, included = 0, excluded = 0;
    foreach (System.Collections.DictionaryEntry e in Environment.GetEnvironmentVariables()) {
      scanned++;
      var key = e.Key?.ToString();
      if (string.IsNullOrEmpty(key)) { excluded++; continue; }
      if (!key.StartsWith("GAMEBOT_", StringComparison.OrdinalIgnoreCase)) { excluded++; continue; }
      // Treat null/empty values as absent so saved file can take precedence (Fix: config source detection)
      var rawVal = e.Value?.ToString();
      if (string.IsNullOrEmpty(rawVal)) { excluded++; continue; }
      dict[key] = rawVal;
      included++;
    }
    return (dict, scanned, included, excluded);
  }

  private GameBotServiceSetup.ListenAddress ResolveListen() =>
    GameBotServiceSetup.ResolveListenAddress(_configuration ?? new ConfigurationBuilder().Build(), _getEnvironmentVariable, _storageRoot);

  private Dictionary<string, object?> BuildDefaultRelevantKeys(GameBotServiceSetup.ListenAddress listen) {
    var installerBindHost = listen.Host;
    var installerPort = listen.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);

    // Always include known GameBot-relevant env vars, even if not set
    var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) {
      // GAMEBOT_* keys and their effective defaults
      ["GAMEBOT_DATA_DIR"] = _storageRoot,
      ["GAMEBOT_DYNAMIC_PORT"] = "false",
      ["GAMEBOT_AUTH_TOKEN"] = null, // secret; will be masked if set
      ["GAMEBOT_AUTH_ENABLED"] = "false", // feature 187: read-only
      ["GAMEBOT_AUTH_PUBLIC_ORIGIN"] = null,
      ["GAMEBOT_AUTH_TRUSTED_PROXIES"] = null,
      ["GAMEBOT_USE_ADB"] = "true", // default enabled unless explicitly "false"
      ["GAMEBOT_TEST_SCREEN_IMAGE_B64"] = null,
      ["GAMEBOT_DEBUG_DUMP_IMAGES"] = "false",
      ["GAMEBOT_TESSERACT_ENABLED"] = "false",
      ["GAMEBOT_TESSERACT_PATH"] = "tesseract",
      ["GAMEBOT_TESSERACT_LANG"] = "eng", // default language
      ["GAMEBOT_TESSERACT_PSM"] = null,
      ["GAMEBOT_TESSERACT_OEM"] = null,
      ["GAMEBOT_TEST_OCR_TEXT"] = "",
      ["GAMEBOT_TEST_OCR_CONF"] = 0.0,
      ["GAMEBOT_ADB_PATH"] = null,
      ["GAMEBOT_ADB_RETRIES"] = 2,
      ["GAMEBOT_ADB_RETRY_DELAY_MS"] = 100,
      ["GAMEBOT_TEXT_INPUT_CHAR_DELAY_MS"] = 100,
      ["GAMEBOT_LDCONSOLE_PATH"] = null,
      ["GAMEBOT_EMULATOR_PROBE_TIMEOUT_MS"] = 10000,
      ["GAMEBOT_EMULATOR_BOOT_WAIT_MS"] = 300000,
      ["GAMEBOT_EMULATOR_POLL_INTERVAL_MS"] = 3000,
      ["GAMEBOT_QUEUE_DEVICE_WATCHDOG_INTERVAL_MS"] = 60000,
      ["GAMEBOT_QUEUE_DEVICE_WATCHDOG_STRIKES"] = 3,
      ["GAMEBOT_QUEUE_DEVICE_WATCHDOG_COOLDOWN_MS"] = 600000,
      ["GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_ATTEMPTS"] = 3,
      ["GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_RETRY_DELAY_MS"] = 60000,
      ["GAMEBOT_QUEUE_DAILY_RETRY_DELAY_MS"] = 1800000,
      ["GAMEBOT_QUEUE_DAILY_RETRY_MAX_ATTEMPTS"] = 3,
      ["GAMEBOT_HTTP_LOG_LEVEL_MINIMUM"] = "Warning",
      ["GAMEBOT_BIND_HOST"] = installerBindHost,
      ["GAMEBOT_PORT"] = installerPort,
      ["GAMEBOT_LOOP_MAX_ITERATIONS"] = 1000,
      ["GAMEBOT_CAPTURE_INTERVAL_MS"] = 500,
      // Feature 229: the idle time before a capture loop pauses. 0 turns the pause off.
      ["GAMEBOT_CAPTURE_IDLE_STOP_SECONDS"] = 60,
      ["GAMEBOT_TAP_RETRY_COUNT"] = 3,
      ["GAMEBOT_TAP_RETRY_PROGRESSION"] = 1.0,
      ["GAMEBOT_TAP_JITTER_RADIUS_PX"] = 5,
      // Feature 230: the package folder of the game install (Advanced).
      ["GAMEBOT_PACKAGES_DIR"] = Path.Combine(_storageRoot, "packages"),

      // ASP.NET Core configuration env keys and their documented defaults/effective values
      ["Service__Storage__Root"] = _storageRoot,
      ["Service__Auth__Token"] = null,
      ["Service__Sessions__MaxConcurrentSessions"] = 3,
      ["Service__Sessions__IdleTimeoutSeconds"] = 1800,
      ["Service__Triggers__Worker__IntervalSeconds"] = 2,
      ["Service__Triggers__Worker__GameFilter"] = null,
      ["Service__Triggers__Worker__SkipWhenNoSessions"] = "true",
      ["Service__Triggers__Worker__IdleBackoffSeconds"] = 5,
      ["Logging__LogLevel__Default"] = null,
    };
    return dict;
  }

  private static Dictionary<string, object?> MergeWithPrecedence(
      Dictionary<string, object?> defaults,
      Dictionary<string, object?> otherFiles,
      Dictionary<string, object?> saved,
      Dictionary<string, object?> env) {
    var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    void Apply(Dictionary<string, object?> src) {
      foreach (var kv in src) {
        result[kv.Key] = kv.Value;
      }
    }

    Apply(defaults);
    Apply(otherFiles);
    Apply(saved);
    Apply(env);
    return result;
  }

  // The effective value and the source of a sign-in setting (feature 187). The environment wins over the service configuration.
  private (object? Value, string Source) DescribeAuthSetting(string name) {
    var configKey = name switch {
      "GAMEBOT_AUTH_ENABLED" => "Service:Auth:Enabled",
      "GAMEBOT_AUTH_PUBLIC_ORIGIN" => "Service:Auth:PublicOrigin",
      _ => "Service:Auth:TrustedProxies"
    };
    var configured = _configuration?[configKey];
    if (!string.IsNullOrWhiteSpace(configured)) {
      return (configured, "File");
    }

    var env = _getEnvironmentVariable(name);
    if (!string.IsNullOrWhiteSpace(env)) {
      return (env, "Environment");
    }

    return (name == "GAMEBOT_AUTH_ENABLED" ? "false" : null, "Default");
  }

  private static string DetermineSource(string name, Dictionary<string, object?> env, Dictionary<string, object?> saved) {
    if (env.TryGetValue(name, out var envVal) && !string.IsNullOrEmpty(envVal?.ToString())) return "Environment";
    if (saved.ContainsKey(name)) return "File";
    return "Default";
  }

  private static readonly JsonSerializerOptions s_jsonOptions = new() {
    WriteIndented = true,
    DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.Never,
    PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
  };

  private async Task PersistSnapshotAsync(ConfigurationSnapshot snapshot, CancellationToken ct) {
    Directory.CreateDirectory(_configDir);
    var tmp = _configFile + ".tmp";

    var json = JsonSerializer.Serialize(snapshot, s_jsonOptions);

    await File.WriteAllTextAsync(tmp, json, ct).ConfigureAwait(false);
    if (File.Exists(_configFile)) {
      File.Delete(_configFile);
    }
    File.Move(tmp, _configFile, true);
  }

  public void Dispose() {
    _gate.Dispose();
  }
}
