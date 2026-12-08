using FluentAssertions;
using GameBot.Domain.Logging;
using Xunit;

namespace GameBot.UnitTests.ExecutionLogs;

public sealed class FileStandardLogRepositoryTests {
  [Fact]
  public async Task UpsertThenGetGivesTheSameEntryAndAReplace() {
    using var repository = new FileStandardLogRepository(CreateTempRoot());
    var started = DateTimeOffset.UtcNow;
    await repository.UpsertAsync(Make("a", started, result: StandardLogResults.Running)).ConfigureAwait(false);

    var first = await repository.GetAsync("a").ConfigureAwait(false);
    first.Should().NotBeNull();
    first!.Result.Should().Be(StandardLogResults.Running);

    await repository.UpsertAsync(Make("a", started, result: StandardLogResults.Success)).ConfigureAwait(false);
    var second = await repository.GetAsync("a").ConfigureAwait(false);
    second!.Result.Should().Be(StandardLogResults.Success);
    (await repository.QueryAsync(new StandardLogQuery()).ConfigureAwait(false)).Items.Should().ContainSingle();
  }

  [Fact]
  public async Task QueryGivesSequenceKindNewestFirstWithPaging() {
    using var repository = new FileStandardLogRepository(CreateTempRoot());
    var now = DateTimeOffset.UtcNow;
    await repository.UpsertAsync(Make("old", now.AddMinutes(-3))).ConfigureAwait(false);
    await repository.UpsertAsync(Make("mid", now.AddMinutes(-2))).ConfigureAwait(false);
    await repository.UpsertAsync(Make("new", now.AddMinutes(-1))).ConfigureAwait(false);
    await repository.UpsertAsync(Make("q", now, kind: StandardLogKinds.Queue)).ConfigureAwait(false);

    var page1 = await repository.QueryAsync(new StandardLogQuery { PageSize = 2 }).ConfigureAwait(false);
    page1.Items.Select(e => e.Id).Should().Equal("new", "mid");
    page1.NextCursor.Should().Be("2");

    var page2 = await repository.QueryAsync(new StandardLogQuery { PageSize = 2, Cursor = page1.NextCursor }).ConfigureAwait(false);
    page2.Items.Select(e => e.Id).Should().Equal("old");
    page2.NextCursor.Should().BeNull();
  }

  [Fact]
  public async Task FilterObjectNameMatchesSequenceOrQueueNameIgnoringCase() {
    using var repository = new FileStandardLogRepository(CreateTempRoot());
    var now = DateTimeOffset.UtcNow;
    await repository.UpsertAsync(Make("a", now, sequenceName: "Collect", queueName: "Farm")).ConfigureAwait(false);
    await repository.UpsertAsync(Make("b", now.AddSeconds(-1), sequenceName: "Boss", queueName: null)).ConfigureAwait(false);

    (await repository.QueryAsync(new StandardLogQuery { FilterObjectName = "COLL" }).ConfigureAwait(false)).Items
      .Select(e => e.Id).Should().Equal("a");
    (await repository.QueryAsync(new StandardLogQuery { FilterObjectName = "farm" }).ConfigureAwait(false)).Items
      .Select(e => e.Id).Should().Equal("a");
    (await repository.QueryAsync(new StandardLogQuery { FilterObjectName = "boss" }).ConfigureAwait(false)).Items
      .Select(e => e.Id).Should().Equal("b");
  }

  [Fact]
  public async Task FilterStatusFailureIncludesCancelledAndGoalReachedUsesTheFlag() {
    using var repository = new FileStandardLogRepository(CreateTempRoot());
    var now = DateTimeOffset.UtcNow;
    await repository.UpsertAsync(Make("ok", now, result: StandardLogResults.Success)).ConfigureAwait(false);
    await repository.UpsertAsync(Make("goal", now.AddSeconds(-1), result: StandardLogResults.Success, goal: true)).ConfigureAwait(false);
    await repository.UpsertAsync(Make("bad", now.AddSeconds(-2), result: StandardLogResults.Failure)).ConfigureAwait(false);
    await repository.UpsertAsync(Make("stop", now.AddSeconds(-3), result: StandardLogResults.Cancelled)).ConfigureAwait(false);
    await repository.UpsertAsync(Make("run", now.AddSeconds(-4), result: StandardLogResults.Running)).ConfigureAwait(false);

    (await repository.QueryAsync(new StandardLogQuery { FilterStatus = "failure" }).ConfigureAwait(false)).Items
      .Select(e => e.Id).Should().BeEquivalentTo("bad", "stop");
    (await repository.QueryAsync(new StandardLogQuery { FilterStatus = "goalReached" }).ConfigureAwait(false)).Items
      .Select(e => e.Id).Should().Equal("goal");
    (await repository.QueryAsync(new StandardLogQuery { FilterStatus = "running" }).ConfigureAwait(false)).Items
      .Select(e => e.Id).Should().Equal("run");
  }

  [Fact]
  public async Task FilterTimestampAndOriginApply() {
    using var repository = new FileStandardLogRepository(CreateTempRoot());
    var now = DateTimeOffset.UtcNow;
    await repository.UpsertAsync(Make("a", now, origin: "step-through")).ConfigureAwait(false);
    await repository.UpsertAsync(Make("b", now.AddSeconds(-1))).ConfigureAwait(false);

    (await repository.QueryAsync(new StandardLogQuery { Origin = "STEP-THROUGH" }).ConfigureAwait(false)).Items
      .Select(e => e.Id).Should().Equal("a");
    var year = now.ToLocalTime().Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
    (await repository.QueryAsync(new StandardLogQuery { FilterTimestamp = year }).ConfigureAwait(false)).Items.Should().HaveCount(2);
    (await repository.QueryAsync(new StandardLogQuery { FilterTimestamp = "no-such-text" }).ConfigureAwait(false)).Items.Should().BeEmpty();
  }

  [Fact]
  public async Task QueueIdWithQueueKindGivesQueueEntries() {
    using var repository = new FileStandardLogRepository(CreateTempRoot());
    var now = DateTimeOffset.UtcNow;
    await repository.UpsertAsync(Make("q1", now, kind: StandardLogKinds.Queue, queueId: "qa")).ConfigureAwait(false);
    await repository.UpsertAsync(Make("q2", now.AddSeconds(-1), kind: StandardLogKinds.Queue, queueId: "qb")).ConfigureAwait(false);
    await repository.UpsertAsync(Make("s1", now, queueId: "qa")).ConfigureAwait(false);

    var page = await repository.QueryAsync(new StandardLogQuery { Kind = StandardLogKinds.Queue, QueueId = "qa" }).ConfigureAwait(false);
    page.Items.Select(e => e.Id).Should().Equal("q1");
  }

  [Fact]
  public async Task DeleteExpiredRemovesOldEntriesAndKeepsRunning() {
    var root = CreateTempRoot();
    using var repository = new FileStandardLogRepository(root);
    var now = DateTimeOffset.UtcNow;
    await repository.UpsertAsync(Make("old", now.AddDays(-3), result: StandardLogResults.Success)).ConfigureAwait(false);
    await repository.UpsertAsync(Make("old-running", now.AddDays(-3), result: StandardLogResults.Running)).ConfigureAwait(false);
    await repository.UpsertAsync(Make("fresh", now.AddHours(-1), result: StandardLogResults.Success)).ConfigureAwait(false);

    var result = await repository.DeleteExpiredAsync(now, TimeSpan.FromDays(1)).ConfigureAwait(false);

    result.DeletedEntries.Should().Be(1);
    (await repository.GetAsync("old").ConfigureAwait(false)).Should().BeNull();
    (await repository.GetAsync("old-running").ConfigureAwait(false)).Should().NotBeNull();
    (await repository.GetAsync("fresh").ConfigureAwait(false)).Should().NotBeNull();
    File.Exists(Path.Combine(root, "standard-logs", "old.json")).Should().BeFalse();
  }

  [Fact]
  public async Task CloseAbandonedRunningClosesOnlyRunningEntriesFromBeforeTheProcessStart() {
    using var repository = new FileStandardLogRepository(CreateTempRoot());
    var processStart = DateTimeOffset.UtcNow;
    var before = processStart.AddMinutes(-10);
    await repository.UpsertAsync(Make("stale", before, result: StandardLogResults.Running)).ConfigureAwait(false);
    await repository.UpsertAsync(Make("current", processStart.AddMinutes(1), result: StandardLogResults.Running)).ConfigureAwait(false);
    await repository.UpsertAsync(Make("done", before, result: StandardLogResults.Success)).ConfigureAwait(false);

    var closed = await repository.CloseAbandonedRunningAsync(processStart).ConfigureAwait(false);

    closed.Should().Be(1);
    var stale = await repository.GetAsync("stale").ConfigureAwait(false);
    stale!.Result.Should().Be(StandardLogResults.Failure);
    stale.EndedAtUtc.Should().Be(before);
    stale.Message.Should().Be("The service stopped before the run ended.");
    (await repository.GetAsync("current").ConfigureAwait(false))!.Result.Should().Be(StandardLogResults.Running);
    (await repository.GetAsync("done").ConfigureAwait(false))!.Result.Should().Be(StandardLogResults.Success);
  }

  [Fact]
  public async Task BrokenFileIsSkippedAndNewRepositoryReadsTheFiles() {
    var root = CreateTempRoot();
    using (var first = new FileStandardLogRepository(root)) {
      await first.UpsertAsync(Make("a", DateTimeOffset.UtcNow)).ConfigureAwait(false);
    }

    await File.WriteAllTextAsync(Path.Combine(root, "standard-logs", "broken.json"), "{ not json").ConfigureAwait(false);

    using var second = new FileStandardLogRepository(root);
    var page = await second.QueryAsync(new StandardLogQuery()).ConfigureAwait(false);
    page.Items.Select(e => e.Id).Should().Equal("a");
  }

  private static StandardLogEntry Make(
    string id,
    DateTimeOffset started,
    string kind = StandardLogKinds.Sequence,
    string result = StandardLogResults.Success,
    string sequenceName = "Seq",
    string? queueName = "Q",
    string? queueId = null,
    string? origin = null,
    bool goal = false)
    => new() {
      Id = id,
      Kind = kind,
      QueueId = queueId ?? (queueName is null ? null : "q-id"),
      QueueName = queueName,
      SequenceId = kind == StandardLogKinds.Sequence ? "s-id" : null,
      SequenceName = kind == StandardLogKinds.Sequence ? sequenceName : null,
      StartedAtUtc = started,
      EndedAtUtc = result == StandardLogResults.Running ? null : started.AddSeconds(5),
      Result = result,
      GoalReached = goal,
      Origin = origin
    };

  private static string CreateTempRoot() {
    var root = Path.Combine(Path.GetTempPath(), "gamebot-standard-log-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    return root;
  }
}
