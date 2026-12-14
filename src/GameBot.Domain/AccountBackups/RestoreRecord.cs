using System.Text.Json;
using GameBot.Domain.Logging;

namespace GameBot.Domain.AccountBackups;

/// <summary>The last restore on one emulator for one game (FR-053).</summary>
public sealed record RestoreRecord {
  /// <summary>The instance name.</summary>
  public string InstanceName { get; init; } = string.Empty;

  /// <summary>The package name.</summary>
  public string PackageName { get; init; } = string.Empty;

  /// <summary>The restored backup.</summary>
  public string BackupId { get; init; } = string.Empty;

  /// <summary>The name of the backup at the time of the restore.</summary>
  public string BackupName { get; init; } = string.Empty;

  /// <summary>The time of the restore.</summary>
  public DateTimeOffset RestoredAtUtc { get; init; }

  /// <summary>The restore job.</summary>
  public string JobId { get; init; } = string.Empty;
}

/// <summary>Keeps the restore records.</summary>
public interface IRestoreRecordStore {
  /// <summary>Gives all records.</summary>
  IReadOnlyList<RestoreRecord> List();

  /// <summary>Sets the record of an instance and a package.</summary>
  /// <param name="record">The record.</param>
  void Upsert(RestoreRecord record);
}

/// <summary>Keeps the restore records in <c>&lt;data&gt;\account-backups\restore-records.json</c>.</summary>
public sealed class FileRestoreRecordStore : IRestoreRecordStore {
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
  private readonly string _path;
  private readonly object _lock = new();
  private readonly List<RestoreRecord> _records;

  /// <summary>Creates the store and reads the file. A damaged file gives an empty list.</summary>
  /// <param name="storageRoot">The data folder of the service.</param>
  public FileRestoreRecordStore(string storageRoot) {
    ArgumentException.ThrowIfNullOrWhiteSpace(storageRoot);
    _path = Path.Combine(storageRoot, "account-backups", "restore-records.json");
    _records = JsonListFile.Load<RestoreRecord>(_path, JsonOptions);
  }

  /// <inheritdoc />
  public IReadOnlyList<RestoreRecord> List() {
    lock (_lock) return _records.OrderBy(r => r.InstanceName, StringComparer.OrdinalIgnoreCase).ToList();
  }

  /// <inheritdoc />
  public void Upsert(RestoreRecord record) {
    ArgumentNullException.ThrowIfNull(record);
    lock (_lock) {
      _records.RemoveAll(r => string.Equals(r.InstanceName, record.InstanceName, StringComparison.OrdinalIgnoreCase)
        && string.Equals(r.PackageName, record.PackageName, StringComparison.Ordinal));
      _records.Add(record);
      AtomicFileWriter.WriteAllBytesAtomic(_path, JsonSerializer.SerializeToUtf8Bytes(_records, JsonOptions));
    }
  }
}
