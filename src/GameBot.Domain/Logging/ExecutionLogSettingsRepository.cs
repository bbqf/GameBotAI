using System.Text.Json;

namespace GameBot.Domain.Logging;

public interface IExecutionLogSettingsRepository {
  Task<ExecutionLogSettings> GetAsync(CancellationToken ct = default);
  Task<ExecutionLogSettings> SaveAsync(bool verboseEnabled, CancellationToken ct = default);
}

public sealed class ExecutionLogSettingsRepository : IExecutionLogSettingsRepository, IDisposable {
  private readonly string _filePath;
  private readonly bool _verboseDefault;
  private readonly SemaphoreSlim _mutex = new(1, 1);
  private ExecutionLogSettings? _current;
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) {
    WriteIndented = true
  };

  public ExecutionLogSettingsRepository(string storageRoot, bool verboseDefault) {
    var configDir = Path.Combine(storageRoot, "config");
    Directory.CreateDirectory(configDir);
    _filePath = Path.Combine(configDir, "execution-log-settings.json");
    _verboseDefault = verboseDefault;
  }

  public async Task<ExecutionLogSettings> GetAsync(CancellationToken ct = default) {
    var cached = _current;
    if (cached is not null) return cached;

    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      if (_current is not null) return _current;
      _current = await ReadFileAsync(ct).ConfigureAwait(false);
      return _current;
    }
    finally {
      _mutex.Release();
    }
  }

  public async Task<ExecutionLogSettings> SaveAsync(bool verboseEnabled, CancellationToken ct = default) {
    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      var persisted = new ExecutionLogSettings {
        VerboseEnabled = verboseEnabled,
        UpdatedAtUtc = DateTimeOffset.UtcNow
      };
      var tempPath = Path.ChangeExtension(_filePath, ".tmp");
      using (var fs = File.Create(tempPath)) {
        await JsonSerializer.SerializeAsync(fs, persisted, JsonOptions, ct).ConfigureAwait(false);
      }

      File.Move(tempPath, _filePath, overwrite: true);
      _current = persisted;
      return persisted;
    }
    finally {
      _mutex.Release();
    }
  }

  // A missing or broken file gives the default value.
  private async Task<ExecutionLogSettings> ReadFileAsync(CancellationToken ct) {
    try {
      if (File.Exists(_filePath)) {
        using var fs = File.OpenRead(_filePath);
        var item = await JsonSerializer.DeserializeAsync<ExecutionLogSettings>(fs, JsonOptions, ct).ConfigureAwait(false);
        if (item is not null) return item;
      }
    }
    catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) {
      // Use the default value below.
    }

    return new ExecutionLogSettings { VerboseEnabled = _verboseDefault };
  }

  public void Dispose() {
    _mutex.Dispose();
  }
}
