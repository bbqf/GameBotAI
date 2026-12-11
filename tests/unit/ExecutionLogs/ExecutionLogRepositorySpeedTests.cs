using FluentAssertions;
using GameBot.Domain.Logging;
using Xunit;

namespace GameBot.UnitTests.ExecutionLogs;

/// <summary>
/// Feature 229 (SC-003, SC-004): the list and the detail stay fast when the store reads the page files from disk.
/// The test uses 20,000 logs as a smaller model of the 100,000 logs of the installed service.
/// </summary>
[Collection(MemoryMeasurementGroup.Name)]
public sealed class ExecutionLogRepositorySpeedTests {
  private const int EntryCount = 20000;

  [Fact]
  public async Task QueriesAndDetailReadsAreFastWithManyLogs() {
    var root = ExecutionLogRepositorySummaryTests.CreateTempStorageRoot();
    try {
      var now = DateTimeOffset.UtcNow;
      for (var i = 0; i < EntryCount; i++) {
        ExecutionLogRepositorySummaryTests.WriteEntryFile(root,
          ExecutionLogRepositorySummaryTests.CreateEntry($"e-{i:D5}", now.AddSeconds(-i), $"Object {i % 50}", i % 3 == 0 ? "failure" : "success"));
      }

      using var repository = new FileExecutionLogRepository(root);
      _ = await repository.QueryAsync(new ExecutionLogQuery { PageSize = 1 }).ConfigureAwait(false);

      var watch = System.Diagnostics.Stopwatch.StartNew();
      var firstPage = await repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);
      var firstPageTime = watch.Elapsed;

      watch.Restart();
      var sorted = await repository.QueryAsync(new ExecutionLogQuery { SortBy = "objectName", SortDirection = "asc", FilterObjectName = "object 1" }).ConfigureAwait(false);
      var sortedTime = watch.Elapsed;

      watch.Restart();
      var detail = await repository.GetAsync("e-12345").ConfigureAwait(false);
      var detailTime = watch.Elapsed;

      firstPage.Items.Should().HaveCount(50);
      firstPage.Items[0].Id.Should().Be("e-00000");
      sorted.Items.Should().HaveCount(50);
      detail.Should().NotBeNull();
      firstPageTime.Should().BeLessThan(TimeSpan.FromMilliseconds(500));
      sortedTime.Should().BeLessThan(TimeSpan.FromMilliseconds(500));
      detailTime.Should().BeLessThan(TimeSpan.FromMilliseconds(100));
    }
    finally {
      if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
  }
}
