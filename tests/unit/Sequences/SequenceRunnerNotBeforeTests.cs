using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Commands;
using GameBot.Domain.Commands.Blocks;
using GameBot.Domain.Services;
using GameBot.Domain.Sessions;
using GameBot.Domain.Vision;
using GameBot.UnitTests.Queues;
using Xunit;

#pragma warning disable CA2007

namespace GameBot.UnitTests.Sequences;

/// <summary>
/// Feature 223: the runner moves the not-before time at each step record, a guard after a step reads a frame
/// from after that step (issue #453), and each guarded step record has a condition trace.
/// </summary>
public sealed class SequenceRunnerNotBeforeTests : IDisposable {
  private static readonly DateTimeOffset T0 = new(2026, 12, 6, 2, 16, 0, TimeSpan.Zero);
  private readonly Bitmap _bitmap = new(1, 1);
  private readonly FakeTimeProvider _clock = new(T0);

  public void Dispose() => _bitmap.Dispose();

  private CachedFrame? Current { get; set; }

  private CachedFrame Frame(string id, double offsetMs) =>
    new(new byte[] { 1 }, _bitmap, T0.AddMilliseconds(offsetMs), 1, 1) { FrameId = id };

  private Func<Condition, CancellationToken, Task<bool>> Evaluator(bool showsImage) => (_, _) => {
    var frame = Current;
    var pass = ImageDetectionPassScope.Current;
    if (frame is null || !FrameReadScope.Admit(frame)) {
      if (pass is not null) pass.LastPass = new ImageDetectionPass(false, null, FrameReadScope.Current?.LastRead);
      return Task.FromResult(false);
    }

    if (pass is not null) pass.LastPass = new ImageDetectionPass(true, showsImage ? 0.97 : 0.12, FrameReadScope.Current?.LastRead);
    return Task.FromResult(showsImage);
  };

  /// <summary>A gate with a wait delegate that answers as the service delegate does (feature 223).</summary>
  private FrameReadScope Gate(Action? onWait = null) {
    FrameReadScope? scope = null;
    scope = new FrameReadScope(5000, _clock, _ => {
      onWait?.Invoke();
      var frame = Current;
      if (frame is null) return Task.FromResult(true);
      var info = FrameFreshness.Describe(frame, _clock.GetUtcNow(), scope!.MaxAgeMs);
      var notReady = info.Stale || scope.IsBeforeNotBefore(info);
      if (notReady) scope.LastRead = info;
      return Task.FromResult(!notReady);
    });
    return scope;
  }

  private static ImageVisibleStepCondition NotVisible() => new() { ImageId = "boss", Negate = true };

  private static Task<SequenceExecutionResult> RunAsync(CommandSequence sequence, Func<Condition, CancellationToken, Task<bool>> evaluator, Action? onCommand = null) =>
    OcrTextTestKit.Runner(sequence).ExecuteAsync(
      "seq",
      (_, _) => {
        onCommand?.Invoke();
        return Task.CompletedTask;
      },
      conditionEvaluator: evaluator,
      ct: CancellationToken.None);

  [Fact]
  public async Task EachStepRecordMovesTheNotBeforeTime() {
    var gate = Gate();
    using var push = FrameReadScope.Push(gate);
    var sequence = OcrTextTestKit.Sequence(OcrTextTestKit.Cmd(0, "a"), OcrTextTestKit.Cmd(1, "b"));

    await RunAsync(sequence, Evaluator(true), onCommand: () => _clock.Advance(TimeSpan.FromSeconds(1)));

    gate.NotBefore.Should().Be(T0.AddSeconds(2));
  }

  [Fact]
  public async Task AGuardAfterAStepWaitsForAFrameFromAfterThatStep() {
    // Issue #453: the frame in memory is fresh by age but older than the end of the previous step.
    Current = Frame("old", -300);
    using var push = FrameReadScope.Push(Gate(onWait: () => Current = Frame("new", 50)));
    var sequence = OcrTextTestKit.Sequence(
      OcrTextTestKit.Cmd(0, "wait-menu"),
      OcrTextTestKit.Cmd(1, "require-menu", NotVisible()));
    var executed = new List<string>();

    var result = await OcrTextTestKit.Runner(sequence).ExecuteAsync(
      "seq",
      (id, _) => {
        executed.Add(id);
        return Task.CompletedTask;
      },
      conditionEvaluator: Evaluator(showsImage: true),
      ct: CancellationToken.None);

    result.Status.Should().Be("Succeeded");
    executed.Should().Equal("wait-menu");
    result.Steps[^1].Status.Should().Be("Skipped");
  }

  [Fact]
  public async Task AGuardAfterAStepWithNoNewerFrameFailsTheStepWithStaleFrame() {
    Current = Frame("old", -300);
    using var push = FrameReadScope.Push(new FrameReadScope(5000, _clock));
    var gate = FrameReadScope.Current!;
    var sequence = OcrTextTestKit.Sequence(
      OcrTextTestKit.Cmd(0, "wait-menu"),
      OcrTextTestKit.Cmd(1, "require-menu", NotVisible()));

    var result = await RunAsync(sequence, Evaluator(showsImage: true));

    gate.NotBefore.Should().NotBeNull();
    result.Status.Should().Be("Failed");
    result.Steps[^1].Message.Should().Contain("captured before the end of the previous step");
    result.Steps[^1].ConditionTrace!.FailureReason.Should().Contain("stale_frame");
  }

  [Fact]
  public async Task AGuardedStepGetsAConditionTraceForATrueGuard() {
    Current = Frame("f1", 10);
    using var push = FrameReadScope.Push(Gate());
    var sequence = OcrTextTestKit.Sequence(OcrTextTestKit.Cmd(0, "a", new ImageVisibleStepCondition { ImageId = "boss" }));

    var result = await RunAsync(sequence, Evaluator(showsImage: true));

    var trace = result.Steps[0].ConditionTrace!;
    trace.FinalResult.Should().BeTrue();
    trace.SelectedBranch.Should().Be("true");
    trace.FailureReason.Should().BeNull();
    trace.OperandResults.Should().ContainSingle().Which["operandType"].Should().Be("imageVisible");
  }

  [Fact]
  public async Task AGuardedStepGetsAConditionTraceForAFalseGuardAndKeepsTheMessage() {
    Current = Frame("f1", 10);
    using var push = FrameReadScope.Push(Gate());
    var sequence = OcrTextTestKit.Sequence(OcrTextTestKit.Cmd(0, "a", NotVisible()));

    var result = await RunAsync(sequence, Evaluator(showsImage: true));

    var step = result.Steps[0];
    step.Status.Should().Be("Skipped");
    step.ConditionTrace!.FinalResult.Should().BeFalse();
    step.ConditionTrace.SelectedBranch.Should().Be("false");
    step.ConditionTrace.OperandResults.Should().ContainSingle().Which["result"].Should().Be(false);
    step.Message.Should().Contain("imageVisible(boss) capture=f1 ageMs=0 score=0.970");
  }

  [Fact]
  public async Task AGuardThatFailsGetsAConditionTraceWithTheFailureReason() {
    var sequence = OcrTextTestKit.Sequence(OcrTextTestKit.Cmd(
      0, "a", new CommandOutcomeStepCondition { StepRef = "missing", ExpectedState = "succeeded" }));

    var result = await RunAsync(sequence, Evaluator(showsImage: true));

    var step = result.Steps[0];
    step.Status.Should().Be("Failed");
    step.ConditionTrace!.SelectedBranch.Should().Be("error");
    step.ConditionTrace.FinalResult.Should().BeFalse();
    step.ConditionTrace.FailureReason.Should().Be(step.Message);
  }

  // Feature 224 (issue #453): the record of a requireDispatch failure keeps the guard trace.
  [Fact]
  public async Task ARequireDispatchFailureRecordKeepsTheGuardTrace() {
    var guard = new AllStepCondition {
      Children = new SequenceStepCondition[] { NotVisible(), NotVisible(), NotVisible() }
    };
    var step = OcrTextTestKit.Cmd(0, "a", guard);
    step.RequireDispatch = true;
    var sequence = OcrTextTestKit.Sequence(step);

    var result = await OcrTextTestKit.Runner(sequence).ExecuteAsync(
      "seq",
      (_, _) => Task.CompletedTask,
      commandDispatcher: (_, _) => Task.FromResult(new CommandDispatchOutcome(false, "detection_failed_after_3_retries")),
      conditionEvaluator: Evaluator(showsImage: false),
      ct: CancellationToken.None);

    result.Status.Should().Be("Failed");
    var record = result.Steps[^1];
    record.ActionOutcome.Should().Be("not_executed");
    record.Message.Should().Contain("requires dispatch but detection_failed_after_3_retries");
    record.ConditionTrace!.OperandResults.Should().HaveCount(3);
    record.ConditionTrace.OperandResults.Should().OnlyContain(o =>
      (string)o["operandType"]! == "imageVisible" && (bool)o["negate"]! && !(bool)o["rawResult"]! && (bool)o["result"]!);
  }

  [Fact]
  public async Task AStepWithNoGuardHasNoConditionTrace() {
    var sequence = OcrTextTestKit.Sequence(OcrTextTestKit.Cmd(0, "a"));

    var result = await RunAsync(sequence, Evaluator(showsImage: true));

    result.Steps[0].ConditionTrace.Should().BeNull();
  }
}
