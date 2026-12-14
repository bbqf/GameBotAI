#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Domain.Installs;
using GameBot.Service.Services.GameInstall;
using GameBot.UnitTests.Packages;
using Xunit;

namespace GameBot.UnitTests.GameInstall;

public sealed class PackageFolderServiceTests : IDisposable {
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-pkgfolder-" + Guid.NewGuid().ToString("N"));
  private readonly PackageFolderService _sut;

  public PackageFolderServiceTests() => _sut = new PackageFolderService(_root, null);

  public void Dispose() {
    if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
  }

  private string Put(string name, byte[] data, DateTime? time = null) {
    Directory.CreateDirectory(_sut.Folder);
    var path = Path.Combine(_sut.Folder, name);
    File.WriteAllBytes(path, data);
    if (time is { } t) File.SetLastWriteTimeUtc(path, t);
    return path;
  }

  [Fact]
  public void CreatesTheDefaultFolderAndListsOnlyPackageFilesOfTheTopLevelNewestFirst() {
    Put("old.apk", TestPackageBuilder.Apk(new TestPackage()), new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    Put("new.xapk", TestPackageBuilder.Xapk(new TestPackage(), [], []), new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
    Put("mid.apkm", TestPackageBuilder.Apkm(new TestPackage()), new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
    Put("notes.txt", [1, 2]);
    Directory.CreateDirectory(Path.Combine(_sut.Folder, "sub"));
    File.WriteAllBytes(Path.Combine(_sut.Folder, "sub", "deep.apk"), TestPackageBuilder.Apk(new TestPackage()));

    var listing = _sut.List()!;

    listing.Folder.Should().Be(Path.Combine(_root, "packages"));
    listing.Files.Select(f => f.FileName).Should().Equal("new.xapk", "mid.apkm", "old.apk");
    listing.Files.Select(f => f.Kind).Should().Equal("xapk", "apkm", "apk");
    var apk = listing.Files[2];
    apk.PackageName.Should().Be("com.global.ztmslg");
    apk.VersionName.Should().Be("7.0.159");
    apk.VersionCode.Should().Be(70159);
    listing.Files[0].PackageName.Should().Be("com.global.ztmslg");
    listing.Files[0].VersionCode.Should().Be(70159);
    listing.Files[1].PackageName.Should().Be("com.global.ztmslg");
  }

  [Fact]
  public void AnEmptyDefaultFolderIsCreated() {
    var listing = _sut.List()!;

    listing.Files.Should().BeEmpty();
    Directory.Exists(_sut.Folder).Should().BeTrue();
  }

  [Fact]
  public void ADamagedFileGivesAReadError() {
    Put("bad.apk", [1, 2, 3]);
    Put("bad.xapk", [1, 2, 3]);

    _sut.List()!.Files.Should().OnlyContain(f => f.ReadError != null);
  }

  [Fact]
  public void UsesTheCacheUntilTheFileChanges() {
    var path = Put("a.apk", TestPackageBuilder.Apk(new TestPackage()), new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    _sut.List();
    _sut.List();
    _sut.ReadCount.Should().Be(1);

    File.SetLastWriteTimeUtc(path, new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));
    _sut.List();
    _sut.ReadCount.Should().Be(2);
  }

  [Theory]
  [InlineData(@"sub\a.apk")]
  [InlineData("sub/a.apk")]
  [InlineData(@"..\a.apk")]
  [InlineData("..")]
  [InlineData(@"C:\a.apk")]
  [InlineData("a..apk")]
  public void ANameWithAFolderPartOrDotsGivesFileOutsideFolder(string name) {
    _sut.IsInFolder(name).Should().BeFalse();
    var act = () => _sut.ResolveFile(name);
    act.Should().Throw<InstallJobFailedException>().Which.ErrorCode.Should().Be(InstallErrorCodes.FileOutsideFolder);
  }

  [Fact]
  public void AMissingFileGivesFileNotFound() {
    Directory.CreateDirectory(_sut.Folder);

    var act = () => _sut.ResolveFile("missing.apk");

    act.Should().Throw<InstallJobFailedException>().Which.ErrorCode.Should().Be(InstallErrorCodes.FileNotFound);
  }

  [Fact]
  public void ResolvesAFileOfTheFolder() {
    var path = Put("game.apk", TestPackageBuilder.Apk(new TestPackage()));

    _sut.ResolveFile(" game.apk ").Should().Be(path);
  }

  [Fact]
  public void AConfiguredFolderThatIsMissingGivesNoList() {
    var missing = Path.Combine(_root, "not-here");
    var sut = new PackageFolderService(_root, missing);

    sut.List().Should().BeNull();
    Directory.Exists(missing).Should().BeFalse();
    var act = () => sut.ResolveFile("a.apk");
    act.Should().Throw<InstallJobFailedException>().Which.ErrorCode.Should().Be(InstallErrorCodes.PackagesFolderMissing);
  }
}
