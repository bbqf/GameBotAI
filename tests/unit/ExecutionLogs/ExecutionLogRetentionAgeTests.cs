using System.Diagnostics;
using FluentAssertions;
using GameBot.Domain.Logging;
using Xunit;

namespace GameBot.UnitTests.ExecutionLogs;

public sealed class ExecutionLogRetentionAgeTests : IDisposable {
  private static readonly TimeSpan Retention = TimeSpan.FromDays(7);
  private readonly string _root = Path.Combine(Path.GetTempPath(), "GameBot.UnitTests", Guid.NewGuid().ToString("N"));
  private readonly FileExecutionLogRepository _repository;
  private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

  public ExecutionLogRetentionAgeTests() {
    Directory.CreateDirectory(_root);
    _repository = new FileExecutionLogRepository(_root);
  }

  private string LogDir => Path.Combine(_root, "execution-logs");

  public void Dispose() {
    _repository.Dispose();
    try { Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
  }

  [Fact]
  public async Task OldEntryWithMaxStoredEndDateIsDeleted() {
    await _repository.AddAsync(Entry("a", _now.AddDays(-10), "success", DateTimeOffset.MaxValue)).ConfigureAwait(false);

    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);

    result.DeletedEntries.Should().Be(1);
    File.Exists(Path.Combine(LogDir, "a.json")).Should().BeFalse();
    (await _repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false)).Items.Should().BeEmpty();
  }

  [Fact]
  public async Task OldEntryWithFarStoredEndDateIsDeleted() {
    var ts = _now.AddDays(-10);
    await _repository.AddAsync(Entry("a", ts, "success", ts.AddDays(30))).ConfigureAwait(false);

    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);

    result.DeletedEntries.Should().Be(1);
  }

  [Fact]
  public async Task NewEntryWithPastStoredEndDateStays() {
    await _repository.AddAsync(Entry("a", _now.AddDays(-2), "success", _now.AddDays(-1))).ConfigureAwait(false);

    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);

    result.DeletedEntries.Should().Be(0);
    (await _repository.GetAsync("a").ConfigureAwait(false)).Should().NotBeNull();
  }

  [Fact]
  public async Task OldRunningEntryStays() {
    await _repository.AddAsync(Entry("a", _now.AddDays(-10), "running", _now.AddDays(-9))).ConfigureAwait(false);

    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);

    result.DeletedEntries.Should().Be(0);
    (await _repository.GetAsync("a").ConfigureAwait(false)).Should().NotBeNull();
  }

  [Fact]
  public async Task EntryWithFutureTimestampStays() {
    await _repository.AddAsync(Entry("a", _now.AddDays(1), "success", _now.AddDays(-9))).ConfigureAwait(false);

    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);

    result.DeletedEntries.Should().Be(0);
  }

  [Fact]
  public async Task OldChildOfRunningRootIsDeleted() {
    await _repository.AddAsync(Entry("root", _now.AddDays(-1), "running", _now.AddDays(5))).ConfigureAwait(false);
    await _repository.AddAsync(Entry("child", _now.AddDays(-10), "success", _now.AddDays(5), "root")).ConfigureAwait(false);

    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);

    result.DeletedEntries.Should().Be(1);
    (await _repository.GetAsync("child").ConfigureAwait(false)).Should().BeNull();
    (await _repository.GetAsync("root").ConfigureAwait(false)).Should().NotBeNull();
  }

  [Fact]
  public async Task ZeroRetentionThrows() {
    Func<Task> act = () => _repository.DeleteExpiredAsync(_now, TimeSpan.Zero);

    await act.Should().ThrowAsync<ArgumentOutOfRangeException>().ConfigureAwait(false);
  }

  [Fact]
  public async Task OldBrokenJsonFileIsDeletedAndCountedAsStrayFile() {
    await _repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);
    var broken = StrayFile("broken.json", "{", 10);

    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);

    File.Exists(broken).Should().BeFalse();
    result.DeletedStrayFiles.Should().Be(1);
    result.DeletedEntries.Should().Be(0);
  }

  [Fact]
  public async Task OldTmpFileIsDeleted() {
    await _repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);
    var tmp = StrayFile("x.tmp", "partial", 10);

    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);

    File.Exists(tmp).Should().BeFalse();
    result.DeletedStrayFiles.Should().Be(1);
  }

  [Fact]
  public async Task NewBrokenJsonAndTmpFilesStay() {
    await _repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);
    var broken = StrayFile("broken.json", "{", 1);
    var tmp = StrayFile("x.tmp", "partial", 1);

    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);

    File.Exists(broken).Should().BeTrue();
    File.Exists(tmp).Should().BeTrue();
    result.DeletedStrayFiles.Should().Be(0);
  }

  [Fact]
  public async Task ValidEntryFileIsNotCountedAsStrayFile() {
    await _repository.AddAsync(Entry("a", _now.AddDays(-1), "success", _now.AddDays(5))).ConfigureAwait(false);
    File.SetLastWriteTimeUtc(Path.Combine(LogDir, "a.json"), _now.UtcDateTime.AddDays(-1));

    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);

    result.DeletedStrayFiles.Should().Be(0);
    File.Exists(Path.Combine(LogDir, "a.json")).Should().BeTrue();
  }

  [Fact]
  public async Task FailedDeleteKeepsEntryAndReportsError() {
    await _repository.AddAsync(Entry("a", _now.AddDays(-10), "success", _now)).ConfigureAwait(false);
    _repository.DeleteFileForTests = _ => throw new IOException("locked");

    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);

    result.DeletedEntries.Should().Be(0);
    result.FailedDeletes.Should().Be(1);
    result.FirstError.Should().Contain("locked");
    (await _repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false)).Items.Should().ContainSingle();
  }

  [Fact]
  public async Task TwoFailedDeletesGiveOneFirstError() {
    await _repository.AddAsync(Entry("a", _now.AddDays(-10), "success", _now)).ConfigureAwait(false);
    await _repository.AddAsync(Entry("b", _now.AddDays(-10), "success", _now)).ConfigureAwait(false);
    var calls = 0;
    _repository.DeleteFileForTests = _ => throw new IOException("locked " + (++calls));

    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);

    result.FailedDeletes.Should().Be(2);
    result.FirstError.Should().Be("locked 1");
  }

  [Fact]
  public async Task NextCycleDeletesEntryAfterFailure() {
    await _repository.AddAsync(Entry("a", _now.AddDays(-10), "success", _now)).ConfigureAwait(false);
    _repository.DeleteFileForTests = _ => throw new IOException("locked");
    await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);
    _repository.DeleteFileForTests = File.Delete;

    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);

    result.DeletedEntries.Should().Be(1);
    result.FailedDeletes.Should().Be(0);
    (await _repository.GetAsync("a").ConfigureAwait(false)).Should().BeNull();
  }

  [Fact]
  public async Task FailedStrayDeleteDoesNotStopTheCycle() {
    await _repository.AddAsync(Entry("a", _now.AddDays(-10), "success", _now)).ConfigureAwait(false);
    var broken = StrayFile("broken.json", "{", 10);
    _repository.DeleteFileForTests = path => {
      if (string.Equals(path, broken, StringComparison.Ordinal)) throw new IOException("locked");
      File.Delete(path);
    };

    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);

    result.FailedDeletes.Should().Be(1);
    result.DeletedEntries.Should().Be(1);
    result.DeletedStrayFiles.Should().Be(0);
  }

  [Fact]
  public async Task UnauthorizedAccessIsHandledLikeIoError() {
    await _repository.AddAsync(Entry("a", _now.AddDays(-10), "success", _now)).ConfigureAwait(false);
    _repository.DeleteFileForTests = _ => throw new UnauthorizedAccessException("denied");

    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);

    result.DeletedEntries.Should().Be(0);
    result.FailedDeletes.Should().Be(1);
    result.FirstError.Should().Contain("denied");
  }

  [Fact]
  public async Task EntryWhoseFileIsAlreadyGoneIsRemovedFromList() {
    await _repository.AddAsync(Entry("a", _now.AddDays(-10), "success", _now)).ConfigureAwait(false);
    await _repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);
    File.Delete(Path.Combine(LogDir, "a.json"));

    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);

    result.DeletedEntries.Should().Be(1);
    (await _repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false)).Items.Should().BeEmpty();
  }

  [Fact]
  [Trait("Category", "Performance")]
  public async Task TenThousandExpiredEntriesAreDeletedInUnderFiveSeconds() {
    for (var i = 0; i < 10_000; i++) {
      await _repository.AddAsync(Entry("e" + i, _now.AddDays(-10), "success", _now)).ConfigureAwait(false);
    }
    await _repository.QueryAsync(new ExecutionLogQuery()).ConfigureAwait(false);

    var sw = Stopwatch.StartNew();
    var result = await _repository.DeleteExpiredAsync(_now, Retention).ConfigureAwait(false);
    sw.Stop();

    result.DeletedEntries.Should().Be(10_000);
    sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
  }

  private string StrayFile(string name, string content, int ageDays) {
    var path = Path.Combine(LogDir, name);
    File.WriteAllText(path, content);
    File.SetLastWriteTimeUtc(path, _now.UtcDateTime.AddDays(-ageDays));
    return path;
  }

  private static ExecutionLogEntry Entry(string id, DateTimeOffset timestampUtc, string status, DateTimeOffset retentionExpiresUtc, string? rootId = null)
    => new() {
      Id = id,
      TimestampUtc = timestampUtc,
      ExecutionType = "command",
      FinalStatus = status,
      ObjectRef = new ExecutionObjectReference("command", id, id),
      Navigation = new ExecutionNavigationContext($"/authoring/commands/{id}", null),
      Hierarchy = rootId is null ? new ExecutionHierarchyContext(id, null, 0, null) : new ExecutionHierarchyContext(rootId, rootId, 1, null),
      Summary = "Summary",
      RetentionExpiresUtc = retentionExpiresUtc
    };
}
