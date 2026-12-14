#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Domain.Installs;
using GameBot.Service.Services.GameInstall;
using GameBot.UnitTests.ApkPure;
using GameBot.UnitTests.Packages;
using Xunit;

namespace GameBot.UnitTests.GameInstall;

/// <summary>A catalog offer whose answers the test sets.</summary>
internal sealed class FakeOffer : ICatalogGamepackOffer {
  public OfferedGamepack? Offered { get; set; } = new("puzzles-survival", "1.2");
  public string? Failure { get; set; }
  public Action? OnInstall { get; set; }
  public int Finds;
  public int Installs;

  public Task<OfferedGamepack?> FindAsync(string packageName, CancellationToken ct) {
    Interlocked.Increment(ref Finds);
    return Task.FromResult(Offered);
  }

  public Task<string?> InstallAsync(OfferedGamepack gamepack, CancellationToken ct) {
    Interlocked.Increment(ref Installs);
    OnInstall?.Invoke();
    return Task.FromResult(Failure);
  }
}

public sealed class CatalogGamepackOfferTests : IDisposable {
  private const string Pkg = "com.global.ztmslg";
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-offer-" + Guid.NewGuid().ToString("N"));
  private readonly FileInstallJobStore _jobs;
  private readonly FileTrustedGameCertificateStore _trust;
  private readonly FakeShell _shell = new("emulator-5554");
  private readonly FakeApkPureHandler _http = new();
  private readonly FakeOffer _offer = new();
  private readonly ApkPureInstaller _sut;

  public CatalogGamepackOfferTests() {
    _jobs = new FileInstallJobStore(_root);
    _trust = new FileTrustedGameCertificateStore(_root);
    _sut = new ApkPureInstaller(new FakeHttpClientFactory(_http), new PackageVerifyAndInstall(new CertificateTrustEvaluator(_trust)), _trust, _offer);
    _http.Answer = ApkPureTestAnswers.Answer(("APK", ApkPureTestAnswers.Address()));
    _http.File = TestPackageBuilder.Apk(new TestPackage());
    // "Get the gamepack first" installs the gamepack: it gives the trusted fingerprint.
    _offer.OnInstall = Trust;
  }

  public void Dispose() {
    _http.Dispose();
    if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
  }

  private void Trust() => _trust.ReplaceForGamepack("puzzles-survival", [new TrustedGameCertificate {
    PackageName = Pkg, Sha256 = TestPackageBuilder.DefaultSha256, GamepackName = "puzzles-survival", GamepackVersion = "1.2", Origin = TrustedCertificateOrigins.Catalog
  }]);

  private InstallJobContext Context() {
    var job = new InstallJob {
      Id = "job-" + Guid.NewGuid().ToString("N")[..8], RunId = "run-1", GameId = "game-1", GameName = "Puzzles",
      PackageName = Pkg, DeviceSerial = _shell.DeviceSerial, SourceType = InstallSourceTypes.ApkPure, State = InstallStates.Checking
    };
    _jobs.SaveJob(job);
    return new InstallJobContext(job, _shell, _jobs, new InstallRunShared(), Path.Combine(_root, "installs", "tmp", job.Id), TimeProvider.System);
  }

  private static async Task WaitForState(InstallJobContext ctx, string state) {
    for (var i = 0; i < 200 && ctx.Job.State != state; i++) await Task.Delay(20);
    ctx.Job.State.Should().Be(state);
  }

  [Fact]
  public async Task NoTrustedEntryAndACatalogGamepackWaitsAndGetGamepackInstallsItFirst() {
    var ctx = Context();

    var run = _sut.RunAsync(ctx, CancellationToken.None);
    await WaitForState(ctx, InstallStates.AwaitingGamepackDecision);
    ctx.Job.OfferedGamepack.Should().Be(new OfferedGamepack("puzzles-survival", "1.2"));
    _http.Requests.Should().BeEmpty();

    ctx.TryCompleteDecision(InstallStates.AwaitingGamepackDecision, new InstallDecision(true, null)).Should().BeTrue();
    await run;

    _offer.Installs.Should().Be(1);
    ctx.Job.State.Should().Be(InstallStates.Installed);
    ctx.Job.CertificateCheck!.Result.Should().Be(CertificateCheckResults.Agrees);
    ctx.Run.GamepackDecision.Should().BeTrue();
  }

  [Fact]
  public async Task ContinueWithoutItGoesOnToTheDownload() {
    var ctx = Context();

    var run = _sut.RunAsync(ctx, CancellationToken.None);
    await WaitForState(ctx, InstallStates.AwaitingGamepackDecision);
    ctx.TryCompleteDecision(InstallStates.AwaitingGamepackDecision, new InstallDecision(false, null));
    await WaitForState(ctx, InstallStates.AwaitingRiskDecision);

    _offer.Installs.Should().Be(0);
    ctx.Job.CertificateCheck!.Result.Should().Be(CertificateCheckResults.NoTrustedFingerprint);
    ctx.TryCompleteDecision(InstallStates.AwaitingRiskDecision, new InstallDecision(true, null));
    await run;
  }

  [Fact]
  public async Task ATrustedEntryGivesNoOffer() {
    Trust();

    await _sut.RunAsync(Context(), CancellationToken.None);

    _offer.Finds.Should().Be(0);
  }

  [Fact]
  public async Task NoCatalogMatchGivesNoOffer() {
    _offer.Offered = null;
    var ctx = Context();

    var run = _sut.RunAsync(ctx, CancellationToken.None);
    await WaitForState(ctx, InstallStates.AwaitingRiskDecision);

    _offer.Finds.Should().Be(1);
    ctx.TryCompleteDecision(InstallStates.AwaitingRiskDecision, new InstallDecision(true, null));
    await run;
  }

  [Fact]
  public async Task AFailedGamepackInstallEndsTheJob() {
    _offer.Failure = "The catalog gave the error unreachable.";
    _offer.OnInstall = null;
    var ctx = Context();

    var run = _sut.RunAsync(ctx, CancellationToken.None);
    await WaitForState(ctx, InstallStates.AwaitingGamepackDecision);
    ctx.TryCompleteDecision(InstallStates.AwaitingGamepackDecision, new InstallDecision(true, null));

    var error = (await run.Invoking(t => t).Should().ThrowAsync<InstallJobFailedException>()).Which;
    error.ErrorCode.Should().Be(InstallErrorCodes.GamepackInstallFailed);
    error.Details.Should().Contain("unreachable");
  }

  [Fact]
  public async Task NoAnswerInTheLimitCancelsTheJob() {
    _sut.GamepackDecisionLimit = TimeSpan.FromMilliseconds(200);

    var act = () => _sut.RunAsync(Context(), CancellationToken.None);

    var error = (await act.Should().ThrowAsync<InstallJobFailedException>()).Which;
    error.ErrorCode.Should().Be(InstallErrorCodes.GamepackDecisionTimedOut);
    error.EndState.Should().Be(InstallStates.Cancelled);
    _http.Requests.Should().BeEmpty();
  }
}
