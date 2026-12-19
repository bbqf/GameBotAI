using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Commands.SelfReschedule;
using GameBot.Domain.Queues;
using GameBot.Domain.QueueTemplates;
using GameBot.Service.Services.QueueExecution;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

#pragma warning disable CA2007, CA1861, CA1859, CA2000

namespace GameBot.UnitTests.Queues;

/// <summary>
/// Feature 226: a resume after a service restart does not repeat work that is done, keeps bookings, and still does
/// the work that was missed. Each test runs the service two times on the same fakes and the same saved-state store.
/// </summary>
public sealed partial class QueueExecutionServiceTests {
  private sealed class InMemoryResumeStateStore : IQueueResumeStateStore {
    private readonly Dictionary<string, QueueResumeState> _states = new(StringComparer.Ordinal);
    private int _saves;
    public List<string> Ops { get; } = new();
    public string? ForcedProblem { get; set; }
    public int Saves => Volatile.Read(ref _saves);

    public QueueResumeState? Get(string queueId) { lock (_states) return _states.TryGetValue(queueId, out var s) ? s : null; }
    public void Put(QueueResumeState state) { lock (_states) _states[state.QueueId] = state; }

    public Task<QueueResumeStateLoadResult> LoadAsync(string queueId, CancellationToken ct = default) {
      lock (Ops) Ops.Add("load");
      if (ForcedProblem is not null) return Task.FromResult(new QueueResumeStateLoadResult(null, ForcedProblem));
      var state = Get(queueId);
      return Task.FromResult(state is null ? new QueueResumeStateLoadResult(null, "missing") : new QueueResumeStateLoadResult(state, null));
    }

    public Task SaveAsync(QueueResumeState state, CancellationToken ct = default) {
      lock (Ops) Ops.Add("save");
      Put(state);
      Interlocked.Increment(ref _saves);
      return Task.CompletedTask;
    }

    public Task DeleteAsync(string queueId, CancellationToken ct = default) {
      lock (Ops) Ops.Add("delete");
      lock (_states) _states.Remove(queueId);
      return Task.CompletedTask;
    }
  }

  private sealed class ThrowingRunStatisticsStore : ISequenceRunStatisticsStore {
    public Task RecordAsync(string queueId, string sequenceId, SequenceRunRecord record, CancellationToken ct = default) => Task.CompletedTask;
    public Task<IReadOnlyDictionary<string, SequenceRunStatistics>> GetForQueueAsync(string queueId, CancellationToken ct = default) =>
      throw new System.IO.IOException("disk gone");
    public Task<SequenceRunStatistics?> GetAsync(string queueId, string sequenceId, CancellationToken ct = default) => throw new System.IO.IOException("disk gone");
    public Task DeleteQueueAsync(string queueId, CancellationToken ct = default) => Task.CompletedTask;
  }

  private sealed class ResumeLogCapture : ILogger<QueueExecutionService> {
    private readonly List<(int EventId, LogLevel Level, string Message)> _entries = new();
    public IReadOnlyList<(int EventId, LogLevel Level, string Message)> Entries { get { lock (_entries) return _entries.ToList(); } }
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
      lock (_entries) _entries.Add((eventId.Id, logLevel, formatter(state, exception)));
    }
  }

  private static readonly DateOnly ResumeToday = new(2026, 12, 7);

  private static DateTimeOffset At(int hour, int minute = 0, int day = 7) => new(2026, 12, day, hour, minute, 0, TimeSpan.Zero);

  private static QueueTemplateEntry TodEntry(string id, int hour, int minute = 0) =>
    new() { EntryId = id, SequenceId = id, ScheduleType = ScheduleType.Timer, TimerTimeOfDay = new TimeOnly(hour, minute) };

  private static QueueTemplateEntry RelEntry(string id, TimeSpan offset) =>
    new() { EntryId = id, SequenceId = id, ScheduleType = ScheduleType.Timer, TimerRelativeOffset = offset };

  private static QueueTemplateEntry OnceEntry(string id) => new() { EntryId = id, SequenceId = id, ScheduleType = ScheduleType.OncePerRun };

  private static QueueTemplateEntry StartEntry(string id) => new() { EntryId = id, SequenceId = id, ScheduleType = ScheduleType.AtQueueStart };

  private static QueueExecutionService ResumeService(
      Harness h,
      InMemoryResumeStateStore store,
      IHostApplicationLifetime? lifetime = null,
      ISequenceRunStatisticsStore? stats = null,
      ILogger<QueueExecutionService>? logger = null,
      GameBot.Domain.Config.AppConfig? config = null)
    => new(h.Queues, h.Runtime, h.Templates, h.Sequences, h.Sessions, h.Log, logger ?? NullLogger<QueueExecutionService>.Instance, h.Registry,
      lifetime: lifetime, timeProvider: h.Clock, config: config, runStatistics: stats, resumeState: store);

  private static QueueResumeState SavedState(RunInput input) => new() {
    QueueId = "q1",
    TemplateId = "tpl-q1",
    SavedAt = input.SavedAt,
    RunStartedAt = input.RunStartedAt,
    OncePerRunPassDone = input.PassDone,
    Entries = input.Entries,
    TimerFirings = input.Timers
  };

  private sealed record RunInput(
    DateTimeOffset SavedAt,
    DateTimeOffset RunStartedAt,
    IReadOnlyList<ResumeEntryState> Entries,
    IReadOnlyList<ResumeBooking> Timers,
    bool PassDone = false);

  private static ResumeEntryState TodState(string key, DateOnly? firedOn, int hour = 8, DateTimeOffset? retryDue = null, int? retryAttempt = null) => new() {
    Key = key,
    ScheduleSignature = $"Timer|{hour:00}:00:00|",
    TimeOfDayFiredOn = firedOn,
    DailyRetryDueAt = retryDue,
    DailyRetryAttempt = retryAttempt
  };

  private static async Task StopHostAsync(FakeLifetime lifetime, IQueueExecutionService service, string queueId) {
    lifetime.FireStopping();
    await WaitUntilStoppedAsync(service, queueId);
  }

  private static async Task SettleAsync() => await Task.Delay(800);

  // ── US1: a restart does not repeat work that is done ──────────────────────

  [Fact]
  public async Task Resume_DoesNotFireATimeOfDayEntryThatFiredBeforeTheRestart() {
    var clock = new FakeTimeProvider(At(8, 5));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { TodEntry("T", 8) }, cycle: true);
    var store = new InMemoryResumeStateStore();
    using var life1 = new FakeLifetime();
    var first = ResumeService(h, store, life1);

    await first.StartAsync("q1");
    await WaitForAsync(() => h.Sequences.Executed.Contains("T"));
    await WaitForAsync(() => store.Get("q1")?.Entries.Any(e => e.TimeOfDayFiredOn is not null) == true);
    await StopHostAsync(life1, first, "q1");
    store.Get("q1").Should().NotBeNull("the file stays when the host stops");

    h.Sequences.Executed.Clear();
    clock.Advance(TimeSpan.FromMinutes(115));
    var second = ResumeService(h, store);
    await second.StartAsync("q1", QueueStartMode.Resume);
    await SettleAsync();

    h.Sequences.Executed.Should().BeEmpty("the entry fired before the restart");
    h.Registry.TryGet("q1", out var handle).Should().BeTrue();
    handle.Schedule!.ComputeNextDue(handle, clock.GetLocalNow()).Should().Be(At(8, 0, day: 8));

    clock.Advance(TimeSpan.FromHours(22));
    await WaitForAsync(() => h.Sequences.Executed.Contains("T"));
    await second.StopAsync("q1");
    h.Sequences.Executed.Should().Contain("T");
  }

  [Fact]
  public async Task Resume_DoesNotRunAgainAOncePerRunEntryOrARelativeTimerThatAreDone() {
    var clock = new FakeTimeProvider(At(6));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { OnceEntry("A"), RelEntry("R1", TimeSpan.FromHours(2)), RelEntry("R2", TimeSpan.FromHours(20)) });
    var store = new InMemoryResumeStateStore();
    using var life1 = new FakeLifetime();
    var first = ResumeService(h, store, life1);

    await first.StartAsync("q1");
    await WaitForAsync(() => h.Sequences.Executed.Contains("A"));
    clock.Advance(TimeSpan.FromHours(2));
    await WaitForAsync(() => h.Sequences.Executed.Contains("R1"));
    await WaitForAsync(() => store.Get("q1")?.Entries.Any(e => e.Key == "R1" && e.RelativeFired) == true);
    await StopHostAsync(life1, first, "q1");

    h.Sequences.Executed.Clear();
    clock.Advance(TimeSpan.FromHours(1));
    var second = ResumeService(h, store);
    await second.StartAsync("q1", QueueStartMode.Resume);
    await SettleAsync();

    h.Sequences.Executed.Should().BeEmpty("A and R1 are done");
    h.Registry.TryGet("q1", out var handle).Should().BeTrue();
    handle.Schedule!.ComputeNextDue(handle, clock.GetLocalNow()).Should().Be(At(6).AddHours(20), "the anchor is the saved run start");

    clock.Advance(TimeSpan.FromHours(18));
    await WaitForAsync(() => h.Sequences.Executed.Contains("R2"));
    await WaitUntilStoppedAsync(second, "q1");
    h.Sequences.Executed.Should().Equal("R2");
    store.Get("q1").Should().BeNull("the file is deleted when the run ends and the host runs");
  }

  [Fact]
  public async Task Resume_KeepsABookingAndFiresItAtItsBookedTime() {
    var clock = new FakeTimeProvider(At(6));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { RelEntry("R", TimeSpan.FromHours(20)) });
    var store = new InMemoryResumeStateStore();
    using var life1 = new FakeLifetime();
    var first = ResumeService(h, store, life1);

    await first.StartAsync("q1");
    await WaitForAsync(() => h.Registry.TryGet("q1", out var hd) && hd.Schedule is not null);
    h.Coordinator.ScheduleSelf("q1", "S", SelfRescheduleOption.Timer, new TimeOnly(14, 0), null)
      .Outcome.Should().Be(SelfRescheduleOutcome.Scheduled);
    await WaitForAsync(() => store.Get("q1")?.TimerFirings.Any(b => b.SequenceId == "S") == true);
    await StopHostAsync(life1, first, "q1");

    h.Sequences.Executed.Clear();
    clock.Advance(TimeSpan.FromHours(4));
    var second = ResumeService(h, store);
    await second.StartAsync("q1", QueueStartMode.Resume);
    await SettleAsync();
    h.Sequences.Executed.Should().BeEmpty("the booking is for 14:00");

    clock.Advance(TimeSpan.FromHours(4));
    await WaitForAsync(() => h.Sequences.Executed.Contains("S"));
    await second.StopAsync("q1");
    h.Sequences.Executed.Count(id => id == "S").Should().Be(1);
  }

  [Fact]
  public async Task Resume_RunsAgainTheAtQueueStartEntries() {
    var clock = new FakeTimeProvider(At(6));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { StartEntry("AS"), RelEntry("R", TimeSpan.FromHours(20)) });
    var store = new InMemoryResumeStateStore();
    using var life1 = new FakeLifetime();
    var first = ResumeService(h, store, life1);

    await first.StartAsync("q1");
    await WaitForAsync(() => h.Sequences.Executed.Contains("AS"));
    await WaitForAsync(() => store.Get("q1") is not null);
    await StopHostAsync(life1, first, "q1");

    h.Sequences.Executed.Clear();
    var second = ResumeService(h, store);
    await second.StartAsync("q1", QueueStartMode.Resume);
    await WaitForAsync(() => h.Sequences.Executed.Contains("AS"));
    await second.StopAsync("q1");

    h.Sequences.Executed.Should().Equal("AS");
  }

  [Fact]
  public async Task ManualStart_DeletesTheOldStateAndFiresTheEntryAgain() {
    var clock = new FakeTimeProvider(At(8, 5));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { TodEntry("T", 8) }, cycle: true);
    var store = new InMemoryResumeStateStore();
    using var life1 = new FakeLifetime();
    var first = ResumeService(h, store, life1);
    await first.StartAsync("q1");
    await WaitForAsync(() => h.Sequences.Executed.Contains("T"));
    await WaitForAsync(() => store.Get("q1")?.Entries.Any(e => e.TimeOfDayFiredOn is not null) == true);
    await StopHostAsync(life1, first, "q1");

    h.Sequences.Executed.Clear();
    lock (store.Ops) store.Ops.Clear();
    clock.Advance(TimeSpan.FromMinutes(115));
    var second = ResumeService(h, store);
    await second.StartAsync("q1");
    await WaitForAsync(() => h.Sequences.Executed.Contains("T"));
    await second.StopAsync("q1");

    h.Sequences.Executed.Should().Contain("T", "a manual start does not read the saved state");
    lock (store.Ops) {
      store.Ops.First().Should().Be("delete", "the old file goes before the first save");
      store.Ops.Should().NotContain("load");
    }
  }

  [Fact]
  public async Task Resume_ContinuesAPartialOncePerRunPassOfACyclingQueue() {
    var clock = new FakeTimeProvider(At(6));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { OnceEntry("A"), OnceEntry("B"), OnceEntry("C") }, cycle: true);
    var blockC = true;
    h.Sequences.Handler = async (id, ct) => {
      if (id == "C" && Volatile.Read(ref blockC)) await Task.Delay(Timeout.Infinite, ct);
      return FakeSequenceExecution.Success(id);
    };
    var store = new InMemoryResumeStateStore();
    using var life1 = new FakeLifetime();
    var first = ResumeService(h, store, life1);

    await first.StartAsync("q1");
    await WaitForAsync(() => h.Sequences.Executed.Contains("C"));
    await WaitForAsync(() => store.Get("q1")?.Entries.Count(e => e.OncePerRunDoneThisCycle) == 2);
    await StopHostAsync(life1, first, "q1");

    h.Sequences.Executed.Clear();
    Volatile.Write(ref blockC, false);
    var second = ResumeService(h, store);
    await second.StartAsync("q1", QueueStartMode.Resume);
    await WaitForAsync(() => h.Sequences.Executed.Count >= 1);
    await second.StopAsync("q1");

    h.Sequences.Executed.First().Should().Be("C", "A and B are done in this cycle");
  }

  [Fact]
  public async Task Resume_RunsAgainABookingThatWasInFlightWhenTheHostStopped() {
    var clock = new FakeTimeProvider(At(6));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { RelEntry("R", TimeSpan.FromHours(20)) });
    var blockS = true;
    h.Sequences.Handler = async (id, ct) => {
      if (id == "S" && Volatile.Read(ref blockS)) await Task.Delay(Timeout.Infinite, ct);
      return FakeSequenceExecution.Success(id);
    };
    var store = new InMemoryResumeStateStore();
    using var life1 = new FakeLifetime();
    var first = ResumeService(h, store, life1);

    await first.StartAsync("q1");
    await WaitForAsync(() => h.Registry.TryGet("q1", out var hd) && hd.Schedule is not null);
    h.Coordinator.ScheduleSelf("q1", "S", SelfRescheduleOption.Timer, null, TimeSpan.FromHours(1));
    await WaitForAsync(() => store.Get("q1")?.TimerFirings.Any(b => b.SequenceId == "S") == true);
    var savesBefore = store.Saves;
    clock.Advance(TimeSpan.FromHours(1));
    await WaitForAsync(() => h.Sequences.Executed.Contains("S"));
    await WaitForAsync(() => store.Saves > savesBefore);
    await Task.Delay(200);
    store.Get("q1")!.TimerFirings.Should().ContainSingle(b => b.SequenceId == "S", "a save during the firing keeps the booking");
    await StopHostAsync(life1, first, "q1");

    h.Sequences.Executed.Clear();
    Volatile.Write(ref blockS, false);
    var second = ResumeService(h, store);
    await second.StartAsync("q1", QueueStartMode.Resume);
    await WaitForAsync(() => h.Sequences.Executed.Contains("S"));
    await second.StopAsync("q1");

    h.Sequences.Executed.Count(id => id == "S").Should().Be(1);
  }

  // ── US2: a restart still does the work that was missed ────────────────────

  [Fact]
  public async Task Resume_WithNoFileFiresAnEntryThatDidNotRunToday() {
    var clock = new FakeTimeProvider(At(9));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { TodEntry("T", 8) }, cycle: true);
    var store = new InMemoryResumeStateStore();
    var service = ResumeService(h, store, stats: new InMemoryRunStatisticsStore());

    await service.StartAsync("q1", QueueStartMode.Resume);
    await WaitForAsync(() => h.Sequences.Executed.Contains("T"));
    await service.StopAsync("q1");

    h.Sequences.Executed.Should().Contain("T");
  }

  [Fact]
  public async Task Resume_FiresABookingThatFellDueDuringTheDownTimeOneTime() {
    var clock = new FakeTimeProvider(At(9, 30));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { RelEntry("R", TimeSpan.FromHours(20)) });
    var store = new InMemoryResumeStateStore();
    store.Put(SavedState(new RunInput(At(8, 30), At(6), Array.Empty<ResumeEntryState>(),
      new[] { new ResumeBooking { Id = "b1", SequenceId = "S", Option = "Timer", FireAt = At(9) } })));
    var service = ResumeService(h, store);

    await service.StartAsync("q1", QueueStartMode.Resume);
    await WaitForAsync(() => h.Sequences.Executed.Contains("S"));
    await SettleAsync();
    await service.StopAsync("q1");

    h.Sequences.Executed.Count(id => id == "S").Should().Be(1);
  }

  [Fact]
  public async Task Resume_KeepsTheDailyRetryThatWasArmedBeforeTheRestart() {
    var clock = new FakeTimeProvider(At(8, 10));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { TodEntry("T", 8) }, cycle: true);
    var store = new InMemoryResumeStateStore();
    store.Put(SavedState(new RunInput(At(8, 5), At(6), new[] { TodState("T", ResumeToday, retryDue: At(8, 30), retryAttempt: 1) }, Array.Empty<ResumeBooking>())));
    var service = ResumeService(h, store);

    await service.StartAsync("q1", QueueStartMode.Resume);
    await SettleAsync();
    h.Sequences.Executed.Should().BeEmpty("the entry fired and its retry is not due");

    clock.Advance(TimeSpan.FromMinutes(21));
    await WaitForAsync(() => h.Sequences.Executed.Contains("T"));
    await service.StopAsync("q1");

    h.Sequences.Executed.Count(id => id == "T").Should().Be(1);
  }

  [Fact]
  public async Task Resume_WithADamagedFileUsesTheRunRecordsAndLogsIt() {
    var clock = new FakeTimeProvider(At(9));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { TodEntry("T", 8) }, cycle: true);
    var store = new InMemoryResumeStateStore { ForcedProblem = "damaged" };
    var log = new ResumeLogCapture();
    var service = ResumeService(h, store, stats: new InMemoryRunStatisticsStore(), logger: log);

    await service.StartAsync("q1", QueueStartMode.Resume);
    await WaitForAsync(() => h.Sequences.Executed.Contains("T"));
    await service.StopAsync("q1");

    h.Sequences.Executed.Should().Contain("T");
    log.Entries.Should().Contain(e => e.EventId == 7312 && e.Message.Contains("damaged", StringComparison.Ordinal));
  }

  [Fact]
  public async Task Resume_WithAFileOfAnotherTemplateUsesTheRunRecords() {
    var clock = new FakeTimeProvider(At(9));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { TodEntry("T", 8) }, cycle: true);
    var store = new InMemoryResumeStateStore();
    store.Put(SavedState(new RunInput(At(8, 5), At(6), new[] { TodState("T", ResumeToday) }, Array.Empty<ResumeBooking>())) with { TemplateId = "other-template" });
    var log = new ResumeLogCapture();
    var service = ResumeService(h, store, stats: new InMemoryRunStatisticsStore(), logger: log);

    await service.StartAsync("q1", QueueStartMode.Resume);
    await WaitForAsync(() => h.Sequences.Executed.Contains("T"));
    await service.StopAsync("q1");

    h.Sequences.Executed.Should().Contain("T", "the state of another template is not used");
    log.Entries.Should().Contain(e => e.EventId == 7312 && e.Message.Contains("template", StringComparison.Ordinal));
  }

  [Fact]
  public async Task Resume_AStateFromYesterdayDoesNotSkipTheEntryOfToday() {
    var clock = new FakeTimeProvider(At(9));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { TodEntry("T", 8) }, cycle: true);
    var store = new InMemoryResumeStateStore();
    store.Put(SavedState(new RunInput(At(23, 50, day: 6), At(6, day: 6), new[] { TodState("T", ResumeToday.AddDays(-1)) }, Array.Empty<ResumeBooking>())));
    var service = ResumeService(h, store);

    await service.StartAsync("q1", QueueStartMode.Resume);
    await WaitForAsync(() => h.Sequences.Executed.Contains("T"));
    await service.StopAsync("q1");

    h.Sequences.Executed.Should().Contain("T");
  }

  [Fact]
  public async Task Resume_WhenTheRunRecordsCannotBeReadDoesTheFullCatchUp() {
    var clock = new FakeTimeProvider(At(9));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { TodEntry("T", 8) }, cycle: true);
    var store = new InMemoryResumeStateStore { ForcedProblem = "damaged" };
    var log = new ResumeLogCapture();
    var service = ResumeService(h, store, stats: new ThrowingRunStatisticsStore(), logger: log);

    await service.StartAsync("q1", QueueStartMode.Resume);
    await WaitForAsync(() => h.Sequences.Executed.Contains("T"));
    await service.StopAsync("q1");

    h.Sequences.Executed.Should().Contain("T");
    log.Entries.Should().Contain(e => e.EventId == 7314);
  }

  [Fact]
  public async Task Resume_AChangedTemplateGivesNoDoneStateToANewOrChangedEntry() {
    var clock = new FakeTimeProvider(At(7, 30));
    var h = new Harness(clock);
    // e1 moved from 08:00 to 07:00. e2 is new. e9 was removed.
    AddQueueWithEntries(h, "q1", new[] { TodEntry("e1", 7), TodEntry("e2", 7) }, cycle: true);
    var store = new InMemoryResumeStateStore();
    store.Put(SavedState(new RunInput(At(7, 20), At(6), new[] { TodState("e1", ResumeToday, hour: 8), TodState("e9", ResumeToday) }, Array.Empty<ResumeBooking>())));
    var log = new ResumeLogCapture();
    var service = ResumeService(h, store, logger: log);

    await service.StartAsync("q1", QueueStartMode.Resume);
    await WaitForAsync(() => h.Sequences.Executed.Contains("e1") && h.Sequences.Executed.Contains("e2"));
    await service.StopAsync("q1");

    h.Sequences.Executed.Should().Contain(new[] { "e1", "e2" });
    log.Entries.Count(e => e.EventId == 7316).Should().Be(2, "one dropped state for the changed entry and one for the removed entry");
  }

  [Fact]
  public async Task Resume_AfterALongStopFiresADueBookingAndAnEntryOneTimeEach() {
    var clock = new FakeTimeProvider(At(9));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { TodEntry("T", 8) }, cycle: true);
    var store = new InMemoryResumeStateStore();
    store.Put(SavedState(new RunInput(At(8, 30, day: 4), At(6, day: 4), new[] { TodState("T", ResumeToday.AddDays(-3)) },
      new[] { new ResumeBooking { Id = "b1", SequenceId = "S", Option = "Timer", FireAt = At(9, day: 4) } })));
    var service = ResumeService(h, store);

    await service.StartAsync("q1", QueueStartMode.Resume);
    await WaitForAsync(() => h.Sequences.Executed.Contains("T") && h.Sequences.Executed.Contains("S"));
    await SettleAsync();
    await service.StopAsync("q1");

    h.Sequences.Executed.Count(id => id == "T").Should().Be(1);
    h.Sequences.Executed.Count(id => id == "S").Should().Be(1);
  }

  [Fact]
  public async Task Resume_FallbackContinuesAPartialPassOfACyclingQueue() {
    var clock = new FakeTimeProvider(At(9));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { OnceEntry("A"), OnceEntry("B"), OnceEntry("C") }, cycle: true);
    var stats = new InMemoryRunStatisticsStore();
    foreach (var id in new[] { "A", "B" }) {
      await stats.RecordAsync("q1", id, new SequenceRunRecord { StartedAt = At(8, 45), EndedAt = At(8, 50), Status = SequenceRunStatus.Success });
    }
    var store = new InMemoryResumeStateStore();
    var service = ResumeService(h, store, stats: stats);

    await service.StartAsync("q1", QueueStartMode.Resume);
    await WaitForAsync(() => h.Sequences.Executed.Count >= 1);
    await service.StopAsync("q1");

    h.Sequences.Executed.First().Should().Be("C", "the run records mark A and B as done");
  }

  // ── US3: the operator can see why an entry was skipped ────────────────────

  [Fact]
  public async Task Resume_FromStateLogsOneLinePerSkippedEntryWithTheNextDueTime() {
    var clock = new FakeTimeProvider(At(10));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { TodEntry("T", 8) }, cycle: true);
    var store = new InMemoryResumeStateStore();
    store.Put(SavedState(new RunInput(At(9, 50), At(6), new[] { TodState("T", ResumeToday) }, Array.Empty<ResumeBooking>())));
    var log = new ResumeLogCapture();
    var service = ResumeService(h, store, logger: log);

    await service.StartAsync("q1", QueueStartMode.Resume);
    await SettleAsync();
    h.Registry.TryGet("q1", out var handle).Should().BeTrue();
    var nextDue = handle.Schedule!.ComputeNextDue(handle, clock.GetLocalNow());
    await service.StopAsync("q1");

    log.Entries.Should().ContainSingle(e => e.EventId == 7310);
    var skipped = log.Entries.Where(e => e.EventId == 7311).ToList();
    skipped.Should().ContainSingle();
    skipped[0].Message.Should().Contain("saved state").And.Contain("2026-12-08 08:00:00Z");
    nextDue.Should().Be(At(8, 0, day: 8), "the monitor reads the same schedule and shows the same next due time");
    h.Sequences.Executed.Should().BeEmpty();
  }

  [Fact]
  public async Task Resume_FallbackLogsTheStateProblemTheMarkedCountAndOneLinePerSkippedEntry() {
    var clock = new FakeTimeProvider(At(9));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { TodEntry("T", 8) }, cycle: true);
    var stats = new InMemoryRunStatisticsStore();
    await stats.RecordAsync("q1", "T", new SequenceRunRecord { StartedAt = At(8, 0), EndedAt = At(8, 5), Status = SequenceRunStatus.Success });
    var store = new InMemoryResumeStateStore();
    var log = new ResumeLogCapture();
    var service = ResumeService(h, store, stats: stats, logger: log);

    await service.StartAsync("q1", QueueStartMode.Resume);
    await SettleAsync();
    await service.StopAsync("q1");

    h.Sequences.Executed.Should().BeEmpty("the run record shows that the entry is done");
    log.Entries.Should().Contain(e => e.EventId == 7312);
    log.Entries.Should().Contain(e => e.EventId == 7313);
    log.Entries.Where(e => e.EventId == 7311).Should().ContainSingle().Which.Message.Should().Contain("run record");
  }

  // ── Feature 237: a watchdog restart keeps and reads the resume state ──────

  [Fact]
  public async Task WatchdogRestart_DoesNotRunAgainAOncePerRunEntryThatIsDone() {
    var clock = new FakeTimeProvider(At(6));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { OnceEntry("A"), RelEntry("R", TimeSpan.FromHours(20)) });
    var store = new InMemoryResumeStateStore();
    using var life = new FakeLifetime();
    var service = ResumeService(h, store, life);

    await service.StartAsync("q1");
    await WaitForAsync(() => h.Sequences.Executed.Contains("A"));
    await WaitForAsync(() => store.Get("q1")?.Entries.Any(e => e.Key == "A" && e.OncePerRunDoneThisCycle) == true);
    h.Sequences.Executed.Clear();
    int opsBefore;
    lock (store.Ops) opsBefore = store.Ops.Count;

    await service.RestartForWatchdogAsync("q1");
    await SettleAsync();

    h.Sequences.Executed.Should().BeEmpty("A is done and the restart reads the saved state");
    store.Get("q1").Should().NotBeNull();
    lock (store.Ops) store.Ops.Skip(opsBefore).Should().Contain("load").And.NotContain("delete");
    await service.StopAsync("q1");
  }

  [Fact]
  public async Task WatchdogRestart_DoesNotFireATimeOfDayEntryThatFiredToday() {
    var clock = new FakeTimeProvider(At(8, 5));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { TodEntry("T", 8) }, cycle: true);
    var store = new InMemoryResumeStateStore();
    using var life = new FakeLifetime();
    var service = ResumeService(h, store, life);

    await service.StartAsync("q1");
    await WaitForAsync(() => h.Sequences.Executed.Contains("T"));
    await WaitForAsync(() => store.Get("q1")?.Entries.Any(e => e.TimeOfDayFiredOn is not null) == true);
    h.Sequences.Executed.Clear();

    await service.RestartForWatchdogAsync("q1");
    await SettleAsync();

    h.Sequences.Executed.Should().BeEmpty("the entry fired today");
    h.Registry.TryGet("q1", out var handle).Should().BeTrue();
    handle.Schedule!.ComputeNextDue(handle, clock.GetLocalNow()).Should().Be(At(8, 0, day: 8));
    await service.StopAsync("q1");
  }

  [Fact]
  public async Task WatchdogRestart_KeepsABookingAndTheRelativeTimerAnchor() {
    var clock = new FakeTimeProvider(At(6));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { RelEntry("R", TimeSpan.FromHours(20)) });
    var store = new InMemoryResumeStateStore();
    using var life = new FakeLifetime();
    var service = ResumeService(h, store, life);

    await service.StartAsync("q1");
    await WaitForAsync(() => h.Registry.TryGet("q1", out var hd) && hd.Schedule is not null);
    h.Coordinator.ScheduleSelf("q1", "S", SelfRescheduleOption.Timer, new TimeOnly(14, 0), null)
      .Outcome.Should().Be(SelfRescheduleOutcome.Scheduled);
    await WaitForAsync(() => store.Get("q1")?.TimerFirings.Any(b => b.SequenceId == "S") == true);

    clock.Advance(TimeSpan.FromHours(1));
    await service.RestartForWatchdogAsync("q1");
    await SettleAsync();

    h.Registry.TryGet("q1", out var handle).Should().BeTrue();
    handle.Schedule!.ComputeNextDue(handle, clock.GetLocalNow()).Should().Be(At(14), "the booking is kept");
    h.Sequences.Executed.Should().BeEmpty();
    await service.StopAsync("q1");
  }

  [Fact]
  public async Task WatchdogRestart_WithNoUsableStateUsesTheRunRecords() {
    var clock = new FakeTimeProvider(At(6));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { RelEntry("R", TimeSpan.FromHours(20)) });
    var store = new InMemoryResumeStateStore();
    var log = new ResumeLogCapture();
    using var life = new FakeLifetime();
    var service = ResumeService(h, store, life, logger: log);

    await service.StartAsync("q1");
    await WaitForAsync(() => store.Get("q1") is not null);
    store.ForcedProblem = "damaged";

    await service.RestartForWatchdogAsync("q1");
    await SettleAsync();

    log.Entries.Should().Contain(e => e.EventId == 7312 && e.Message.Contains("(WatchdogRestart)", StringComparison.Ordinal));
    await service.StopAsync("q1");
  }

  [Fact]
  public async Task WatchdogStop_SavesLastAndKeepsTheFile() {
    var clock = new FakeTimeProvider(At(6));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { RelEntry("R", TimeSpan.FromHours(20)) });
    var store = new InMemoryResumeStateStore();
    using var life = new FakeLifetime();
    var service = ResumeService(h, store, life);

    await service.StartAsync("q1");
    await WaitForAsync(() => store.Get("q1") is not null);
    lock (store.Ops) store.Ops.Clear();

    await service.RestartForWatchdogAsync("q1");
    await SettleAsync();

    string[] ops;
    lock (store.Ops) ops = store.Ops.ToArray();
    var firstLoad = Array.IndexOf(ops, "load");
    firstLoad.Should().BeGreaterThan(0);
    ops.Take(firstLoad).Should().Contain("save").And.NotContain("delete");
    await service.StopAsync("q1");
  }

  [Fact]
  public async Task WatchdogRestart_WhenTheNewStartDoesNotOccurKeepsTheFile() {
    var clock = new FakeTimeProvider(At(6));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { RelEntry("R", TimeSpan.FromHours(20)) });
    var store = new InMemoryResumeStateStore();
    using var life = new FakeLifetime();
    var service = ResumeService(h, store, life);

    await service.StartAsync("q1");
    await WaitForAsync(() => store.Get("q1") is not null);
    await h.Queues.DeleteAsync("q1");
    lock (store.Ops) store.Ops.Clear();

    var outcome = await service.RestartForWatchdogAsync("q1");
    await SettleAsync();

    outcome.Should().Be(QueueStartOutcome.NotFound);
    store.Get("q1").Should().NotBeNull();
    lock (store.Ops) store.Ops.Should().NotContain("delete");
  }

  [Fact]
  public async Task StopByThePerson_DeletesTheFile() {
    var clock = new FakeTimeProvider(At(6));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { RelEntry("R", TimeSpan.FromHours(20)) });
    var store = new InMemoryResumeStateStore();
    using var life = new FakeLifetime();
    var service = ResumeService(h, store, life);

    await service.StartAsync("q1");
    await WaitForAsync(() => store.Get("q1") is not null);
    await service.StopAsync("q1");

    store.Get("q1").Should().BeNull("a stop by a person ends the run for good");
  }
}
