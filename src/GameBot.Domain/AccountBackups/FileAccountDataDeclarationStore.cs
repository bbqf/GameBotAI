using System.Text.Json;
using GameBot.Domain.Gamepacks;
using GameBot.Domain.Installs;
using GameBot.Domain.Logging;
using Microsoft.Extensions.Logging;

namespace GameBot.Domain.AccountBackups;

/// <summary>
/// Keeps the gamepack account data declarations in <c>&lt;data&gt;\config\account-data-declarations.json</c>
/// (research.md R-004). The replace and rollback rules are the same as for the trusted game fingerprints. A damaged file
/// gives an empty list and a log warning.
/// </summary>
public sealed class FileAccountDataDeclarationStore : IAccountDataDeclarationStore {
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

  private static readonly Action<ILogger, string, Exception?> DamagedFile =
    LoggerMessage.Define<string>(LogLevel.Warning, new EventId(23101, nameof(DamagedFile)),
      "The account data declaration file {Path} is damaged. GameBot uses an empty list.");

  private readonly string _path;
  private readonly string _previousPath;
  private readonly object _lock = new();
  private readonly List<AccountDataDeclaration> _entries;
  private readonly List<AccountDataDeclaration> _previous;

  /// <summary>Creates the store and reads the file.</summary>
  /// <param name="storageRoot">The data folder of the service.</param>
  /// <param name="logger">Optional. Gets the warning for a damaged file.</param>
  public FileAccountDataDeclarationStore(string storageRoot, ILogger<FileAccountDataDeclarationStore>? logger = null) {
    ArgumentException.ThrowIfNullOrWhiteSpace(storageRoot);
    _path = Path.Combine(storageRoot, "config", "account-data-declarations.json");
    _previousPath = Path.Combine(storageRoot, "config", "account-data-declarations-previous.json");
    _entries = Load(_path, logger);
    _previous = Load(_previousPath, logger);
  }

  /// <inheritdoc />
  public AccountDataDeclaration? GetEffective(string? packageName) {
    if (string.IsNullOrWhiteSpace(packageName)) return null;
    lock (_lock) {
      // The newest gamepack entry wins: a later entry in the list is newer.
      var fromPack = _entries.LastOrDefault(e => string.Equals(e.PackageName, packageName, StringComparison.Ordinal));
      return fromPack ?? BuiltInAccountDataDeclarations.Find(packageName);
    }
  }

  /// <inheritdoc />
  public IReadOnlyList<AccountDataDeclaration> ListEffective() {
    lock (_lock) {
      var names = _entries.Select(e => e.PackageName)
        .Concat(BuiltInAccountDataDeclarations.All.Select(d => d.PackageName))
        .Distinct(StringComparer.Ordinal)
        .OrderBy(n => n, StringComparer.Ordinal);
      return names.Select(GetEffective).OfType<AccountDataDeclaration>().ToList();
    }
  }

  /// <inheritdoc />
  public void ReplaceForGamepack(string gamepackName, IReadOnlyList<AccountDataDeclaration> declarations) {
    ArgumentException.ThrowIfNullOrWhiteSpace(gamepackName);
    ArgumentNullException.ThrowIfNull(declarations);
    lock (_lock) {
      var old = _entries.Where(e => SameGamepack(e, gamepackName)).ToList();
      if (old.Count == 0 && declarations.Count == 0) return;
      _entries.RemoveAll(e => SameGamepack(e, gamepackName));
      _entries.AddRange(declarations);

      var newVersion = declarations.Count > 0 ? declarations[0].GamepackVersion : null;
      if (old.Count > 0 && !string.Equals(old[0].GamepackVersion, newVersion, StringComparison.Ordinal)) {
        _previous.RemoveAll(e => SameGamepack(e, gamepackName));
        _previous.AddRange(old);
        AtomicFileWriter.WriteAllBytesAtomic(_previousPath, JsonSerializer.SerializeToUtf8Bytes(_previous, JsonOptions));
      }

      AtomicFileWriter.WriteAllBytesAtomic(_path, JsonSerializer.SerializeToUtf8Bytes(_entries, JsonOptions));
    }
  }

  /// <inheritdoc />
  public void RestoreVersion(string gamepackName, string version) {
    ArgumentException.ThrowIfNullOrWhiteSpace(gamepackName);
    lock (_lock) {
      var current = _entries.Where(e => SameGamepack(e, gamepackName)).ToList();
      if (current.Count > 0 && string.Equals(current[0].GamepackVersion, version, StringComparison.Ordinal)) return;
      var restored = _previous.Where(e => SameGamepack(e, gamepackName) && string.Equals(e.GamepackVersion, version, StringComparison.Ordinal)).ToList();
      if (current.Count == 0 && restored.Count == 0) return;

      _entries.RemoveAll(e => SameGamepack(e, gamepackName));
      _entries.AddRange(restored);
      _previous.RemoveAll(e => SameGamepack(e, gamepackName));
      _previous.AddRange(current);
      AtomicFileWriter.WriteAllBytesAtomic(_previousPath, JsonSerializer.SerializeToUtf8Bytes(_previous, JsonOptions));
      AtomicFileWriter.WriteAllBytesAtomic(_path, JsonSerializer.SerializeToUtf8Bytes(_entries, JsonOptions));
    }
  }

  /// <summary>
  /// Makes the store entries for the games of one gamepack file. A game with no <c>accountData</c>, an invalid package
  /// name, or an invalid path gives no entry.
  /// </summary>
  /// <param name="file">The gamepack file.</param>
  /// <returns>The declarations of the gamepack.</returns>
  public static IReadOnlyList<AccountDataDeclaration> EntriesFor(GamepackFile file) {
    ArgumentNullException.ThrowIfNull(file);
    var name = file.Manifest?.Name ?? string.Empty;
    var version = file.Manifest?.Version ?? string.Empty;
    var list = new List<AccountDataDeclaration>();
    foreach (var game in file.Games) {
      if (game.AccountData is not { } data || !AndroidPackageRules.IsSafePackageName(game.PackageName)) continue;
      var paths = data.Paths ?? [];
      if (paths.Count is 0 or > AccountDataDeclaration.MaxPaths) continue;
      if (paths.Any(p => !AccountDataLocations.IsValid(p.Location) || AccountDataPathRules.Validate(p.Path) is not null)) continue;
      if (list.Exists(d => d.PackageName == game.PackageName)) continue;
      list.Add(new AccountDataDeclaration {
        PackageName = game.PackageName!,
        Paths = paths.Select(p => new AccountDataPath { Location = p.Location!, Path = p.Path!, Optional = p.Optional }).ToList(),
        Source = AccountDataSources.Gamepack,
        GamepackName = name,
        GamepackVersion = version
      });
    }
    return list;
  }

  private static bool SameGamepack(AccountDataDeclaration e, string gamepackName) =>
    string.Equals(e.GamepackName, gamepackName, StringComparison.OrdinalIgnoreCase);

  private static List<AccountDataDeclaration> Load(string path, ILogger? logger) {
    if (!File.Exists(path)) return [];
    try {
      return JsonSerializer.Deserialize<List<AccountDataDeclaration>>(File.ReadAllBytes(path), JsonOptions) ?? [];
    }
    catch (JsonException ex) {
      if (logger is not null) DamagedFile(logger, path, ex);
      return [];
    }
  }
}
