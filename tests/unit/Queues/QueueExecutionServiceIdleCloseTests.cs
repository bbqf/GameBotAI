using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Config;
using GameBot.Domain.Emulators;
using GameBot.Domain.Queues;
using GameBot.Domain.QueueTemplates;
using GameBot.Domain.Sessions;
using GameBot.Emulator.Management;
using GameBot.Service.Services.Emulators;
using GameBot.Service.Services.EnsureEmulatorRunning;
using GameBot.Service.Services.EnsureGameRunning;
using GameBot.Service.Services.Notifications;
using GameBot.Service.Services.QueueExecution;
using GameBot.UnitTests.Emulators;
using Microsoft.Extensions.Logging;
using Xunit;

#pragma warning disable CA2007, CA2000, CA1034, CA1861 // CA1034: nested so that the tests can use the queue harness

namespace GameBot.UnitTests.Queues;

public sealed partial class QueueExecutionServiceTests {
  /// <summary>Feature 240: the run loop closes the emulator during a long gap and starts it for a due task.</summary>
  public sealed class QueueExecutionServiceIdleCloseTests : IDisposable {
    private static readonly DateTimeOffset Start = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    private sealed class EventLogger : ILogger<QueueExecutionService> {
      private readonly object _lock = new();
      private readonly List<(int Id, string Message)> _entries = new();
      public IReadOnlyList<(int Id, string Message)> Entries { get { lock (_lock) { return _entries.ToArray(); } } }
      public IReadOnlyList<string> Of(int id) => Entries.Where(e => e.Id == id).Select(e => e.Message).ToList();
      public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
      public bool IsEnabled(LogLevel logLevel) => true;
      public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
        lock (_lock) { _entries.Add((eventId.Id, formatter(state, exception))); }
      }
    }

    private readonly string _root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gb-idleclose-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _clock = new(Start);
    private readonly FakeQueueRepository _queues = new();
    private readonly FakeTemplateRepository _templates = new();
    private readonly FakeSequenceExecution _sequences = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly RecordingExecutionLog _log = new();
    private readonly QueueRunRegistry _registry = new();
    private readonly DeviceClaimRegistry _claims = new();
    private readonly FakeEnsureGameRunning _game = new();
    private readonly FakeEnsureEmulatorRunning _start = new();
    private readonly FakeEmulatorProvider _provider = new();
    private readonly AlertRecorder _alerts = new();
    private readonly EventLogger _logger = new();
    private readonly FileIdleCloseSettingsStore _settings;
    private readonly object _eventsLock = new();
    private readonly List<string> _events = new();

    public QueueExecutionServiceIdleCloseTests() {
      _settings = new FileIdleCloseSettingsStore(_root);
      _provider.Add(2, "PNS", running: true);
      _provider.Add(3, "Other", running: true);
      _start.OnExecute = () => Record("start");
      _sessions.OnCreate = () => Record("bind");
      _game.OnExecute = () => Record("game");
      _sequences.Handler = (id, _) => {
        Record("run:" + id);
        return Task.FromResult(FakeSequenceExecution.Success(id));
      };
    }

    public void Dispose() {
      foreach (var handle in _registry.Snapshot()) {
        try { handle.Cts.Cancel(); }
        catch (ObjectDisposedException) { }
      }
      if (System.IO.Directory.Exists(_root)) System.IO.Directory.Delete(_root, recursive: true);
    }

    private void Record(string item) { lock (_eventsLock) { _events.Add(item); } }
    private IReadOnlyList<string> Events { get { lock (_eventsLock) { return _events.ToArray(); } } }
    private void ClearEvents() { lock (_eventsLock) { _events.Clear(); } }

    private QueueExecutionService NewService(bool liveness = false) {
      var usage = new EmulatorUsage(_queues, _claims, _registry, new FileEmulatorJobStore(_root));
      var closer = new QueueIdleEmulatorCloser(_settings, new EmulatorProviderRegistry([_provider]), _sessions, usage, _start);
      var config = new AppConfig { QueueDeviceWatchdogStartAttempts = 3, QueueDeviceWatchdogStartRetryDelayMs = 10 };
      return new QueueExecutionService(_queues, new QueueRuntimeStore(), _templates, _sequences, _sessions, _log, _logger, _registry,
        timeProvider: _clock, ensureGameRunning: _game, ensureEmulatorRunning: _start, deviceClaims: _claims, config: config,
        notifications: _alerts, liveness: liveness ? new FakeSessionLivenessService { Options = new DeviceLivenessOptions { QueueCheckIntervalMs = 10 } } : null,
        idleCloser: closer);
    }

    private static QueueTemplateEntry Relative(string id, double minutes) =>
      new() { EntryId = "e-" + id, SequenceId = id, ScheduleType = ScheduleType.Timer, TimerRelativeOffset = TimeSpan.FromMinutes(minutes) };

    private ExecutionQueue AddQueue(params QueueTemplateEntry[] entries) {
      var template = new QueueTemplate { Id = "tpl-q1", Name = "T-q1" };
      foreach (var entry in entries) template.Entries.Add(entry);
      _templates.Add(template);
      var queue = new ExecutionQueue {
        Id = "q1", Name = "Q-q1", EmulatorSerial = "emulator-5558", EmulatorInstanceName = "PNS",
        LinkedTemplateId = "tpl-q1", PauseWhenIdle = true
      };
      _queues.Add(queue);
      return queue;
    }

    private QueueRunHandle Handle => _registry.TryGet("q1", out var handle) ? handle : throw new InvalidOperationException("no run");

    private async Task<QueueExecutionService> StartAndCloseAsync(bool liveness = false, params QueueTemplateEntry[] entries) {
      AddQueue(entries.Length > 0 ? entries : new[] { Relative("A", 30), Relative("Z", 600) });
      var service = NewService(liveness);
      await service.StartAsync("q1");
      await WaitForCloseAsync(1);
      ClearEvents();
      return service;
    }

    private Task WaitForCloseAsync(int count) => WaitForAsync(() => _logger.Of(1180).Count >= count);

    private static Task SettleAsync(int ms = 700) => Task.Delay(ms);

    // ── Close ────────────────────────────────────────────────────────────

    [Fact]
    public async Task AGapOfThirtyMinutesStopsTheInstanceAndTheSession() {
      var service = await StartAndCloseAsync();

      _provider.StopTargets.Should().ContainSingle().Which.Name.Should().Be("PNS");
      _sessions.Stopped.Should().ContainSingle();
      _sessions.ActiveCount.Should().Be(0);
      Handle.SessionId.Should().BeNull();
      Handle.IsEmulatorIdleClosed.Should().BeTrue();
      Handle.IdlePausedUntil.Should().Be(Start.AddMinutes(30));
      _sessions.HomeCount.Should().Be(0);
      service.IsEmulatorIdleClosed("q1").Should().BeTrue();
      service.IsEmulatorIdleClosed("none").Should().BeFalse();
      await service.StopAsync("q1");
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(20, true)]
    [InlineData(30, false)]
    public async Task AShortGapOrNoPauseWhenIdleDoesNotStopTheInstance(int minutes, bool pauseWhenIdle) {
      AddQueue(Relative("A", minutes)).PauseWhenIdle = pauseWhenIdle;
      var service = NewService();
      await service.StartAsync("q1");
      await SettleAsync();

      _provider.StopTargets.Should().BeEmpty();
      Handle.IsEmulatorIdleClosed.Should().BeFalse();
      Handle.IsIdlePaused.Should().Be(pauseWhenIdle);
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task AFailedStopKeepsTheSessionAndGivesTheUsualIdlePause() {
      _provider.StopFails = true;
      AddQueue(Relative("A", 30));
      var service = NewService();
      await service.StartAsync("q1");
      await WaitForAsync(() => _sessions.HomeCount == 1);

      _sessions.HomeCount.Should().Be(1);
      _sessions.Stopped.Should().BeEmpty();
      Handle.SessionId.Should().NotBeNull();
      Handle.IsEmulatorIdleClosed.Should().BeFalse();
      Handle.IsIdlePaused.Should().BeTrue();
      _logger.Of(1181).Should().ContainSingle().Which.Should().Contain("q1").And.Contain("PNS").And.Contain("30 minutes");
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task AChangedLimitAppliesToTheNextIdlePauseOnly() {
      _settings.SaveMinutes(45);
      AddQueue(Relative("A", 30), Relative("Z", 600));
      var service = NewService();
      await service.StartAsync("q1");
      await WaitForAsync(() => _sessions.HomeCount == 1);

      _settings.SaveMinutes(20);
      await SettleAsync();
      _provider.StopTargets.Should().BeEmpty("the current gap does not change");

      _clock.Advance(TimeSpan.FromMinutes(30));
      await WaitForCloseAsync(1);
      _provider.StopTargets.Should().ContainSingle();
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task TheCloseChangesOnlyTheInstanceOfTheQueueAndKeepsTheDeviceClaim() {
      var service = await StartAndCloseAsync();

      _provider.Instances.Single(i => i.Name == "PNS").Running.Should().BeFalse();
      _provider.Instances.Single(i => i.Name == "Other").Running.Should().BeTrue();
      _claims.TryClaim("emulator-5558", "account-backup:j1", "Account backup").Should().BeFalse("the queue keeps its claim");
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task TheCloseWritesTheServiceLogEntry() {
      var service = await StartAndCloseAsync();

      _logger.Of(1180).Should().ContainSingle().Which.Should().Contain("q1").And.Contain("PNS").And.Contain("30 minutes");
      await service.StopAsync("q1");
    }

    // ── Start ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADueTaskStartsTheEmulatorBindsStartsTheGameAndThenRuns(bool liveness) {
      var service = await StartAndCloseAsync(liveness);

      _clock.Advance(TimeSpan.FromMinutes(29));
      await SettleAsync();
      Events.Should().BeEmpty("no start occurs before the due time");

      _clock.Advance(TimeSpan.FromMinutes(1));
      await WaitForAsync(() => Events.Contains("run:A"));

      Events.Where(e => e != "game").Should().ContainInOrder("start", "bind", "run:A");
      Events.ToList().IndexOf("game").Should().BeGreaterThan(Events.ToList().IndexOf("bind"))
        .And.BeLessThan(Events.ToList().IndexOf("run:A"));
      _logger.Of(1182).Should().ContainSingle().Which.Should().Contain("q1").And.Contain("PNS").And.Contain("30 minutes");
      await WaitForCloseAsync(2);
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task TheTaskRunsAfterSixtySecondsWhenTheGameIsNotInFront() {
      var service = await StartAndCloseAsync();
      _game.Outcome = EnsureGameRunningOutcome.GameNotRunning;
      _clock.AutoAdvanceTimers = true;
      var from = Start.AddMinutes(30);

      _clock.Advance(TimeSpan.FromMinutes(30));
      await WaitForAsync(() => Events.Contains("run:A"));

      Events.Count(e => e == "game").Should().BeGreaterThan(5);
      (_clock.GetUtcNow() - from).Should().BeGreaterThanOrEqualTo(TimeSpan.FromSeconds(60));
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task AnErrorOfTheGameStartContinuesTheWaitAndThenTheTaskRuns() {
      var service = await StartAndCloseAsync();
      _game.OnExecute = () => {
        Record("game");
        throw new InvalidOperationException("adb gave an error");
      };
      _clock.AutoAdvanceTimers = true;

      _clock.Advance(TimeSpan.FromMinutes(30));
      await WaitForAsync(() => Events.Contains("run:A"));

      Events.Should().Contain("run:A");
      Events.Count(e => e == "game").Should().BeGreaterThan(5);
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task TheWatchBindsALostSessionWhileTheEmulatorIsOpen() {
      AddQueue(Relative("A", 10));
      var service = NewService(liveness: true);
      await service.StartAsync("q1");
      await WaitForAsync(() => _sessions.ActiveCount == 1 && Handle.Schedule is not null);
      var first = Handle.SessionId!;

      _sessions.StopSession(first);
      Handle.SessionId = null;
      await WaitForAsync(() => Handle.SessionId is not null);

      Handle.SessionId.Should().NotBeNull().And.NotBe(first);
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task WithNoLinkedGameThereIsNoWait() {
      var service = await StartAndCloseAsync();
      _game.Outcome = EnsureGameRunningOutcome.NoLinkedGame;

      _clock.Advance(TimeSpan.FromMinutes(30));
      await WaitForAsync(() => Events.Contains("run:A"), 3000);

      Events.Count(e => e == "game").Should().Be(1);
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task AStopRequestEndsTheWaitForTheGame() {
      var service = await StartAndCloseAsync();
      _game.Outcome = EnsureGameRunningOutcome.GameNotRunning;
      _clock.Advance(TimeSpan.FromMinutes(30));
      await WaitForAsync(() => Events.Contains("game"));

      var stop = service.StopAsync("q1");

      (await Task.WhenAny(stop, Task.Delay(3000))).Should().Be(stop);
      Events.Should().NotContain("run:A");
      _sessions.ActiveCount.Should().Be(0);
    }

    [Fact]
    public async Task ALiveScheduleThatIsDueEarlierStartsTheEmulatorEarlier() {
      var service = await StartAndCloseAsync();
      service.ScheduleRelative("q1", "L", TimeSpan.FromMinutes(5));

      _clock.Advance(TimeSpan.FromMinutes(5));
      await WaitForAsync(() => Events.Contains("run:L"));

      Events.Should().ContainInOrder("start", "bind", "run:L");
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task APauseAResumeAndATemplateChangeDoNotStartTheEmulator() {
      var service = await StartAndCloseAsync();

      Handle.RequestOperatorPause(_clock.GetLocalNow());
      await WaitForAsync(() => Handle.OperatorPause == OperatorPauseState.Paused);
      Handle.ReleaseOperatorPause();
      await SettleAsync();
      Handle.RequestAutoApply(_clock.GetLocalNow());
      await SettleAsync();
      Handle.TakeAutoApplyRequest();
      await SettleAsync();

      Events.Should().BeEmpty();
      Handle.IsEmulatorIdleClosed.Should().BeTrue();
      Handle.IsIdlePaused.Should().BeTrue("the hold starts again after the resume");
      _provider.StopTargets.Should().ContainSingle();
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task APauseThatEndsAfterTheDueTimeStartsTheEmulatorAfterTheResume() {
      var service = await StartAndCloseAsync();
      Handle.RequestOperatorPause(_clock.GetLocalNow());
      await WaitForAsync(() => Handle.OperatorPause == OperatorPauseState.Paused);

      _clock.Advance(TimeSpan.FromMinutes(40));
      await SettleAsync();
      Events.Should().BeEmpty();

      Handle.ReleaseOperatorPause();
      await WaitForAsync(() => Events.Contains("run:A"));
      Events.Should().ContainInOrder("start", "bind", "run:A");
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task AnEmulatorThatSomebodyStartedByHandIsUsedAndNotClosedAgain() {
      var service = await StartAndCloseAsync();
      _provider.Instances.Single(i => i.Name == "PNS").Running = true;
      await SettleAsync();
      _provider.StopTargets.Should().ContainSingle();

      _clock.Advance(TimeSpan.FromMinutes(30));
      await WaitForAsync(() => Events.Contains("run:A"));

      await service.StopAsync("q1");
    }

    [Fact]
    public async Task AStopDuringTheIdleCloseStartsNothing() {
      var service = await StartAndCloseAsync();
      var handle = Handle;

      await service.StopAsync("q1");

      Events.Should().BeEmpty();
      handle.IsEmulatorIdleClosed.Should().BeFalse();
      _provider.Calls.Should().Equal("stop PNS");
      _log.Summary.Should().Contain("stopped manually");
    }

    [Fact]
    public async Task TheCloseAndTheStartWriteNoExecutionLogEntry() {
      var service = await StartAndCloseAsync(liveness: true);

      _clock.Advance(TimeSpan.FromMinutes(30));
      await WaitForAsync(() => Events.Contains("run:A"));
      await WaitForCloseAsync(2);

      _log.SequenceEntries.Should().BeEmpty();
      await service.StopAsync("q1");
    }

    // ── Failed start ─────────────────────────────────────────────────────

    [Fact]
    public async Task AFailedGroupDoesTheTriesAndTheRunGoesOn() {
      var service = await StartAndCloseAsync();
      _start.Outcome = EnsureEmulatorRunningOutcome.RecoveryTimedOut;
      var before = _start.Calls;

      _clock.Advance(TimeSpan.FromMinutes(30));
      await WaitForAsync(() => _logger.Of(1183).Count == 1);

      (_start.Calls - before).Should().Be(3);
      service.IsRunning("q1").Should().BeTrue();
      service.IsStartingEmulator("q1").Should().BeFalse();
      Handle.IsEmulatorIdleClosed.Should().BeTrue();
      Handle.IsIdlePaused.Should().BeFalse();
      Handle.Liveness.Snapshot().MarkState.Should().Be("not_live");
      Events.Should().NotContain("run:A");
      _logger.Of(1183).Single().Should().Contain("q1").And.Contain("PNS").And.Contain("30 minutes").And.Contain("3 tries");
      _logger.Entries.Should().NotContain(e => e.Message.Contains("watchdog", StringComparison.OrdinalIgnoreCase));
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task TheNextGroupStartsTenMinutesAfterTheFailedGroup() {
      var service = await StartAndCloseAsync(liveness: true);
      _start.Outcome = EnsureEmulatorRunningOutcome.RecoveryTimedOut;
      var before = _start.Calls;
      _clock.Advance(TimeSpan.FromMinutes(30));
      await WaitForAsync(() => _logger.Of(1183).Count == 1);

      _clock.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));
      await SettleAsync();
      (_start.Calls - before).Should().Be(3);

      _clock.Advance(TimeSpan.FromSeconds(1));
      await WaitForAsync(() => _logger.Of(1183).Count == 2);
      (_start.Calls - before).Should().Be(6);
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task ADueTaskThatWaitsForTheNextGroupShowsTheMissingDevice() {
      var service = await StartAndCloseAsync();
      _start.Outcome = EnsureEmulatorRunningOutcome.RecoveryTimedOut;
      _clock.Advance(TimeSpan.FromMinutes(30));
      await WaitForAsync(() => _logger.Of(1183).Count == 1);
      var before = _start.Calls;

      // A template change can remove the due tasks. The hold then records the unknown state again.
      Handle.Liveness.Observe(new(DeviceLivenessStates.Unknown, null, null, null, false, null, null, false), _clock.GetLocalNow());

      await WaitForAsync(() => Handle.Liveness.Snapshot().MarkState == "not_live");

      Handle.Liveness.Snapshot().MarkState.Should().Be("not_live");
      _start.Calls.Should().Be(before, "the next group is not due");
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task ASuccessfulStartEndsTheFaultEpisodeOfTheFailedGroup() {
      var service = await StartAndCloseAsync();
      _start.Outcome = EnsureEmulatorRunningOutcome.RecoveryTimedOut;
      _clock.Advance(TimeSpan.FromMinutes(30));
      await WaitForAsync(() => _logger.Of(1183).Count == 1);
      Handle.Liveness.Snapshot().NotLiveSince.Should().NotBeNull();
      DateTimeOffset? atRun = DateTimeOffset.MaxValue;
      _sequences.Handler = (id, _) => {
        atRun = Handle.Liveness.Snapshot().NotLiveSince;
        Record("run:" + id);
        return Task.FromResult(FakeSequenceExecution.Success(id));
      };

      _start.Outcome = EnsureEmulatorRunningOutcome.Started;
      _clock.Advance(TimeSpan.FromMinutes(10));
      await WaitForAsync(() => Events.Contains("run:A"));

      atRun.Should().BeNull();
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task ThreeFailedGroupsSendOneAlertAndANewIdleCloseCanSendANewOne() {
      var service = await StartAndCloseAsync(true, Relative("A", 30), Relative("B", 120), Relative("Z", 900));
      _start.Outcome = EnsureEmulatorRunningOutcome.RecoveryTimedOut;
      _clock.Advance(TimeSpan.FromMinutes(30));
      for (var group = 1; group <= 3; group++) {
        var expected = group;
        await WaitForAsync(() => _logger.Of(1183).Count == expected);
        if (group < 3) _clock.Advance(TimeSpan.FromMinutes(10));
      }
      _alerts.Alerts.Should().ContainSingle().Which.Kind.Should().Be(QueueAlertKind.RecoveryFailed);
      _alerts.Alerts[0].Attempts.Should().Be(3);

      _start.Outcome = EnsureEmulatorRunningOutcome.Started;
      _clock.Advance(TimeSpan.FromMinutes(10));
      await WaitForCloseAsync(2);
      _start.Outcome = EnsureEmulatorRunningOutcome.RecoveryTimedOut;
      _clock.Advance(TimeSpan.FromMinutes(120));
      await WaitForAsync(() => _alerts.Alerts.Count == 2);

      _alerts.Alerts.Should().HaveCount(2);
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task TheTasksThatWaitedRunInTheirOrderAfterALaterGroup() {
      var daily = new QueueTemplateEntry { EntryId = "e-D", SequenceId = "D", ScheduleType = ScheduleType.Timer, TimerTimeOfDay = new TimeOnly(12, 0) };
      AddQueue(new QueueTemplateEntry { EntryId = "e-N", SequenceId = "N" }, daily, Relative("R", 35), Relative("Z", 600));
      var failDaily = true;
      _sequences.Handler = (id, _) => {
        Record("run:" + id);
        var fail = id == "D" && failDaily;
        if (fail) failDaily = false;
        return Task.FromResult(fail ? FakeSequenceExecution.Failure(id) : FakeSequenceExecution.Success(id));
      };
      var service = NewService();
      await service.StartAsync("q1");
      await WaitForCloseAsync(1);
      ClearEvents();
      _start.Outcome = EnsureEmulatorRunningOutcome.RecoveryTimedOut;

      _clock.Advance(TimeSpan.FromMinutes(35));
      await WaitForAsync(() => _logger.Of(1183).Count == 1);
      service.RunNext("q1", "e-N").Outcome.Should().Be(RunNextOutcome.Queued);
      await SettleAsync(1500);
      Events.Should().NotContain(e => e.StartsWith("run:", StringComparison.Ordinal));

      _start.Outcome = EnsureEmulatorRunningOutcome.Started;
      _clock.Advance(TimeSpan.FromMinutes(10));
      await WaitForAsync(() => Events.Contains("run:N"));

      Events.Where(e => e.StartsWith("run:", StringComparison.Ordinal)).Should().Equal("run:D", "run:R", "run:N");
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task AStartWithAFailedBindIsAFailedTry() {
      var service = await StartAndCloseAsync();
      var before = _start.Calls;
      _sessions.CreateThrows = new KeyNotFoundException("ADB device 'emulator-5558' not found");

      _clock.Advance(TimeSpan.FromMinutes(30));
      await WaitForAsync(() => _logger.Of(1183).Count == 1);

      (_start.Calls - before).Should().Be(3);
      _logger.Of(1183).Single().Should().Contain("not found");
      Handle.SessionId.Should().BeNull();
      service.IsRunning("q1").Should().BeTrue();

      _sessions.CreateThrows = null;
      _clock.Advance(TimeSpan.FromMinutes(10));
      await WaitForAsync(() => Events.Contains("run:A"));
      await service.StopAsync("q1");
    }

    [Fact]
    public async Task AStopDuringAGroupEndsTheRunWithNoAlertAndNoMoreTries() {
      var service = await StartAndCloseAsync();
      _start.Gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      _start.Outcome = EnsureEmulatorRunningOutcome.RecoveryTimedOut;
      var before = _start.Calls;
      _clock.Advance(TimeSpan.FromMinutes(30));
      await WaitForAsync(() => _start.Calls > before);
      service.IsStartingEmulator("q1").Should().BeTrue();

      var stop = service.StopAsync("q1");
      // The real start handler returns "timed out" when a stop cancels its wait.
      _start.Gate.SetResult(true);
      await stop;

      (_start.Calls - before).Should().Be(1);
      _alerts.Alerts.Should().BeEmpty();
      _logger.Of(1183).Should().BeEmpty();
      _log.Summary.Should().Contain("stopped manually");
    }

    [Fact]
    public async Task AStopJustAfterTheBindStopsTheNewSession() {
      var service = await StartAndCloseAsync();
      var handle = Handle;
      _sessions.OnCreate = () => handle.Cts.Cancel();

      _clock.Advance(TimeSpan.FromMinutes(30));
      await WaitUntilStoppedAsync(service, "q1");

      service.IsRunning("q1").Should().BeFalse();
      _sessions.Stopped.Should().HaveCount(2);
      _sessions.ActiveCount.Should().Be(0);
      Events.Should().NotContain("run:A");
    }
  }
}
