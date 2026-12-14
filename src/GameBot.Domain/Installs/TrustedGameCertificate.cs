namespace GameBot.Domain.Installs;

/// <summary>The origins of a <see cref="TrustedGameCertificate"/> (research.md R-012).</summary>
public static class TrustedCertificateOrigins {
  /// <summary>The gamepack came from the configured catalog (install or update).</summary>
  public const string Catalog = "catalog";

  /// <summary>The gamepack came from a file or another apply path.</summary>
  public const string File = "file";
}

/// <summary>
/// One fingerprint of one game from one gamepack (feature 230). It is trusted only when the gamepack signature is valid,
/// or when the gamepack came from the catalog (FR-031).
/// </summary>
public sealed record TrustedGameCertificate {
  public required string PackageName { get; init; }
  public required string Sha256 { get; init; }
  public required string GamepackName { get; init; }
  public string GamepackVersion { get; init; } = string.Empty;
  public string SignatureStatus { get; init; } = "not_checked";
  public string Origin { get; init; } = TrustedCertificateOrigins.File;
  public DateTimeOffset UpdatedAtUtc { get; init; }

  /// <summary>The trust rule of data-model.md: a valid signature, or the origin "catalog".</summary>
  public bool IsTrusted =>
    string.Equals(SignatureStatus, "valid", StringComparison.OrdinalIgnoreCase)
    || string.Equals(Origin, TrustedCertificateOrigins.Catalog, StringComparison.OrdinalIgnoreCase);
}
