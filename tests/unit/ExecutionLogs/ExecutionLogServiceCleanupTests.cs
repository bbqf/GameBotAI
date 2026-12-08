using FluentAssertions;
using GameBot.Domain.Logging;
using GameBot.Service.Hosted;
using GameBot.Service.Services.ExecutionLog;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameBot.UnitTests.ExecutionLogs;

/// <summary>Feature 228: one retention policy applies to the verbose store and the standard store.</summary>
public sealed class ExecutionLogServiceCleanupTests {
  [Fact]
  public async Task CleanupRemovesExpiredEntriesOfBothStoresAndSumsTheCounts() {
    using var rig = new ExecutionLogRig(verbose: true);
    await rig.Retention.SaveAsync(new ExecutionLogRetentionPolicy { Enabled = true, RetentionDays = 1, CleanupIntervalMinutes = 60 }).ConfigureAwait(false);
    var old = DateTimeOffset.UtcNow.AddDays(-5);
    await rig.Verbose.AddAsync(NewVerbose("old-verbose", old)).ConfigureAwait(false);
    await rig.Verbose.AddAsync(NewVerbose("new-verbose", DateTimeOffset.UtcNow)).ConfigureAwait(false);
    await rig.Standard.UpsertAsync(NewStandard("old-standard", old)).ConfigureAwait(false);
    await rig.Standard.UpsertAsync(NewStandard("new-standard", DateTimeOffset.UtcNow)).ConfigureAwait(false);

    var result = await rig.Service.CleanupExpiredAsync().ConfigureAwait(false);

    result.DeletedEntries.Should().Be(2);
    (await rig.Verbose.GetAsync("old-verbose").ConfigureAwait(false)).Should().BeNull();
    (await rig.Verbose.GetAsync("new-verbose").ConfigureAwait(false)).Should().NotBeNull();
    (await rig.Standard.GetAsync("old-standard").ConfigureAwait(false)).Should().BeNull();
    (await rig.Standard.GetAsync("new-standard").ConfigureAwait(false)).Should().NotBeNull();
  }

  [Fact]
  public async Task CleanupWithThePolicyOffRemovesNothing() {
    using var rig = new ExecutionLogRig(verbose: true);
    await rig.Retention.SaveAsync(new ExecutionLogRetentionPolicy { Enabled = false, RetentionDays = 1, CleanupIntervalMinutes = 60 }).ConfigureAwait(false);
    var old = DateTimeOffset.UtcNow.AddDays(-5);
    await rig.Verbose.AddAsync(NewVerbose("old-verbose", old)).ConfigureAwait(false);
    await rig.Standard.UpsertAsync(NewStandard("old-standard", old)).ConfigureAwait(false);

    var result = await rig.Service.CleanupExpiredAsync().ConfigureAwait(false);

    result.DeletedEntries.Should().Be(0);
    (await rig.Verbose.GetAsync("old-verbose").ConfigureAwait(false)).Should().NotBeNull();
    (await rig.Standard.GetAsync("old-standard").ConfigureAwait(false)).Should().NotBeNull();
  }

  [Fact]
  public async Task TheStartSweepClosesRunningEntriesOfBothStores() {
    using var rig = new ExecutionLogRig(verbose: true);
    var before = DateTimeOffset.UtcNow.AddMinutes(-10);
    await rig.Verbose.AddAsync(NewVerbose("run-verbose", before, "running")).ConfigureAwait(false);
    await rig.Standard.UpsertAsync(NewStandard("run-standard", before, StandardLogResults.Running)).ConfigureAwait(false);

    await RunStartSweepAsync(rig, rig.Standard).ConfigureAwait(false);

    (await rig.Verbose.GetAsync("run-verbose").ConfigureAwait(false))!.FinalStatus.Should().Be("failure");
    (await rig.Standard.GetAsync("run-standard").ConfigureAwait(false))!.Result.Should().Be(StandardLogResults.Failure);
  }

  [Fact]
  public async Task AFaultInTheStandardStoreDoesNotStopTheVerboseSweep() {
    using var rig = new ExecutionLogRig(verbose: true);
    var before = DateTimeOffset.UtcNow.AddMinutes(-10);
    await rig.Verbose.AddAsync(NewVerbose("run-verbose", before, "running")).ConfigureAwait(false);

    await RunStartSweepAsync(rig, new ThrowingStandardRepository()).ConfigureAwait(false);

    (await rig.Verbose.GetAsync("run-verbose").ConfigureAwait(false))!.FinalStatus.Should().Be("failure");
  }

  [Fact]
  public async Task AFaultInTheVerboseStoreDoesNotStopTheStandardSweep() {
    using var rig = new ExecutionLogRig(verbose: true);
    var before = DateTimeOffset.UtcNow.AddMinutes(-10);
    await rig.Standard.UpsertAsync(NewStandard("run-standard", before, StandardLogResults.Running)).ConfigureAwait(false);

    await RunStartSweepAsync(rig, rig.Standard, new ThrowingVerboseRepository()).ConfigureAwait(false);

    (await rig.Standard.GetAsync("run-standard").ConfigureAwait(false))!.Result.Should().Be(StandardLogResults.Failure);
  }

  private static async Task RunStartSweepAsync(ExecutionLogRig rig, IStandardLogRepository standard, IExecutionLogRepository? verbose = null) {
    var services = new ServiceCollection();
    services.AddSingleton(verbose ?? rig.Verbose);
    services.AddSingleton(standard);
    services.AddSingleton<IExecutionLogService>(rig.Service);
    using var provider = services.BuildServiceProvider();
    using var sweep = new ExecutionLogRetentionCleanupService(provider, NullLogger<ExecutionLogRetentionCleanupService>.Instance, DateTimeOffset.UtcNow);
    await sweep.StartAsync(CancellationToken.None).ConfigureAwait(false);
    // Wait until no entry has the status running.
    var deadline = DateTime.UtcNow.AddSeconds(5);
    while (DateTime.UtcNow < deadline && !await IsDoneAsync(rig).ConfigureAwait(false)) {
      await Task.Delay(20).ConfigureAwait(false);
    }

    await sweep.StopAsync(CancellationToken.None).ConfigureAwait(false);
  }

  private static async Task<bool> IsDoneAsync(ExecutionLogRig rig) {
    var verbose = await rig.Verbose.QueryAsync(new ExecutionLogQuery { FinalStatus = "running" }).ConfigureAwait(false);
    var standard = await rig.Standard.QueryAsync(new StandardLogQuery { FilterStatus = "running" }).ConfigureAwait(false);
    return verbose.Items.Count == 0 && standard.Items.Count == 0;
  }

  private static ExecutionLogEntry NewVerbose(string id, DateTimeOffset timestamp, string status = "success")
    => new() {
      Id = id,
      TimestampUtc = timestamp,
      ExecutionType = "sequence",
      FinalStatus = status,
      ObjectRef = new ExecutionObjectReference("sequence", "s1", "Seq"),
      Navigation = new ExecutionNavigationContext("/x", null),
      Hierarchy = new ExecutionHierarchyContext(id, null, 0, null)
    };

  private static StandardLogEntry NewStandard(string id, DateTimeOffset started, string result = StandardLogResults.Success)
    => new() {
      Id = id,
      Kind = StandardLogKinds.Sequence,
      SequenceId = "s1",
      SequenceName = "Seq",
      StartedAtUtc = started,
      Result = result
    };

  private sealed class ThrowingStandardRepository : IStandardLogRepository {
    public Task UpsertAsync(StandardLogEntry entry, CancellationToken ct = default) => throw new IOException("Disk fault.");
    public Task<StandardLogEntry?> GetAsync(string id, CancellationToken ct = default) => throw new IOException("Disk fault.");
    public Task<StandardLogPage> QueryAsync(StandardLogQuery query, CancellationToken ct = default) => throw new IOException("Disk fault.");
    public Task<ExecutionLogCleanupResult> DeleteExpiredAsync(DateTimeOffset nowUtc, TimeSpan retention, CancellationToken ct = default) => throw new IOException("Disk fault.");
    public Task<int> CloseAbandonedRunningAsync(DateTimeOffset processStartUtc, CancellationToken ct = default) => throw new IOException("Disk fault.");
  }

  private sealed class ThrowingVerboseRepository : IExecutionLogRepository {
    public Task AddAsync(ExecutionLogEntry entry, CancellationToken ct = default) => throw new IOException("Disk fault.");
    public Task UpsertAsync(ExecutionLogEntry entry, CancellationToken ct = default) => throw new IOException("Disk fault.");
    public Task<ExecutionLogEntry?> GetAsync(string id, CancellationToken ct = default) => throw new IOException("Disk fault.");
    public Task<IReadOnlyList<ExecutionLogEntry>> GetSubtreeAsync(string rootId, CancellationToken ct = default) => throw new IOException("Disk fault.");
    public Task<ExecutionLogPage> QueryAsync(ExecutionLogQuery query, CancellationToken ct = default) => throw new IOException("Disk fault.");
    public Task<ExecutionLogCleanupResult> DeleteExpiredAsync(DateTimeOffset nowUtc, TimeSpan retention, CancellationToken ct = default) => throw new IOException("Disk fault.");
    public Task<int> CloseAbandonedRunningAsync(DateTimeOffset processStartUtc, CancellationToken ct = default) => throw new IOException("Disk fault.");
  }
}
