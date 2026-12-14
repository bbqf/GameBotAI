#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Domain.Installs;
using GameBot.Emulator.Packages;
using GameBot.Service.Services.GameInstall;
using GameBot.UnitTests.Packages;
using Xunit;

namespace GameBot.UnitTests.GameInstall;

public sealed class PackageVerifyAndInstallTests : IDisposable {
  private const string Pkg = "com.global.ztmslg";
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-verify-" + Guid.NewGuid().ToString("N"));
  private readonly FileInstallJobStore _jobs;
  private readonly FileTrustedGameCertificateStore _trust;
  private readonly FakeShell _shell = new("emulator-5554");
  private readonly PackageVerifyAndInstall _sut;

  public PackageVerifyAndInstallTests() {
    _jobs = new FileInstallJobStore(_root);
    _trust = new FileTrustedGameCertificateStore(_root);
    _sut = new PackageVerifyAndInstall(new CertificateTrustEvaluator(_trust));
  }

  public void Dispose() {
    if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
  }

  private InstallJobContext Context(InstallRunShared? run = null) {
    var job = new InstallJob {
      Id = "job-" + Guid.NewGuid().ToString("N")[..8],
      RunId = "run-1",
      GameId = "game-1",
      GameName = "Puzzles",
      PackageName = Pkg,
      DeviceSerial = _shell.DeviceSerial,
      SourceType = InstallSourceTypes.ApkPure,
      State = InstallStates.Checking
    };
    _jobs.SaveJob(job);
    return new InstallJobContext(job, _shell, _jobs, run ?? new InstallRunShared(), Path.Combine(_root, "tmp", job.Id), TimeProvider.System);
  }

  private PackageFileSet Set(params TestPackage[] packages) {
    var folder = Path.Combine(_root, "files", Guid.NewGuid().ToString("N"));
    var files = packages.Select((p, i) => {
      var path = TestPackageBuilder.WriteApk(folder, $"f{i}.apk", p);
      return new PackageFile(path, ApkReader.Read(path));
    }).ToList();
    return new PackageFileSet { Files = files };
  }

  private void TrustDefault(string origin = TrustedCertificateOrigins.Catalog) =>
    _trust.ReplaceForGamepack("puzzles-survival", [new TrustedGameCertificate {
      PackageName = Pkg, Sha256 = TestPackageBuilder.DefaultSha256, GamepackName = "puzzles-survival", GamepackVersion = "1.0", Origin = origin
    }]);

  private static async Task WaitForState(InstallJobContext ctx, string state) {
    for (var i = 0; i < 200 && ctx.Job.State != state; i++) await Task.Delay(20);
    ctx.Job.State.Should().Be(state);
  }

  private async Task<string> FailCode(PackageFileSet set) {
    var act = () => _sut.RunAsync(Context(), set, "APKPure", null, CancellationToken.None);
    var error = (await act.Should().ThrowAsync<InstallJobFailedException>()).Which;
    _shell.Installs.Should().BeEmpty();
    return error.ErrorCode;
  }

  [Fact]
  public async Task AnotherPackageGivesPackageMismatch() {
    (await FailCode(Set(new TestPackage { PackageName = "com.other.game" }))).Should().Be(InstallErrorCodes.PackageMismatch);
  }

  [Fact]
  public async Task FilesOfDifferentVersionsGiveSplitSetInvalid() {
    (await FailCode(Set(new TestPackage(), new TestPackage { Split = "config.en", VersionCode = 1 }))).Should().Be(InstallErrorCodes.SplitSetInvalid);
  }

  [Fact]
  public async Task TwoBaseFilesGiveSplitSetInvalid() {
    (await FailCode(Set(new TestPackage(), new TestPackage()))).Should().Be(InstallErrorCodes.SplitSetInvalid);
  }

  [Fact]
  public async Task ANewerInstalledVersionGivesVersionDowngrade() {
    _shell.Package = new InstalledPackageInfo("8.0.0", 80000, null);

    (await FailCode(Set(new TestPackage()))).Should().Be(InstallErrorCodes.VersionDowngrade);
  }

  [Fact]
  public async Task AnOldAndroidGivesAndroidTooOld() {
    _shell.Sdk = 19;

    (await FailCode(Set(new TestPackage { MinSdk = 21 }))).Should().Be(InstallErrorCodes.AndroidTooOld);
  }

  [Fact]
  public async Task AnotherProcessorTypeGivesCpuNotSupported() {
    _shell.Abis = ["x86"];

    (await FailCode(Set(new TestPackage { Abis = ["arm64-v8a"] }))).Should().Be(InstallErrorCodes.CpuNotSupported);
  }

  [Fact]
  public async Task TooLittleSpaceGivesInsufficientStorage() {
    _shell.FreeBytes = 10;

    (await FailCode(Set(new TestPackage()))).Should().Be(InstallErrorCodes.InsufficientStorage);
  }

  [Fact]
  public async Task AnAgreeingFingerprintInstallsWithNoWaitAndThePlayStoreAsInstaller() {
    TrustDefault();
    var ctx = Context();

    await _sut.RunAsync(ctx, Set(new TestPackage(), new TestPackage { Split = "config.x86_64" }), "APKPure", null, CancellationToken.None);

    ctx.Job.State.Should().Be(InstallStates.Installed);
    ctx.Job.CertificateCheck!.Result.Should().Be(CertificateCheckResults.Agrees);
    ctx.Job.RiskAcceptance.Should().BeNull();
    ctx.Job.InstalledVersionName.Should().Be("7.0.159");
    ctx.Job.UserMessage.Should().Contain("The file is the original game").And.Contain("puzzles-survival");
    var install = _shell.Installs.Should().ContainSingle().Subject;
    install.Installer.Should().Be("com.android.vending");
    install.Files.Should().HaveCount(2);
    Path.GetFileName(install.Files[0]).Should().Be("f0.apk");
  }

  [Fact]
  public async Task NoPlayStoreInstallsWithNoInstaller() {
    TrustDefault();
    _shell.PlayStore = false;

    await _sut.RunAsync(Context(), Set(new TestPackage()), "APKPure", null, CancellationToken.None);

    _shell.Installs.Single().Installer.Should().BeNull();
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task AMissingOrDifferentFingerprintWaitsAndAnAcceptInstalls(bool differentFingerprint) {
    if (differentFingerprint) {
      _trust.ReplaceForGamepack("p", [new TrustedGameCertificate { PackageName = Pkg, Sha256 = TestPackageBuilder.Sha256Of(TestPackageBuilder.OtherCertificate), GamepackName = "p", Origin = TrustedCertificateOrigins.Catalog }]);
    }
    var ctx = Context();

    var run = _sut.RunAsync(ctx, Set(new TestPackage()), "APKPure", null, CancellationToken.None);
    await WaitForState(ctx, InstallStates.AwaitingRiskDecision);
    ctx.Job.CertificateCheck!.Result.Should().Be(differentFingerprint ? CertificateCheckResults.DifferentFingerprint : CertificateCheckResults.NoTrustedFingerprint);
    ctx.Job.DecisionDeadlineUtc.Should().NotBeNull();
    _shell.Installs.Should().BeEmpty();

    ctx.TryCompleteDecision(InstallStates.AwaitingRiskDecision, new InstallDecision(true, "admin")).Should().BeTrue();
    await run;

    ctx.Job.State.Should().Be(InstallStates.Installed);
    ctx.Job.RiskAcceptance!.AcceptedBy.Should().Be("admin");
    ctx.Job.RiskAcceptance.FileSha256.Should().Be(TestPackageBuilder.DefaultSha256);
    ctx.Job.UserMessage.Should().Contain("with your risk acceptance");
  }

  [Fact]
  public async Task ACancelInTheWarningInstallsNothing() {
    var ctx = Context();
    using var cts = new CancellationTokenSource();

    var run = _sut.RunAsync(ctx, Set(new TestPackage()), "APKPure", null, cts.Token);
    await WaitForState(ctx, InstallStates.AwaitingRiskDecision);
    await cts.CancelAsync();

    await run.Invoking(t => t).Should().ThrowAsync<OperationCanceledException>();
    _shell.Installs.Should().BeEmpty();
  }

  [Fact]
  public async Task NoDecisionInTheLimitCancelsTheJob() {
    _sut.DecisionLimit = TimeSpan.FromMilliseconds(200);

    var act = () => _sut.RunAsync(Context(), Set(new TestPackage()), "APKPure", null, CancellationToken.None);

    var error = (await act.Should().ThrowAsync<InstallJobFailedException>()).Which;
    error.ErrorCode.Should().Be(InstallErrorCodes.RiskDecisionTimedOut);
    error.EndState.Should().Be(InstallStates.Cancelled);
    _shell.Installs.Should().BeEmpty();
  }

  [Fact]
  public async Task ALaterJobOfTheRunUsesTheRecordedAnswer() {
    var run = new InstallRunShared();
    var first = Context(run);
    var task = _sut.RunAsync(first, Set(new TestPackage()), "APKPure", null, CancellationToken.None);
    await WaitForState(first, InstallStates.AwaitingRiskDecision);
    first.TryCompleteDecision(InstallStates.AwaitingRiskDecision, new InstallDecision(true, null));
    await task;

    var second = Context(run);
    await _sut.RunAsync(second, Set(new TestPackage()), "APKPure", null, CancellationToken.None);

    second.Job.State.Should().Be(InstallStates.Installed);
    second.Job.RiskAcceptance.Should().NotBeNull().And.NotBeSameAs(first.Job.RiskAcceptance);
    _shell.Installs.Should().HaveCount(2);
  }

  [Fact]
  public async Task AnAndroidCertificateConflictEndsTheJob() {
    TrustDefault();
    _shell.OnInstall = (_, _) => new AdbInstallResult(false, InstallErrorCodes.InstalledCertificateConflict, "Failure [INSTALL_FAILED_UPDATE_INCOMPATIBLE]", false);

    var act = () => _sut.RunAsync(Context(), Set(new TestPackage()), "APKPure", null, CancellationToken.None);

    var error = (await act.Should().ThrowAsync<InstallJobFailedException>()).Which;
    error.ErrorCode.Should().Be(InstallErrorCodes.InstalledCertificateConflict);
    error.Details.Should().Contain("INSTALL_FAILED_UPDATE_INCOMPATIBLE");
  }

  [Fact]
  public async Task ExpansionFilesArePushedAfterTheInstall() {
    TrustDefault();
    var archive = Path.Combine(_root, "game.xapk");
    Directory.CreateDirectory(_root);
    await File.WriteAllBytesAsync(archive, TestPackageBuilder.Xapk(new TestPackage(), [], [("main.obb", "Android/obb/com.global.ztmslg/main.70159.com.global.ztmslg.obb")]));
    var set = await PackageArchiveExtractor.ExtractAsync(archive, Path.Combine(_root, "x"), CancellationToken.None);
    var ctx = Context();
    var states = new List<string>();
    _shell.OnInstall = (_, _) => { states.Add(ctx.Job.State); return new AdbInstallResult(true, null, null, false); };

    await _sut.RunAsync(ctx, set, "APKPure", null, CancellationToken.None);

    states.Should().Equal(InstallStates.Installing);
    _shell.Pushes.Should().ContainSingle().Which.Device.Should().Be("/sdcard/Android/obb/com.global.ztmslg/main.70159.com.global.ztmslg.obb");
    ctx.Job.State.Should().Be(InstallStates.Installed);
  }
}
