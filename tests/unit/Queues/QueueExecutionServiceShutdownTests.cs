using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Service.Services.QueueExecution;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

#pragma warning disable CA2007, CA2000

namespace GameBot.UnitTests.Queues;

/// <summary>Feature 237: the service stop waits for the queue runs (<see cref="IQueueExecutionService.StopAllForShutdownAsync"/>).</summary>
public sealed partial class QueueExecutionServiceTests {
  [Fact]
  public async Task StopAllForShutdown_WaitsForEachRunAndKeepsTheState() {
    var clock = new FakeTimeProvider(At(6));
    var h = new Harness(clock);
    AddQueueWithEntries(h, "q1", new[] { RelEntry("R", TimeSpan.FromHours(20)) });
    var q2 = AddQueueWithEntries(h, "q2", new[] { RelEntry("R", TimeSpan.FromHours(20)) });
    q2.EmulatorSerial = "emu-2";
    var store = new InMemoryResumeStateStore();
    using var life = new FakeLifetime();
    var service = ResumeService(h, store, life);

    await service.StartAsync("q1");
    await service.StartAsync("q2");
    await WaitForAsync(() => store.Get("q1") is not null && store.Get("q2") is not null);
    life.FireStopping();

    var left = await service.StopAllForShutdownAsync(CancellationToken.None);

    left.Should().BeEmpty();
    service.IsRunning("q1").Should().BeFalse();
    service.IsRunning("q2").Should().BeFalse();
    store.Get("q1").Should().NotBeNull();
    store.Get("q2").Should().NotBeNull();
    h.Log.QueueFinalizes.Should().Be(2);
  }

  [Fact]
  public async Task StopAllForShutdown_ReturnsTheRunsThatDidNotEndInTheTimeLimit() {
    var clock = new FakeTimeProvider(At(6));
    var h = new Harness(clock);
    var queue = AddQueueWithEntries(h, "q1", new[] { RelEntry("R", TimeSpan.FromHours(20)) });
    queue.EmulatorInstanceName = "Farm-1";
    var gate = new TaskCompletionSource<bool>();
    h.EnsureEmulator.Gate = gate;
    using var life = new FakeLifetime();
    var service = new QueueExecutionService(h.Queues, h.Runtime, h.Templates, h.Sequences, h.Sessions, h.Log,
      NullLogger<QueueExecutionService>.Instance, h.Registry, lifetime: life, timeProvider: clock, ensureEmulatorRunning: h.EnsureEmulator);

    await service.StartAsync("q1");
    await WaitForAsync(() => h.EnsureEmulator.Calls == 1);
    life.FireStopping();

    using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
    var started = DateTime.UtcNow;
    var left = await service.StopAllForShutdownAsync(cts.Token);

    left.Should().Equal("q1");
    (DateTime.UtcNow - started).Should().BeLessThan(TimeSpan.FromSeconds(2));
    gate.SetResult(true);
    await WaitUntilStoppedAsync(service, "q1");
  }
}
