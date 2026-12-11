using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Logging;
using Xunit;

namespace GameBot.UnitTests.ExecutionLogs;

/// <summary>
/// Feature 229: the execution log store keeps summaries in memory and reads the full entries from their files.
/// </summary>
public sealed class ExecutionLogRepositorySummaryTests {
  private static readonly JsonSerializerOptions WebOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

  [Fact]
  public async Task StoreStartedOnAFolderGivesPageItemsWithFullDetails() {
    var root = CreateTempStorageRoot();
    var now = DateTimeOffset.UtcNow;
    WriteEntryFile(root, CreateEntry("entry-a", now.AddMinutes(-2), "Alpha", "success", detailCount: 3));
    WriteEntryFile(root, CreateEntry("entry-b", now.AddMinutes(-1), "Bravo", "failure", detailCount: 2));
    using var repository = new FileExecutionLogRepository(root);

    var page = await repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);

    page.Items.Select(i => i.Id).Should().Equal("entry-b", "entry-a");
    page.Items[0].Details.Should().HaveCount(2);
    page.Items[1].Details.Should().HaveCount(3);
    page.Items[1].StepOutcomes.Should().ContainSingle();
    page.Items[1].Summary.Should().Be("Summary of entry-a");
  }

  [Fact]
  public async Task AddAndUpsertAfterTheLoadChangeTheQueryResult() {
    var root = CreateTempStorageRoot();
    var now = DateTimeOffset.UtcNow;
    using var repository = new FileExecutionLogRepository(root);
    await repository.AddAsync(CreateEntry("entry-a", now.AddMinutes(-2), "Alpha", "running")).ConfigureAwait(false);
    _ = await repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);

    await repository.AddAsync(CreateEntry("entry-b", now.AddMinutes(-1), "Bravo", "success")).ConfigureAwait(false);
    await repository.UpsertAsync(CreateEntry("entry-a", now.AddMinutes(-2), "Alpha", "failure")).ConfigureAwait(false);

    var failures = await repository.QueryAsync(new ExecutionLogQuery { FinalStatus = "failure" }).ConfigureAwait(false);
    var all = await repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);

    failures.Items.Should().ContainSingle().Which.Id.Should().Be("entry-a");
    all.Items.Select(i => i.Id).Should().Equal("entry-b", "entry-a");
    repository.SummaryCount.Should().Be(2);
  }

  [Fact]
  public async Task CloseAbandonedRunningRewritesOnlyTheAbandonedFile() {
    var root = CreateTempStorageRoot();
    var start = DateTimeOffset.UtcNow;
    WriteEntryFile(root, CreateEntry("old-running", start.AddMinutes(-10), "Run", "running"));
    WriteEntryFile(root, CreateEntry("old-success", start.AddMinutes(-9), "Run", "success"));
    var dir = Path.Combine(root, "execution-logs");
    var oldTime = DateTime.UtcNow.AddHours(-1);
    foreach (var file in Directory.GetFiles(dir)) File.SetLastWriteTimeUtc(file, oldTime);
    using var repository = new FileExecutionLogRepository(root);

    var closed = await repository.CloseAbandonedRunningAsync(start).ConfigureAwait(false);

    closed.Should().Be(1);
    File.GetLastWriteTimeUtc(Path.Combine(dir, "old-success.json")).Should().Be(oldTime);
    File.GetLastWriteTimeUtc(Path.Combine(dir, "old-running.json")).Should().BeAfter(oldTime);
    var running = await repository.QueryAsync(new ExecutionLogQuery { FinalStatus = "running" }).ConfigureAwait(false);
    running.Items.Should().BeEmpty();
    var rewritten = await repository.GetAsync("old-running").ConfigureAwait(false);
    rewritten!.FinalStatus.Should().Be("failure");
    rewritten.Details.Should().ContainSingle();
  }

  [Fact]
  public async Task SummaryCountIsZeroBeforeTheLoadAndCountsValidFilesAfterIt() {
    var root = CreateTempStorageRoot();
    var now = DateTimeOffset.UtcNow;
    WriteEntryFile(root, CreateEntry("entry-a", now, "Alpha", "success"));
    WriteEntryFile(root, CreateEntry("entry-b", now, "Bravo", "success"));
    await File.WriteAllTextAsync(Path.Combine(root, "execution-logs", "broken.json"), "{ not json").ConfigureAwait(false);
    await File.WriteAllTextAsync(Path.Combine(root, "execution-logs", "no-hierarchy.json"), """{ "id": "no-hierarchy", "objectRef": {} }""").ConfigureAwait(false);
    using var repository = new FileExecutionLogRepository(root);

    repository.SummaryCount.Should().Be(0);
    _ = await repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);

    repository.SummaryCount.Should().Be(2);
  }

  [Fact]
  public async Task DeletedPageFileIsSkippedAndRemovedFromLaterQueries() {
    var root = CreateTempStorageRoot();
    var now = DateTimeOffset.UtcNow;
    WriteEntryFile(root, CreateEntry("entry-a", now.AddMinutes(-2), "Alpha", "success"));
    WriteEntryFile(root, CreateEntry("entry-b", now.AddMinutes(-1), "Bravo", "success"));
    using var repository = new FileExecutionLogRepository(root);
    _ = await repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);

    File.Delete(Path.Combine(root, "execution-logs", "entry-b.json"));
    var first = await repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);
    var second = await repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);

    first.Items.Select(i => i.Id).Should().Equal("entry-a");
    second.Items.Select(i => i.Id).Should().Equal("entry-a");
    repository.SummaryCount.Should().Be(1);
  }

  [Fact]
  public async Task DamagedPageFileIsNotInThePage() {
    var root = CreateTempStorageRoot();
    var now = DateTimeOffset.UtcNow;
    WriteEntryFile(root, CreateEntry("entry-a", now.AddMinutes(-2), "Alpha", "success"));
    WriteEntryFile(root, CreateEntry("entry-b", now.AddMinutes(-1), "Bravo", "success"));
    using var repository = new FileExecutionLogRepository(root);
    _ = await repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);

    await File.WriteAllTextAsync(Path.Combine(root, "execution-logs", "entry-b.json"), "{ broken").ConfigureAwait(false);
    var page = await repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);

    page.Items.Select(i => i.Id).Should().Equal("entry-a");
  }

  [Fact]
  public async Task QueriesDuringParallelAddsDoNotThrowAndShowTheNewEntries() {
    var root = CreateTempStorageRoot();
    var now = DateTimeOffset.UtcNow;
    using var repository = new FileExecutionLogRepository(root);
    await repository.AddAsync(CreateEntry("seed", now.AddMinutes(-5), "Seed", "success")).ConfigureAwait(false);
    _ = await repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);

    var adds = Enumerable.Range(0, 50)
      .Select(i => repository.AddAsync(CreateEntry($"new-{i:D2}", now.AddSeconds(i), "New", "success")))
      .ToList();
    var queries = Enumerable.Range(0, 20)
      .Select(_ => repository.QueryAsync(new ExecutionLogQuery { PageSize = 200 }))
      .ToList();
    await Task.WhenAll(adds).ConfigureAwait(false);
    await Task.WhenAll(queries).ConfigureAwait(false);

    var all = await repository.QueryAsync(new ExecutionLogQuery { PageSize = 200 }).ConfigureAwait(false);
    all.Items.Should().HaveCount(51);
    all.Items[0].Id.Should().Be("new-49");
  }

  [Fact]
  public async Task VeryLargeEntryLoadsAndReadsInLessThanOneSecond() {
    var root = CreateTempStorageRoot();
    var now = DateTimeOffset.UtcNow;
    var large = CreateEntry("large", now, "Large Sequence", "success", detailCount: 12000);
    WriteEntryFile(root, large);
    new FileInfo(Path.Combine(root, "execution-logs", "large.json")).Length.Should().BeGreaterThan(1_500_000);
    using var repository = new FileExecutionLogRepository(root);

    var page = await repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);
    var watch = System.Diagnostics.Stopwatch.StartNew();
    var read = await repository.GetAsync("large").ConfigureAwait(false);
    watch.Stop();

    page.Items.Should().ContainSingle().Which.Details.Should().HaveCount(12000);
    read!.Details.Should().HaveCount(12000);
    watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1), "SC-004 sets 1 second for the detail of a 1.6 MB log");
  }

  internal static ExecutionLogEntry CreateEntry(
      string id, DateTimeOffset timestampUtc, string objectName, string status,
      int detailCount = 1, string? rootId = null, string? parentId = null, int depth = 0) => new() {
    Id = id,
    TimestampUtc = timestampUtc,
    ExecutionType = "command",
    FinalStatus = status,
    ObjectRef = new ExecutionObjectReference("command", id, objectName),
    Navigation = new ExecutionNavigationContext($"/authoring/commands/{id}", null),
    Hierarchy = new ExecutionHierarchyContext(rootId ?? id, parentId, depth, null),
    Summary = $"Summary of {id}",
    Details = Enumerable.Range(0, detailCount)
      .Select(i => new ExecutionDetailItem("step", $"Detail {i} of {id}", null, "normal"))
      .ToArray(),
    StepOutcomes = new[] { new ExecutionStepOutcome(1, "tap", "executed", null, null) },
    RetentionExpiresUtc = timestampUtc.AddDays(7)
  };

  internal static void WriteEntryFile(string storageRoot, ExecutionLogEntry entry) {
    var dir = Path.Combine(storageRoot, "execution-logs");
    Directory.CreateDirectory(dir);
    File.WriteAllText(Path.Combine(dir, entry.Id + ".json"), JsonSerializer.Serialize(entry, WebOptions));
  }

  internal static string CreateTempStorageRoot() {
    var root = Path.Combine(Path.GetTempPath(), "GameBot.UnitTests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    return root;
  }
}
