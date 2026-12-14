#pragma warning disable CA2007, CA2000, CA1849 // test code: no ConfigureAwait; the test kit disposes the data folder
using FluentAssertions;
using GameBot.Domain.Installs;
using GameBot.Domain.Logging;
using GameBot.Service.Services.GameInstall;
using Xunit;

namespace GameBot.UnitTests.GameInstall;

public sealed class GameInstallServiceTests : IDisposable {
  private readonly GameInstallTestKit _kit = new();
  private readonly FakeRunner _runner = new();

  public GameInstallServiceTests() => _kit.Runners.Add(_runner);

  public void Dispose() => _kit.Dispose();

  private async Task<(GameInstallService Service, InstallRunView View)> StartAndWaitAsync(StartInstallRequest request) {
    var service = _kit.Build();
    var result = await service.StartAsync(request, "anna", CancellationToken.None);
    result.Error.Should().BeNull();
    await service.WaitForAllRunsAsync();
    return (service, service.GetRun(result.Value!.Run.Id)!);
  }

  [Fact]
  public async Task StartGivesARunWithQueuedJobs() {
    var service = _kit.Build();
    _runner.Behavior = async (ctx, ct) => {
      await Task.Delay(50, ct);
      ctx.Succeed(InstallStates.Installed, "1", 1);
    };

    var result = await service.StartAsync(GameInstallTestKit.Request(0, 1), "anna", CancellationToken.None);

    var view = result.Value!;
    view.Jobs.Should().HaveCount(2);
    view.Jobs.Should().OnlyContain(j => j.State == InstallStates.Queued && j.StartedBy == "anna" && j.PackageName == "com.example.game");
    view.Jobs.Select(j => j.DeviceSerial).Should().Equal("emulator-5554", "emulator-5556");
    view.Run.JobIds.Should().HaveCount(2);
    await service.WaitForAllRunsAsync();
  }

  [Fact]
  public async Task ASecondRunOnASerialWithAnActiveRunGivesInstallInProgress() {
    var service = _kit.Build();
    var gate = new TaskCompletionSource();
    _runner.Behavior = async (ctx, ct) => {
      await gate.Task.WaitAsync(ct);
      ctx.Succeed(InstallStates.Installed, "1", 1);
    };
    var first = await service.StartAsync(GameInstallTestKit.Request(0), null, CancellationToken.None);

    var second = await service.StartAsync(GameInstallTestKit.Request(1, 0), null, CancellationToken.None);

    second.Error!.Code.Should().Be(InstallErrorCodes.InstallInProgress);
    second.Error.StatusCode.Should().Be(409);
    second.Error.RunId.Should().Be(first.Value!.Run.Id);
    gate.SetResult();
    await service.WaitForAllRunsAsync();
  }

  [Fact]
  public async Task ADeviceThatAQueueHoldsFailsOnlyItsJob() {
    _kit.Claims.TryClaim("emulator-5554", "queue-1", "Farm").Should().BeTrue();

    var (_, view) = await StartAndWaitAsync(GameInstallTestKit.Request(0, 1));

    var busy = view.Jobs[0];
    busy.State.Should().Be(InstallStates.Failed);
    busy.ErrorCode.Should().Be(InstallErrorCodes.EmulatorBusy);
    busy.UserMessage.Should().Contain("Farm");
    view.Jobs[1].State.Should().Be(InstallStates.Installed);
    _runner.Ran.Should().Equal("emulator-5556");
    _kit.Claims.TryGetHolder("emulator-5554", out var holder).Should().BeTrue();
    holder.QueueId.Should().Be("queue-1", "the install does not take or release the claim of the queue");
  }

  [Fact]
  public async Task ASessionWithAnActivityLeaseFailsItsJob() {
    _kit.Activity.Busy.Add("emulator-5554");

    var (_, view) = await StartAndWaitAsync(GameInstallTestKit.Request(0));

    view.Jobs[0].ErrorCode.Should().Be(InstallErrorCodes.EmulatorBusy);
    _runner.Ran.Should().BeEmpty();
  }

  [Fact]
  public async Task ASuccessfulJobWritesTheInstalledGameRecord() {
    var (_, view) = await StartAndWaitAsync(GameInstallTestKit.Request(0));

    view.Jobs[0].State.Should().Be(InstallStates.Installed);
    var record = _kit.Installed.Find("emulator-5554", "com.example.game")!;
    record.SourceType.Should().Be(InstallSourceTypes.GooglePlay);
    record.VersionCode.Should().Be(70159);
    record.JobId.Should().Be(view.Jobs[0].Id);
  }

  [Fact]
  public async Task AFailedJobWritesNoRecord() {
    _runner.Behavior = (_, _) => throw new InstallJobFailedException(InstallErrorCodes.PlayNotCompatible, "dump");

    var (_, view) = await StartAndWaitAsync(GameInstallTestKit.Request(0));

    var job = view.Jobs[0];
    job.State.Should().Be(InstallStates.Failed);
    job.ErrorCode.Should().Be(InstallErrorCodes.PlayNotCompatible);
    job.Actions.Should().Equal(InstallActions.InstallWithoutGoogle);
    job.Details.Should().Be("dump");
    _kit.Installed.List().Should().BeEmpty();
  }

  [Fact]
  public async Task ADeviceThatIsNotReadyGivesEmulatorNotAvailable() {
    _kit.Shells["emulator-5554"].State = "offline";

    var (_, view) = await StartAndWaitAsync(GameInstallTestKit.Request(0));

    view.Jobs[0].ErrorCode.Should().Be(InstallErrorCodes.EmulatorNotAvailable);
    _runner.Ran.Should().BeEmpty();
  }

  [Fact]
  public async Task AGameWithNoPackageNameGivesGamePackageMissing() {
    var result = await _kit.Build().StartAsync(GameInstallTestKit.Request(0) with { GameId = "game-nopkg" }, null, CancellationToken.None);

    result.Error!.Code.Should().Be(InstallErrorCodes.GamePackageMissing);
    result.Error.StatusCode.Should().Be(409);
  }

  [Fact]
  public async Task AnUnknownGameGivesGameNotFound() {
    var result = await _kit.Build().StartAsync(GameInstallTestKit.Request(0) with { GameId = "nope" }, null, CancellationToken.None);

    result.Error!.Code.Should().Be("game_not_found");
  }

  [Fact]
  public async Task AHostWithNoSupportGivesNotSupported() {
    _kit.Supported = false;

    var result = await _kit.Build().StartAsync(GameInstallTestKit.Request(0), null, CancellationToken.None);

    result.Error!.StatusCode.Should().Be(501);
    result.Error.Code.Should().Be(InstallErrorCodes.NotSupported);
  }

  [Fact]
  public async Task CancelGivesCancelledAndReleasesTheClaim() {
    var service = _kit.Build();
    var started = new TaskCompletionSource();
    _runner.Behavior = async (_, ct) => {
      started.SetResult();
      await Task.Delay(Timeout.Infinite, ct);
    };
    var view = (await service.StartAsync(GameInstallTestKit.Request(0), null, CancellationToken.None)).Value!;
    await started.Task;
    _kit.Claims.TryGetHolder("emulator-5554", out var holder).Should().BeTrue();
    holder.QueueName.Should().Be(GameInstallService.ClaimName);

    var cancel = await service.CancelAsync(view.Jobs[0].Id, CancellationToken.None);
    await service.WaitForAllRunsAsync();

    cancel.Error.Should().BeNull();
    service.Get(view.Jobs[0].Id)!.State.Should().Be(InstallStates.Cancelled);
    _kit.Claims.TryGetHolder("emulator-5554", out _).Should().BeFalse();
    Directory.Exists(Path.Combine(_kit.Root, "installs", "tmp", view.Jobs[0].Id)).Should().BeFalse("the clean-up deletes the temporary folder");
  }

  [Fact]
  public async Task TheClaimIsReleasedAtEachEndState() {
    _runner.Behavior = (_, _) => throw new InstallJobFailedException(InstallErrorCodes.InstallFailed, details: null);

    await StartAndWaitAsync(GameInstallTestKit.Request(0));

    _kit.Claims.TryGetHolder("emulator-5554", out _).Should().BeFalse();
  }

  [Fact]
  public async Task EachEndStateWritesOneInstallLogEntry() {
    _runner.Behavior = (ctx, _) => {
      if (ctx.Job.DeviceSerial == "emulator-5556") throw new InstallJobFailedException(InstallErrorCodes.VersionDowngrade, details: null);
      ctx.Succeed(InstallStates.Installed, "7.0.159", 70159);
      return Task.CompletedTask;
    };

    var (_, view) = await StartAndWaitAsync(GameInstallTestKit.Request(0, 1));

    _kit.Log.Entries.Should().HaveCount(2);
    var ok = _kit.Log.Entries["install-" + view.Jobs[0].Id];
    ok.Kind.Should().Be(StandardLogKinds.Install);
    ok.Result.Should().Be(StandardLogResults.Success);
    ok.Message.Should().Contain("Puzzles").And.Contain("emulator-5554").And.Contain("googlePlay").And.Contain("7.0.159");
    var bad = _kit.Log.Entries["install-" + view.Jobs[1].Id];
    bad.Result.Should().Be(StandardLogResults.Failure);
    bad.Message.Should().Contain("version_downgrade");
  }

  [Fact]
  public void TheLogMessageNamesTheRiskAcceptance() {
    var job = FileInstallJobStoreTests.NewJob("j", InstallStates.Installed) with {
      GameName = "Puzzles",
      InstalledVersionName = "1",
      RiskAcceptance = new RiskAcceptance { AcceptedBy = "anna", CheckResult = CertificateCheckResults.DifferentFingerprint, FileSha256 = "AA", TrustedSha256 = ["BB"] }
    };

    GameInstallService.BuildLogMessage(job).Should().Contain("risk accepted by anna").And.Contain("differentFingerprint").And.Contain("AA").And.Contain("BB");
  }

  [Fact]
  public async Task GetStatusGivesTheFieldsOfTheContract() {
    var service = _kit.Build();
    var shell = _kit.Shells["emulator-5554"];
    shell.Package = new InstalledPackageInfo("7.0.159", 70159, "com.android.vending");
    shell.Account = false;
    _kit.Installed.RecordSuccess(FileInstallJobStoreTests.NewJob("old", InstallStates.Installed) with { SourceType = InstallSourceTypes.ApkPure, EndedAtUtc = DateTimeOffset.UtcNow });

    var status = (await service.GetStatusAsync("game-1", 0, null, CancellationToken.None)).Value!;

    status.InstanceIndex.Should().Be(0);
    status.InstanceName.Should().Be("Monday");
    status.DeviceSerial.Should().Be("emulator-5554");
    status.DeviceState.Should().Be("device");
    status.Installed.Should().BeTrue();
    status.InstalledVersionName.Should().Be("7.0.159");
    status.InstallSource.Should().Be(InstallSourceTypes.ApkPure, "the source comes from the record, not from the installer value");
    status.InstalledAtUtc.Should().NotBeNull();
    status.HasPlayStore.Should().BeTrue();
    status.HasGoogleAccount.Should().BeFalse();
    status.ActiveJobId.Should().BeNull();
  }

  [Fact]
  public async Task GetStatusOfAStoppedInstanceHasNoDeviceFields() {
    _kit.Locator.Items[1] = _kit.Locator.Items[1] with { State = EmulatorInstanceStates.Stopped };

    var status = (await _kit.Build().GetStatusAsync("game-1", 1, null, CancellationToken.None)).Value!;

    status.DeviceState.Should().Be("stopped");
    status.Installed.Should().BeNull();
    status.HasPlayStore.Should().BeNull();
    status.HasGoogleAccount.Should().BeNull();
    status.InstallSource.Should().Be("unknown");
  }

  [Fact]
  public async Task AStoppedInstanceIsStartedFirst() {
    _kit.Locator.Items[1] = _kit.Locator.Items[1] with { State = EmulatorInstanceStates.Stopped };

    var (_, view) = await StartAndWaitAsync(GameInstallTestKit.Request(1));

    _kit.Locator.Started.Should().Equal(1);
    view.Jobs[0].State.Should().Be(InstallStates.Installed);
  }

  [Fact]
  public async Task AStartFailureGivesEmulatorStartFailed() {
    _kit.Locator.Items[1] = _kit.Locator.Items[1] with { State = EmulatorInstanceStates.Stopped };
    _kit.Locator.StartError = (InstallErrorCodes.EmulatorStartFailed, "recovery_timed_out");

    var (_, view) = await StartAndWaitAsync(GameInstallTestKit.Request(1));

    view.Jobs[0].ErrorCode.Should().Be(InstallErrorCodes.EmulatorStartFailed);
    view.Jobs[0].Details.Should().Contain("recovery_timed_out");
    _runner.Ran.Should().BeEmpty();
  }

  [Fact]
  public async Task AnUnknownIndexGivesEmulatorInstanceNotFound() {
    var result = await _kit.Build().StartAsync(GameInstallTestKit.Request(9), null, CancellationToken.None);

    result.Error!.StatusCode.Should().Be(404);
    result.Error.Code.Should().Be("emulator_instance_not_found");
  }

  [Fact]
  public async Task AGivenSerialThatIsNotConnectedGivesEmulatorNotAvailable() {
    _kit.Shells["emulator-5600"].State = "missing";

    var result = await _kit.Build().StartAsync(new StartInstallRequest { GameId = "game-1", DeviceSerials = ["emulator-5600"], SourceType = InstallSourceTypes.GooglePlay }, null, CancellationToken.None);

    result.Error!.Code.Should().Be(InstallErrorCodes.EmulatorNotAvailable);
  }

  [Fact]
  public async Task AcceptRiskCompletesTheWait() {
    var service = _kit.Build();
    _runner.Behavior = async (ctx, ct) => {
      var answer = await ctx.WaitForDecisionAsync(InstallStates.AwaitingRiskDecision, TimeSpan.FromMinutes(30), null, ct);
      answer.Should().NotBeNull();
      ctx.Update(j => j with { RiskAcceptance = new RiskAcceptance { AcceptedBy = answer!.AcceptedBy, CheckResult = "x", FileSha256 = "y" } });
      ctx.Succeed(InstallStates.Installed, "1", 1);
    };
    var view = (await service.StartAsync(GameInstallTestKit.Request(0), null, CancellationToken.None)).Value!;
    var id = view.Jobs[0].Id;
    await WaitForStateAsync(service, id, InstallStates.AwaitingRiskDecision);
    service.Get(id)!.DecisionDeadlineUtc.Should().NotBeNull();

    var wrong = await service.AnswerGamepackOfferAsync(id, true, null, CancellationToken.None);
    var accept = await service.AcceptRiskAsync(id, "anna", CancellationToken.None);
    await service.WaitForAllRunsAsync();

    wrong.Error!.Code.Should().Be("install_not_awaiting_decision");
    accept.Error.Should().BeNull();
    var job = service.Get(id)!;
    job.State.Should().Be(InstallStates.Installed);
    job.RiskAcceptance!.AcceptedBy.Should().Be("anna");
  }

  internal static async Task WaitForStateAsync(GameInstallService service, string id, string state) {
    for (var i = 0; i < 200 && service.Get(id)?.State != state; i++) await Task.Delay(20);
    service.Get(id)!.State.Should().Be(state);
  }
}
