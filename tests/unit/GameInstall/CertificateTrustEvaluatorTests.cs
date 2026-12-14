#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Domain.Installs;
using Xunit;

namespace GameBot.UnitTests.GameInstall;

public sealed class CertificateTrustEvaluatorTests {
  private const string Pkg = "com.global.ztmslg";
  private static readonly string ShaA = string.Join(':', Enumerable.Repeat("AA", 32));
  private static readonly string ShaB = string.Join(':', Enumerable.Repeat("BB", 32));

  private sealed class MemoryStore(params TrustedGameCertificate[] entries) : ITrustedGameCertificateStore {
    public IReadOnlyList<TrustedGameCertificate> List(string? packageName = null) =>
      entries.Where(e => packageName is null || e.PackageName == packageName).ToList();

    public void ReplaceForGamepack(string gamepackName, IReadOnlyList<TrustedGameCertificate> replacement) => throw new NotSupportedException();

    public (string SignatureStatus, string Origin)? FindTrust(string gamepackName, string version) => null;

    public void RestoreVersion(string gamepackName, string version) => throw new NotSupportedException();
  }

  private static TrustedGameCertificate Entry(string sha, string status, string origin, string pkg = Pkg, string gamepack = "puzzles-survival") =>
    new() { PackageName = pkg, Sha256 = sha, GamepackName = gamepack, SignatureStatus = status, Origin = origin };

  [Fact]
  public void AgreesWithAGamepackWithAValidSignature() {
    var check = new CertificateTrustEvaluator(new MemoryStore(Entry(ShaA, "valid", TrustedCertificateOrigins.File))).Evaluate(Pkg, ShaA, null, "APKPure");

    check.Result.Should().Be(CertificateCheckResults.Agrees);
    check.Trusted.Should().ContainSingle().Which.GamepackName.Should().Be("puzzles-survival");
    check.SourceLabel.Should().Be("APKPure");
  }

  [Fact]
  public void AgreesWithACatalogGamepackThatIsNotChecked() {
    var check = new CertificateTrustEvaluator(new MemoryStore(Entry(ShaA, "not_checked", TrustedCertificateOrigins.Catalog))).Evaluate(Pkg, ShaA.Replace(":", string.Empty, StringComparison.Ordinal), null, "APKPure");

    check.Result.Should().Be(CertificateCheckResults.Agrees);
  }

  [Fact]
  public void IgnoresAFileGamepackThatIsNotChecked() {
    var check = new CertificateTrustEvaluator(new MemoryStore(Entry(ShaA, "not_checked", TrustedCertificateOrigins.File, gamepack: "my-pack"))).Evaluate(Pkg, ShaA, null, "APKPure");

    check.Result.Should().Be(CertificateCheckResults.NoTrustedFingerprint);
    check.Trusted.Should().BeEmpty();
    check.Ignored.Should().ContainSingle().Which.GamepackName.Should().Be("my-pack");
  }

  [Fact]
  public void GivesDifferentFingerprintWhenNoTrustedValueAgrees() {
    var check = new CertificateTrustEvaluator(new MemoryStore(Entry(ShaA, "valid", TrustedCertificateOrigins.File))).Evaluate(Pkg, ShaB, "11:22", "APKPure");

    check.Result.Should().Be(CertificateCheckResults.DifferentFingerprint);
    check.FileSha256.Should().Be(ShaB);
    check.FileSha1.Should().Be("11:22");
  }

  [Fact]
  public void IgnoresTheEntriesOfOtherPackages() {
    var check = new CertificateTrustEvaluator(new MemoryStore(Entry(ShaA, "valid", TrustedCertificateOrigins.Catalog, pkg: "com.other.game"))).Evaluate(Pkg, ShaA, null, "APKPure");

    check.Result.Should().Be(CertificateCheckResults.NoTrustedFingerprint);
  }

  [Fact]
  public void TrustsTheFingerprintOfASavedSourceForThatSourceOnly() {
    var evaluator = new CertificateTrustEvaluator(new MemoryStore());

    evaluator.Evaluate(Pkg, ShaB, null, "Saved source: Mirror", [ShaB.Replace(":", string.Empty, StringComparison.Ordinal)]).Result.Should().Be(CertificateCheckResults.Agrees);
    evaluator.Evaluate(Pkg, ShaB, null, "APKPure").Result.Should().Be(CertificateCheckResults.NoTrustedFingerprint);
  }

  [Fact]
  public void GivesDifferentFingerprintForAFileWithNoSignature() {
    var check = new CertificateTrustEvaluator(new MemoryStore(Entry(ShaA, "valid", TrustedCertificateOrigins.File))).Evaluate(Pkg, null, null, "APKPure");

    check.Result.Should().Be(CertificateCheckResults.DifferentFingerprint);
    check.FileSha256.Should().BeEmpty();
  }
}
