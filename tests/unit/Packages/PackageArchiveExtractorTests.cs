#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Emulator.Packages;
using Xunit;

namespace GameBot.UnitTests.Packages;

public sealed class PackageArchiveExtractorTests : IDisposable {
  private readonly string _dir = Path.Combine(Path.GetTempPath(), "gamebot-archive-" + Guid.NewGuid().ToString("N"));

  public void Dispose() {
    if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
  }

  private string Write(string name, byte[] data) {
    Directory.CreateDirectory(_dir);
    var path = Path.Combine(_dir, name);
    File.WriteAllBytes(path, data);
    return path;
  }

  private string Target => Path.Combine(_dir, "out");

  [Fact]
  public async Task ExtractsAnApkm() {
    var path = Write("game.apkm", TestPackageBuilder.Apkm(new TestPackage(), "config.x86_64", "config.en"));

    var set = await PackageArchiveExtractor.ExtractAsync(path, Target, CancellationToken.None);

    set.Files.Should().HaveCount(3);
    set.Base.Info.PackageName.Should().Be("com.global.ztmslg");
    set.Files.Where(f => !f.Info.IsBase).Select(f => f.Info.SplitName).Should().BeEquivalentTo("config.x86_64", "config.en");
    set.Expansions.Should().BeEmpty();
    set.TemporaryFolder.Should().Be(Path.GetFullPath(Target));
    set.Files.Should().OnlyContain(f => File.Exists(f.Path));
  }

  [Fact]
  public async Task ExtractsAnXapkWithExpansions() {
    var path = Write("game.xapk", TestPackageBuilder.Xapk(new TestPackage(), ["x86_64"], [("Android/obb/com.global.ztmslg/main.70159.com.global.ztmslg.obb", "Android/obb/com.global.ztmslg/main.70159.com.global.ztmslg.obb")]));

    var set = await PackageArchiveExtractor.ExtractAsync(path, Target, CancellationToken.None);

    set.Files.Should().HaveCount(2);
    set.Expansions.Should().ContainSingle();
    set.Expansions[0].DevicePath.Should().Be("Android/obb/com.global.ztmslg/main.70159.com.global.ztmslg.obb");
    File.Exists(set.Expansions[0].LocalPath).Should().BeTrue();
  }

  [Theory]
  [InlineData("Android/obb/com.other.game/main.obb")]
  [InlineData("Android/data/com.global.ztmslg/main.obb")]
  [InlineData("Android/obb/com.global.ztmslg/../../evil.obb")]
  public async Task RefusesAnExpansionPathOutsideTheGameFolder(string installPath) {
    var path = Write("bad.xapk", TestPackageBuilder.Xapk(new TestPackage(), [], [("main.obb", installPath)]));

    var act = () => PackageArchiveExtractor.ExtractAsync(path, Target, CancellationToken.None);

    (await act.Should().ThrowAsync<PackageReadException>()).Which.ErrorCode.Should().Be("archive_unreadable");
  }

  [Theory]
  [InlineData("../evil.apk")]
  [InlineData("/rooted.apk")]
  [InlineData("C:/drive.apk")]
  [InlineData("a/../../evil.apk")]
  public async Task RefusesAnUnsafeEntryName(string name) {
    var path = Write("slip.apkm", TestPackageBuilder.Zip(("base.apk", TestPackageBuilder.Apk(new TestPackage())), (name, [1])));

    var act = () => PackageArchiveExtractor.ExtractAsync(path, Target, CancellationToken.None);

    (await act.Should().ThrowAsync<PackageReadException>()).Which.ErrorCode.Should().Be("archive_unreadable");
    File.Exists(Path.Combine(_dir, "evil.apk")).Should().BeFalse();
  }

  [Fact]
  public async Task RefusesAnEncryptedApkm() {
    var path = Write("old.apkm", [0x45, 0x4E, 0x43, 0x00, 1, 2, 3, 4, 5, 6, 7, 8]);

    var act = () => PackageArchiveExtractor.ExtractAsync(path, Target, CancellationToken.None);

    (await act.Should().ThrowAsync<PackageReadException>()).Which.ErrorCode.Should().Be("archive_unreadable");
  }

  [Fact]
  public async Task RefusesAnArchiveWithNoBaseFile() {
    var path = Write("splits.apkm", TestPackageBuilder.Zip(("split_config.en.apk", TestPackageBuilder.Apk(new TestPackage { Split = "config.en" }))));

    var act = () => PackageArchiveExtractor.ExtractAsync(path, Target, CancellationToken.None);

    (await act.Should().ThrowAsync<PackageReadException>()).Which.ErrorCode.Should().Be("archive_unreadable");
  }

  [Fact]
  public async Task RefusesAnArchiveLargerThanTheLimit() {
    var path = Write("big.apkm", TestPackageBuilder.Apkm(new TestPackage()));

    var act = () => PackageArchiveExtractor.ExtractAsync(path, Target, CancellationToken.None, maxBytes: 100);

    (await act.Should().ThrowAsync<PackageReadException>()).Which.ErrorCode.Should().Be("archive_unreadable");
  }

  [Theory]
  [InlineData("game.apkm", true)]
  [InlineData("game.XAPK", true)]
  [InlineData("game.apk", false)]
  public void KnowsTheArchiveNames(string name, bool expected) {
    PackageArchiveExtractor.IsArchive(name).Should().Be(expected);
  }
}
