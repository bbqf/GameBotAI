using System.Threading.Tasks;
using FluentAssertions;
using Xunit;

namespace GameBot.UnitTests.Queues;

/// <summary>The log fake must count the calls of queue runs that write at the same time.</summary>
public sealed class RecordingExecutionLogTests {
  [Fact]
  public void QueueCountersKeepEachParallelCall() {
    const int calls = 100_000;
    var log = new RecordingExecutionLog();

    Parallel.For(0, calls, i => {
      _ = log.LogQueueFinalizeAsync("e", "q", "Queue", "success", "Done");
      _ = log.LogCommandExecutionAsync("c", "Command", "success", [], null, 0);
    });

    log.QueueFinalizes.Should().Be(calls);
    log.SequenceOrCommandLogCalls.Should().Be(calls);
  }
}
