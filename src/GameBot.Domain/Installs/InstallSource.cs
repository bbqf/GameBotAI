namespace GameBot.Domain.Installs;

// The download address is text in the JSON file and in the API (contracts/game-install-api.md). InstallSourceRules
// checks that it is an absolute https address.
#pragma warning disable CA1054, CA1056

/// <summary>A saved external source of a game file (feature 230, Advanced, FR-050, FR-051).</summary>
public sealed record InstallSource {
  /// <summary>The largest length of the name.</summary>
  public const int MaxNameLength = 80;

  /// <summary>The largest length of the download address.</summary>
  public const int MaxUrlLength = 2048;

  public required string Id { get; init; }
  public required string Name { get; init; }
  public required string DownloadUrl { get; init; }
  public required string PackageName { get; init; }

  /// <summary>Optional. Trusted for this source only, in addition to the gamepack fingerprints.</summary>
  public string? CertificateSha256 { get; init; }

  public DateTimeOffset CreatedAtUtc { get; init; }
  public DateTimeOffset UpdatedAtUtc { get; init; }
}

/// <summary>The values of a new or changed saved source, as the user gives them.</summary>
/// <param name="Name">The name.</param>
/// <param name="DownloadUrl">The <c>https</c> address.</param>
/// <param name="PackageName">The Android package name.</param>
/// <param name="CertificateSha256">The optional trusted fingerprint.</param>
public sealed record InstallSourceInput(string? Name, string? DownloadUrl, string? PackageName, string? CertificateSha256);

#pragma warning restore CA1054, CA1056

/// <summary>The validation of the saved source values (data-model.md).</summary>
public static class InstallSourceRules {
  /// <summary>Gives the problem text, or null when the values are good.</summary>
  /// <param name="input">The values.</param>
  /// <param name="normalized">The values in their normal form when they are good.</param>
  public static string? Validate(InstallSourceInput? input, out InstallSourceInput normalized) {
    normalized = new InstallSourceInput(null, null, null, null);
    if (input is null) return "The body is required.";

    var name = input.Name?.Trim();
    if (string.IsNullOrEmpty(name) || name.Length > InstallSource.MaxNameLength) {
      return $"The name is required and can have 1 to {InstallSource.MaxNameLength} characters.";
    }

    var url = input.DownloadUrl?.Trim();
    if (string.IsNullOrEmpty(url) || url.Length > InstallSource.MaxUrlLength
        || !Uri.TryCreate(url, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps
        || string.IsNullOrEmpty(address.Host) || !string.IsNullOrEmpty(address.UserInfo)) {
      return $"The download address must be an absolute https address with no user name, max {InstallSource.MaxUrlLength} characters.";
    }

    var package = input.PackageName?.Trim();
    if (!AndroidPackageRules.IsSafePackageName(package)) return "The package name is not a valid Android package name.";

    string? sha = null;
    if (!string.IsNullOrWhiteSpace(input.CertificateSha256)) {
      sha = AndroidPackageRules.NormalizeSha256(input.CertificateSha256);
      if (sha is null) return "The certificate fingerprint must have 32 hex pairs (SHA-256).";
    }

    normalized = new InstallSourceInput(name, url, package, sha);
    return null;
  }
}
