using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Config;
using GameBot.Service.Services.EnsureEmulatorRunning;
using GameBot.Service.Services.Notifications;
using GameBot.Service.Services.QueueExecution;
using Xunit;

#pragma warning disable CA2007

namespace GameBot.UnitTests.Queues;

/// <summary>Issue #474: a watchdog restart tries a failed emulator start again, and a watchdog stop has its own reason.</summary>
public sealed partial class QueueExecutionServiceTests {
  private sealed class AlertRecorder : INotificationDispatcher {
    private readonly object _lock = new();
    private readonly List<QueueAlert> _alerts = new();
    public IReadOnlyList<QueueAlert> Alerts { get { lock (_lock) { return _alerts.ToArray(); } } }
    public void Enqueue(QueueNotificationJob job) { }
    public void ResetStreaks(string queueId) { }
    public void SendAlert(QueueAlert alert) { lock (_lock) { _alerts.Add(alert); } }
    public Task<TextSendOutcome> SendText(string text, string scopeKey, string sequenceId, CancellationToken ct) => Task.FromResult(TextSendOutcome.NoTarget());
  }

  private static FakeTimeProvider NewWatchdogClock() => new(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero));

  private static Harness NewWatchdogHarness(FakeTimeProvider clock, AlertRecorder alerts, int attempts = 3, int delayMs = 10) {
    var config = new AppConfig { QueueDeviceWatchdogStartAttempts = attempts, QueueDeviceWatchdogStartRetryDelayMs = delayMs };
    var h = new Harness(clock, config: config, notifications: alerts);
    var queue = h.AddQueue("q1", new[] { "A" });
    queue.EmulatorInstanceName = "PNS";
    return h;
  }

  [Fact]
  public async Task WatchdogRestartRetriesTheEmulatorStartAndThenRuns() {
    var clock = NewWatchdogClock();
    var alerts = new AlertRecorder();
    var h = NewWatchdogHarness(clock, alerts, delayMs: 600);
    h.AddQueue("q2", new[] { "A" });
    h.EnsureEmulator.Outcomes.Enqueue(EnsureEmulatorRunningOutcome.RecoveryTimedOut);
    h.EnsureEmulator.Outcomes.Enqueue(EnsureEmulatorRunningOutcome.Started);

    (await h.Service.StartAsync("q1", QueueStartMode.WatchdogRestart)).Should().Be(QueueStartOutcome.Started);
    await WaitForAsync(() => h.EnsureEmulator.Calls >= 1);
    
    h.Service.IsRunning("q1").Should().BeTrue("the run waits between the attempts");
    h.Service.IsStartingEmulator("q1").Should().BeTrue();
    (await h.Service.StartAsync("q2")).Should().Be(QueueStartOutcome.DeviceInUse, "the run keeps its device claim");

    await WaitUntilStoppedAsync(h.Service, "q1");

    h.EnsureEmulator.Calls.Should().Be(2);
    h.Sequences.Executed.Should().Equal("A");
    alerts.Alerts.Should().BeEmpty();
  }

  [Fact]
  public async Task WatchdogRestartRetriesAfterAnExceptionOfTheEmulatorStart() {
    var clock = NewWatchdogClock();
    var h = NewWatchdogHarness(clock, new AlertRecorder());
    h.EnsureEmulator.ThrowOnCalls.Add(1);

    await h.Service.StartAsync("q1", QueueStartMode.WatchdogRestart);
    await WaitUntilStoppedAsync(h.Service, "q1");

    h.EnsureEmulator.Calls.Should().Be(2);
    h.Sequences.Executed.Should().Equal("A");
  }

  [Fact]
  public async Task AStopDuringTheRetryWaitEndsTheRunAsStoppedManually() {
    var clock = NewWatchdogClock();
    var alerts = new AlertRecorder();
    var h = NewWatchdogHarness(clock, alerts, delayMs: 60000);
    h.EnsureEmulator.Outcome = EnsureEmulatorRunningOutcome.RecoveryTimedOut;

    await h.Service.StartAsync("q1", QueueStartMode.WatchdogRestart);
    await WaitForAsync(() => h.EnsureEmulator.Calls >= 1);
        await h.Service.StopAsync("q1");

    h.EnsureEmulator.Calls.Should().Be(1);
    h.Log.Summary.Should().Contain("stopped manually");
    alerts.Alerts.Should().BeEmpty();
  }

  [Fact]
  public Task ManualStartDoesNotRetryAFailedEmulatorStart() => AssertNoRetryAsync(QueueStartMode.Manual);

  [Fact]
  public Task ResumeStartDoesNotRetryAFailedEmulatorStart() => AssertNoRetryAsync(QueueStartMode.Resume);

  private static async Task AssertNoRetryAsync(QueueStartMode mode) {
    var clock = NewWatchdogClock();
    var alerts = new AlertRecorder();
    var h = NewWatchdogHarness(clock, alerts);
    h.EnsureEmulator.Outcome = EnsureEmulatorRunningOutcome.RecoveryTimedOut;

    await h.Service.StartAsync("q1", mode);
    await WaitUntilStoppedAsync(h.Service, "q1");

    h.EnsureEmulator.Calls.Should().Be(1);
    h.Log.FinalStatus.Should().Be("failure");
    alerts.Alerts.Should().BeEmpty();
  }

  [Fact]
  public async Task IsStartingEmulatorIsTrueOnlyDuringTheEmulatorStart() {
    var clock = NewWatchdogClock();
    var h = NewWatchdogHarness(clock, new AlertRecorder(), delayMs: 600);
    h.EnsureEmulator.Outcomes.Enqueue(EnsureEmulatorRunningOutcome.RecoveryTimedOut);

    await h.Service.StartAsync("q1", QueueStartMode.WatchdogRestart);
    await WaitForAsync(() => h.EnsureEmulator.Calls >= 1);
        h.Service.IsStartingEmulator("q1").Should().BeTrue("the run waits for the next attempt");

    await WaitUntilStoppedAsync(h.Service, "q1");
    h.Service.IsStartingEmulator("q1").Should().BeFalse();
  }

  [Fact]
  public async Task IsStartingEmulatorIsTrueWhileAManualStartBlocksInTheEmulatorStart() {
    var h = new Harness();
    h.AddQueue("q1", new[] { "A" }).EmulatorInstanceName = "PNS";
    h.EnsureEmulator.Gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

    await h.Service.StartAsync("q1");
    await WaitForAsync(() => h.EnsureEmulator.Calls >= 1);
    h.Service.IsStartingEmulator("q1").Should().BeTrue();

    h.EnsureEmulator.Gate.SetResult(true);
    await WaitUntilStoppedAsync(h.Service, "q1");
    h.Service.IsStartingEmulator("q1").Should().BeFalse();
  }

  [Fact]
  public async Task WatchdogRestartSendsOneRecoveryFailedAlertWhenAllAttemptsFail() {
    var clock = NewWatchdogClock();
    var alerts = new AlertRecorder();
    var h = NewWatchdogHarness(clock, alerts);
    h.EnsureEmulator.Outcome = EnsureEmulatorRunningOutcome.RecoveryTimedOut;

    await h.Service.StartAsync("q1", QueueStartMode.WatchdogRestart);
    await WaitUntilStoppedAsync(h.Service, "q1");

    h.EnsureEmulator.Calls.Should().Be(3);
    h.Log.FinalStatus.Should().Be("failure");
    h.Log.Summary.Should().Contain("could not be started: recovery_timed_out");
    var alert = alerts.Alerts.Should().ContainSingle().Which;
    alert.Kind.Should().Be(QueueAlertKind.RecoveryFailed);
    alert.Attempts.Should().Be(3);
  }

  [Fact]
  public async Task WatchdogRestartDoesNotRetryInstanceNotFoundButSendsTheAlert() {
    var clock = NewWatchdogClock();
    var alerts = new AlertRecorder();
    var h = NewWatchdogHarness(clock, alerts);
    h.EnsureEmulator.Outcome = EnsureEmulatorRunningOutcome.InstanceNotFound;

    await h.Service.StartAsync("q1", QueueStartMode.WatchdogRestart);
    await WaitUntilStoppedAsync(h.Service, "q1");

    h.EnsureEmulator.Calls.Should().Be(1);
    h.Log.FinalStatus.Should().Be("failure");
    alerts.Alerts.Should().ContainSingle().Which.Attempts.Should().Be(1);
  }

  [Fact]
  public async Task WatchdogRestartWithOneAttemptSendsTheAlertAfterTheFirstFailure() {
    var clock = NewWatchdogClock();
    var alerts = new AlertRecorder();
    var h = NewWatchdogHarness(clock, alerts, attempts: 1);
    h.EnsureEmulator.Outcome = EnsureEmulatorRunningOutcome.RecoveryTimedOut;

    await h.Service.StartAsync("q1", QueueStartMode.WatchdogRestart);
    await WaitUntilStoppedAsync(h.Service, "q1");

    h.EnsureEmulator.Calls.Should().Be(1);
    alerts.Alerts.Should().ContainSingle().Which.Attempts.Should().Be(1);
  }

  [Fact]
  public async Task WatchdogStopRecordsStoppedByWatchdog() {
    var h = new Harness();
    h.AddQueue("q1", new[] { "A" }, cycle: true);

    await h.Service.StartAsync("q1");
    await WaitForAsync(() => h.Sequences.Executed.Count > 0);

    (await h.Service.RestartForWatchdogAsync("q1")).Should().Be(QueueStartOutcome.Started);

    h.Log.Summary.Should().Contain("stopped by the device watchdog");
    h.Log.Summary.Should().NotContain("stopped manually");
    h.Log.FinalStatus.Should().Be("success");
    h.Log.QueueStarts.Should().Be(2);
    h.Service.IsRunning("q1").Should().BeTrue();
    await h.Service.StopAsync("q1");
  }

  [Fact]
  public async Task ManualStopStillRecordsStoppedManually() {
    var h = new Harness();
    h.AddQueue("q1", new[] { "A" }, cycle: true);

    await h.Service.StartAsync("q1");
    await WaitForAsync(() => h.Sequences.Executed.Count > 0);
    await h.Service.StopAsync("q1");

    h.Log.Summary.Should().Contain("stopped manually");
  }
}
