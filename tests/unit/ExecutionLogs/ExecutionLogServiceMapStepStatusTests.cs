using System.Collections.Generic;
using FluentAssertions;
using GameBot.Service.Services.ExecutionLog;
using Xunit;

namespace GameBot.UnitTests.ExecutionLogs;

/// <summary>
/// Feature 066: the execution-log step-status mapping must render break outcomes correctly —
/// a fired break as a success, a non-firing break as a distinct neutral "no_break" node status
/// (never the red "failure", never "skipped"), and it must keep no_break out of failure counts.
/// </summary>
public sealed class ExecutionLogServiceMapStepStatusTests {
  [Fact] // Feature 223: a stored condition trace keeps its operand results and operator steps.
  public void AStoredConditionTraceKeepsTheOperandResults() {
    var json = """
      {"finalResult":false,"selectedBranch":"false","failureReason":null,
       "operandResults":[{"operandType":"imageVisible","targetRef":"boss","score":0.97,"captureId":null,"result":false}],
       "operatorSteps":[{"step":"all"}]}
      """;
    using var document = System.Text.Json.JsonDocument.Parse(json);
    var attributes = new Dictionary<string, object?> { ["conditionTrace"] = document.RootElement.Clone() };

    var trace = ExecutionLogService.TryGetConditionTrace(attributes, "conditionTrace");

    trace.Should().NotBeNull();
    trace!.FinalResult.Should().BeFalse();
    trace.SelectedBranch.Should().Be("false");
    var entry = trace.OperandResults.Should().ContainSingle().Which;
    entry["operandType"].Should().BeOfType<System.Text.Json.JsonElement>().Which.GetString().Should().Be("imageVisible");
    entry["score"].Should().BeOfType<System.Text.Json.JsonElement>().Which.GetDouble().Should().Be(0.97);
    entry["captureId"].Should().BeNull();
    trace.OperatorSteps.Should().ContainSingle();
  }

  [Fact] // Feature 223: a stored trace with no lists still loads, with empty lists.
  public void AStoredConditionTraceWithNoListsHasEmptyLists() {
    using var document = System.Text.Json.JsonDocument.Parse("""{"finalResult":true,"selectedBranch":"true"}""");
    var attributes = new Dictionary<string, object?> { ["conditionTrace"] = document.RootElement.Clone() };

    var trace = ExecutionLogService.TryGetConditionTrace(attributes, "conditionTrace");

    trace!.FinalResult.Should().BeTrue();
    trace.OperandResults.Should().BeEmpty();
    trace.OperatorSteps.Should().BeEmpty();
  }

  [Fact] // T006 (US1)
  public void MapsBreakOutcomeToSuccess() {
    ExecutionLogService.MapStepStatus("break").Should().Be("success");
  }

  [Fact] // T006 (US1)
  public void MapsNoBreakOutcomeToNeutralNoBreak() {
    var status = ExecutionLogService.MapStepStatus("no_break");
    status.Should().Be("no_break");
    status.Should().NotBe("failure");
    status.Should().NotBe("skipped");
  }

  [Fact] // Feature 129: a restart step is the step working.
  public void MapsRestartedOutcomeToSuccess() {
    ExecutionLogService.MapStepStatus("restarted").Should().Be("success");
  }

  [Fact] // Feature 175: a WaitForImage step in absent mode that sees the image gone is the step working.
  public void MapsImageAbsentOutcomeToSuccess() {
    ExecutionLogService.MapStepStatus("image_absent").Should().Be("success");
  }

  [Fact] // T021 (US2) — FR-008: no_break is not a failure and so contributes nothing to failure counts.
  public void NoBreakIsNotCountedAsFailure() {
    // Failure counts/health/alerts key on the "failure" node status; no_break must never map to it.
    ExecutionLogService.MapStepStatus("no_break").Should().NotBe("failure");
  }

  // A while loop whose condition finally goes false, and a count loop that runs every iteration,
  // have each done exactly what they were asked. These runner statuses used to fall through to the
  // failure default, which painted a healthy recovery guard red on every single run.
  [Theory]
  [InlineData("false")]
  [InlineData("Succeeded")]
  [InlineData("true")]
  public void MapsNormalLoopExitsToSuccess(string outcome) {
    ExecutionLogService.MapStepStatus(outcome).Should().Be("success");
  }

  [Fact]
  public void MapsFailedLoopToFailure() {
    ExecutionLogService.MapStepStatus("Failed").Should().Be("failure");
  }

  [Fact]
  public void MapsExhaustedLoopToNotExecuted() {
    // The loop opted out of failing at its ceiling: the body ran, the goal was not reached, and
    // the sequence carried on. That is neither a success nor a failure.
    var status = ExecutionLogService.MapStepStatus("exhausted");
    status.Should().Be("not_executed");
    status.Should().NotBe("failure");
  }

  // Feature 065: a self-reschedule that booked the next firing is the step working, and one that
  // declined because its queue run had ended is a no-op — neither is a failure.
  [Fact]
  public void MapsSelfRescheduleOutcomes() {
    ExecutionLogService.MapStepStatus("scheduled").Should().Be("success");
    ExecutionLogService.MapStepStatus("noop").Should().Be("skipped");
  }

  // A primitive or WaitForImage step that a stop cut off has the outcome cancelled. Only a
  // reschedule-self node gets success for it (feature 200, issue #414). This test guards the scope of that fix.
  [Fact]
  public void CancelledOutcomeStaysFailureInTheSharedMapping() {
    ExecutionLogService.MapStepStatus("cancelled").Should().Be("failure");
  }

  // Feature 200: a reschedule-self Cancel that could not run has the outcome failed. Its status is failure.
  [Fact]
  public void FailedOutcomeOfARescheduleCancelIsFailure() {
    ExecutionLogService.MapStepStatus("failed").Should().Be("failure");
  }
}
