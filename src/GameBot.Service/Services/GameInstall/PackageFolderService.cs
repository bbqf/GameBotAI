using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using GameBot.Domain.Installs;
using GameBot.Emulator.Packages;

namespace GameBot.Service.Services.GameInstall;

/// <summary>One row of the package folder list (data-model.md, PackageFolderEntry).</summary>
internal sealed record PackageFolderEntry {
  public required string FileName { get; init; }
  public required string Kind { get; init; }
  public long SizeBytes { get; init; }
  public DateTimeOffset ModifiedAtUtc { get; init; }
  public string? PackageName { get; init; }
  public string? VersionName { get; init; }
  public long? VersionCode { get; init; }
  public string? SplitName { get; init; }
  public string? ReadError { get; init; }
}

/// <summary>The answer of <c>GET /api/installs/package-files</c>.</summary>
internal sealed record PackageFolderListing(string Folder, IReadOnlyList<PackageFolderEntry> Files);

/// <summary>
/// The package folder of Advanced (feature 230, research.md R-006): <c>GAMEBOT_PACKAGES_DIR</c>, or
/// <c>&lt;data&gt;\packages</c>. The list shows the <c>.apk</c>, <c>.apkm</c>, and <c>.xapk</c> files of the top level.
/// A request gives file names, not paths: <see cref="ResolveFile"/> refuses each name that is not a file of the folder.
/// </summary>
internal sealed class PackageFolderService {
  /// <summary>The name of the setting.</summary>
  public const string SettingName = "GAMEBOT_PACKAGES_DIR";

  private static readonly string[] Kinds = ["apk", "apkm", "xapk"];
  private readonly ConcurrentDictionary<string, PackageFolderEntry> _cache = new(StringComparer.OrdinalIgnoreCase);
  private readonly bool _isDefault;

  /// <summary>Creates the service.</summary>
  /// <param name="storageRoot">The data folder of the service.</param>
  /// <param name="configuredFolder">The value of the setting, or null for the default folder.</param>
  public PackageFolderService(string storageRoot, string? configuredFolder) {
    ArgumentException.ThrowIfNullOrWhiteSpace(storageRoot);
    _isDefault = string.IsNullOrWhiteSpace(configuredFolder);
    Folder = Path.GetFullPath(_isDefault ? Path.Combine(storageRoot, "packages") : configuredFolder!.Trim());
  }

  /// <summary>The full path of the folder.</summary>
  public string Folder { get; }

  /// <summary>The number of file reads. Tests use it to check the cache.</summary>
  internal int ReadCount;

  /// <summary>Lists the package files, newest first. Gives null when the folder is missing and the service cannot create it.</summary>
  public PackageFolderListing? List() {
    if (!EnsureFolder()) return null;
    var files = new List<PackageFolderEntry>();
    foreach (var path in Directory.EnumerateFiles(Folder)) {
      var kind = KindOf(path);
      if (kind is null) continue;
      var info = new FileInfo(path);
      var key = $"{path}|{info.Length.ToString(CultureInfo.InvariantCulture)}|{info.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture)}";
      files.Add(_cache.GetOrAdd(key, _ => Read(info, kind)));
    }

    return new PackageFolderListing(Folder, files.OrderByDescending(f => f.ModifiedAtUtc).ThenBy(f => f.FileName, StringComparer.OrdinalIgnoreCase).ToList());
  }

  /// <summary>True when the name is only a file name, with no folder part, and it stays in the folder.</summary>
  public bool IsInFolder(string? name) {
    if (string.IsNullOrWhiteSpace(name)) return false;
    var trimmed = name.Trim();
    if (trimmed.IndexOfAny(['\\', '/', ':']) >= 0 || trimmed is "." or ".." || trimmed.Contains("..", StringComparison.Ordinal)
        || trimmed.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) {
      return false;
    }

    var full = Path.GetFullPath(Path.Combine(Folder, trimmed));
    return string.Equals(Path.GetDirectoryName(full), Folder.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
  }

  /// <summary>Gives the full path of a file of the folder, or throws the job error.</summary>
  public string ResolveFile(string name) {
    if (!IsInFolder(name)) throw new InstallJobFailedException(InstallErrorCodes.FileOutsideFolder, name);
    if (!Directory.Exists(Folder)) throw new InstallJobFailedException(InstallErrorCodes.PackagesFolderMissing, Folder);
    var full = Path.GetFullPath(Path.Combine(Folder, name.Trim()));
    if (!File.Exists(full)) throw new InstallJobFailedException(InstallErrorCodes.FileNotFound, name.Trim());
    if (KindOf(full) is null) throw new InstallJobFailedException(InstallErrorCodes.InvalidPackage, "Only .apk, .apkm, and .xapk files can be installed: " + name.Trim());
    return full;
  }

  private bool EnsureFolder() {
    if (Directory.Exists(Folder)) return true;
    if (!_isDefault) return false;
    try {
      Directory.CreateDirectory(Folder);
      return true;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      return false;
    }
  }

  private static string? KindOf(string path) {
    var ext = Path.GetExtension(path).TrimStart('.');
    return Kinds.FirstOrDefault(k => string.Equals(k, ext, StringComparison.OrdinalIgnoreCase));
  }

  private PackageFolderEntry Read(FileInfo info, string kind) {
    Interlocked.Increment(ref ReadCount);
    var entry = new PackageFolderEntry {
      FileName = info.Name, Kind = kind, SizeBytes = info.Length, ModifiedAtUtc = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero)
    };
    try {
      if (kind == "apk") {
        var package = ApkReader.Read(info.FullName);
        return entry with { PackageName = package.PackageName, VersionName = package.VersionName, VersionCode = package.VersionCode, SplitName = package.SplitName };
      }

      return ReadArchive(entry, info.FullName);
    }
    catch (Exception ex) when (ex is PackageReadException or InvalidDataException or IOException or JsonException or UnauthorizedAccessException) {
      return entry with { ReadError = ex.Message };
    }
  }

  // An archive: the package values come from its manifest.json (.xapk) or info.json (.apkm), with no extraction.
  private static PackageFolderEntry ReadArchive(PackageFolderEntry entry, string path) {
    using var zip = ZipFile.OpenRead(path);
    var manifest = zip.GetEntry("manifest.json") ?? zip.GetEntry("info.json");
    if (manifest is null) {
      return zip.Entries.Any(e => e.FullName.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
        ? entry
        : entry with { ReadError = "The archive has no package file." };
    }

    using var stream = manifest.Open();
    using var doc = JsonDocument.Parse(stream);
    var root = doc.RootElement;
    return entry with {
      PackageName = Text(root, "package_name") ?? Text(root, "pname"),
      VersionName = Text(root, "version_name") ?? Text(root, "release_version"),
      VersionCode = Number(root, "version_code") ?? Number(root, "versioncode")
    };
  }

  private static string? Text(JsonElement root, string name) =>
    root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

  private static long? Number(JsonElement root, string name) {
    if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(name, out var v)) return null;
    if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n)) return n;
    return v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) ? s : null;
  }
}
