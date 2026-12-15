#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Emulator.Packages;
using Xunit;

namespace GameBot.UnitTests.Packages;

public sealed class BinaryXmlManifestReaderTests {
  [Fact]
  public void ReadsTheFieldsOfABaseFile() {
    var m = BinaryXmlManifestReader.Read(TestPackageBuilder.Manifest(new TestPackage()));

    m.PackageName.Should().Be("com.global.ztmslg");
    m.VersionCode.Should().Be(70159);
    m.VersionName.Should().Be("7.0.159");
    m.SplitName.Should().BeNull();
    m.MinSdk.Should().Be(21);
  }

  [Fact]
  public void ReadsTheSplitName() {
    var m = BinaryXmlManifestReader.Read(TestPackageBuilder.Manifest(new TestPackage { Split = "config.x86_64" }));

    m.SplitName.Should().Be("config.x86_64");
  }

  [Fact]
  public void AddsVersionCodeMajorAsTheHighPart() {
    var m = BinaryXmlManifestReader.Read(TestPackageBuilder.Manifest(new TestPackage { VersionCode = 5, VersionCodeMajor = 2 }));

    m.VersionCode.Should().Be((2L << 32) | 5);
  }

  [Fact]
  public void DoesNotUseCompileSdkVersionAsVersionCodeMajor() {
    // A real base file of com.global.ztmslg has compileSdkVersion 36, and its split files do not.
    var m = BinaryXmlManifestReader.Read(TestPackageBuilder.Manifest(new TestPackage { VersionCode = 385, CompileSdk = 36 }));

    m.VersionCode.Should().Be(385);
  }

  [Fact]
  public void GivesNoMinSdkWhenUsesSdkIsMissing() {
    var m = BinaryXmlManifestReader.Read(TestPackageBuilder.Manifest(new TestPackage { MinSdk = null }));

    m.MinSdk.Should().BeNull();
  }

  [Fact]
  public void ReadsAUtf16StringPool() {
    var m = BinaryXmlManifestReader.Read(TestPackageBuilder.Manifest(new TestPackage { Utf16 = true, VersionName = "7.0.159-é" }));

    m.PackageName.Should().Be("com.global.ztmslg");
    m.VersionName.Should().Be("7.0.159-é");
  }

  [Fact]
  public void ReadsFromAStream() {
    using var stream = new MemoryStream(TestPackageBuilder.Manifest(new TestPackage()));

    BinaryXmlManifestReader.Read(stream).PackageName.Should().Be("com.global.ztmslg");
  }

  [Fact]
  public void RefusesADamagedChunk() {
    var bytes = TestPackageBuilder.Manifest(new TestPackage());
    // The size of the string pool chunk points past the end of the file.
    BitConverter.GetBytes(int.MaxValue).CopyTo(bytes, 12);

    var act = () => BinaryXmlManifestReader.Read(bytes);

    act.Should().Throw<PackageReadException>().Which.ErrorCode.Should().Be("invalid_package");
  }

  [Fact]
  public void RefusesAFileThatIsNotBinaryXml() {
    var act = () => BinaryXmlManifestReader.Read("<manifest package=\"x\"/>"u8.ToArray());

    act.Should().Throw<PackageReadException>().Which.ErrorCode.Should().Be("invalid_package");
  }

  [Fact]
  public void RefusesATruncatedFile() {
    var bytes = TestPackageBuilder.Manifest(new TestPackage());

    var act = () => BinaryXmlManifestReader.Read(bytes.AsSpan(0, 40).ToArray());

    act.Should().Throw<PackageReadException>().Which.ErrorCode.Should().Be("invalid_package");
  }
}
