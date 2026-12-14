using System.IO.Compression;
using System.Text.Json;

namespace GameBot.Emulator.Packages;

/// <summary>
/// Extracts an <c>.apkm</c> or <c>.xapk</c> archive (feature 230, research.md R-003). It refuses unsafe entry names
/// (zip slip), an archive that is larger than the limit, an archive with no base file, and expansion paths outside
/// <c>Android/obb/&lt;package&gt;/</c>. Each refusal gives <see cref="PackageReadException"/> with <c>archive_unreadable</c>.
/// </summary>
public static class PackageArchiveExtractor {
  /// <summary>The largest extracted size: 4 GB.</summary>
  public const long DefaultMaxBytes = 4L * 1024 * 1024 * 1024;

  private const string Unreadable = "archive_unreadable";

  /// <summary>True for a file name that the extractor reads (<c>.apkm</c> or <c>.xapk</c>).</summary>
  public static bool IsArchive(string path) {
    ArgumentNullException.ThrowIfNull(path);
    return path.EndsWith(".apkm", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".xapk", StringComparison.OrdinalIgnoreCase);
  }

  /// <summary>Extracts the archive into the target folder and reads the package files.</summary>
  public static async Task<PackageFileSet> ExtractAsync(string archivePath, string targetFolder, CancellationToken ct, long maxBytes = DefaultMaxBytes) {
    ArgumentException.ThrowIfNullOrEmpty(archivePath);
    ArgumentException.ThrowIfNullOrEmpty(targetFolder);
    Directory.CreateDirectory(targetFolder);
    var root = Path.GetFullPath(targetFolder);

    ZipArchive zip;
    try {
      zip = ZipFile.OpenRead(archivePath);
    }
    catch (InvalidDataException ex) {
      throw new PackageReadException(Unreadable, "The archive is not a ZIP file. An old .apkm file can be encrypted.", ex);
    }

    using (zip) {
      foreach (var entry in zip.Entries) CheckName(entry.FullName);

      var manifest = ReadXapkManifest(zip);
      var expansionNames = manifest?.Expansions.Select(e => e.File).ToHashSet(StringComparer.Ordinal) ?? [];
      var wanted = zip.Entries.Where(e => e.FullName.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) || expansionNames.Contains(e.FullName)).ToList();
      if (wanted.Sum(e => e.Length) > maxBytes) throw new PackageReadException(Unreadable, "The extracted files are larger than the limit.");

      long written = 0;
      var extracted = new Dictionary<string, string>(StringComparer.Ordinal);
      foreach (var entry in wanted) {
        ct.ThrowIfCancellationRequested();
        var target = Path.GetFullPath(Path.Combine(root, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
        if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) {
          throw new PackageReadException(Unreadable, "An entry name points outside the folder.");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var input = entry.Open();
        await using (input.ConfigureAwait(false)) {
          var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
          await using (output.ConfigureAwait(false)) {
            var buffer = new byte[81920];
            int n;
            while ((n = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0) {
              written += n;
              if (written > maxBytes) throw new PackageReadException(Unreadable, "The extracted files are larger than the limit.");
              await output.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
            }
          }
        }
        extracted[entry.FullName] = target;
      }

      var files = extracted.Where(kv => kv.Key.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
        .Select(kv => new PackageFile(kv.Value, ApkReader.Read(kv.Value)))
        .ToList();
      var bases = files.Where(f => f.Info.IsBase).ToList();
      if (bases.Count != 1) throw new PackageReadException(Unreadable, bases.Count == 0 ? "The archive has no base file." : "The archive has more than one base file.");
      var package = bases[0].Info.PackageName;

      var expansions = new List<PackageExpansion>();
      foreach (var item in manifest?.Expansions ?? []) {
        var prefix = $"Android/obb/{package}/";
        var path = item.InstallPath.Replace('\\', '/');
        if (!path.StartsWith(prefix, StringComparison.Ordinal) || path.Contains("..", StringComparison.Ordinal) || path.Length <= prefix.Length) {
          throw new PackageReadException(Unreadable, $"An expansion path is not in {prefix}.");
        }
        if (!extracted.TryGetValue(item.File, out var local)) throw new PackageReadException(Unreadable, "An expansion file is missing in the archive.");
        expansions.Add(new PackageExpansion(local, path));
      }

      return new PackageFileSet { Files = files, Expansions = expansions, TemporaryFolder = root };
    }
  }

  private static void CheckName(string name) {
    var n = name.Replace('\\', '/');
    if (n.StartsWith('/') || n.Contains(':', StringComparison.Ordinal) || n.Split('/').Any(p => p == "..")) {
      throw new PackageReadException(Unreadable, "The archive has an unsafe entry name.");
    }
  }

  private sealed record XapkExpansion(string File, string InstallPath);

  private sealed record XapkManifest(IReadOnlyList<XapkExpansion> Expansions);

  private static XapkManifest? ReadXapkManifest(ZipArchive zip) {
    var entry = zip.GetEntry("manifest.json");
    if (entry is null || entry.Length > 1024 * 1024) return null;
    try {
      using var s = entry.Open();
      using var doc = JsonDocument.Parse(s);
      var list = new List<XapkExpansion>();
      if (doc.RootElement.TryGetProperty("expansions", out var expansions) && expansions.ValueKind == JsonValueKind.Array) {
        foreach (var item in expansions.EnumerateArray()) {
          var file = item.TryGetProperty("file", out var f) ? f.GetString() : null;
          var path = item.TryGetProperty("install_path", out var p) ? p.GetString() : null;
          if (string.IsNullOrWhiteSpace(file) || string.IsNullOrWhiteSpace(path)) throw new PackageReadException(Unreadable, "An expansion item is not complete.");
          CheckName(file);
          list.Add(new XapkExpansion(file, path));
        }
      }
      return new XapkManifest(list);
    }
    catch (JsonException ex) {
      throw new PackageReadException(Unreadable, "The manifest.json of the archive is damaged.", ex);
    }
  }
}
