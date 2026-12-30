using System.Text.Json;
using GameBot.Domain.Logging;

namespace GameBot.Domain.Emulators;

/// <summary>Keeps the close limit in <c>&lt;data&gt;\emulators\idle-close.json</c>.</summary>
public sealed class FileIdleCloseSettingsStore : IIdleCloseSettingsStore {
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) {
    WriteIndented = true,
    NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict
  };

  private readonly string _path;
  private readonly TimeProvider _time;
  private readonly object _lock = new();
  private readonly Func<string, byte[]> _readFile;

  /// <summary>Creates the store.</summary>
  /// <param name="storageRoot">The data folder of the service.</param>
  /// <param name="time">The clock. Null gives the system clock.</param>
  public FileIdleCloseSettingsStore(string storageRoot, TimeProvider? time = null)
    : this(storageRoot, time, File.ReadAllBytes) { }

  // Tests give their own read step, to make an access error.
  internal FileIdleCloseSettingsStore(string storageRoot, TimeProvider? time, Func<string, byte[]> readFile) {
    _readFile = readFile;
    ArgumentException.ThrowIfNullOrWhiteSpace(storageRoot);
    _path = Path.Combine(storageRoot, "emulators", "idle-close.json");
    _time = time ?? TimeProvider.System;
  }

  /// <inheritdoc />
  public int ReadMinutes() {
    lock (_lock) return Load();
  }

  /// <inheritdoc />
  public void SaveMinutes(int minutes) {
    if (!IdleCloseSettings.IsValid(minutes)) {
      throw new ArgumentOutOfRangeException(nameof(minutes), minutes, "The close limit is out of the permitted range.");
    }
    lock (_lock) {
      var file = new StoredFile { IdleCloseMinutes = minutes, UpdatedAtUtc = _time.GetUtcNow() };
      AtomicFileWriter.WriteAllBytesAtomic(_path, JsonSerializer.SerializeToUtf8Bytes(file, JsonOptions));
    }
  }

  private int Load() {
    try {
      if (File.Exists(_path)) {
        var file = JsonSerializer.Deserialize<StoredFile>(_readFile(_path), JsonOptions);
        if (file?.IdleCloseMinutes is { } minutes && IdleCloseSettings.IsValid(minutes)) return minutes;
      }
    }
    catch (JsonException) {
      // A damaged file gives the default.
    }
    catch (IOException) {
      // A locked file gives the default.
    }
    catch (UnauthorizedAccessException) {
      // A file with no read access gives the default. The run loop reads the limit, so a throw would end the run.
    }
    return IdleCloseSettings.DefaultMinutes;
  }

  private sealed class StoredFile {
    public int? IdleCloseMinutes { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }
  }
}
