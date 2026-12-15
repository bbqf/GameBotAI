using System;
using FluentAssertions;
using GameBot.Domain.Logging;
using GameBot.Domain.Services;
using GameBot.Domain.Sessions;
using GameBot.UnitTests.Queues;
using Xunit;

namespace GameBot.UnitTests.Sequences;

/// <summary>Feature 232 (research R-007): each step record gets the transparent capture data of its step.</summary>
public sealed class StepResultTransparentCaptureTests {
  private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

  private static TransparentCaptureState Total(long total) => new(total, (int)total, T0, T0);

  [Fact]
  public void AStepGetsTheCountAndTheWaitSumAndTheNextStepGetsNull() {
    var total = 0L;
    var scope = new FrameReadScope(5000, new FakeTimeProvider(T0), transparentState: () => Total(total));
    scope.MarkStepEnded();
    using var push = FrameReadScope.Push(scope);
    var result = SequenceExecutionResult.Start("seq");

    total = 3;
    scope.AddTransparentWait(1500);
    result.AddStep("cmd-a", 0);
    result.AddStep("cmd-b", 0);

    result.Steps[0].TransparentCaptureCount.Should().Be(3);
    result.Steps[0].TransparentWaitMs.Should().Be(1500);
    result.Steps[1].TransparentCaptureCount.Should().BeNull();
    result.Steps[1].TransparentWaitMs.Should().BeNull();
  }

  [Fact]
  public void ANewTransparentCaptureInALaterStepIsCountedFromTheEndOfTheEarlierStep() {
    var total = 0L;
    var scope = new FrameReadScope(5000, new FakeTimeProvider(T0), transparentState: () => Total(total));
    scope.MarkStepEnded();
    using var push = FrameReadScope.Push(scope);
    var result = SequenceExecutionResult.Start("seq");

    total = 3;
    result.AddStep("cmd-a", 0);
    total = 5;
    result.AddStep("cmd-b", 0);

    result.Steps[1].TransparentCaptureCount.Should().Be(2);
  }

  [Fact]
  public void AConditionTraceAlsoTakesTheDataOfItsStep() {
    var total = 0L;
    var scope = new FrameReadScope(5000, new FakeTimeProvider(T0), transparentState: () => Total(total));
    scope.MarkStepEnded();
    using var push = FrameReadScope.Push(scope);
    var result = SequenceExecutionResult.Start("seq");
    var trace = new ConditionEvaluationTrace(
      true, "none", null, Array.Empty<System.Collections.Generic.Dictionary<string, object?>>(), Array.Empty<System.Collections.Generic.Dictionary<string, object?>>());

    total = 4;
    scope.AddTransparentWait(700);
    result.AddConditionTrace("cond-1", "Condition", trace);

    result.ConditionTraces[0].TransparentCaptureCount.Should().Be(4);
    result.ConditionTraces[0].TransparentWaitMs.Should().Be(700);
  }

  [Fact]
  public void WithNoScopeTheFieldsAreNull() {
    var result = SequenceExecutionResult.Start("seq");

    result.AddStep("cmd-a", 0);

    result.Steps[0].TransparentCaptureCount.Should().BeNull();
    result.Steps[0].TransparentWaitMs.Should().BeNull();
  }
}
