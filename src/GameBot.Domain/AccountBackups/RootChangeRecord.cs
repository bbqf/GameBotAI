using System.Text.Json;
using GameBot.Domain.Logging;

namespace GameBot.Domain.AccountBackups;

/// <summary>A root change that the service must set back (research.md R-003).</summary>
public sealed record RootChangeRecord {
  /// <summary>The LDPlayer index.</summary>
  public int InstanceIndex { get; init; }

  /// <summary>The instance name.</summary>
  public string InstanceName { get; init; } = string.Empty;

  /// <summary>The root value before the change. Always false in this feature.</summary>
  public bool PreviousRootMode { get; init; }

  /// <summary>The job that changed root.</summary>
  public string JobId { get; init; } = string.Empty;

  /// <summary>The time of the change.</summary>
  public DateTimeOffset ChangedAtUtc { get; init; }
}

/// <summary>Keeps the root change records.</summary>
public interface IRootChangeStore {
  /// <summary>Gives all records.</summary>
  IReadOnlyList<RootChangeRecord> List();

  /// <summary>Adds or replaces the record of an instance.</summary>
  /// <param name="record">The record.</param>
  void Add(RootChangeRecord record);

  /// <summary>Removes the record of an instance.</summary>
  /// <param name="instanceIndex">The LDPlayer index.</param>
  void Remove(int instanceIndex);
}

/// <summary>Keeps the root change records in <c>&lt;data&gt;\account-backups\root-changes.json</c>.</summary>
public sealed class FileRootChangeStore : IRootChangeStore {
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
  private readonly string _path;
  private readonly object _lock = new();
  private readonly List<RootChangeRecord> _records;

  /// <summary>Creates the store and reads the file. A damaged file gives an empty list.</summary>
  /// <param name="storageRoot">The data folder of the service.</param>
  public FileRootChangeStore(string storageRoot) {
    ArgumentException.ThrowIfNullOrWhiteSpace(storageRoot);
    _path = Path.Combine(storageRoot, "account-backups", "root-changes.json");
    _records = JsonListFile.Load<RootChangeRecord>(_path, JsonOptions);
  }

  /// <inheritdoc />
  public IReadOnlyList<RootChangeRecord> List() {
    lock (_lock) return _records.ToList();
  }

  /// <inheritdoc />
  public void Add(RootChangeRecord record) {
    ArgumentNullException.ThrowIfNull(record);
    lock (_lock) {
      _records.RemoveAll(r => r.InstanceIndex == record.InstanceIndex);
      _records.Add(record);
      AtomicFileWriter.WriteAllBytesAtomic(_path, JsonSerializer.SerializeToUtf8Bytes(_records, JsonOptions));
    }
  }

  /// <inheritdoc />
  public void Remove(int instanceIndex) {
    lock (_lock) {
      if (_records.RemoveAll(r => r.InstanceIndex == instanceIndex) == 0) return;
      AtomicFileWriter.WriteAllBytesAtomic(_path, JsonSerializer.SerializeToUtf8Bytes(_records, JsonOptions));
    }
  }
}

/// <summary>Reads a JSON list file. A missing or damaged file gives an empty list.</summary>
internal static class JsonListFile {
  public static List<T> Load<T>(string path, JsonSerializerOptions options) {
    if (!File.Exists(path)) return [];
    try {
      return JsonSerializer.Deserialize<List<T>>(File.ReadAllBytes(path), options) ?? [];
    }
    catch (JsonException) {
      return [];
    }
    catch (IOException) {
      return [];
    }
  }
}
