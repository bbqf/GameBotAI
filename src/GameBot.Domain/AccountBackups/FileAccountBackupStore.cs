using System.Text.Json;
using System.Text.RegularExpressions;
using GameBot.Domain.Logging;

namespace GameBot.Domain.AccountBackups;

/// <summary>
/// Keeps the account backups in <c>&lt;data&gt;\account-backups\&lt;id&gt;\</c> with <c>backup.json</c> and the
/// <c>files</c> folder (research.md R-006). The store keeps the metadata in memory, so that a list is fast.
/// </summary>
public sealed partial class FileAccountBackupStore : IAccountBackupStore {
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

  private readonly string _root;
  private readonly object _lock = new();
  private readonly Dictionary<string, AccountBackup> _backups = new(StringComparer.Ordinal);

  /// <summary>Creates the store and reads the metadata of all backups.</summary>
  /// <param name="storageRoot">The data folder of the service.</param>
  public FileAccountBackupStore(string storageRoot) {
    ArgumentException.ThrowIfNullOrWhiteSpace(storageRoot);
    _root = Path.Combine(storageRoot, "account-backups");
    Directory.CreateDirectory(_root);
    foreach (var dir in Directory.EnumerateDirectories(_root)) {
      var id = Path.GetFileName(dir);
      if (!IsId(id)) continue;
      var meta = Path.Combine(dir, "backup.json");
      if (!File.Exists(meta)) continue;
      try {
        var backup = JsonSerializer.Deserialize<AccountBackup>(File.ReadAllBytes(meta), JsonOptions);
        if (backup is not null && backup.Id == id) _backups[id] = backup;
      }
      catch (JsonException) {
        // A damaged file is ignored.
      }
      catch (IOException) {
        // A locked file is ignored.
      }
    }
  }

  /// <summary>True when the text is a backup id: 32 lowercase hex characters.</summary>
  /// <param name="id">The text.</param>
  public static bool IsId(string? id) => id is not null && IdRegex().IsMatch(id);

  /// <inheritdoc />
  public AccountBackup Create(AccountBackup backup, string filesFolder) {
    ArgumentNullException.ThrowIfNull(backup);
    ArgumentException.ThrowIfNullOrWhiteSpace(filesFolder);
    if (!IsId(backup.Id)) throw new ArgumentException("The backup id is not valid.", nameof(backup));
    lock (_lock) {
      var dir = Path.Combine(_root, backup.Id);
      if (Directory.Exists(dir)) throw new InvalidOperationException("A backup with this id exists.");
      Directory.CreateDirectory(dir);
      Directory.Move(filesFolder, Path.Combine(dir, "files"));
      AtomicFileWriter.WriteAllBytesAtomic(Path.Combine(dir, "backup.json"), JsonSerializer.SerializeToUtf8Bytes(backup, JsonOptions));
      _backups[backup.Id] = backup;
      return backup;
    }
  }

  /// <inheritdoc />
  public AccountBackup? Find(string id) {
    if (!IsId(id)) return null;
    lock (_lock) return _backups.TryGetValue(id, out var backup) ? backup : null;
  }

  /// <inheritdoc />
  public IReadOnlyList<AccountBackup> List(string? gameId = null, string? packageName = null, string? instanceName = null) {
    lock (_lock) {
      return _backups.Values
        .Where(b => string.IsNullOrWhiteSpace(gameId) || string.Equals(b.GameId, gameId, StringComparison.Ordinal))
        .Where(b => string.IsNullOrWhiteSpace(packageName) || string.Equals(b.PackageName, packageName, StringComparison.Ordinal))
        .Where(b => string.IsNullOrWhiteSpace(instanceName) || string.Equals(b.SourceInstanceName, instanceName, StringComparison.OrdinalIgnoreCase))
        .OrderByDescending(b => b.CreatedAtUtc)
        .ThenByDescending(b => b.Id, StringComparer.Ordinal)
        .ToList();
    }
  }

  /// <inheritdoc />
  public string GetFilePath(string id, AccountBackupFile file) {
    ArgumentNullException.ThrowIfNull(file);
    if (!IsId(id)) throw new ArgumentException("The backup id is not valid.", nameof(id));
    if (!AccountDataLocations.IsValid(file.Location) || AccountDataPathRules.ValidateFilePath(file.Path) is not null) {
      throw new ArgumentException("The file path is not valid.", nameof(file));
    }
    return Path.Combine(_root, id, "files", file.Location, file.Path.Replace('/', Path.DirectorySeparatorChar));
  }

  /// <inheritdoc />
  public AccountBackup? Update(string id, string? name, bool changeNote, string? note) {
    if (!IsId(id)) return null;
    lock (_lock) {
      if (!_backups.TryGetValue(id, out var backup)) return null;
      var updated = backup with {
        Name = name is null ? backup.Name : name.Trim(),
        Note = changeNote ? (string.IsNullOrEmpty(note) ? null : note) : backup.Note
      };
      AtomicFileWriter.WriteAllBytesAtomic(Path.Combine(_root, id, "backup.json"), JsonSerializer.SerializeToUtf8Bytes(updated, JsonOptions));
      _backups[id] = updated;
      return updated;
    }
  }

  /// <inheritdoc />
  public bool Delete(string id) {
    if (!IsId(id)) return false;
    lock (_lock) {
      if (!_backups.Remove(id)) return false;
      var dir = Path.Combine(_root, id);
      if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
      return true;
    }
  }

  [GeneratedRegex("^[0-9a-f]{32}$", RegexOptions.CultureInvariant, 1000)]
  private static partial Regex IdRegex();
}
