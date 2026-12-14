#pragma warning disable CA2007, CA2000, CA1849
using System.Net;
using FluentAssertions;
using GameBot.Domain.Installs;
using GameBot.Service.Services.GameInstall;
using GameBot.UnitTests.ApkPure;
using GameBot.UnitTests.Packages;
using Xunit;

namespace GameBot.UnitTests.GameInstall;

public sealed class SavedSourceInstallerTests : IDisposable {
  private const string Pkg = "com.global.ztmslg";
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-saved-" + Guid.NewGuid().ToString("N"));
  private readonly FileInstallJobStore _jobs;
  private readonly FileTrustedGameCertificateStore _trust;
  private readonly FileInstallSourceRepository _sources;
  private readonly FakeShell _shell = new("emulator-5554");
  private readonly FakeSiteHandler _site = new();
  private readonly SavedSourceInstaller _sut;
  private InstallSource _source = null!;

  public SavedSourceInstallerTests() {
    _jobs = new FileInstallJobStore(_root);
    _trust = new FileTrustedGameCertificateStore(_root);
    _sources = new FileInstallSourceRepository(_root);
    _site.File = TestPackageBuilder.Apk(new TestPackage());
    _sut = new SavedSourceInstaller(new FakeHttpClientFactory(_site), _sources, new PackageVerifyAndInstall(new CertificateTrustEvaluator(_trust)));
    Save(TestPackageBuilder.DefaultSha256);
  }

  public void Dispose() {
    _site.Dispose();
    if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
  }

  private void Save(string? sha) {
    if (_source is not null) _sources.Delete(_source.Id);
    _source = _sources.Add(new InstallSourceInput("Mirror", "https://files.example.org/game.apk", Pkg, sha)).Source!;
  }

  private InstallJobContext Context() {
    var job = new InstallJob {
      Id = "job-" + Guid.NewGuid().ToString("N")[..8], RunId = "run-1", GameId = "game-1", GameName = "Puzzles",
      PackageName = Pkg, DeviceSerial = _shell.DeviceSerial, SourceType = InstallSourceTypes.SavedSource, State = InstallStates.Checking, SavedSourceId = _source.Id
    };
    _jobs.SaveJob(job);
    return new InstallJobContext(job, _shell, _jobs, new InstallRunShared(), Path.Combine(_root, "installs", "tmp", job.Id), TimeProvider.System);
  }

  private async Task<InstallJobFailedException> Fails() {
    var act = () => _sut.RunAsync(Context(), CancellationToken.None);
    return (await act.Should().ThrowAsync<InstallJobFailedException>()).Which;
  }

  [Fact]
  public async Task DownloadsOnlyTheSavedAddressAndTrustsTheFingerprintOfTheSource() {
    var ctx = Context();

    await _sut.RunAsync(ctx, CancellationToken.None);

    _site.Requests.Should().Equal(new Uri("https://files.example.org/game.apk"));
    ctx.Job.State.Should().Be(InstallStates.Installed);
    var check = ctx.Job.CertificateCheck!;
    check.Result.Should().Be(CertificateCheckResults.Agrees);
    check.SourceLabel.Should().Be("Saved source: Mirror");
    check.Trusted.Should().ContainSingle(t => t.Origin == "savedSource");
  }

  [Theory]
  [InlineData(HttpStatusCode.Forbidden, "403")]
  [InlineData(HttpStatusCode.ServiceUnavailable, "503")]
  [InlineData(HttpStatusCode.Found, "302")]
  public async Task ARefusalGivesDownloadRefusedWithTheCode(HttpStatusCode status, string code) {
    _site.Status = status;

    var error = await Fails();

    error.ErrorCode.Should().Be(InstallErrorCodes.DownloadRefused);
    error.Details.Should().Contain(code);
  }

  [Fact]
  public async Task AWebPageGivesDownloadRefused() {
    _site.Type = "text/html";

    (await Fails()).ErrorCode.Should().Be(InstallErrorCodes.DownloadRefused);
  }

  [Theory]
  [InlineData("http://files.example.org/game.apk")]
  [InlineData("https://other.example.org/game.apk")]
  public async Task AMoveToAnotherAddressIsRefused(string final) {
    _site.FinalAddress = new Uri(final);

    (await Fails()).ErrorCode.Should().Be(InstallErrorCodes.DownloadRefused);
    _shell.Installs.Should().BeEmpty();
  }

  [Fact]
  public async Task WithNoFingerprintOnTheSourceTheWarningShows() {
    Save(null);
    var ctx = Context();

    var run = _sut.RunAsync(ctx, CancellationToken.None);
    for (var i = 0; i < 200 && ctx.Job.State != InstallStates.AwaitingRiskDecision; i++) await Task.Delay(20);

    ctx.Job.State.Should().Be(InstallStates.AwaitingRiskDecision);
    ctx.TryCompleteDecision(InstallStates.AwaitingRiskDecision, new InstallDecision(false, null));
    await run.Invoking(t => t).Should().ThrowAsync<OperationCanceledException>();
  }

  [Fact]
  public async Task AMissingSourceIsRefusedBeforeTheStart() {
    var error = await ((IInstallSourceRunner)_sut).ValidateRequestAsync(new StartInstallRequest { SavedSourceId = "none" }, CancellationToken.None);

    error!.Code.Should().Be(InstallErrorCodes.SavedSourceMissing);
    error.StatusCode.Should().Be(404);
  }
}
