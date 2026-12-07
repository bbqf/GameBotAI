using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Queues;
using Xunit;
using Xunit.Abstractions;

#pragma warning disable CA2007

namespace GameBot.UnitTests.Queues;

/// <summary>
/// Feature 226: the file store of the saved queue run state. Each test uses a new temp folder.
/// </summary>
public sealed class FileQueueResumeStateStoreTests : IDisposable {
  private static readonly DateTimeOffset T0 = new(2026, 12, 7, 10, 0, 0, TimeSpan.FromHours(1));
  private readonly string _root;
  private readonly ITestOutputHelper _output;

  public FileQueueResumeStateStoreTests(ITestOutputHelper output) {
    _output = output;
    _root = Path.Combine(Path.GetTempPath(), "GameBotResumeStateTests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(_root);
  }

  public void Dispose() {
    try { Directory.Delete(_root, recursive: true); } catch { /* ignore */ }
  }

  private string FileFor(string queueId) => Path.Combine(_root, FileQueueResumeStateStore.FolderName, queueId + ".json");

  private static QueueResumeState Sample(string queueId = "q1") => new() {
    QueueId = queueId,
    TemplateId = "t1",
    SavedAt = T0,
    RunStartedAt = T0.AddHours(-4),
    OncePerRunPassDone = true,
    Entries = [
      new ResumeEntryState {
        Key = "e1",
        ScheduleSignature = "Timer|08:00:00|",
        TimeOfDayFiredOn = new DateOnly(2026, 12, 7),
        DailyRetryDueAt = T0.AddMinutes(5),
        DailyRetryAttempt = 2,
        RelativeFired = true,
        OncePerRunDoneThisCycle = true,
        RanThisRun = true
      }
    ],
    TimerFirings = [
      new ResumeBooking {
        Id = "b1",
        SequenceId = "s1",
        Option = "Timer",
        FireAt = T0.AddHours(4),
        EntryKey = "e1",
        Postponement = new ResumePostponement { RequestedAt = T0, TargetSequenceId = "s2", TargetKind = "TemplateTimer" }
      }
    ],
    OncePerRunFirings = [new ResumeBooking { Id = "b2", SequenceId = "s3", Option = "OncePerRun" }],
    NextCycleStartFirings = [new ResumeBooking { Id = "b3", SequenceId = "s4", Option = "AtQueueStart" }],
    EveryStepInjections = [new ResumeBooking { Id = "b4", SequenceId = "s5", Option = "EveryStep" }],
    LiveSchedules = [new ResumeLiveSchedule { SequenceId = "s6", FireAt = T0.AddMinutes(90) }],
    RunNextRequests = [new ResumeRunNext { EntryId = "e1", SequenceId = "s1", RequestedAt = T0 }]
  };

  [Fact]
  public async Task SaveThenLoadGivesEqualValues() {
    using var store = new FileQueueResumeStateStore(_root);
    var saved = Sample();

    await store.SaveAsync(saved);
    var result = await store.LoadAsync("q1");

    result.Problem.Should().BeNull();
    result.State.Should().NotBeNull();
    var loaded = result.State!;
    loaded.TemplateId.Should().Be("t1");
    loaded.SavedAt.Should().Be(T0);
    loaded.RunStartedAt.Should().Be(saved.RunStartedAt);
    loaded.OncePerRunPassDone.Should().BeTrue();
    loaded.Entries.Should().BeEquivalentTo(saved.Entries);
    loaded.TimerFirings.Should().BeEquivalentTo(saved.TimerFirings);
    loaded.OncePerRunFirings.Should().BeEquivalentTo(saved.OncePerRunFirings);
    loaded.NextCycleStartFirings.Should().BeEquivalentTo(saved.NextCycleStartFirings);
    loaded.EveryStepInjections.Should().BeEquivalentTo(saved.EveryStepInjections);
    loaded.LiveSchedules.Should().BeEquivalentTo(saved.LiveSchedules);
    loaded.RunNextRequests.Should().BeEquivalentTo(saved.RunNextRequests);
  }

  [Fact]
  public async Task MissingFileGivesMissing() {
    using var store = new FileQueueResumeStateStore(_root);

    var result = await store.LoadAsync("q1");

    result.State.Should().BeNull();
    result.Problem.Should().Be("missing");
  }

  [Fact]
  public async Task BadJsonGivesDamagedAndNoException() {
    using var store = new FileQueueResumeStateStore(_root);
    await File.WriteAllTextAsync(FileFor("q1"), "{ this is not json");

    var result = await store.LoadAsync("q1");

    result.State.Should().BeNull();
    result.Problem.Should().Be("damaged");
  }

  [Fact]
  public async Task OtherSchemaVersionGivesVersion() {
    using var store = new FileQueueResumeStateStore(_root);
    await File.WriteAllTextAsync(FileFor("q1"), "{\"schemaVersion\":2,\"queueId\":\"q1\",\"templateId\":\"t1\"}");

    var result = await store.LoadAsync("q1");

    result.State.Should().BeNull();
    result.Problem.Should().Be("version");
  }

  [Fact]
  public async Task OtherQueueIdInTheFileGivesQueue() {
    using var store = new FileQueueResumeStateStore(_root);
    await store.SaveAsync(Sample("q2"));
    File.Copy(FileFor("q2"), FileFor("q1"));

    var result = await store.LoadAsync("q1");

    result.State.Should().BeNull();
    result.Problem.Should().Be("queue");
  }

  [Fact]
  public async Task ALeftoverTempFileDoesNotChangeALoad() {
    using var store = new FileQueueResumeStateStore(_root);
    await store.SaveAsync(Sample());
    await File.WriteAllTextAsync(FileFor("q1") + ".tmp", "{ half");

    var result = await store.LoadAsync("q1");

    result.Problem.Should().BeNull();
    result.State!.TemplateId.Should().Be("t1");
  }

  [Fact]
  public async Task ASaveOverALeftoverTempFileWorks() {
    using var store = new FileQueueResumeStateStore(_root);
    await File.WriteAllTextAsync(FileFor("q1") + ".tmp", "{ half");

    await store.SaveAsync(Sample());

    File.Exists(FileFor("q1") + ".tmp").Should().BeFalse();
    (await store.LoadAsync("q1")).Problem.Should().BeNull();
  }

  [Theory]
  [InlineData("..\\x")]
  [InlineData("a/b")]
  [InlineData("..")]
  public async Task AnUnsafeQueueIdThrowsArgumentException(string queueId) {
    using var store = new FileQueueResumeStateStore(_root);

    await FluentActions.Awaiting(() => store.LoadAsync(queueId)).Should().ThrowAsync<ArgumentException>();
    await FluentActions.Awaiting(() => store.DeleteAsync(queueId)).Should().ThrowAsync<ArgumentException>();
    await FluentActions.Awaiting(() => store.SaveAsync(Sample(queueId))).Should().ThrowAsync<ArgumentException>();
  }

  [Fact]
  public async Task ADeleteOfAMissingFileDoesNotThrow() {
    using var store = new FileQueueResumeStateStore(_root);

    await FluentActions.Awaiting(() => store.DeleteAsync("q1")).Should().NotThrowAsync();
  }

  [Fact]
  public async Task ADeleteRemovesTheFileAndTheTempFile() {
    using var store = new FileQueueResumeStateStore(_root);
    await store.SaveAsync(Sample());
    await File.WriteAllTextAsync(FileFor("q1") + ".tmp", "x");

    await store.DeleteAsync("q1");

    File.Exists(FileFor("q1")).Should().BeFalse();
    File.Exists(FileFor("q1") + ".tmp").Should().BeFalse();
  }

  [Fact]
  public async Task UnknownJsonMembersAreIgnored() {
    using var store = new FileQueueResumeStateStore(_root);
    await store.SaveAsync(Sample());
    var text = await File.ReadAllTextAsync(FileFor("q1"));
    text = text.Replace("\"schemaVersion\": 1,", "\"schemaVersion\": 1, \"future\": {\"a\": 1},", StringComparison.Ordinal);
    await File.WriteAllTextAsync(FileFor("q1"), text);

    var result = await store.LoadAsync("q1");

    result.Problem.Should().BeNull();
    result.State!.Entries.Should().HaveCount(1);
  }

  [Fact]
  public async Task AnItemWithNoSequenceIdIsDroppedAndTheOthersStay() {
    using var store = new FileQueueResumeStateStore(_root);
    var json = "{\"schemaVersion\":1,\"queueId\":\"q1\",\"templateId\":\"t1\","
      + "\"timerFirings\":[{\"id\":\"a\",\"option\":\"Timer\"},{\"id\":\"b\",\"sequenceId\":\"s1\",\"option\":\"Timer\"}],"
      + "\"liveSchedules\":[{\"fireAt\":\"2026-12-07T10:00:00+01:00\"}],"
      + "\"runNextRequests\":[{\"entryId\":\"e1\"}]}";
    await File.WriteAllTextAsync(FileFor("q1"), json);

    var result = await store.LoadAsync("q1");

    result.Problem.Should().BeNull();
    result.State!.TimerFirings.Select(b => b.Id).Should().Equal("b");
    result.State.LiveSchedules.Should().BeEmpty();
    result.State.RunNextRequests.Should().BeEmpty();
    result.State.OncePerRunFirings.Should().BeEmpty();
  }

  [Fact]
  public async Task TimingOfALargeStateStaysInTheLooseLimits() {
    using var store = new FileQueueResumeStateStore(_root);
    var big = Sample() with {
      Entries = Enumerable.Range(0, 100).Select(i => new ResumeEntryState {
        Key = "e" + i,
        ScheduleSignature = "Timer|08:00:00|",
        TimeOfDayFiredOn = new DateOnly(2026, 12, 7)
      }).ToList(),
      TimerFirings = Enumerable.Range(0, 100).Select(i => new ResumeBooking {
        Id = "b" + i,
        SequenceId = "s" + i,
        Option = "Timer",
        FireAt = T0.AddMinutes(i),
        EntryKey = "e" + i
      }).ToList()
    };
    var saves = new List<double>();
    var loads = new List<double>();

    for (var run = 0; run < 20; run++) {
      var watch = Stopwatch.StartNew();
      await store.SaveAsync(big);
      saves.Add(watch.Elapsed.TotalMilliseconds);
      watch.Restart();
      var loaded = await store.LoadAsync("q1");
      loads.Add(watch.Elapsed.TotalMilliseconds);
      loaded.State!.Entries.Should().HaveCount(100);
    }

    var saveMedian = Median(saves);
    var loadMedian = Median(loads);
    _output.WriteLine($"Median save of 100 entries and 100 bookings: {saveMedian:F2} ms");
    _output.WriteLine($"Median load of 100 entries and 100 bookings: {loadMedian:F2} ms");
    saveMedian.Should().BeLessThan(200);
    loadMedian.Should().BeLessThan(500);
  }

  private static double Median(List<double> values) {
    var sorted = values.OrderBy(v => v).ToList();
    return sorted[sorted.Count / 2];
  }
}
