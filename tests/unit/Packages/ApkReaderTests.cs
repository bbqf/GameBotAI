#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Emulator.Packages;
using Xunit;

namespace GameBot.UnitTests.Packages;

public sealed class ApkReaderTests : IDisposable {
  private readonly string _dir = Path.Combine(Path.GetTempPath(), "gamebot-apk-" + Guid.NewGuid().ToString("N"));

  public void Dispose() {
    if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
  }

  [Fact]
  public void ReadsAllFields() {
    var path = TestPackageBuilder.WriteApk(_dir, "game.apk", new TestPackage { Abis = ["x86_64", "arm64-v8a"] });

    var info = ApkReader.Read(path);

    info.PackageName.Should().Be("com.global.ztmslg");
    info.VersionCode.Should().Be(70159);
    info.VersionName.Should().Be("7.0.159");
    info.SplitName.Should().BeNull();
    info.IsBase.Should().BeTrue();
    info.MinSdk.Should().Be(21);
    info.NativeAbis.Should().Equal("arm64-v8a", "x86_64");
    info.CertificateSha256.Should().Be(TestPackageBuilder.DefaultSha256);
    info.CertificateSha1.Should().NotBeNullOrEmpty();
    info.SizeBytes.Should().Be(new FileInfo(path).Length);
  }

  [Fact]
  public void ReadsASplitFile() {
    var path = TestPackageBuilder.WriteApk(_dir, "split.apk", new TestPackage { Split = "config.x86_64" });

    var info = ApkReader.Read(path);

    info.SplitName.Should().Be("config.x86_64");
    info.IsBase.Should().BeFalse();
  }

  [Fact]
  public void UsesTheV1SignatureWhenNoBlockExists() {
    var path = TestPackageBuilder.WriteApk(_dir, "v1.apk", new TestPackage { Signature = TestSignature.V1, CertificateDer = TestPackageBuilder.OtherCertificate });

    ApkReader.Read(path).CertificateSha256.Should().Be(TestPackageBuilder.Sha256Of(TestPackageBuilder.OtherCertificate));
  }

  [Fact]
  public void GivesNoFingerprintWithNoSignature() {
    var path = TestPackageBuilder.WriteApk(_dir, "none.apk", new TestPackage { Signature = TestSignature.None });

    ApkReader.Read(path).CertificateSha256.Should().BeNull();
  }

  [Fact]
  public void RefusesAFileThatIsNotAZip() {
    Directory.CreateDirectory(_dir);
    var path = Path.Combine(_dir, "text.apk");
    File.WriteAllText(path, "This is not a package.");

    var act = () => ApkReader.Read(path);

    act.Should().Throw<PackageReadException>().Which.ErrorCode.Should().Be("invalid_package");
  }

  [Fact]
  public void RefusesAZipWithNoManifest() {
    Directory.CreateDirectory(_dir);
    var path = Path.Combine(_dir, "nomanifest.apk");
    File.WriteAllBytes(path, TestPackageBuilder.Zip(("classes.dex", [1, 2, 3])));

    var act = () => ApkReader.Read(path);

    act.Should().Throw<PackageReadException>().Which.ErrorCode.Should().Be("invalid_package");
  }
}
