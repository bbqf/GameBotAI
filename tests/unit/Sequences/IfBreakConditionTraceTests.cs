using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Commands;
using GameBot.Domain.Services;
using Xunit;

#pragma warning disable CA2007, CA1861

namespace GameBot.UnitTests.Sequences;

/// <summary>
/// Feature 224 (issue #453): the records of an If step and of a conditional Break step have a condition
/// trace with operand results. The messages do not change.
/// </summary>
public sealed class IfBreakConditionTraceTests {
  private static ImageVisibleStepCondition Image(bool negate = false) => new() { ImageId = "boss", Negate = negate };

  private static Task<SequenceExecutionResult> RunAsync(
      SequenceStep[] steps, bool imageVisible, bool withEvaluator = true) =>
    OcrTextTestKit.Runner(OcrTextTestKit.Sequence(steps)).ExecuteAsync(
      "seq",
      (_, _) => Task.CompletedTask,
      conditionEvaluator: withEvaluator ? (_, _) => Task.FromResult(imageVisible) : null,
      ct: CancellationToken.None);

  private static SequenceStep IfStep(SequenceStepCondition condition, params SequenceStep[] thenSteps) => new() {
    Order = 0,
    StepId = "if-1",
    StepType = SequenceStepType.If,
    If = new IfConfig { Condition = condition },
    Body = thenSteps
  };

  private static SequenceStep BreakStep(string id, SequenceStepCondition? condition) => new() {
    Order = 0,
    StepId = id,
    StepType = SequenceStepType.Break,
    BreakCondition = condition
  };

  private static SequenceStep CountLoop(int count, params SequenceStep[] body) => new() {
    Order = 0,
    StepId = "loop-1",
    StepType = SequenceStepType.Loop,
    Loop = new CountLoopConfig { Count = count },
    Body = body.Select((s, i) => { s.Order = i; return s; }).ToArray()
  };

  private static List<StepResult> Records(SequenceExecutionResult result, string stepId) =>
    result.Steps.Where(s => s.CommandId == stepId).ToList();

  [Fact]
  public async Task AnIfStepWithATrueConditionHasOperandResults() {
    var result = await RunAsync(new[] { IfStep(Image(), OcrTextTestKit.Cmd(0, "a")) }, imageVisible: true);

    var record = Records(result, "if-1").Single();
    record.ActionOutcome.Should().Be("then");
    var trace = record.ConditionTrace!;
    trace.FinalResult.Should().BeTrue();
    trace.SelectedBranch.Should().Be("true");
    trace.FailureReason.Should().BeNull();
    var operand = trace.OperandResults.Should().ContainSingle().Subject;
    operand["operandType"].Should().Be("imageVisible");
    operand["targetRef"].Should().Be("boss");
    operand["result"].Should().Be(true);
  }

  [Fact]
  public async Task AnIfStepWithAFalseConditionHasOperandResults() {
    var result = await RunAsync(new[] { IfStep(Image(), OcrTextTestKit.Cmd(0, "a")) }, imageVisible: false);

    var trace = Records(result, "if-1").Single().ConditionTrace!;
    trace.FinalResult.Should().BeFalse();
    trace.SelectedBranch.Should().Be("false");
    trace.OperandResults.Should().ContainSingle();
  }

  [Fact]
  public async Task AnIfStepKeepsItsMessageText() {
    var result = await RunAsync(new[] { IfStep(Image(), OcrTextTestKit.Cmd(0, "a")) }, imageVisible: true);

    var record = Records(result, "if-1").Single();
    record.Message.Should().StartWith("If 'if-1': ");
    record.Message.Should().Contain("evaluated to true → then branch");
  }

  [Fact]
  public async Task AnIfStepWithACompositeConditionHasOneEntryForEachReachedLeaf() {
    var any = new AnyStepCondition { Children = new SequenceStepCondition[] { Image(), Image(negate: true) } };
    var all = new AllStepCondition { Children = new SequenceStepCondition[] { Image(), Image() } };

    var anyResult = await RunAsync(new[] { IfStep(any) }, imageVisible: false);
    var allResult = await RunAsync(new[] { IfStep(all) }, imageVisible: false);

    // any: the first leaf is false, the second (negated) is true: two entries.
    Records(anyResult, "if-1").Single().ConditionTrace!.OperandResults.Should().HaveCount(2);
    // all: the first leaf is false and the run stops there: one entry.
    Records(allResult, "if-1").Single().ConditionTrace!.OperandResults.Should().HaveCount(1);
  }

  [Fact]
  public async Task AnIfStepWhoseEvaluationThrowsHasAnErrorTrace() {
    var result = await RunAsync(new[] { IfStep(Image()) }, imageVisible: true, withEvaluator: false);

    var record = Records(result, "if-1").Single();
    record.Status.Should().Be("Failed");
    var trace = record.ConditionTrace!;
    trace.SelectedBranch.Should().Be("error");
    trace.FinalResult.Should().BeFalse();
    trace.FailureReason.Should().NotBeNullOrWhiteSpace();
    record.Message.Should().Contain("condition evaluation failed");
  }

  [Fact]
  public async Task AGuardedStepInAnIfBranchKeepsItsOwnTrace() {
    var guarded = OcrTextTestKit.Cmd(0, "a", Image());
    var result = await RunAsync(new[] { IfStep(Image(), guarded) }, imageVisible: true);

    var ifRecord = Records(result, "if-1").Single();
    var cmdRecord = Records(result, "a").Single();
    ifRecord.ConditionTrace!.OperandResults.Should().ContainSingle();
    cmdRecord.ConditionTrace!.OperandResults.Should().ContainSingle();
    cmdRecord.ConditionTrace.Should().NotBeSameAs(ifRecord.ConditionTrace);
  }

  [Fact]
  public async Task ABreakStepWithATrueConditionHasOperandResults() {
    var loop = CountLoop(2, BreakStep("brk", Image()));

    var result = await RunAsync(new[] { loop }, imageVisible: true);

    var record = Records(result, "brk").Single();
    record.ActionOutcome.Should().Be("break");
    record.ConditionTrace!.FinalResult.Should().BeTrue();
    record.ConditionTrace.SelectedBranch.Should().Be("true");
    record.ConditionTrace.OperandResults.Should().ContainSingle();
    record.Message.Should().StartWith("Break triggered: ");
  }

  [Fact]
  public async Task ABreakStepWithAFalseConditionHasItsOwnTraceInEachIteration() {
    var loop = CountLoop(2, BreakStep("brk", Image()));

    var result = await RunAsync(new[] { loop }, imageVisible: false);

    var records = Records(result, "brk");
    records.Should().HaveCount(2);
    foreach (var record in records) {
      record.ActionOutcome.Should().Be("no_break");
      record.ConditionTrace!.FinalResult.Should().BeFalse();
      record.ConditionTrace.SelectedBranch.Should().Be("false");
      record.ConditionTrace.OperandResults.Should().ContainSingle();
      record.Message.Should().StartWith("No break: ");
      record.Message.Should().Contain("evaluated to false");
    }

    records[0].ConditionTrace.Should().NotBeSameAs(records[1].ConditionTrace);
  }

  [Fact]
  public async Task ABreakStepWhoseEvaluationThrowsHasAnErrorTraceAndTheLoopContinues() {
    var loop = CountLoop(2, BreakStep("brk", Image()));

    var result = await RunAsync(new[] { loop }, imageVisible: true, withEvaluator: false);

    result.Status.Should().Be("Succeeded");
    var records = Records(result, "brk");
    records.Should().HaveCount(2);
    foreach (var record in records) {
      record.ActionOutcome.Should().Be("no_break");
      record.ConditionResult.Should().Be("error");
      record.ConditionTrace!.SelectedBranch.Should().Be("error");
      record.ConditionTrace.FailureReason.Should().NotBeNullOrWhiteSpace();
      record.Message.Should().Contain("could not be evaluated (");
    }
  }

  [Fact]
  public async Task AnUnconditionalBreakHasNoTrace() {
    var loop = CountLoop(2, BreakStep("brk", null));

    var result = await RunAsync(new[] { loop }, imageVisible: true);

    var record = Records(result, "brk").Single();
    record.ConditionTrace.Should().BeNull();
    record.Message.Should().Be("Unconditional break triggered");
  }

  [Fact]
  public async Task ABreakInAnIfBranchInALoopAndTheIfRecordHaveTheirOwnTraces() {
    var loop = CountLoop(2, IfStep(Image(), BreakStep("brk", Image())));

    var result = await RunAsync(new[] { loop }, imageVisible: true);

    Records(result, "if-1").Single().ConditionTrace!.OperandResults.Should().ContainSingle();
    Records(result, "brk").Single().ConditionTrace!.OperandResults.Should().ContainSingle();
  }
}
