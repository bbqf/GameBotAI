using FluentAssertions;
using GameBot.Domain.Logging;
using GameBot.Service.Services.ExecutionLog;
using Xunit;

namespace GameBot.UnitTests.ExecutionLogs;

public sealed class ExecutionLogServiceStandardTests {
  private static ExecutionLogContext QueueContext(string rootId) => new() {
    ParentExecutionId = rootId,
    RootExecutionId = rootId,
    Depth = 1,
    OriginatingQueueId = "q1",
    OriginatingQueueName = "Farm"
  };

  [Fact]
  public async Task SequenceStartWithQueueContextWritesARunningEntryWithQueueFields() {
    using var rig = new ExecutionLogRig(verbose: true);
    var rootId = await rig.Service.LogQueueStartAsync("q1", "Farm").ConfigureAwait(false);

    var id = await rig.Service.LogSequenceStartAsync("s1", "Collect", QueueContext(rootId)).ConfigureAwait(false);

    var entry = await rig.Standard.GetAsync(id).ConfigureAwait(false);
    entry.Should().NotBeNull();
    entry!.Kind.Should().Be(StandardLogKinds.Sequence);
    entry.Result.Should().Be(StandardLogResults.Running);
    entry.QueueId.Should().Be("q1");
    entry.QueueName.Should().Be("Farm");
    entry.SequenceId.Should().Be("s1");
    entry.SequenceName.Should().Be("Collect");
    entry.EndedAtUtc.Should().BeNull();
    entry.HasVerboseEntry.Should().BeTrue();
    entry.VerboseRootId.Should().Be(rootId);
  }

  [Fact]
  public async Task SequenceStartWithOriginKeepsTheOrigin() {
    using var rig = new ExecutionLogRig(verbose: true);

    var id = await rig.Service.LogSequenceStartAsync(
      "s1", "Collect", new ExecutionLogContext { Origin = ExecutionOrigins.StepThrough }).ConfigureAwait(false);

    (await rig.Standard.GetAsync(id).ConfigureAwait(false))!.Origin.Should().Be(ExecutionOrigins.StepThrough);
  }

  [Fact]
  public async Task SequenceStartWithNoParentContextWritesNullQueueFields() {
    using var rig = new ExecutionLogRig(verbose: true);

    var id = await rig.Service.LogSequenceStartAsync("s1", "Collect").ConfigureAwait(false);

    var entry = await rig.Standard.GetAsync(id).ConfigureAwait(false);
    entry!.QueueId.Should().BeNull();
    entry.QueueName.Should().BeNull();
    entry.VerboseRootId.Should().Be(id);
  }

  [Fact]
  public async Task SequenceFinalizeUpdatesTheEntryAndKeepsTheQueueFields() {
    using var rig = new ExecutionLogRig(verbose: true);
    var rootId = await rig.Service.LogQueueStartAsync("q1", "Farm").ConfigureAwait(false);
    var id = await rig.Service.LogSequenceStartAsync("s1", "Collect", QueueContext(rootId)).ConfigureAwait(false);

    await rig.Service.LogSequenceFinalizeAsync(
      id, "s1", "Collect", "failure", "Sequence failed.", new ExecutionLogContext { Depth = 0 },
      new[] {
        new ExecutionDetailItem("step", "Image was not found.", new Dictionary<string, object?> {
          ["stepOrder"] = 1, ["stepType"] = "waitForImage", ["status"] = "failed"
        }, "normal")
      }).ConfigureAwait(false);

    var entry = await rig.Standard.GetAsync(id).ConfigureAwait(false);
    entry!.Result.Should().Be(StandardLogResults.Failure);
    entry.EndedAtUtc.Should().NotBeNull();
    entry.Message.Should().Be("Image was not found.");
    entry.QueueId.Should().Be("q1");
    entry.QueueName.Should().Be("Farm");
    (await rig.Standard.QueryAsync(new StandardLogQuery()).ConfigureAwait(false)).Items.Should().ContainSingle();
  }

  [Fact]
  public async Task SequenceFinalizeWithSuccessAndNoStartBuildsAnEntryFromTheContext() {
    using var rig = new ExecutionLogRig(verbose: true);

    await rig.Service.LogSequenceFinalizeAsync(
      "no-start", "s1", "Collect", "success", "ok", new ExecutionLogContext { OriginatingQueueId = "q9", OriginatingQueueName = "Nine" })
      .ConfigureAwait(false);

    var entry = await rig.Standard.GetAsync("no-start").ConfigureAwait(false);
    entry!.Result.Should().Be(StandardLogResults.Success);
    entry.QueueName.Should().Be("Nine");
  }

  [Fact]
  public async Task DeviceFaultSequenceCallWritesOneFinalFailureEntry() {
    using var rig = new ExecutionLogRig(verbose: true);
    var rootId = await rig.Service.LogQueueStartAsync("q1", "Farm").ConfigureAwait(false);

    await rig.Service.LogSequenceExecutionAsync("s1", "Collect", "failure", "device_not_live: offline", QueueContext(rootId)).ConfigureAwait(false);

    var page = await rig.Standard.QueryAsync(new StandardLogQuery()).ConfigureAwait(false);
    var entry = page.Items.Should().ContainSingle().Subject;
    entry.Result.Should().Be(StandardLogResults.Failure);
    entry.Message.Should().Be("device_not_live: offline");
    entry.EndedAtUtc.Should().Be(entry.StartedAtUtc);
    entry.QueueName.Should().Be("Farm");
  }

  [Fact]
  public async Task QueueStartAndFinalizeWriteOneQueueEntry() {
    using var rig = new ExecutionLogRig(verbose: true);

    var rootId = await rig.Service.LogQueueStartAsync("q1", "Farm").ConfigureAwait(false);
    (await rig.Standard.GetAsync(rootId).ConfigureAwait(false))!.Result.Should().Be(StandardLogResults.Running);

    await rig.Service.LogQueueFinalizeAsync(rootId, "q1", "Farm", "failure", "Queue 'Farm' failed.").ConfigureAwait(false);

    var entry = await rig.Standard.GetAsync(rootId).ConfigureAwait(false);
    entry!.Kind.Should().Be(StandardLogKinds.Queue);
    entry.Result.Should().Be(StandardLogResults.Failure);
    entry.Message.Should().Be("Queue 'Farm' failed.");
    (await rig.Standard.QueryAsync(new StandardLogQuery { Kind = StandardLogKinds.Queue }).ConfigureAwait(false)).Items.Should().ContainSingle();
  }

  [Fact]
  public async Task QueueFinalizeWithARunIdUpdatesTheFirstEntryAfterARotation() {
    using var rig = new ExecutionLogRig(verbose: true);
    var firstRoot = await rig.Service.LogQueueStartAsync("q1", "Farm").ConfigureAwait(false);
    var secondRoot = await rig.Service.LogQueueRotateAsync(firstRoot, "q1", "Farm").ConfigureAwait(false);

    await rig.Service.LogQueueFinalizeAsync(secondRoot, "q1", "Farm", "success", "Queue 'Farm' ended.", runId: firstRoot).ConfigureAwait(false);

    var page = await rig.Standard.QueryAsync(new StandardLogQuery { Kind = StandardLogKinds.Queue }).ConfigureAwait(false);
    var entry = page.Items.Should().ContainSingle().Subject;
    entry.Id.Should().Be(firstRoot);
    entry.Result.Should().Be(StandardLogResults.Success);
    entry.Message.Should().Be("Queue 'Farm' ended.");
  }

  [Fact]
  public async Task AFailingStandardRepositoryDoesNotStopTheVerboseWriteOrThrow() {
    using var rig = new ExecutionLogRig(verbose: true, standardOverride: new ThrowingStandardRepository());

    var id = await rig.Service.LogSequenceStartAsync("s1", "Collect").ConfigureAwait(false);
    await rig.Service.LogSequenceFinalizeAsync(id, "s1", "Collect", "success", "ok", new ExecutionLogContext()).ConfigureAwait(false);

    var verbose = await rig.Verbose.GetAsync(id).ConfigureAwait(false);
    verbose.Should().NotBeNull();
    verbose!.FinalStatus.Should().Be("success");
  }

  [Fact]
  public async Task NoStandardRepositoryMeansNoStandardLog() {
    var root = Path.Combine(Path.GetTempPath(), "GameBot.UnitTests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    using var verbose = new FileExecutionLogRepository(root);
    using var retention = new ExecutionLogRetentionPolicyRepository(root);
    var service = new ExecutionLogService(verbose, retention);

    var id = await service.LogSequenceStartAsync("s1", "Collect").ConfigureAwait(false);

    (await service.QueryStandardAsync(new StandardLogQuery()).ConfigureAwait(false)).Items.Should().BeEmpty();
    (await service.GetSettingsAsync().ConfigureAwait(false)).VerboseEnabled.Should().BeTrue();
    (await verbose.GetAsync(id).ConfigureAwait(false)).Should().NotBeNull();
  }

  private sealed class ThrowingStandardRepository : IStandardLogRepository {
    public Task UpsertAsync(StandardLogEntry entry, CancellationToken ct = default) => throw new IOException("Disk fault.");
    public Task<StandardLogEntry?> GetAsync(string id, CancellationToken ct = default) => throw new IOException("Disk fault.");
    public Task<StandardLogPage> QueryAsync(StandardLogQuery query, CancellationToken ct = default) => throw new IOException("Disk fault.");
    public Task<ExecutionLogCleanupResult> DeleteExpiredAsync(DateTimeOffset nowUtc, TimeSpan retention, CancellationToken ct = default) => throw new IOException("Disk fault.");
    public Task<int> CloseAbandonedRunningAsync(DateTimeOffset processStartUtc, CancellationToken ct = default) => throw new IOException("Disk fault.");
  }
}
