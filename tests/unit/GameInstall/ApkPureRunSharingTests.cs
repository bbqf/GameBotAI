#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Domain.Games;
using GameBot.Domain.Installs;
using GameBot.Service.Services.GameInstall;
using GameBot.UnitTests.ApkPure;
using GameBot.UnitTests.Packages;
using Xunit;

namespace GameBot.UnitTests.GameInstall;

/// <summary>Feature 230, research.md R-008a: the jobs of one "Install without Google" run share one download and one answer.</summary>
public sealed class ApkPureRunSharingTests : IDisposable {
  private readonly GameInstallTestKit _kit = new();
  private readonly FakeApkPureHandler _http = new();
  private readonly FakeOffer _offer = new();
  private readonly FileTrustedGameCertificateStore _trust;
  private readonly GameInstallService _service;

  public ApkPureRunSharingTests() {
    _kit.Games.Add(new GameArtifact { Id = "pns", Name = "Puzzles & Survival", PackageName = "com.global.ztmslg" });
    _trust = new FileTrustedGameCertificateStore(_kit.Root);
    _http.Answer = ApkPureTestAnswers.Answer(("APK", ApkPureTestAnswers.Address()));
    _http.File = TestPackageBuilder.Apk(new TestPackage());
    // The offered gamepack has another fingerprint. Thus the risk warning shows after "Get the gamepack first".
    _offer.OnInstall = () => _trust.ReplaceForGamepack("pns", [new TrustedGameCertificate {
      PackageName = "com.global.ztmslg", Sha256 = TestPackageBuilder.Sha256Of(TestPackageBuilder.OtherCertificate),
      GamepackName = "pns", Origin = TrustedCertificateOrigins.Catalog
    }]);
    _kit.Runners.Add(new ApkPureInstaller(new FakeHttpClientFactory(_http), new PackageVerifyAndInstall(new CertificateTrustEvaluator(_trust)), _trust, _offer));
    _service = _kit.Build();
  }

  public void Dispose() {
    _service.Dispose();
    _http.Dispose();
    _kit.Dispose();
  }

  private static StartInstallRequest Request() => new() {
    GameId = "pns", InstanceIndexes = [0, 1, 2], SourceType = InstallSourceTypes.ApkPure
  };

  private string RunFolder(string runId) => Path.Combine(_kit.Root, "installs", "tmp", "run-" + runId);

  private async Task<InstallJob> WaitForJob(string runId, string state) {
    for (var i = 0; i < 300; i++) {
      var job = _kit.Store.ListJobs(10, runId: runId).FirstOrDefault(j => j.State == state);
      if (job is not null) return job;
      await Task.Delay(20);
    }
    throw new TimeoutException("No job reached " + state + ".");
  }

  [Fact]
  public async Task ThreeJobsMakeOneDownloadAndAskOneTime() {
    var runId = (await _service.StartAsync(Request(), null, CancellationToken.None)).Value!.Run.Id;

    var first = await WaitForJob(runId, InstallStates.AwaitingGamepackDecision);
    (await _service.AnswerGamepackOfferAsync(first.Id, true, null, CancellationToken.None)).Error.Should().BeNull();
    var warned = await WaitForJob(runId, InstallStates.AwaitingRiskDecision);
    warned.Id.Should().Be(first.Id);
    Directory.Exists(RunFolder(runId)).Should().BeTrue();
    (await _service.AcceptRiskAsync(warned.Id, "anna", CancellationToken.None)).Error.Should().BeNull();
    await _service.WaitForAllRunsAsync();

    var jobs = _kit.Store.ListJobs(10, runId: runId);
    jobs.Should().HaveCount(3).And.OnlyContain(j => j.State == InstallStates.Installed);
    _http.Downloads.Should().Be(1);
    _offer.Finds.Should().Be(1);
    _offer.Installs.Should().Be(1);
    jobs.Should().OnlyContain(j => j.RiskAcceptance != null && j.RiskAcceptance.FileSha256 == TestPackageBuilder.DefaultSha256);
    jobs.Select(j => j.RiskAcceptance!.AcceptedBy).Should().OnlyContain(a => a == "anna");
    _kit.Store.GetRun(runId)!.RiskAcceptance.Should().NotBeNull();
    Directory.Exists(RunFolder(runId)).Should().BeFalse();
  }

  [Fact]
  public async Task ACancelInTheWarningDeletesTheRunFolder() {
    _offer.Offered = null;
    var runId = (await _service.StartAsync(Request(), null, CancellationToken.None)).Value!.Run.Id;

    await WaitForJob(runId, InstallStates.AwaitingRiskDecision);
    Directory.Exists(RunFolder(runId)).Should().BeTrue();
    (await _service.CancelRunAsync(runId, CancellationToken.None)).Error.Should().BeNull();
    await _service.WaitForAllRunsAsync();

    _kit.Store.ListJobs(10, runId: runId).Should().OnlyContain(j => j.State == InstallStates.Cancelled);
    Directory.Exists(RunFolder(runId)).Should().BeFalse();
    _http.Downloads.Should().Be(1);
  }
}
