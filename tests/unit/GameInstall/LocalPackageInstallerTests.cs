#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Domain.Installs;
using GameBot.Service.Services.GameInstall;
using GameBot.UnitTests.Packages;
using Xunit;

namespace GameBot.UnitTests.GameInstall;

public sealed class LocalPackageInstallerTests : IDisposable {
  private const string Pkg = "com.global.ztmslg";
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-local-" + Guid.NewGuid().ToString("N"));
  private readonly FileInstallJobStore _jobs;
  private readonly FileTrustedGameCertificateStore _trust;
  private readonly PackageFolderService _folder;
  private readonly FakeShell _shell = new("emulator-5554");
  private readonly LocalPackageInstaller _sut;

  public LocalPackageInstallerTests() {
    _jobs = new FileInstallJobStore(_root);
    _trust = new FileTrustedGameCertificateStore(_root);
    _trust.ReplaceForGamepack("pns", [new TrustedGameCertificate {
      PackageName = Pkg, Sha256 = TestPackageBuilder.DefaultSha256, GamepackName = "pns", Origin = TrustedCertificateOrigins.Catalog
    }]);
    _folder = new PackageFolderService(_root, null);
    Directory.CreateDirectory(_folder.Folder);
    _sut = new LocalPackageInstaller(_folder, new PackageVerifyAndInstall(new CertificateTrustEvaluator(_trust)));
  }

  public void Dispose() {
    if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
  }

  private void Put(string name, byte[] data) => File.WriteAllBytes(Path.Combine(_folder.Folder, name), data);

  private InstallJobContext Context(params string[] names) {
    var job = new InstallJob {
      Id = "job-" + Guid.NewGuid().ToString("N")[..8], RunId = "run-1", GameId = "game-1", GameName = "Puzzles",
      PackageName = Pkg, DeviceSerial = _shell.DeviceSerial, SourceType = InstallSourceTypes.Local, State = InstallStates.Checking, FileNames = names
    };
    _jobs.SaveJob(job);
    return new InstallJobContext(job, _shell, _jobs, new InstallRunShared(), Path.Combine(_root, "installs", "tmp", job.Id), TimeProvider.System);
  }

  [Fact]
  public async Task InstallsOneFileWithTheSourceLabel() {
    Put("game.apk", TestPackageBuilder.Apk(new TestPackage()));
    var ctx = Context("game.apk");

    await _sut.RunAsync(ctx, CancellationToken.None);

    ctx.Job.State.Should().Be(InstallStates.Installed);
    ctx.Job.CertificateCheck!.SourceLabel.Should().Be("Package folder: game.apk");
    _shell.Installs.Single().Files.Should().Equal(Path.Combine(_folder.Folder, "game.apk"));
  }

  [Fact]
  public async Task InstallsASplitSetWithTheBaseFirst() {
    Put("split.apk", TestPackageBuilder.Apk(new TestPackage { Split = "config.x86_64" }));
    Put("base.apk", TestPackageBuilder.Apk(new TestPackage()));
    var ctx = Context("split.apk", "base.apk");

    await _sut.RunAsync(ctx, CancellationToken.None);

    ctx.Job.State.Should().Be(InstallStates.Installed);
    _shell.Installs.Single().Files.Select(Path.GetFileName).Should().Equal("base.apk", "split.apk");
  }

  [Fact]
  public async Task InstallsAnApkm() {
    Put("game.apkm", TestPackageBuilder.Apkm(new TestPackage(), "config.x86_64"));
    var ctx = Context("game.apkm");

    await _sut.RunAsync(ctx, CancellationToken.None);

    ctx.Job.State.Should().Be(InstallStates.Installed);
    _shell.Installs.Single().Files.Should().HaveCount(2);
  }

  [Fact]
  public async Task InstallsAnXapkAndCopiesTheExpansions() {
    Put("game.xapk", TestPackageBuilder.Xapk(new TestPackage(), ["x86_64"], [("main.obb", "Android/obb/com.global.ztmslg/main.70159.com.global.ztmslg.obb")]));
    var ctx = Context("game.xapk");

    await _sut.RunAsync(ctx, CancellationToken.None);

    ctx.Job.State.Should().Be(InstallStates.Installed);
    _shell.Pushes.Single().Device.Should().Be("/sdcard/Android/obb/com.global.ztmslg/main.70159.com.global.ztmslg.obb");
  }

  [Fact]
  public async Task AnArchiveWithOtherFilesIsRefused() {
    Put("game.apkm", TestPackageBuilder.Apkm(new TestPackage()));
    Put("base.apk", TestPackageBuilder.Apk(new TestPackage()));

    var act = () => _sut.RunAsync(Context("game.apkm", "base.apk"), CancellationToken.None);

    (await act.Should().ThrowAsync<InstallJobFailedException>()).Which.ErrorCode.Should().Be(InstallErrorCodes.SplitSetInvalid);
  }

  [Fact]
  public async Task ADamagedArchiveGivesArchiveUnreadable() {
    Put("bad.xapk", [1, 2, 3]);

    var act = () => _sut.RunAsync(Context("bad.xapk"), CancellationToken.None);

    (await act.Should().ThrowAsync<InstallJobFailedException>()).Which.ErrorCode.Should().Be(InstallErrorCodes.ArchiveUnreadable);
  }

  [Fact]
  public async Task TheRequestCheckRefusesANameOutsideTheFolder() {
    var error = await ((IInstallSourceRunner)_sut).ValidateRequestAsync(new StartInstallRequest { FileNames = ["ok.apk", @"..\x.apk"] }, CancellationToken.None);

    error!.Code.Should().Be(InstallErrorCodes.FileOutsideFolder);
    error.StatusCode.Should().Be(400);
    (await ((IInstallSourceRunner)_sut).ValidateRequestAsync(new StartInstallRequest { FileNames = ["ok.apk"] }, CancellationToken.None)).Should().BeNull();
  }
}
