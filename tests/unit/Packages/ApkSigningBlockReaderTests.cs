#pragma warning disable CA2007, CA2000, CA1849
using System.Diagnostics;
using FluentAssertions;
using GameBot.Emulator.Packages;
using Xunit;

namespace GameBot.UnitTests.Packages;

public sealed class ApkSigningBlockReaderTests {
  [Theory]
  [InlineData("V2")]
  [InlineData("V3")]
  public void ReadsTheCertificateOfTheSigningBlock(string scheme) {
    var apk = TestPackageBuilder.Apk(new TestPackage { Signature = Enum.Parse<TestSignature>(scheme) });
    using var stream = new MemoryStream(apk);

    var fp = ApkSigningBlockReader.Read(stream);

    fp.Should().NotBeNull();
    fp!.Sha256.Should().Be(TestPackageBuilder.DefaultSha256);
    fp.Sha1.Should().Be(TestPackageBuilder.Sha1Of(TestPackageBuilder.DefaultCertificate));
  }

  [Fact]
  public void GivesTheFormatOfApksigner() {
    using var stream = new MemoryStream(TestPackageBuilder.Apk(new TestPackage()));

    var fp = ApkSigningBlockReader.Read(stream)!;

    fp.Sha256.Should().MatchRegex("^([0-9A-F]{2}:){31}[0-9A-F]{2}$");
    fp.Sha1.Should().MatchRegex("^([0-9A-F]{2}:){19}[0-9A-F]{2}$");
  }

  [Theory]
  [InlineData("V1")]
  [InlineData("None")]
  public void GivesNullWithNoSigningBlock(string scheme) {
    using var stream = new MemoryStream(TestPackageBuilder.Apk(new TestPackage { Signature = Enum.Parse<TestSignature>(scheme) }));

    ApkSigningBlockReader.Read(stream).Should().BeNull();
  }

  [Fact]
  public void ReadsTheV1SignatureFile() {
    var der = TestPackageBuilder.OtherCertificate;
    using var cert = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificate(der);
    var pkcs7 = new System.Security.Cryptography.X509Certificates.X509Certificate2Collection { cert }
      .Export(System.Security.Cryptography.X509Certificates.X509ContentType.Pkcs7)!;

    ApkSigningBlockReader.ReadPkcs7(pkcs7)!.Sha256.Should().Be(TestPackageBuilder.Sha256Of(der));
  }

  [Fact]
  public void GivesNullForAFileThatIsNotAZip() {
    using var stream = new MemoryStream(new byte[4096]);

    ApkSigningBlockReader.Read(stream).Should().BeNull();
  }

  [Fact]
  public void ReadsOnlyTheEndOfALargeFile() {
    const long size = 600L * 1024 * 1024;
    var tail = TestPackageBuilder.ApkTail(TestPackageBuilder.Apk(new TestPackage()), size, out _);
    using var stream = new SparseTailStream(size, tail);

    var watch = Stopwatch.StartNew();
    var fp = ApkSigningBlockReader.Read(stream);
    watch.Stop();

    fp!.Sha256.Should().Be(TestPackageBuilder.DefaultSha256);
    watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));
    stream.BytesRead.Should().BeLessThan(1024 * 1024);
  }
}
