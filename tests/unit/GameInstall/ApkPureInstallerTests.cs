#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Domain.Installs;
using GameBot.Service.Services.GameInstall;
using GameBot.UnitTests.ApkPure;
using GameBot.UnitTests.Packages;
using Xunit;

namespace GameBot.UnitTests.GameInstall;

/// <summary>A job store that records each state text.</summary>
internal sealed class RecordingJobStore(IInstallJobStore inner) : IInstallJobStore {
  public List<string?> Texts { get; } = [];
  public void SaveJob(InstallJob job) {
    lock (Texts) Texts.Add(job.StateText);
    inner.SaveJob(job);
  }
  public InstallJob? GetJob(string id) => inner.GetJob(id);
  public IReadOnlyList<InstallJob> ListJobs(int limit, string? deviceSerial = null, string? gameId = null, string? runId = null) => inner.ListJobs(limit, deviceSerial, gameId, runId);
  public void SaveRun(InstallRun run) => inner.SaveRun(run);
  public InstallRun? GetRun(string id) => inner.GetRun(id);
  public int MarkInterruptedAtStartup(DateTimeOffset nowUtc) => inner.MarkInterruptedAtStartup(nowUtc);
}

public sealed class ApkPureInstallerTests : IDisposable {
  private const string Pkg = "com.global.ztmslg";
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-apkpure-" + Guid.NewGuid().ToString("N"));
  private readonly RecordingJobStore _jobs;
  private readonly FileTrustedGameCertificateStore _trust;
  private readonly FakeShell _shell = new("emulator-5554");
  private readonly FakeApkPureHandler _http = new();
  private readonly ApkPureInstaller _sut;

  public ApkPureInstallerTests() {
    _jobs = new RecordingJobStore(new FileInstallJobStore(_root));
    _trust = new FileTrustedGameCertificateStore(_root);
    _trust.ReplaceForGamepack("puzzles-survival", [new TrustedGameCertificate {
      PackageName = Pkg, Sha256 = TestPackageBuilder.DefaultSha256, GamepackName = "puzzles-survival", Origin = TrustedCertificateOrigins.Catalog
    }]);
    _sut = new ApkPureInstaller(new FakeHttpClientFactory(_http), new PackageVerifyAndInstall(new CertificateTrustEvaluator(_trust)), _trust);
    _http.Answer = ApkPureTestAnswers.Answer(("APK", ApkPureTestAnswers.Address()));
    _http.File = TestPackageBuilder.Apk(new TestPackage());
  }

  public void Dispose() {
    _http.Dispose();
    if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
  }

  internal string TmpRoot => Path.Combine(_root, "installs", "tmp");

  private InstallJobContext Context(InstallRunShared? run = null, string runId = "run-1") {
    var job = new InstallJob {
      Id = "job-" + Guid.NewGuid().ToString("N")[..8], RunId = runId, GameId = "game-1", GameName = "Puzzles",
      PackageName = Pkg, DeviceSerial = _shell.DeviceSerial, SourceType = InstallSourceTypes.ApkPure, State = InstallStates.Checking
    };
    _jobs.SaveJob(job);
    return new InstallJobContext(job, _shell, _jobs, run ?? new InstallRunShared(), Path.Combine(TmpRoot, job.Id), TimeProvider.System);
  }

  private async Task<InstallJobFailedException> Fails() {
    var act = () => _sut.RunAsync(Context(), CancellationToken.None);
    return (await act.Should().ThrowAsync<InstallJobFailedException>()).Which;
  }

  [Fact]
  public async Task SendsTheRequestWithTheFourHeadersAndTheAbiListOfTheEmulator() {
    _shell.Abis = ["x86_64", "arm64-v8a"];

    await _sut.RunAsync(Context(), CancellationToken.None);

    var request = _http.Requests.First();
    request.RequestUri!.AbsoluteUri.Should().Be("https://api.pureapk.com/m/v3/cms/app_version?hl=en-US&package_name=com.global.ztmslg");
    request.Headers.GetValues("x-cv").Should().Equal("3172501");
    request.Headers.GetValues("x-sv").Should().Equal("29");
    request.Headers.GetValues("x-abis").Should().Equal("x86_64,arm64-v8a");
    request.Headers.GetValues("x-gp").Should().Equal("1");
  }

  [Fact]
  public async Task DownloadsToTheRunFolderWithThePercentTextAndInstalls() {
    var ctx = Context();

    await _sut.RunAsync(ctx, CancellationToken.None);

    File.Exists(Path.Combine(TmpRoot, "run-run-1", "download.apk")).Should().BeTrue();
    _jobs.Texts.Should().Contain("Downloading 100%");
    ctx.Run.SharedFileFolder.Should().Be(Path.Combine(TmpRoot, "run-run-1"));
    ctx.Job.State.Should().Be(InstallStates.Installed);
    ctx.Job.DownloadedVersionName.Should().Be("7.0.159");
    _shell.Installs.Should().ContainSingle();
  }

  [Fact]
  public async Task AnHttpErrorGivesDownloadServiceUnavailable() {
    _http.AnswerStatus = System.Net.HttpStatusCode.ServiceUnavailable;

    var error = await Fails();

    error.ErrorCode.Should().Be(InstallErrorCodes.DownloadServiceUnavailable);
    error.Details.Should().Contain("503");
    InstallErrorCodes.Describe(error.ErrorCode, []).Actions.Should().Equal(InstallActions.TryAgain, InstallActions.InstallFromGooglePlay);
  }

  [Fact]
  public async Task NoMatchGivesDownloadServiceUnavailable() {
    _http.Answer = "nothing here"u8.ToArray();

    (await Fails()).ErrorCode.Should().Be(InstallErrorCodes.DownloadServiceUnavailable);
  }

  [Fact]
  public async Task AWebPageGivesDownloadServiceUnavailable() {
    _http.AnswerType = "text/html";

    (await Fails()).ErrorCode.Should().Be(InstallErrorCodes.DownloadServiceUnavailable);
  }

  [Fact]
  public async Task NoConnectionToTheServiceGivesDownloadServiceUnavailable() {
    _http.FailAnswer = true;

    (await Fails()).ErrorCode.Should().Be(InstallErrorCodes.DownloadServiceUnavailable);
  }

  [Fact]
  public async Task AConnectionErrorInTheDownloadGivesDownloadFailed() {
    _http.FailDownload = true;

    (await Fails()).ErrorCode.Should().Be(InstallErrorCodes.DownloadFailed);
  }

  [Fact]
  public async Task ALargeDownloadGivesDownloadTooLarge() {
    _sut.MaxDownloadBytes = 100;

    (await Fails()).ErrorCode.Should().Be(InstallErrorCodes.DownloadTooLarge);
    _shell.Installs.Should().BeEmpty();
  }

  [Fact]
  public async Task AnXapkGoesThroughTheExtractor() {
    _http.Answer = ApkPureTestAnswers.Answer(("XAPK", ApkPureTestAnswers.Address()));
    _http.File = TestPackageBuilder.Xapk(new TestPackage(), ["x86_64"], [("main.obb", "Android/obb/com.global.ztmslg/main.70159.com.global.ztmslg.obb")]);
    var ctx = Context();

    await _sut.RunAsync(ctx, CancellationToken.None);

    ctx.Job.State.Should().Be(InstallStates.Installed);
    _shell.Installs.Single().Files.Should().HaveCount(2);
    _shell.Pushes.Should().ContainSingle();
  }

  [Fact]
  public async Task ADamagedArchiveGivesArchiveUnreadable() {
    _http.Answer = ApkPureTestAnswers.Answer(("XAPK", ApkPureTestAnswers.Address()));
    _http.File = [1, 2, 3, 4];

    (await Fails()).ErrorCode.Should().Be(InstallErrorCodes.ArchiveUnreadable);
  }
}
