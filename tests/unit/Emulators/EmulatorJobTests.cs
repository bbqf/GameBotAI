#pragma warning disable CA2007, CA2000
using FluentAssertions;
using GameBot.Domain.Emulators;
using GameBot.Domain.Games;
using GameBot.Domain.Queues;
using GameBot.Service.Services.Emulators;
using Xunit;

namespace GameBot.UnitTests.Emulators;

/// <summary>Feature 234 (FR-014 to FR-022, SC-004): create, copy, delete, apply and the job worker.</summary>
public sealed class EmulatorJobTests : IDisposable {
  private readonly EmulatorTestKit _kit = new();

  public EmulatorJobTests() {
    _kit.Games.Add(new GameArtifact { Id = "pns", Name = "PNS", PackageName = "com.example.pns" });
    _kit.Declarations.Packages.Add("com.example.pns");
  }

  public void Dispose() => _kit.Dispose();

  private async Task<EmulatorJob> RunAsync(EmulatorJob job) {
    _kit.Jobs.Save(job);
    await _kit.Worker().ProcessAsync(job.Id, CancellationToken.None);
    return _kit.Jobs.Find(job.Id)!;
  }

  private static EmulatorJob New(string kind, Func<EmulatorJob, EmulatorJob>? change = null) {
    var job = new EmulatorJob { Id = Guid.NewGuid().ToString("N"), Kind = kind, RequestedAtUtc = DateTimeOffset.UtcNow };
    return change is null ? job : change(job);
  }

  [Fact]
  public async Task CreateMakesTheInstanceAndAppliesTheRecommendedSettings() {
    var job = await RunAsync(New(EmulatorJobKinds.Create, j => j with { InstanceName = "Farm-3", ApplyRecommended = true }));
    job.State.Should().Be(EmulatorJobStates.Done);
    var instance = _kit.Provider.Instances.Single();
    instance.Name.Should().Be("Farm-3");
    instance.Settings.MemoryMb.Should().Be(4096);
    job.InstanceIndex.Should().Be(instance.Index);
  }

  [Fact]
  public async Task CreateWithoutRecommendedKeepsTheSettingsOfTheTool() {
    var job = await RunAsync(New(EmulatorJobKinds.Create, j => j with { InstanceName = "Farm-3", ApplyRecommended = false }));
    job.State.Should().Be(EmulatorJobStates.Done);
    _kit.Provider.Instances.Single().Settings.MemoryMb.Should().Be(2048);
  }

  [Fact]
  public async Task AFailedCreateKeepsTheErrorAndCanBeRetried() {
    _kit.Provider.CreateFails = true;
    var job = await RunAsync(New(EmulatorJobKinds.Create, j => j with { InstanceName = "Farm-3" }));
    job.State.Should().Be(EmulatorJobStates.Failed);
    job.ErrorCode.Should().Be(EmulatorErrorCodes.CommandFailed);
    _kit.Notifier.System.Should().ContainSingle();
    _kit.Provider.CreateFails = false;
    var retry = _kit.Service().RetryJob(job.Id, null);
    retry.Error.Should().BeNull();
    retry.Value!.Id.Should().NotBe(job.Id);
    _kit.Queue.Ids.Should().Contain(retry.Value.Id);
    await _kit.Worker().ProcessAsync(retry.Value.Id, CancellationToken.None);
    _kit.Jobs.Find(retry.Value.Id)!.State.Should().Be(EmulatorJobStates.Done);
  }

  [Fact]
  public async Task CopyMakesAnInstanceWithANewIdentity() {
    _kit.Provider.Add(0, "Monday", settings: RecommendedSettings.Defaults with { MemoryMb = 1024 });
    var job = await RunAsync(New(EmulatorJobKinds.Copy, j => j with { InstanceName = "Copy", SourceIndex = 0, ApplyRecommended = false }));
    job.State.Should().Be(EmulatorJobStates.Done);
    _kit.Provider.Calls.Should().Contain("copy Copy from 0").And.Contain("identity 1");
    _kit.Provider.Instances.Single(i => i.Name == "Copy").Settings.MemoryMb.Should().Be(1024);
  }

  [Fact]
  public async Task ACopyOfARunningSourceFails() {
    _kit.Provider.Add(0, "Monday", running: true);
    var job = await RunAsync(New(EmulatorJobKinds.Copy, j => j with { InstanceName = "Copy", SourceIndex = 0 }));
    job.State.Should().Be(EmulatorJobStates.Failed);
    job.ErrorCode.Should().Be(EmulatorErrorCodes.SourceRunning);
    _kit.Provider.Instances.Should().ContainSingle();
  }

  [Fact]
  public async Task DeleteMakesABackupThenStopsAndRemoves() {
    _kit.Provider.Add(2, "Farm-1", running: true);
    _kit.Backups.Installed["pns"] = true;
    var job = await RunAsync(New(EmulatorJobKinds.Delete, j => j with { InstanceIndex = 2, InstanceName = "Farm-1" }));
    job.State.Should().Be(EmulatorJobStates.Done);
    job.BackupResult.Should().Be(EmulatorBackupResults.Made);
    job.BackupIds.Should().ContainSingle();
    _kit.Backups.Started.Single().Name.Should().StartWith("Before delete Farm-1 ");
    _kit.Provider.Instances.Should().BeEmpty();
  }

  [Fact]
  public async Task AFailedBackupStopsTheDelete() {
    _kit.Provider.Add(2, "Farm-1", running: true);
    _kit.Backups.Installed["pns"] = true;
    _kit.Backups.FailMessage = "No root.";
    var job = await RunAsync(New(EmulatorJobKinds.Delete, j => j with { InstanceIndex = 2, InstanceName = "Farm-1" }));
    job.State.Should().Be(EmulatorJobStates.Failed);
    job.ErrorCode.Should().Be(EmulatorErrorCodes.BackupFailed);
    job.BackupResult.Should().Be(EmulatorBackupResults.Failed);
    _kit.Provider.Instances.Should().ContainSingle();
    _kit.Provider.Calls.Should().NotContain("delete 2");
  }

  [Fact]
  public async Task NoGameWithAccountDataGivesNoBackupAndSkipBackupIsNoted() {
    _kit.Provider.Add(2, "Farm-1");
    _kit.Provider.Add(3, "Farm-2");
    _kit.Declarations.Packages.Clear();
    var first = await RunAsync(New(EmulatorJobKinds.Delete, j => j with { InstanceIndex = 2, InstanceName = "Farm-1" }));
    first.BackupResult.Should().Be(EmulatorBackupResults.NoGame);
    first.State.Should().Be(EmulatorJobStates.Done);
    var second = await RunAsync(New(EmulatorJobKinds.Delete, j => j with { InstanceIndex = 3, InstanceName = "Farm-2", SkipBackup = true }));
    second.BackupResult.Should().Be(EmulatorBackupResults.Skipped);
    _kit.Backups.Started.Should().BeEmpty();
  }

  [Fact]
  public async Task AQueueThatUsesTheInstanceStopsTheDeleteAndThePrecheckGivesTheNames() {
    _kit.Provider.Add(2, "Farm-1");
    _kit.Queues.Items.Add(new ExecutionQueue { Id = "q1", Name = "Night", EmulatorSerial = "emulator-5558" });
    var error = (await _kit.Service().StartDeleteAsync("ldplayer:2", true, false, null, CancellationToken.None)).Error!;
    error.Code.Should().Be(EmulatorErrorCodes.UsedByQueues);
    error.Queues!.Select(q => q.Name).Should().Equal("Night");
    var job = await RunAsync(New(EmulatorJobKinds.Delete, j => j with { InstanceIndex = 2, InstanceName = "Farm-1" }));
    job.ErrorCode.Should().Be(EmulatorErrorCodes.UsedByQueues);
    _kit.Provider.Instances.Should().ContainSingle();
  }

  [Fact]
  public async Task DeleteNeedsTheConfirmation() {
    _kit.Provider.Add(2, "Farm-1");
    (await _kit.Service().StartDeleteAsync("ldplayer:2", false, false, null, CancellationToken.None)).Error!.Code.Should().Be(EmulatorErrorCodes.ConfirmationRequired);
    var started = await _kit.Service().StartDeleteAsync("ldplayer:2", true, false, "me", CancellationToken.None);
    started.Value!.State.Should().Be(EmulatorJobStates.Waiting);
    _kit.Queue.Ids.Should().Contain(started.Value.Id);
  }

  [Fact]
  public async Task ApplyRecommendedChangesOnlyTheDifferencesAndSkipsABusyInstance() {
    _kit.Provider.Add(1, "A", settings: RecommendedSettings.Defaults with { MemoryMb = 2048 });
    _kit.Provider.Add(2, "B", settings: RecommendedSettings.Defaults with { MemoryMb = 2048 });
    _kit.Claims.TryClaim("emulator-5558", "q1", "Night");
    var a = await RunAsync(New(EmulatorJobKinds.ApplyRecommended, j => j with { InstanceIndex = 1, InstanceName = "A" }));
    var b = await RunAsync(New(EmulatorJobKinds.ApplyRecommended, j => j with { InstanceIndex = 2, InstanceName = "B" }));
    a.State.Should().Be(EmulatorJobStates.Done);
    _kit.Provider.Instances.Single(i => i.Index == 1).Settings.MemoryMb.Should().Be(4096);
    b.State.Should().Be(EmulatorJobStates.Skipped);
    _kit.Provider.Instances.Single(i => i.Index == 2).Settings.MemoryMb.Should().Be(2048);
  }

  [Fact]
  public async Task ApplyOfARunningInstanceWithoutTheConfirmationFailsAndWithItRestarts() {
    _kit.Provider.Add(1, "A", running: true, settings: RecommendedSettings.Defaults with { MemoryMb = 2048 });
    var refused = await RunAsync(New(EmulatorJobKinds.ApplyRecommended, j => j with { InstanceIndex = 1, InstanceName = "A" }));
    refused.State.Should().Be(EmulatorJobStates.Failed);
    refused.ErrorCode.Should().Be(EmulatorErrorCodes.ConfirmationRequired);
    var done = await RunAsync(New(EmulatorJobKinds.ApplyRecommended, j => j with { InstanceIndex = 1, InstanceName = "A", ConfirmRestart = true }));
    done.State.Should().Be(EmulatorJobStates.Done);
    _kit.Locator.Started.Should().Equal(1);
  }

  [Fact]
  public async Task TheBulkApplyMakesOneJobPerInstanceWithOneBatchId() {
    _kit.Provider.Add(1, "A", settings: RecommendedSettings.Defaults with { MemoryMb = 2048 });
    _kit.Provider.Add(2, "B");
    var result = await _kit.Service().StartApplyRecommendedAsync(["ldplayer:1", "ldplayer:2"], false, null, CancellationToken.None);
    result.Value!.Jobs.Should().HaveCount(2);
    result.Value.BatchId.Should().NotBeNullOrEmpty();
    _kit.Queue.Ids.Should().HaveCount(2);
    (await _kit.Service().StartApplyRecommendedAsync(["ldplayer:9"], false, null, CancellationToken.None)).Error!.Code.Should().Be(EmulatorErrorCodes.InstanceNotFound);
  }

  [Fact]
  public async Task AnUnfinishedJobAtStartIsFailedWithServiceStopped() {
    _kit.Jobs.Save(New(EmulatorJobKinds.Create, j => j with { Id = "r", InstanceName = "x", State = EmulatorJobStates.Running }));
    _kit.Jobs.Save(New(EmulatorJobKinds.Create, j => j with { Id = "w", InstanceName = "y", State = EmulatorJobStates.Waiting }));
    var worker = _kit.Worker();
    worker.RecoverInterrupted().Should().Be(2);
    _kit.Jobs.Find("r")!.State.Should().Be(EmulatorJobStates.Failed);
    _kit.Jobs.Find("w")!.ErrorCode.Should().Be(EmulatorErrorCodes.ServiceStopped);
    await Task.CompletedTask;
  }

  [Fact]
  public async Task DismissHidesAJobAndAnUnknownJobGives404() {
    _kit.Jobs.Save(New(EmulatorJobKinds.Create, j => j with { Id = "f", InstanceName = "x", State = EmulatorJobStates.Failed }));
    _kit.Jobs.Save(New(EmulatorJobKinds.Create, j => j with { Id = "a", InstanceName = "y", State = EmulatorJobStates.Running }));
    var service = _kit.Service();
    service.DismissJob("f").Should().BeNull();
    _kit.Jobs.Find("f")!.Dismissed.Should().BeTrue();
    service.DismissJob("none")!.StatusCode.Should().Be(404);
    await Task.CompletedTask;
  }

  [Fact]
  public async Task CreateValidatesTheNameAndAcceptsAGoodName() {
    _kit.Provider.Add(0, "Monday");
    var service = _kit.Service();
    var bad = await service.StartCreateAsync(new CreateEmulatorRequest { Name = "Mon/day" }, null, CancellationToken.None);
    bad.Error!.Fields!.Should().ContainKey("name");
    (await service.StartCreateAsync(new CreateEmulatorRequest { Name = "monday" }, null, CancellationToken.None)).Error!.Fields!.Should().ContainKey("name");
    var good = await service.StartCreateAsync(new CreateEmulatorRequest { Name = "Farm-3", CopyFromKey = "ldplayer:0" }, null, CancellationToken.None);
    good.Value!.Kind.Should().Be(EmulatorJobKinds.Copy);
    good.Value.SourceIndex.Should().Be(0);
  }
}