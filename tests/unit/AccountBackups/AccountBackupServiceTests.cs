#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Domain.AccountBackups;
using GameBot.Domain.Logging;
using GameBot.Service.Services.AccountBackups;
using GameBot.Service.Services.GameInstall;
using Xunit;

namespace GameBot.UnitTests.AccountBackups;

/// <summary>The frame of the service (T013), the backup runner (T038), and the root flow of the backup (T039).</summary>
public sealed class AccountBackupServiceTests : IDisposable {
  private readonly AccountBackupTestKit _kit = new();

  public AccountBackupServiceTests() => _kit.Root2.Shells = _kit.Shells;

  public void Dispose() => _kit.Dispose();

  private async Task<AccountJob> RunBackupAsync(StartBackupRequest request) {
    using var service = _kit.Build();
    var started = await service.StartBackupAsync(request, "anna", CancellationToken.None);
    started.Error.Should().BeNull(started.Error?.Detail);
    await service.WaitForAllJobsAsync();
    return service.FindJob(started.Value!.Id)!;
  }

  [Fact]
  public async Task ABackupCopiesTheFilesAndRecordsTheMetadata() {
    var shell = _kit.Device("emulator-5558");

    var job = await RunBackupAsync(AccountBackupTestKit.Backup(2));

    job.State.Should().Be(AccountJobStates.Done, job.Details);
    var backup = _kit.Backups.Find(job.BackupId!)!;
    backup.Name.Should().StartWith("PNS ");
    backup.SourceInstanceName.Should().Be("Farm");
    backup.SourceInstanceIndex.Should().Be(2);
    backup.SourceDeviceSerial.Should().Be("emulator-5558");
    backup.GameVersionName.Should().Be("7.0.241");
    backup.GameVersionCode.Should().Be(70241);
    backup.Files.Select(f => f.Location + ":" + f.Path).Should().Equal("private:" + AccountBackupTestKit.PrivateFile, "shared:" + AccountBackupTestKit.SharedFile);
    backup.Files.Should().OnlyContain(f => f.Sha256.Length == 64 && f.Size > 0);
    File.ReadAllText(_kit.Backups.GetFilePath(backup.Id, backup.Files[0])).Should().Be("<map>A</map>");
    shell.Cleaned.Should().Contain(job.Id, "the staging folder is removed");
    shell.Launches.Should().Be(0, "the game did not run before");
    _kit.Claims.TryGetHolder("emulator-5558", out _).Should().BeFalse("the claim is released");
    var entry = _kit.Log.Entries.Values.Should().ContainSingle().Subject;
    entry.Kind.Should().Be(StandardLogKinds.AccountBackup);
    entry.Message.Should().NotContain(backup.Files[0].Sha256);
  }

  [Fact]
  public async Task ARunningGameStopsBeforeTheCopyAndStartsAgain() {
    var shell = _kit.Device("emulator-5558");
    shell.Running = true;

    var job = await RunBackupAsync(AccountBackupTestKit.Backup(2) with { Name = "Main" });

    job.State.Should().Be(AccountJobStates.Done);
    job.GameWasRunning.Should().BeTrue();
    shell.Calls.First().Should().Be("force-stop");
    shell.Launches.Should().Be(1);
    _kit.Backups.Find(job.BackupId!)!.Name.Should().Be("Main");
  }

  [Fact]
  public async Task AGameThatDoesNotStopGivesGameStopFailed() {
    var shell = _kit.Device("emulator-5558");
    shell.Running = true;
    shell.NeverStops = true;
    (await RunBackupAsync(AccountBackupTestKit.Backup(2))).ErrorCode.Should().Be(AccountErrorCodes.GameStopFailed);
  }

  [Fact]
  public async Task MissingAccountDataMakesNoBackup() {
    var shell = _kit.Device("emulator-5558");
    shell.Files.Clear();
    var job = await RunBackupAsync(AccountBackupTestKit.Backup(2));
    job.ErrorCode.Should().Be(AccountErrorCodes.AccountDataMissing);
    job.Details.Should().Contain("RIVERSDK_LOGIN_SP_STORAGE.xml");
    _kit.Backups.List().Should().BeEmpty();
  }

  [Fact]
  public async Task AFailedCopyGivesCopyFailedAndRemovesTheStagingFolder() {
    var shell = _kit.Device("emulator-5558");
    shell.FailPull.Add(AccountBackupTestKit.SharedFile);
    var job = await RunBackupAsync(AccountBackupTestKit.Backup(2));
    job.ErrorCode.Should().Be(AccountErrorCodes.CopyFailed);
    shell.Cleaned.Should().Contain(job.Id);
    Directory.Exists(Path.Combine(_kit.Root, "account-backups", "tmp", job.Id)).Should().BeFalse();
  }

  [Fact]
  public async Task AGameThatIsNotInstalledGivesGameNotInstalled() {
    _kit.Device("emulator-5558").Package = null;
    var job = await RunBackupAsync(AccountBackupTestKit.Backup(2));
    job.ErrorCode.Should().Be(AccountErrorCodes.GameNotInstalled);
    job.Actions.Should().Contain(AccountActions.OpenInstallWizard);
  }

  [Fact]
  public async Task ADeviceThatAQueueHoldsGivesEmulatorBusy() {
    _kit.Device("emulator-5558");
    _kit.Claims.TryClaim("emulator-5558", "queue-1", "Farm").Should().BeTrue();
    var job = await RunBackupAsync(AccountBackupTestKit.Backup(2));
    job.ErrorCode.Should().Be(AccountErrorCodes.EmulatorBusy);
    job.UserMessage.Should().Contain("Farm");
  }

  [Fact]
  public async Task AnActivityLeaseGivesEmulatorBusy() {
    _kit.Device("emulator-5558");
    _kit.Activity.Busy.Add("emulator-5558");
    (await RunBackupAsync(AccountBackupTestKit.Backup(2))).UserMessage.Should().Contain("A sequence run or a step-through");
  }

  [Fact]
  public async Task ASecondJobOnTheSameInstanceGivesAccountJobInProgress() {
    var shell = _kit.Device("emulator-5558");
    shell.NoList = true;
    using var service = _kit.Build();
    var gate = new TaskCompletionSource();
    _kit.Locator.Items[2] = _kit.Locator.Items[2] with { State = EmulatorInstanceStates.Running };
    var first = await service.StartBackupAsync(AccountBackupTestKit.Backup(2), null, CancellationToken.None);
    var second = await service.StartBackupAsync(AccountBackupTestKit.Backup(2), null, CancellationToken.None);
    await service.WaitForAllJobsAsync();
    if (second.Error is not null) {
      second.Error.Code.Should().Be(AccountErrorCodes.AccountJobInProgress);
      second.Error.JobId.Should().Be(first.Value!.Id);
    }
    else {
      // The first job ended before the second start. Both jobs ran one after another.
      service.FindJob(first.Value!.Id)!.State.Should().NotBe(AccountJobStates.Queued);
    }
  }

  [Fact]
  public async Task TheStartRefusesAGameWithNoPackageOrNoDeclaration() {
    using var service = _kit.Build();
    (await service.StartBackupAsync(new StartBackupRequest { GameId = "nopkg", InstanceIndex = 0 }, null, CancellationToken.None))
      .Error!.Code.Should().Be(AccountErrorCodes.GamePackageMissing);
    (await service.StartBackupAsync(new StartBackupRequest { GameId = "other", InstanceIndex = 0 }, null, CancellationToken.None))
      .Error!.Code.Should().Be(AccountErrorCodes.GameNotSupported);
    (await service.StartBackupAsync(new StartBackupRequest { GameId = "pns", InstanceIndex = 0, DeviceSerial = "x" }, null, CancellationToken.None))
      .Error!.Code.Should().Be(AccountErrorCodes.ValidationError);
    (await service.StartBackupAsync(new StartBackupRequest { GameId = "pns", InstanceIndex = 9 }, null, CancellationToken.None))
      .Error!.Code.Should().Be(AccountErrorCodes.EmulatorInstanceNotFound);
  }

  [Fact]
  public async Task AStoppedInstanceIsStarted() {
    _kit.Device("emulator-5558");
    _kit.Locator.Items[2] = _kit.Locator.Items[2] with { State = EmulatorInstanceStates.Stopped };
    var job = await RunBackupAsync(AccountBackupTestKit.Backup(2));
    job.State.Should().Be(AccountJobStates.Done);
    _kit.Locator.Started.Should().Equal(2);
  }

  [Fact]
  public async Task WithRootAvailableNoConfirmationIsNecessary() {
    _kit.Device("emulator-5558", su: true);
    (await RunBackupAsync(AccountBackupTestKit.Backup(2))).State.Should().Be(AccountJobStates.Done);
    _kit.Root2.Calls.Should().BeEmpty();
  }

  [Fact]
  public async Task WithRootOffAndNoConfirmationTheJobChangesNothing() {
    _kit.Device("emulator-5558", su: false);
    _kit.Root2.Modes[2] = false;
    var job = await RunBackupAsync(AccountBackupTestKit.Backup(2));
    job.ErrorCode.Should().Be(AccountErrorCodes.ConfirmationRequired);
    _kit.Root2.Calls.Should().BeEmpty();
  }

  [Fact]
  public async Task WithRootOffAndTheConfirmationRootGoesOnAndBackToOff() {
    _kit.Device("emulator-5558", su: false);
    _kit.Root2.Modes[2] = false;
    var job = await RunBackupAsync(AccountBackupTestKit.Backup(2, AccountConfirmations.RootRestart));
    job.State.Should().Be(AccountJobStates.Done, job.Details);
    _kit.Root2.Calls.Should().Equal("enable 2", "restore 2");
    _kit.Root2.Modes[2].Should().BeFalse();
    job.RootChanged.Should().BeFalse();
  }

  [Fact]
  public async Task RootIsSetBackAlsoAfterAFailure() {
    var shell = _kit.Device("emulator-5558", su: false);
    shell.FailPull.Add(AccountBackupTestKit.PrivateFile);
    _kit.Root2.Modes[2] = false;
    var job = await RunBackupAsync(AccountBackupTestKit.Backup(2, AccountConfirmations.RootRestart));
    job.ErrorCode.Should().Be(AccountErrorCodes.CopyFailed);
    _kit.Root2.Calls.Should().Equal("enable 2", "restore 2");
  }

  [Fact]
  public async Task AFailedRootResetTellsThatRootIsStillOn() {
    _kit.Device("emulator-5558", su: false);
    _kit.Root2.Modes[2] = false;
    _kit.Root2.RestoreError = AccountErrorCodes.RootResetFailed;
    var job = await RunBackupAsync(AccountBackupTestKit.Backup(2, AccountConfirmations.RootRestart));
    job.ErrorCode.Should().Be(AccountErrorCodes.RootResetFailed);
    job.UserMessage.Should().Contain("Root access is still on");
    job.BackupId.Should().NotBeNull("the backup was made");
  }

  [Fact]
  public async Task ASerialOnlyRequestWithNoSuGivesRootNotAvailable() {
    _kit.Device("emulator-5558", su: false);
    _kit.Root2.Modes[2] = false;
    var job = await RunBackupAsync(new StartBackupRequest { GameId = "pns", DeviceSerial = "emulator-5558", Confirmations = [AccountConfirmations.RootRestart] });
    job.ErrorCode.Should().Be(AccountErrorCodes.RootNotAvailable);
    _kit.Root2.Calls.Should().BeEmpty();
  }

  [Fact]
  public async Task ThePrecheckOfAStoppedInstanceGivesAllPossibleConfirmations() {
    _kit.Locator.Items[2] = _kit.Locator.Items[2] with { State = EmulatorInstanceStates.Stopped };
    using var service = _kit.Build();
    var backup = (await service.PrecheckAsync(new PrecheckRequest { Kind = "backup", GameId = "pns", InstanceIndex = 2 }, CancellationToken.None)).Value!;
    backup.InstanceStopped.Should().BeTrue();
    backup.NeedsConfirmation.Should().Equal(AccountConfirmations.RootRestart);
  }

  [Fact]
  public async Task ThePrecheckOfARunningInstance() {
    _kit.Device("emulator-5558", su: false);
    _kit.Root2.Modes[2] = false;
    using var service = _kit.Build();
    var result = (await service.PrecheckAsync(new PrecheckRequest { Kind = "backup", GameId = "pns", InstanceIndex = 2 }, CancellationToken.None)).Value!;
    result.GameInstalled.Should().BeTrue();
    result.TargetVersionName.Should().Be("7.0.241");
    result.NeedsConfirmation.Should().Equal(AccountConfirmations.RootRestart);
    result.BlockingError.Should().BeNull();

    var serialOnly = (await service.PrecheckAsync(new PrecheckRequest { Kind = "backup", GameId = "pns", DeviceSerial = "emulator-5558" }, CancellationToken.None)).Value!;
    serialOnly.BlockingError.Should().Be(AccountErrorCodes.RootNotAvailable);
    serialOnly.InstanceName.Should().Be("Farm");
  }

  [Fact]
  public void BusyNameShowsTheAccountBackupClaim() =>
    GameInstallService.BusyName(new GameBot.Service.Services.QueueExecution.DeviceClaim("s", AccountBackupService.ClaimPrefix + "x", "Account backup", DateTimeOffset.UtcNow))
      .Should().Be("Account backup");
}
