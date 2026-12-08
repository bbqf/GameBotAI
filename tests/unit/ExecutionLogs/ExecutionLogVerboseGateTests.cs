using FluentAssertions;
using GameBot.Domain.Logging;
using GameBot.Service.Services;
using GameBot.Service.Services.ExecutionLog;
using Xunit;

namespace GameBot.UnitTests.ExecutionLogs;

/// <summary>Feature 228: the verbose log setting stops the verbose entries and keeps the standard entries.</summary>
public sealed class ExecutionLogVerboseGateTests {
  private static ExecutionLogContext QueueContext(string rootId) => new() {
    ParentExecutionId = rootId,
    RootExecutionId = rootId,
    Depth = 1,
    OriginatingQueueId = "q1",
    OriginatingQueueName = "Farm"
  };

  private static StepExecutionLogRecord StepRecord() => new(
    "session-1",
    "PrimitiveTap",
    new PrimitiveTapStepOutcome(1, "executed", null, null, null),
    1,
    DateTimeOffset.UtcNow,
    5);

  [Fact]
  public async Task SettingOffWritesNoVerboseEntryAndKeepsTheStandardEntries() {
    using var rig = new ExecutionLogRig(verbose: false);
    var service = rig.Service;

    var rootId = await service.LogQueueStartAsync("q1", "Farm").ConfigureAwait(false);
    var seqId = await service.LogSequenceStartAsync("s1", "Collect", QueueContext(rootId)).ConfigureAwait(false);
    await service.LogCommandExecutionAsync("c1", "Cmd", "success", Array.Empty<PrimitiveTapStepOutcome>(), QueueContext(seqId)).ConfigureAwait(false);
    await service.LogCommandExecutionAsync("c2", "Standalone", "success", Array.Empty<PrimitiveTapStepOutcome>(), new ExecutionLogContext()).ConfigureAwait(false);
    await service.LogStepExecutionAsync(StepRecord()).ConfigureAwait(false);
    await service.LogSequenceExecutionAsync("s2", "Fault", "failure", "device_not_live: off", QueueContext(rootId)).ConfigureAwait(false);
    await service.LogQueueDeviceFaultAsync(rootId, "q1", "Farm", "offline").ConfigureAwait(false);
    await service.LogSequenceFinalizeAsync(seqId, "s1", "Collect", "success", "ok", new ExecutionLogContext()).ConfigureAwait(false);
    await service.LogQueueFinalizeAsync(rootId, "q1", "Farm", "success", "Queue ended.").ConfigureAwait(false);

    (await rig.VerboseCountAsync().ConfigureAwait(false)).Should().Be(0);
    var sequences = await rig.Standard.QueryAsync(new StandardLogQuery()).ConfigureAwait(false);
    sequences.Items.Should().HaveCount(2);
    sequences.Items.Should().OnlyContain(e => !e.HasVerboseEntry && e.VerboseRootId == null);
    var queues = await rig.Standard.QueryAsync(new StandardLogQuery { Kind = StandardLogKinds.Queue }).ConfigureAwait(false);
    queues.Items.Should().ContainSingle().Which.Result.Should().Be(StandardLogResults.Success);
    seqId.Should().NotBeNullOrEmpty();
  }

  [Fact]
  public async Task SettingOnWritesAllVerboseEntriesWithTheRootIds() {
    using var rig = new ExecutionLogRig(verbose: true);
    var service = rig.Service;

    var rootId = await service.LogQueueStartAsync("q1", "Farm").ConfigureAwait(false);
    var seqId = await service.LogSequenceStartAsync("s1", "Collect", QueueContext(rootId)).ConfigureAwait(false);
    var directId = await service.LogSequenceStartAsync("s2", "Direct").ConfigureAwait(false);
    await service.LogStepExecutionAsync(StepRecord()).ConfigureAwait(false);

    (await rig.VerboseCountAsync().ConfigureAwait(false)).Should().Be(4);
    (await rig.Standard.GetAsync(seqId).ConfigureAwait(false))!.VerboseRootId.Should().Be(rootId);
    (await rig.Standard.GetAsync(directId).ConfigureAwait(false))!.VerboseRootId.Should().Be(directId);
  }

  [Fact]
  public async Task ARunStartedWithTheSettingOnIsFinalizedAfterTheSettingGoesOff() {
    using var rig = new ExecutionLogRig(verbose: true);
    var id = await rig.Service.LogSequenceStartAsync("s1", "Collect").ConfigureAwait(false);

    await rig.SetVerboseAsync(false).ConfigureAwait(false);
    await rig.Service.LogSequenceFinalizeAsync(id, "s1", "Collect", "success", "ok", new ExecutionLogContext()).ConfigureAwait(false);

    (await rig.Verbose.GetAsync(id).ConfigureAwait(false))!.FinalStatus.Should().Be("success");
    (await rig.Standard.GetAsync(id).ConfigureAwait(false))!.HasVerboseEntry.Should().BeTrue();
  }

  [Fact]
  public async Task ARunStartedWithTheSettingOffWritesNoVerboseEntryAtFinalize() {
    using var rig = new ExecutionLogRig(verbose: false);
    var id = await rig.Service.LogSequenceStartAsync("s1", "Collect").ConfigureAwait(false);

    await rig.SetVerboseAsync(true).ConfigureAwait(false);
    await rig.Service.LogSequenceFinalizeAsync(id, "s1", "Collect", "success", "ok", new ExecutionLogContext()).ConfigureAwait(false);

    (await rig.VerboseCountAsync().ConfigureAwait(false)).Should().Be(0);
    (await rig.Standard.GetAsync(id).ConfigureAwait(false))!.Result.Should().Be(StandardLogResults.Success);
  }

  [Fact]
  public async Task ACommandWithAParentIsWrittenOnlyWhenTheParentEntryExists() {
    using var rig = new ExecutionLogRig(verbose: true);
    var parentId = await rig.Service.LogSequenceStartAsync("s1", "Collect").ConfigureAwait(false);

    await rig.Service.LogCommandExecutionAsync("c1", "WithParent", "success", Array.Empty<PrimitiveTapStepOutcome>(),
      new ExecutionLogContext { ParentExecutionId = parentId, RootExecutionId = parentId, Depth = 1 }).ConfigureAwait(false);
    await rig.Service.LogCommandExecutionAsync("c2", "Orphan", "success", Array.Empty<PrimitiveTapStepOutcome>(),
      new ExecutionLogContext { ParentExecutionId = "missing-parent", RootExecutionId = "missing-parent", Depth = 1 }).ConfigureAwait(false);

    var page = await rig.Verbose.QueryAsync(new ExecutionLogQuery { PageSize = 200 }).ConfigureAwait(false);
    page.Items.Select(e => e.ObjectRef.DisplayNameSnapshot).Should().BeEquivalentTo("Collect", "WithParent");
  }

  [Fact]
  public async Task AQueueRunStartedWithTheSettingOffGetsItsRootWhenTheSettingGoesOn() {
    using var rig = new ExecutionLogRig(verbose: false);
    var rootId = await rig.Service.LogQueueStartAsync("q1", "Farm").ConfigureAwait(false);
    (await rig.Verbose.GetAsync(rootId).ConfigureAwait(false)).Should().BeNull();

    await rig.SetVerboseAsync(true).ConfigureAwait(false);
    var seqId = await rig.Service.LogSequenceStartAsync("s1", "Collect", QueueContext(rootId)).ConfigureAwait(false);

    var root = await rig.Verbose.GetAsync(rootId).ConfigureAwait(false);
    root.Should().NotBeNull();
    root!.FinalStatus.Should().Be("running");
    root.ObjectRef.ObjectId.Should().Be("q1");
    root.ObjectRef.DisplayNameSnapshot.Should().Be("Farm");
    var child = await rig.Verbose.GetAsync(seqId).ConfigureAwait(false);
    child!.Hierarchy.ParentExecutionId.Should().Be(rootId);
  }

  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  public async Task QueueFinalizeWritesNothingWhenNoRootExists(bool settingOnAtStart, bool settingOnAtFinalize) {
    using var rig = new ExecutionLogRig(verbose: settingOnAtStart);
    var rootId = await rig.Service.LogQueueStartAsync("q1", "Farm").ConfigureAwait(false);
    if (settingOnAtStart) {
      File.Delete(Path.Combine(rig.Root, "execution-logs", rootId + ".json"));
    }

    await rig.SetVerboseAsync(settingOnAtFinalize).ConfigureAwait(false);
    // The in-memory list of the verbose store does not hold the deleted file for a direct read by id.
    await rig.Service.LogQueueFinalizeAsync(rootId, "q1", "Farm", "success", "Queue ended.").ConfigureAwait(false);

    (await rig.Verbose.GetAsync(rootId).ConfigureAwait(false)).Should().BeNull();
  }

  [Fact]
  public async Task QueueFinalizeUpdatesAnExistingRootAlsoWhenTheSettingIsOff() {
    using var rig = new ExecutionLogRig(verbose: true);
    var rootId = await rig.Service.LogQueueStartAsync("q1", "Farm").ConfigureAwait(false);

    await rig.SetVerboseAsync(false).ConfigureAwait(false);
    await rig.Service.LogQueueFinalizeAsync(rootId, "q1", "Farm", "success", "Queue ended.").ConfigureAwait(false);

    (await rig.Verbose.GetAsync(rootId).ConfigureAwait(false))!.FinalStatus.Should().Be("success");
  }

  [Fact]
  public async Task AnUnsetSettingsRepositoryMeansVerboseOn() {
    var root = Path.Combine(Path.GetTempPath(), "GameBot.UnitTests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    using var verbose = new FileExecutionLogRepository(root);
    using var retention = new ExecutionLogRetentionPolicyRepository(root);
    var service = new ExecutionLogService(verbose, retention, null, null);

    var id = await service.LogSequenceStartAsync("s1", "Collect").ConfigureAwait(false);

    (await verbose.GetAsync(id).ConfigureAwait(false)).Should().NotBeNull();
  }

  [Fact]
  public async Task ARotationKeepsOneQueueEntryAndOneQueueIdForTheSequences() {
    using var rig = new ExecutionLogRig(verbose: true);
    var firstRoot = await rig.Service.LogQueueStartAsync("q1", "Farm").ConfigureAwait(false);
    var before = await rig.Service.LogSequenceStartAsync("s1", "Collect", QueueContext(firstRoot)).ConfigureAwait(false);
    var secondRoot = await rig.Service.LogQueueRotateAsync(firstRoot, "q1", "Farm").ConfigureAwait(false);
    var after = await rig.Service.LogSequenceStartAsync("s1", "Collect", QueueContext(secondRoot)).ConfigureAwait(false);

    await rig.Service.LogQueueFinalizeAsync(secondRoot, "q1", "Farm", "success", "Queue ended.", runId: firstRoot).ConfigureAwait(false);

    (await rig.Standard.GetAsync(before).ConfigureAwait(false))!.QueueId.Should().Be("q1");
    (await rig.Standard.GetAsync(after).ConfigureAwait(false))!.QueueId.Should().Be("q1");
    var queues = await rig.Standard.QueryAsync(new StandardLogQuery { Kind = StandardLogKinds.Queue }).ConfigureAwait(false);
    var queue = queues.Items.Should().ContainSingle().Subject;
    queue.Result.Should().Be(StandardLogResults.Success);
  }

  [Fact]
  public async Task ARotationWithTheSettingOffClosesTheOldSegmentAndOpensNoNewOne() {
    using var rig = new ExecutionLogRig(verbose: true);
    var firstRoot = await rig.Service.LogQueueStartAsync("q1", "Farm").ConfigureAwait(false);

    await rig.SetVerboseAsync(false).ConfigureAwait(false);
    var secondRoot = await rig.Service.LogQueueRotateAsync(firstRoot, "q1", "Farm").ConfigureAwait(false);

    secondRoot.Should().NotBe(firstRoot);
    var closed = await rig.Verbose.GetAsync(firstRoot).ConfigureAwait(false);
    closed!.FinalStatus.Should().NotBe("running");
    closed.RotatedToExecutionId.Should().BeNull();
    closed.Details.Should().Contain(d => d.Message.Contains("verbose log is off", StringComparison.Ordinal));
    (await rig.Verbose.GetAsync(secondRoot).ConfigureAwait(false)).Should().BeNull();

    var skipped = await rig.Service.LogSequenceStartAsync("s1", "Collect", QueueContext(secondRoot)).ConfigureAwait(false);
    (await rig.Verbose.GetAsync(skipped).ConfigureAwait(false)).Should().BeNull();

    await rig.SetVerboseAsync(true).ConfigureAwait(false);
    var written = await rig.Service.LogSequenceStartAsync("s1", "Collect", QueueContext(secondRoot)).ConfigureAwait(false);
    (await rig.Verbose.GetAsync(secondRoot).ConfigureAwait(false)).Should().NotBeNull();
    (await rig.Verbose.GetAsync(written).ConfigureAwait(false))!.Hierarchy.ParentExecutionId.Should().Be(secondRoot);
  }

  [Fact]
  public async Task SettingsCanBeReadAndUpdatedThroughTheService() {
    using var rig = new ExecutionLogRig(verbose: false);

    (await rig.Service.GetSettingsAsync().ConfigureAwait(false)).VerboseEnabled.Should().BeFalse();
    var updated = await rig.Service.UpdateSettingsAsync(true).ConfigureAwait(false);

    updated.VerboseEnabled.Should().BeTrue();
    updated.UpdatedAtUtc.Should().NotBeNull();
    (await rig.Service.GetSettingsAsync().ConfigureAwait(false)).VerboseEnabled.Should().BeTrue();
  }
}
