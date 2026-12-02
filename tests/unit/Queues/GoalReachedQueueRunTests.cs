using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Queues;
using GameBot.Domain.Services;
using GameBot.Service.Services.Notifications;
using GameBot.Service.Services.QueueExecution;
using Xunit;

#pragma warning disable CA2007, CA1861, CA1859, CA1707

namespace GameBot.UnitTests.Queues;

/// <summary>
/// Feature 214: a sequence run that ends with a goal is recorded as goalReached, sends a goal job with the text, is not
/// a failure for the cycle, and plans no daily retry.
/// </summary>
public sealed partial class QueueExecutionServiceTests {
  private static SequenceExecutionResult GoalResult(string id, string text) {
    var result = SequenceExecutionResult.Start(id);
    result.ReachGoal(text);
    return result;
  }

  [Fact]
  public async Task Goal_IsRecordedWithTheTextAndTheJobHasTheText() {
    var h = new Harness();
    h.AddQueue("q1", new[] { "A" });
    h.Sequences.Handler = (id, ct) => Task.FromResult(GoalResult(id, "Found quest-b"));
    var store = new InMemoryRunStatisticsStore();
    var dispatcher = new RecordingDispatcher();
    var service = NotifyService(h, dispatcher, store: store);

    await service.StartAsync("q1");
    await WaitUntilStoppedAsync(service, "q1");

    var record = store.Records.Should().ContainSingle().Subject.Record;
    record.Status.Should().Be(SequenceRunStatus.GoalReached);
    record.Message.Should().Be("Found quest-b");
    var stats = await store.GetAsync("q1", "A");
    stats!.GoalReachedCount.Should().Be(1);
    stats.SuccessCount.Should().Be(0);
    stats.FailureCount.Should().Be(0);
    var job = dispatcher.Jobs.Should().ContainSingle().Subject;
    job.Status.Should().Be(NotificationRunStatus.GoalReached);
    job.Message.Should().Be("Found quest-b");
  }

  [Fact]
  public async Task Goal_QueueGoesOnWithTheNextEntryAndTheCycleIsNotAFailure() {
    var h = new Harness();
    h.AddQueue("q1", new[] { "A", "B" }, cycle: true);
    var calls = 0;
    QueueCycleHealth? health = null;
    QueueCycleRecord? firstCycle = null;
    h.Sequences.Handler = async (id, ct) => {
      var n = System.Threading.Interlocked.Increment(ref calls);
      if (n <= 2) return n == 1 ? GoalResult(id, "Found it") : FakeSequenceExecution.Success(id);
      if (h.Registry.TryGet("q1", out var handle)) {
        health = handle.Cycles.SnapshotHealth();
        firstCycle = handle.Cycles.SnapshotCycles(1)[0];
      }

      await Task.Delay(System.Threading.Timeout.Infinite, ct);
      return FakeSequenceExecution.Success(id);
    };
    var store = new InMemoryRunStatisticsStore();
    var service = StatsService(h, store);

    await service.StartAsync("q1");
    await WaitForAsync(() => firstCycle is not null);
    await service.StopAsync("q1");

    firstCycle!.Succeeded.Should().BeTrue();
    firstCycle.Entries.Select(e => (e.SequenceId, e.GoalReached)).Should().Equal(("A", true), ("B", false));
    health!.ConsecutiveFailedCycles.Should().Be(0);
  }
}
