using System.Text.Json;
using GameBot.Domain.Logging;

namespace GameBot.Domain.Emulators;

/// <summary>Keeps the recommended settings in <c>&lt;data&gt;\emulators\recommended-settings.json</c>.</summary>
public sealed class FileRecommendedSettingsStore : IRecommendedSettingsStore {
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

  private readonly string _path;
  private readonly TimeProvider _time;
  private readonly object _lock = new();

  /// <summary>Creates the store.</summary>
  /// <param name="storageRoot">The data folder of the service.</param>
  /// <param name="time">The clock. Null gives the system clock.</param>
  public FileRecommendedSettingsStore(string storageRoot, TimeProvider? time = null) {
    ArgumentException.ThrowIfNullOrWhiteSpace(storageRoot);
    _path = Path.Combine(storageRoot, "emulators", "recommended-settings.json");
    _time = time ?? TimeProvider.System;
  }

  /// <inheritdoc />
  public EmulatorSettings Read(string typeId) {
    lock (_lock) return Load().Types.TryGetValue(typeId, out var settings) ? settings : RecommendedSettings.Defaults;
  }

  /// <inheritdoc />
  public bool IsDefault(string typeId) {
    lock (_lock) return !Load().Types.ContainsKey(typeId);
  }

  /// <inheritdoc />
  public void Save(string typeId, EmulatorSettings settings) {
    ArgumentException.ThrowIfNullOrWhiteSpace(typeId);
    ArgumentNullException.ThrowIfNull(settings);
    lock (_lock) {
      var file = Load();
      file.Types[typeId] = settings;
      file.UpdatedAtUtc = _time.GetUtcNow();
      AtomicFileWriter.WriteAllBytesAtomic(_path, JsonSerializer.SerializeToUtf8Bytes(file, JsonOptions));
    }
  }

  private StoredFile Load() {
    try {
      if (File.Exists(_path)) {
        var file = JsonSerializer.Deserialize<StoredFile>(File.ReadAllBytes(_path), JsonOptions);
        if (file?.Types is not null) return new StoredFile { Types = new Dictionary<string, EmulatorSettings>(file.Types, StringComparer.Ordinal), UpdatedAtUtc = file.UpdatedAtUtc };
      }
    }
    catch (JsonException) {
      // A damaged file gives the defaults.
    }
    catch (IOException) {
      // A locked file gives the defaults.
    }
    return new StoredFile();
  }

  private sealed class StoredFile {
    public Dictionary<string, EmulatorSettings> Types { get; set; } = new(StringComparer.Ordinal);
    public DateTimeOffset? UpdatedAtUtc { get; set; }
  }
}
