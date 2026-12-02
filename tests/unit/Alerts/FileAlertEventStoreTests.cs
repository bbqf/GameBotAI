using FluentAssertions;
using GameBot.Domain.Alerts;
using Xunit;

namespace GameBot.UnitTests.Alerts;

public sealed class FileAlertEventStoreTests : IDisposable {
  private readonly string _root = Path.Combine(Path.GetTempPath(), "GameBot.UnitTests", Guid.NewGuid().ToString("N"));

  private static readonly System.Text.Json.JsonSerializerOptions WebOptions = new(System.Text.Json.JsonSerializerDefaults.Web);

  private string EventsDir => Path.Combine(_root, "alert-events");

  public void Dispose() {
    try {
      if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
    catch (IOException) {
      // A temp folder that stays is not a test failure.
    }
  }

  internal static AlertEvent Make(DateTimeOffset at, string status = AlertEventStatuses.Success, string? queue = "Farm A", string? text = null) =>
    AlertEvent.Create(at, AlertEventKinds.Run, status, "q1", queue, "s1", "Daily", text);

  [Fact]
  public async Task AppendThenSnapshotGivesTheEventAsync() {
    using var store = new FileAlertEventStore(_root);
    var e = Make(DateTimeOffset.UtcNow);

    store.Append(e);

    store.Snapshot().Should().ContainSingle().Which.Should().Be(e);
    (await store.PendingWrites.ReadAsync().ConfigureAwait(false)).Should().Be(e);
  }

  [Fact]
  public async Task WriteAsyncAddsOneLineToTheFileOfTheUtcDayAsync() {
    using var store = new FileAlertEventStore(_root);
    var e = Make(new DateTimeOffset(2026, 12, 2, 23, 59, 0, TimeSpan.Zero));

    await store.WriteAsync(e, CancellationToken.None).ConfigureAwait(false);
    await store.WriteAsync(Make(new DateTimeOffset(2026, 12, 2, 1, 0, 0, TimeSpan.Zero)), CancellationToken.None).ConfigureAwait(false);

    var file = Path.Combine(EventsDir, "alert-events-20261202.jsonl");
    File.Exists(file).Should().BeTrue();
    (await File.ReadAllLinesAsync(file).ConfigureAwait(false)).Should().HaveCount(2);
  }

  [Fact]
  public async Task FileHasNoNullFieldsAsync() {
    using var store = new FileAlertEventStore(_root);
    var e = AlertEvent.Create(DateTimeOffset.UtcNow, AlertEventKinds.Device, AlertEventStatuses.LiveAgain, "q1", null, null, null, null);

    await store.WriteAsync(e, CancellationToken.None).ConfigureAwait(false);

    var line = (await File.ReadAllLinesAsync(Directory.GetFiles(EventsDir).Single()).ConfigureAwait(false)).Single();
    line.Should().NotContain("null");
    line.Should().Contain("\"status\":\"liveAgain\"");
  }

  [Fact]
  public async Task LoadFromTwoDayFilesGivesTimeOrderAsync() {
    using var writer = new FileAlertEventStore(_root);
    var late = Make(new DateTimeOffset(2026, 12, 3, 8, 0, 0, TimeSpan.Zero), AlertEventStatuses.Failure);
    var early = Make(new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero));
    await writer.WriteAsync(late, CancellationToken.None).ConfigureAwait(false);
    await writer.WriteAsync(early, CancellationToken.None).ConfigureAwait(false);

    using var reader = new FileAlertEventStore(_root);
    await reader.EnsureLoadedAsync(CancellationToken.None).ConfigureAwait(false);

    reader.Snapshot().Select(x => x.Id).Should().Equal(early.Id, late.Id);
  }

  [Fact]
  public async Task BrokenLineIsSkippedAndOtherLinesLoadAsync() {
    using var writer = new FileAlertEventStore(_root);
    var good = Make(new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero));
    await writer.WriteAsync(good, CancellationToken.None).ConfigureAwait(false);
    var file = Path.Combine(EventsDir, "alert-events-20261202.jsonl");
    await File.AppendAllTextAsync(file, "{ this is not json\n").ConfigureAwait(false);

    var reported = new List<(string File, int Count)>();
    using var reader = new FileAlertEventStore(_root) { OnSkippedLines = (f, c) => reported.Add((f, c)) };
    await reader.EnsureLoadedAsync(CancellationToken.None).ConfigureAwait(false);

    reader.Snapshot().Should().ContainSingle().Which.Id.Should().Be(good.Id);
    reported.Should().ContainSingle().Which.Count.Should().Be(1);
  }

  [Fact]
  public async Task FileWithAnotherNameIsIgnoredAsync() {
    Directory.CreateDirectory(EventsDir);
    var e = Make(DateTimeOffset.UtcNow);
    await File.WriteAllTextAsync(Path.Combine(EventsDir, "other.jsonl"), System.Text.Json.JsonSerializer.Serialize(e, WebOptions) + "\n").ConfigureAwait(false);

    using var store = new FileAlertEventStore(_root);
    await store.EnsureLoadedAsync(CancellationToken.None).ConfigureAwait(false);

    store.Snapshot().Should().BeEmpty();
  }

  [Fact]
  public async Task DeleteOlderThanRemovesOldFilesAndRewritesTheBoundaryFileAsync() {
    using var store = new FileAlertEventStore(_root);
    var old = Make(new DateTimeOffset(2026, 11, 20, 8, 0, 0, TimeSpan.Zero));
    var beforeCut = Make(new DateTimeOffset(2026, 12, 1, 6, 0, 0, TimeSpan.Zero));
    var afterCut = Make(new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero));
    var recent = Make(new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero));
    foreach (var e in new[] { old, beforeCut, afterCut, recent }) {
      store.Append(e);
      await store.WriteAsync(e, CancellationToken.None).ConfigureAwait(false);
    }

    var removed = await store.DeleteOlderThanAsync(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero), CancellationToken.None).ConfigureAwait(false);

    removed.Should().Be(2);
    store.Snapshot().Select(x => x.Id).Should().Equal(afterCut.Id, recent.Id);
    File.Exists(Path.Combine(EventsDir, "alert-events-20261120.jsonl")).Should().BeFalse();
    (await File.ReadAllLinesAsync(Path.Combine(EventsDir, "alert-events-20261201.jsonl")).ConfigureAwait(false)).Should().ContainSingle();
    File.Exists(Path.Combine(EventsDir, "alert-events-20261202.jsonl")).Should().BeTrue();
    Directory.GetFiles(EventsDir, "*.tmp").Should().BeEmpty();
  }

  [Fact]
  public async Task DeleteOlderThanWithNothingOldReturnsZeroAsync() {
    using var store = new FileAlertEventStore(_root);
    var e = Make(DateTimeOffset.UtcNow);
    store.Append(e);
    await store.WriteAsync(e, CancellationToken.None).ConfigureAwait(false);

    var removed = await store.DeleteOlderThanAsync(DateTimeOffset.UtcNow.AddDays(-1), CancellationToken.None).ConfigureAwait(false);

    removed.Should().Be(0);
    store.Snapshot().Should().ContainSingle();
  }

  [Fact]
  public async Task AppendDuringDeleteStaysAsync() {
    using var store = new FileAlertEventStore(_root);
    var old = Make(DateTimeOffset.UtcNow.AddDays(-10));
    store.Append(old);
    await store.WriteAsync(old, CancellationToken.None).ConfigureAwait(false);

    var delete = store.DeleteOlderThanAsync(DateTimeOffset.UtcNow.AddDays(-5), CancellationToken.None);
    var fresh = Make(DateTimeOffset.UtcNow);
    store.Append(fresh);
    await delete.ConfigureAwait(false);

    store.Snapshot().Should().ContainSingle().Which.Id.Should().Be(fresh.Id);
  }

  [Fact]
  public async Task ClearRemovesAllEventsFromMemoryAndDiskAsync() {
    using var store = new FileAlertEventStore(_root);
    foreach (var at in new[] { DateTimeOffset.UtcNow.AddDays(-3), DateTimeOffset.UtcNow.AddMinutes(-1) }) {
      var e = Make(at);
      store.Append(e);
      await store.WriteAsync(e, CancellationToken.None).ConfigureAwait(false);
    }

    var removed = await store.ClearAsync(CancellationToken.None).ConfigureAwait(false);

    removed.Should().Be(2);
    store.Snapshot().Should().BeEmpty();
    Directory.GetFiles(EventsDir, "alert-events-*.jsonl").Should().BeEmpty();
    using var reader = new FileAlertEventStore(_root);
    reader.Snapshot().Should().BeEmpty();
  }

  [Fact]
  public async Task ClearWithNoEventsReturnsZeroAsync() {
    using var store = new FileAlertEventStore(_root);

    (await store.ClearAsync(CancellationToken.None).ConfigureAwait(false)).Should().Be(0);
  }

  [Fact]
  public async Task EventFromBeforeTheClearIsNotWrittenOrKeptAsync() {
    using var store = new FileAlertEventStore(_root);
    var pending = Make(DateTimeOffset.UtcNow.AddSeconds(-1));
    store.Append(pending);

    await store.ClearAsync(CancellationToken.None).ConfigureAwait(false);
    // The writer gets the event from the channel after the clear.
    await store.WriteAsync(pending, CancellationToken.None).ConfigureAwait(false);
    store.Append(Make(DateTimeOffset.UtcNow.AddSeconds(-5)));

    store.Snapshot().Should().BeEmpty();
    (Directory.Exists(EventsDir) ? Directory.GetFiles(EventsDir) : []).Should().BeEmpty();
  }

  [Fact]
  public async Task EventAfterTheClearIsKeptAndWrittenAsync() {
    using var store = new FileAlertEventStore(_root);
    await store.ClearAsync(CancellationToken.None).ConfigureAwait(false);
    var fresh = Make(DateTimeOffset.UtcNow.AddSeconds(1));

    store.Append(fresh);
    await store.WriteAsync(fresh, CancellationToken.None).ConfigureAwait(false);

    store.Snapshot().Should().ContainSingle().Which.Id.Should().Be(fresh.Id);
    Directory.GetFiles(EventsDir, "alert-events-*.jsonl").Should().ContainSingle();
  }
}
