namespace GameBot.Emulator.Packages;

/// <summary>The details that the package reader gets from one <c>.apk</c> file (feature 230, data-model.md). Not saved.</summary>
public sealed record PackageInfo {
  /// <summary><c>manifest@package</c>.</summary>
  public required string PackageName { get; init; }

  /// <summary><c>manifest@versionCode</c> plus <c>versionCodeMajor</c> shifted left by 32.</summary>
  public long VersionCode { get; init; }

  /// <summary><c>manifest@versionName</c>, or null.</summary>
  public string? VersionName { get; init; }

  /// <summary><c>manifest@split</c>. Null for the base file.</summary>
  public string? SplitName { get; init; }

  /// <summary><c>uses-sdk@minSdkVersion</c>, or null.</summary>
  public int? MinSdk { get; init; }

  /// <summary>The folder names under <c>lib/</c>.</summary>
  public IReadOnlyList<string> NativeAbis { get; init; } = [];

  /// <summary>The SHA-256 of the signing certificate, as 32 uppercase hex pairs with <c>:</c>. Null with no signature.</summary>
  public string? CertificateSha256 { get; init; }

  /// <summary>The SHA-1 of the signing certificate, as 20 uppercase hex pairs with <c>:</c>.</summary>
  public string? CertificateSha1 { get; init; }

  /// <summary>The size of the file in bytes.</summary>
  public long SizeBytes { get; init; }

  /// <summary>True for the base file (no split name).</summary>
  public bool IsBase => string.IsNullOrEmpty(SplitName);
}

/// <summary>One package file and its details.</summary>
/// <param name="Path">The local path of the file.</param>
/// <param name="Info">The details of the file.</param>
public sealed record PackageFile(string Path, PackageInfo Info);

/// <summary>One expansion file of an <c>.xapk</c> archive.</summary>
/// <param name="LocalPath">The local path of the extracted file.</param>
/// <param name="DevicePath">The path on the device, relative to <c>/sdcard/</c>. It starts with <c>Android/obb/&lt;package&gt;/</c>.</param>
public sealed record PackageExpansion(string LocalPath, string DevicePath);

/// <summary>The files of one install (feature 230, data-model.md): one base file, its split files, and expansion files.</summary>
public sealed record PackageFileSet {
  /// <summary>The package files. Exactly one is the base file.</summary>
  public required IReadOnlyList<PackageFile> Files { get; init; }

  /// <summary>The expansion files, from an <c>.xapk</c> only.</summary>
  public IReadOnlyList<PackageExpansion> Expansions { get; init; } = [];

  /// <summary>The temporary folder of an archive or a download, or null.</summary>
  public string? TemporaryFolder { get; init; }

  /// <summary>The base file.</summary>
  public PackageFile Base => Files.Single(f => f.Info.IsBase);
}

/// <summary>A package file or archive that the reader cannot use. <see cref="ErrorCode"/> is an install error code.</summary>
public sealed class PackageReadException : Exception {
  public PackageReadException() : this("invalid_package", "The package file is not valid.") { }

  public PackageReadException(string message) : this("invalid_package", message) { }

  public PackageReadException(string message, Exception? innerException) : base(message, innerException) {
    ErrorCode = "invalid_package";
  }

  /// <summary>Makes the exception.</summary>
  /// <param name="errorCode"><c>invalid_package</c> or <c>archive_unreadable</c>.</param>
  /// <param name="message">The technical text.</param>
  /// <param name="innerException">The cause, or null.</param>
  public PackageReadException(string errorCode, string message, Exception? innerException = null) : base(message, innerException) {
    ErrorCode = errorCode;
  }

  /// <summary>The install error code.</summary>
  public string ErrorCode { get; }
}
