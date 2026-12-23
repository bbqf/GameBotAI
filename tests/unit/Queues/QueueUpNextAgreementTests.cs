using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Commands;
using GameBot.Domain.Commands.SelfReschedule;
using GameBot.Domain.QueueTemplates;
using GameBot.Service.Services.QueueExecution;
using Xunit;

#pragma warning disable CA2007, CA1861, CA1859, CA2000

namespace GameBot.UnitTests.Queues;

// Feature 239 (SC-001): the first item of "Up next" is the main sequence that runs next.
public sealed partial class QueueExecutionServiceTests {
  private sealed class UpNextProbe {
    public List<(string Sequence, string? First, int Position)> Reads { get; } = new();
  }

  // Reads the monitor before each sequence returns and keeps the sequence with the first item of "Up next".
  private static UpNextProbe Probe(Harness h, Action<string, int>? onRun = null) {
    var probe = new UpNextProbe();
    var monitor = new QueueMonitorService(h.Registry, h.Queues, h.Templates, new FakeSequenceRepository(), h.Log, h.Clock);
    h.Sequences.Handler = async (id, ct) => {
      var position = h.Sequences.Executed.Count - 1;
      onRun?.Invoke(id, position);
      var snap = await monitor.BuildAsync("q1", ct);
      probe.Reads.Add((id, snap.Upcoming.Count > 0 ? snap.Upcoming[0].SequenceId : null, position));
      return FakeSequenceExecution.Success(id);
    };
    return probe;
  }

  private static void AssertFirstItemRunsNext(Harness h, UpNextProbe probe, params string[] helpers) {
    var executed = h.Sequences.Executed.ToList();
    var wrong = new List<string>();
    foreach (var (sequence, first, position) in probe.Reads) {
      var next = executed.Skip(position + 1).FirstOrDefault(id => !helpers.Contains(id));
      if (next is not null && first != next) wrong.Add($"#{position} {sequence}: first '{first}', next '{next}'");
    }
    wrong.Should().BeEmpty("the run order was {0}", string.Join(",", executed));
  }

  private static void Book(Harness h, string sequenceId, SelfRescheduleOption option, TimeSpan? fromNow = null) {
    h.Registry.TryGet("q1", out var handle).Should().BeTrue();
    if (option == SelfRescheduleOption.Timer) {
      handle.AddTimerFiring(new SelfRescheduleEntry(Guid.NewGuid().ToString("N"), sequenceId, option,
        h.Clock!.GetLocalNow() + (fromNow ?? TimeSpan.Zero)));
    }
    else {
      handle.PendingOncePerRun.Enqueue(new SelfRescheduleEntry(Guid.NewGuid().ToString("N"), sequenceId, option, null));
    }
  }

  [Fact]
  public async Task UpNextAgreesWithTheRunForDueSelfRescheduleTimers() {
    var h = new Harness(new FakeTimeProvider(FakeStart));
    AddQueueWithEntries(h, "q1", new[] { BeforeEachRun("H"), OncePerRun("A") });
    var booked = false;
    var probe = Probe(h, (id, _) => {
      if (id != "A" || booked) return;
      booked = true;
      for (var i = 0; i < 9; i++) Book(h, "T" + i, SelfRescheduleOption.Timer);
      Book(h, "T9", SelfRescheduleOption.Timer);
    });

    await h.Service.StartAsync("q1");
    await WaitUntilStoppedAsync(h.Service, "q1");

    h.Sequences.Executed.Count(id => id.StartsWith('T')).Should().Be(10);
    // The read of the first run of A has no booking after it yet in its own snapshot order, so all reads count.
    AssertFirstItemRunsNext(h, probe, "H");
  }

  [Fact]
  public async Task UpNextAgreesWithTheRunForAMixOfBookings() {
    var h = new Harness(new FakeTimeProvider(FakeStart));
    var daily = TimerEntry("D", TimeOnly.FromDateTime(h.Clock!.GetLocalNow().DateTime));
    AddQueueWithEntries(h, "q1", new[] {
      BeforeEachRun("H"), daily, RelativeTimer("R", TimeSpan.Zero), WithId(OncePerRun("A"), "e-a"), WithId(OncePerRun("B"), "e-b")
    });
    var probe = Probe(h, (id, _) => {
      if (id == "D") {
        h.Registry.TryGet("q1", out var handle).Should().BeTrue();
        handle.PendingLiveSchedules["L"] = h.Clock!.GetLocalNow();
      }
      if (id == "A") {
        h.Service.RunNext("q1", "e-b");
        Book(h, "O", SelfRescheduleOption.OncePerRun);
      }
    });

    await h.Service.StartAsync("q1");
    await WaitUntilStoppedAsync(h.Service, "q1");

    h.Sequences.Executed.Should().Contain(new[] { "D", "R", "L", "A", "B", "O" });
    AssertFirstItemRunsNext(h, probe, "H");
  }

  [Fact]
  public async Task UpNextAgreesWithTheRunWithMoreHelpersAndTheOrderStays() {
    var entries = new[] {
      BeforeEachRun("H1"), BeforeEachRun("H2"), EveryStep("E"),
      RelativeTimer("R1", TimeSpan.Zero), RelativeTimer("R2", TimeSpan.Zero), OncePerRun("A"), OncePerRun("B")
    };
    var plain = new Harness(new FakeTimeProvider(FakeStart));
    AddQueueWithEntries(plain, "q1", entries);
    await plain.Service.StartAsync("q1");
    await WaitUntilStoppedAsync(plain.Service, "q1");

    var h = new Harness(new FakeTimeProvider(FakeStart));
    AddQueueWithEntries(h, "q1", entries);
    var probe = Probe(h);
    await h.Service.StartAsync("q1");
    await WaitUntilStoppedAsync(h.Service, "q1");

    h.Sequences.Executed.Should().Equal(plain.Sequences.Executed);
    AssertFirstItemRunsNext(h, probe, "H1", "H2", "E");
  }
}
