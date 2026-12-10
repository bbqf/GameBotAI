using FluentAssertions;
using GameBot.Domain.Logging;
using Xunit;

namespace GameBot.UnitTests.ExecutionLogs;

/// <summary>Feature 229 (FR-006): the standard log store sets one item for each upsert.</summary>
public sealed class FileStandardLogRepositoryDictionaryTests {
  [Fact]
  public async Task ManyNewAndRepeatedUpsertsGiveCorrectResults() {
    var root = Path.Combine(Path.GetTempPath(), "GameBot.UnitTests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    using var repository = new FileStandardLogRepository(root);
    var start = DateTimeOffset.UtcNow.AddHours(-1);

    for (var i = 0; i < 1000; i++) {
      await repository.UpsertAsync(CreateEntry(i, start, StandardLogResults.Running)).ConfigureAwait(false);
    }

    for (var i = 0; i < 1000; i++) {
      await repository.UpsertAsync(CreateEntry(i, start, i % 2 == 0 ? StandardLogResults.Success : StandardLogResults.Failure)).ConfigureAwait(false);
    }

    repository.EntryCount.Should().Be(1000);
    var entry = await repository.GetAsync("std-0007").ConfigureAwait(false);
    entry.Should().NotBeNull();
    entry!.Result.Should().Be(StandardLogResults.Failure);

    var page = await repository.QueryAsync(new StandardLogQuery { FilterStatus = StandardLogResults.Success, PageSize = 200 }).ConfigureAwait(false);
    page.Items.Should().HaveCount(200);
    page.Items.Should().OnlyContain(e => e.Result == StandardLogResults.Success);
    page.Items[0].Id.Should().Be("std-0998");
    page.NextCursor.Should().Be("200");

    var running = await repository.QueryAsync(new StandardLogQuery { FilterStatus = StandardLogResults.Running }).ConfigureAwait(false);
    running.Items.Should().BeEmpty();
  }

  [Fact]
  public void EntryCountIsZeroBeforeTheLoad() {
    var root = Path.Combine(Path.GetTempPath(), "GameBot.UnitTests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    using var repository = new FileStandardLogRepository(root);

    repository.EntryCount.Should().Be(0);
  }

  private static StandardLogEntry CreateEntry(int index, DateTimeOffset start, string result) => new() {
    Id = $"std-{index:D4}",
    Kind = StandardLogKinds.Sequence,
    QueueId = "queue-1",
    QueueName = "Queue",
    SequenceId = "seq-1",
    SequenceName = "Daily",
    StartedAtUtc = start.AddSeconds(index),
    Result = result,
    RetentionExpiresUtc = start.AddDays(7)
  };
}
