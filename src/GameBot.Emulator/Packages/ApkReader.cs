using System.IO.Compression;

namespace GameBot.Emulator.Packages;

/// <summary>Reads the details of one <c>.apk</c> file (feature 230, research.md R-001). No Android tools are needed.</summary>
public static class ApkReader {
  /// <summary>Reads the file. A file that is not a valid package gives <see cref="PackageReadException"/>.</summary>
  public static PackageInfo Read(string path) {
    ArgumentException.ThrowIfNullOrEmpty(path);
    try {
      using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.RandomAccess);
      return Read(stream);
    }
    catch (IOException ex) when (ex is not FileNotFoundException) {
      throw new PackageReadException("invalid_package", "The package file cannot be read.", ex);
    }
  }

  /// <summary>Reads a package from a stream that can seek.</summary>
  public static PackageInfo Read(Stream stream) {
    ArgumentNullException.ThrowIfNull(stream);
    var fingerprint = ApkSigningBlockReader.Read(stream);
    stream.Seek(0, SeekOrigin.Begin);

    ZipArchive zip;
    try {
      zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
    }
    catch (InvalidDataException ex) {
      throw new PackageReadException("invalid_package", "The file is not a ZIP file.", ex);
    }

    using (zip) {
      var manifestEntry = zip.GetEntry("AndroidManifest.xml") ?? throw new PackageReadException("invalid_package", "The file has no AndroidManifest.xml.");
      ManifestFields manifest;
      try {
        using var manifestStream = manifestEntry.Open();
        manifest = BinaryXmlManifestReader.Read(manifestStream);
      }
      catch (InvalidDataException ex) {
        throw new PackageReadException("invalid_package", "The manifest cannot be read.", ex);
      }

      var abis = zip.Entries
        .Select(e => e.FullName.Split('/'))
        .Where(p => p.Length >= 3 && p[0] == "lib" && p[1].Length > 0)
        .Select(p => p[1])
        .Distinct(StringComparer.Ordinal)
        .Order(StringComparer.Ordinal)
        .ToList();

      fingerprint ??= ReadV1(zip);

      return new PackageInfo {
        PackageName = manifest.PackageName,
        VersionCode = manifest.VersionCode,
        VersionName = manifest.VersionName,
        SplitName = manifest.SplitName,
        MinSdk = manifest.MinSdk,
        NativeAbis = abis,
        CertificateSha256 = fingerprint?.Sha256,
        CertificateSha1 = fingerprint?.Sha1,
        SizeBytes = stream.Length
      };
    }
  }

  private static CertificateFingerprint? ReadV1(ZipArchive zip) {
    var entry = zip.Entries.FirstOrDefault(e =>
      e.FullName.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase)
      && (e.Name.EndsWith(".RSA", StringComparison.OrdinalIgnoreCase)
        || e.Name.EndsWith(".DSA", StringComparison.OrdinalIgnoreCase)
        || e.Name.EndsWith(".EC", StringComparison.OrdinalIgnoreCase)));
    if (entry is null || entry.Length > 1024 * 1024) return null;
    using var s = entry.Open();
    using var buffer = new MemoryStream();
    s.CopyTo(buffer);
    return ApkSigningBlockReader.ReadPkcs7(buffer.ToArray());
  }
}
