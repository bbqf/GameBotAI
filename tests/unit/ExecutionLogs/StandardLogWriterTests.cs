using FluentAssertions;
using GameBot.Domain.Logging;
using GameBot.Service.Services.ExecutionLog;
using Xunit;

namespace GameBot.UnitTests.ExecutionLogs;

public sealed class StandardLogWriterTests {
  private static readonly IReadOnlyList<ExecutionStepOutcome> NoSteps = Array.Empty<ExecutionStepOutcome>();

  [Fact]
  public void SuccessGivesSuccessAndNoMessage() {
    var (result, message) = StandardLogWriter.ResolveResult("success", new ExecutionLogContext(), "Sequence done.", NoSteps);

    result.Should().Be(StandardLogResults.Success);
    message.Should().BeNull();
  }

  [Fact]
  public void SuccessWithGoalReachedSetsTheFlagOnTheFinalEntry() {
    var context = new ExecutionLogContext { GoalReached = true };

    var entry = StandardLogWriter.BuildSequenceFinal(
      null, "id", "s", "Seq", "success", "ok", context, NoSteps,
      DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, DateTimeOffset.MaxValue, false, null);

    entry.Result.Should().Be(StandardLogResults.Success);
    entry.GoalReached.Should().BeTrue();
  }

  [Fact]
  public void FailureWithCancellationReasonGivesCancelledAndTheSummary() {
    var context = new ExecutionLogContext { CancellationReason = "sequence_time_limit", TimeLimitMs = 1000 };

    var (result, message) = StandardLogWriter.ResolveResult("failure", context, "Sequence exceeded its limit.", NoSteps);

    result.Should().Be(StandardLogResults.Cancelled);
    message.Should().Be("Sequence exceeded its limit.");
  }

  [Fact]
  public void FailureWithStoppedGivesCancelled() {
    var (result, message) = StandardLogWriter.ResolveResult("failure", new ExecutionLogContext { Stopped = true }, "Stopped.", NoSteps);

    result.Should().Be(StandardLogResults.Cancelled);
    message.Should().Be("Stopped.");
  }

  [Fact]
  public void FailureGivesTheReasonOfTheLastFailedStep() {
    var steps = new[] {
      new ExecutionStepOutcome(1, "waitForImage", "failed", "timeout", "First error."),
      new ExecutionStepOutcome(2, "tap", "executed", null, "Tap done."),
      new ExecutionStepOutcome(3, "waitForImage", "failed", "timeout", "Last error.")
    };

    var (result, message) = StandardLogWriter.ResolveResult("failure", new ExecutionLogContext(), "Summary text.", steps);

    result.Should().Be(StandardLogResults.Failure);
    message.Should().Be("Last error.");
  }

  [Fact]
  public void FailureWithNoStepReasonGivesTheSummary() {
    var steps = new[] { new ExecutionStepOutcome(1, "tap", "executed", null, "Tap done.") };

    var (result, message) = StandardLogWriter.ResolveResult("failure", new ExecutionLogContext(), "Summary text.", steps);

    result.Should().Be(StandardLogResults.Failure);
    message.Should().Be("Summary text.");
  }

  [Fact]
  public void FailureWithEmptySummaryGivesNullMessage() {
    var (result, message) = StandardLogWriter.ResolveResult("failure", new ExecutionLogContext(), " ", NoSteps);

    result.Should().Be(StandardLogResults.Failure);
    message.Should().BeNull();
  }

  [Fact]
  public void LongMessageIsCutTo500Characters() {
    var (_, message) = StandardLogWriter.ResolveResult("failure", new ExecutionLogContext(), new string('x', 900), NoSteps);

    message.Should().HaveLength(500);
  }
}
