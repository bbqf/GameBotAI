using System.Text.Json;
using GameBot.Domain.Logging;
using Microsoft.Extensions.Logging;

namespace GameBot.Domain.Installs;

/// <summary>
/// Keeps the installed game records in <c>&lt;data&gt;\installs\installed-games.json</c>, one JSON array (feature 230).
/// The job store clean-up does not change this file. A damaged file gives an empty list and a log warning.
/// </summary>
public sealed class FileInstalledGameStore : IInstalledGameStore {
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

  private static readonly Action<ILogger, string, Exception?> DamagedFile =
    LoggerMessage.Define<string>(LogLevel.Warning, new EventId(23001, nameof(DamagedFile)),
      "The installed game file {Path} is damaged. GameBot uses an empty list.");

  private readonly string _path;
  private readonly object _lock = new();
  private readonly List<InstalledGameRecord> _records;

  /// <summary>Creates the store and reads the file.</summary>
  /// <param name="storageRoot">The data folder of the service.</param>
  /// <param name="logger">Optional. Gets the warning for a damaged file.</param>
  public FileInstalledGameStore(string storageRoot, ILogger<FileInstalledGameStore>? logger = null) {
    ArgumentException.ThrowIfNullOrWhiteSpace(storageRoot);
    _path = Path.Combine(storageRoot, "installs", "installed-games.json");
    _records = Load(_path, logger);
  }

  /// <inheritdoc />
  public InstalledGameRecord? Find(string deviceSerial, string packageName) {
    if (string.IsNullOrWhiteSpace(deviceSerial) || string.IsNullOrWhiteSpace(packageName)) return null;
    lock (_lock) return _records.Find(r => Matches(r, deviceSerial, packageName));
  }

  /// <inheritdoc />
  public IReadOnlyList<InstalledGameRecord> List() {
    lock (_lock) return _records.ToList();
  }

  /// <inheritdoc />
  public bool RecordSuccess(InstallJob job) {
    ArgumentNullException.ThrowIfNull(job);
    if (!InstallStates.IsSuccess(job.State)) return false;
    var record = new InstalledGameRecord {
      DeviceSerial = job.DeviceSerial.Trim(),
      PackageName = job.PackageName,
      SourceType = job.SourceType,
      VersionName = job.InstalledVersionName,
      VersionCode = job.InstalledVersionCode ?? 0,
      InstalledAtUtc = job.EndedAtUtc ?? DateTimeOffset.UtcNow,
      JobId = job.Id
    };

    lock (_lock) {
      var index = _records.FindIndex(r => Matches(r, record.DeviceSerial, record.PackageName));
      if (job.State == InstallStates.AlreadyCurrent) {
        if (index >= 0) return false;
        _records.Add(record);
      }
      else if (index >= 0) {
        _records[index] = record;
      }
      else {
        _records.Add(record);
      }
      AtomicFileWriter.WriteAllBytesAtomic(_path, JsonSerializer.SerializeToUtf8Bytes(_records, JsonOptions));
      return true;
    }
  }

  private static bool Matches(InstalledGameRecord r, string deviceSerial, string packageName) =>
    string.Equals(r.DeviceSerial, deviceSerial.Trim(), StringComparison.OrdinalIgnoreCase)
    && string.Equals(r.PackageName, packageName, StringComparison.Ordinal);

  private static List<InstalledGameRecord> Load(string path, ILogger? logger) {
    if (!File.Exists(path)) return [];
    try {
      return JsonSerializer.Deserialize<List<InstalledGameRecord>>(File.ReadAllBytes(path), JsonOptions) ?? [];
    }
    catch (JsonException ex) {
      if (logger is not null) DamagedFile(logger, path, ex);
      return [];
    }
  }
}
