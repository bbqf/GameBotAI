namespace GameBot.Domain.Installs;

/// <summary>
/// Compares the certificate fingerprint of a game file with the trusted fingerprints (feature 230, research.md R-012,
/// FR-031). Only trusted store entries count: a valid gamepack signature, or a gamepack from the catalog. The other
/// entries of the package go to <see cref="CertificateCheck.Ignored"/>, so that the warning can name their gamepacks.
/// </summary>
public sealed class CertificateTrustEvaluator {
  /// <summary>The origin of a fingerprint that a saved source gives (FR-051). It is trusted only for that source.</summary>
  public const string SavedSourceOrigin = "savedSource";

  private readonly ITrustedGameCertificateStore _store;

  /// <summary>Creates the evaluator.</summary>
  public CertificateTrustEvaluator(ITrustedGameCertificateStore store) {
    _store = store ?? throw new ArgumentNullException(nameof(store));
  }

  /// <summary>Gives the result of the check.</summary>
  /// <param name="packageName">The package name of the game.</param>
  /// <param name="fileSha256">The fingerprint of the base file, or null when the file has no signature.</param>
  /// <param name="fileSha1">The SHA-1 value of the same certificate, or null.</param>
  /// <param name="sourceLabel">The text for the source, for example "APKPure".</param>
  /// <param name="extraTrustedSha256">The fingerprint of a saved source, or null. It is trusted for this check only.</param>
  public CertificateCheck Evaluate(string packageName, string? fileSha256, string? fileSha1, string sourceLabel, IReadOnlyList<string>? extraTrustedSha256 = null) {
    ArgumentException.ThrowIfNullOrWhiteSpace(packageName);
    var entries = _store.List(packageName);
    var trusted = entries.Where(e => e.IsTrusted).ToList();
    var ignored = entries.Where(e => !e.IsTrusted).ToList();

    foreach (var value in extraTrustedSha256 ?? []) {
      if (AndroidPackageRules.NormalizeSha256(value) is not { } sha) continue;
      trusted.Add(new TrustedGameCertificate {
        PackageName = packageName,
        Sha256 = sha,
        GamepackName = sourceLabel,
        SignatureStatus = "not_checked",
        Origin = SavedSourceOrigin
      });
    }

    var file = AndroidPackageRules.NormalizeSha256(fileSha256);
    string result;
    if (trusted.Count == 0) {
      result = CertificateCheckResults.NoTrustedFingerprint;
    }
    else if (file is not null && trusted.Exists(t => string.Equals(t.Sha256, file, StringComparison.Ordinal))) {
      result = CertificateCheckResults.Agrees;
    }
    else {
      result = CertificateCheckResults.DifferentFingerprint;
    }

    return new CertificateCheck {
      Result = result,
      FileSha256 = file ?? string.Empty,
      FileSha1 = fileSha1,
      Trusted = trusted,
      Ignored = ignored,
      SourceLabel = sourceLabel
    };
  }
}
