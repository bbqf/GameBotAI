using System.Text.Json;
using GameBot.Domain.Gamepacks;
using GameBot.Domain.Logging;
using Microsoft.Extensions.Logging;

namespace GameBot.Domain.Installs;

/// <summary>
/// Keeps the trusted game fingerprints in <c>&lt;data&gt;\config\trusted-game-certificates.json</c>, one JSON array
/// (feature 230, research.md R-012). Only a gamepack apply changes the file. A damaged file gives an empty list and a log
/// warning.
/// </summary>
public sealed class FileTrustedGameCertificateStore : ITrustedGameCertificateStore {
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

  private static readonly Action<ILogger, string, Exception?> DamagedFile =
    LoggerMessage.Define<string>(LogLevel.Warning, new EventId(23002, nameof(DamagedFile)),
      "The trusted game certificate file {Path} is damaged. GameBot uses an empty list.");

  private readonly string _path;
  private readonly string _previousPath;
  private readonly object _lock = new();
  private readonly List<TrustedGameCertificate> _entries;
  private readonly List<TrustedGameCertificate> _previous;

  /// <summary>Creates the store and reads the file.</summary>
  /// <param name="storageRoot">The data folder of the service.</param>
  /// <param name="logger">Optional. Gets the warning for a damaged file.</param>
  public FileTrustedGameCertificateStore(string storageRoot, ILogger<FileTrustedGameCertificateStore>? logger = null) {
    ArgumentException.ThrowIfNullOrWhiteSpace(storageRoot);
    _path = Path.Combine(storageRoot, "config", "trusted-game-certificates.json");
    _previousPath = Path.Combine(storageRoot, "config", "trusted-game-certificates-previous.json");
    _entries = Load(_path, logger);
    _previous = Load(_previousPath, logger);
  }

  /// <inheritdoc />
  public IReadOnlyList<TrustedGameCertificate> List(string? packageName = null) {
    lock (_lock) {
      return packageName is null
        ? _entries.ToList()
        : _entries.Where(e => string.Equals(e.PackageName, packageName, StringComparison.Ordinal)).ToList();
    }
  }

  /// <inheritdoc />
  public void ReplaceForGamepack(string gamepackName, IReadOnlyList<TrustedGameCertificate> entries) {
    ArgumentException.ThrowIfNullOrWhiteSpace(gamepackName);
    ArgumentNullException.ThrowIfNull(entries);
    lock (_lock) {
      var old = _entries.Where(e => SameGamepack(e, gamepackName)).ToList();
      if (old.Count == 0 && entries.Count == 0) return;
      _entries.RemoveAll(e => SameGamepack(e, gamepackName));
      _entries.AddRange(entries);

      // The entries of an other version become the previous version, so that a rollback can keep their trust.
      var newVersion = entries.Count > 0 ? entries[0].GamepackVersion : null;
      if (old.Count > 0 && !string.Equals(old[0].GamepackVersion, newVersion, StringComparison.Ordinal)) {
        _previous.RemoveAll(e => SameGamepack(e, gamepackName));
        _previous.AddRange(old);
        AtomicFileWriter.WriteAllBytesAtomic(_previousPath, JsonSerializer.SerializeToUtf8Bytes(_previous, JsonOptions));
      }

      AtomicFileWriter.WriteAllBytesAtomic(_path, JsonSerializer.SerializeToUtf8Bytes(_entries, JsonOptions));
    }
  }

  /// <inheritdoc />
  public (string SignatureStatus, string Origin)? FindTrust(string gamepackName, string version) {
    lock (_lock) {
      var hit = _entries.Find(e => SameGamepack(e, gamepackName) && e.GamepackVersion == version)
        ?? _previous.Find(e => SameGamepack(e, gamepackName) && e.GamepackVersion == version);
      return hit is null ? null : (hit.SignatureStatus, hit.Origin);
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

  private static bool SameGamepack(TrustedGameCertificate e, string gamepackName) =>
    string.Equals(e.GamepackName, gamepackName, StringComparison.OrdinalIgnoreCase);

  /// <summary>
  /// Makes the store entries for the games of one gamepack file. Invalid package names and fingerprints are not used.
  /// </summary>
  public static IReadOnlyList<TrustedGameCertificate> EntriesFor(GamepackFile file, string signatureStatus, string origin, DateTimeOffset now) {
    ArgumentNullException.ThrowIfNull(file);
    var name = file.Manifest?.Name ?? string.Empty;
    var version = file.Manifest?.Version ?? string.Empty;
    var list = new List<TrustedGameCertificate>();
    foreach (var game in file.Games) {
      if (!AndroidPackageRules.IsSafePackageName(game.PackageName)) continue;
      foreach (var value in game.TrustedCertificateSha256 ?? []) {
        if (AndroidPackageRules.NormalizeSha256(value) is not { } sha) continue;
        if (list.Exists(e => e.PackageName == game.PackageName && e.Sha256 == sha)) continue;
        list.Add(new TrustedGameCertificate {
          PackageName = game.PackageName!,
          Sha256 = sha,
          GamepackName = name,
          GamepackVersion = version,
          SignatureStatus = signatureStatus,
          Origin = origin,
          UpdatedAtUtc = now
        });
      }
    }
    return list;
  }

  private static List<TrustedGameCertificate> Load(string path, ILogger? logger) {
    if (!File.Exists(path)) return [];
    try {
      return JsonSerializer.Deserialize<List<TrustedGameCertificate>>(File.ReadAllBytes(path), JsonOptions) ?? [];
    }
    catch (JsonException ex) {
      if (logger is not null) DamagedFile(logger, path, ex);
      return [];
    }
  }
}
