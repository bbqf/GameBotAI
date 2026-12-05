using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Actions;
using GameBot.Domain.Commands;
using GameBot.Domain.Services;
using Xunit;

// Test-code analyzer relaxations (permitted by the constitution for test code).
#pragma warning disable CA2007, CA1861, CA1859

namespace GameBot.UnitTests.Sequences;

/// <summary>
/// Feature 222 (issue #450): a <c>commandOutcome</c> condition that names a step that did not run reads
/// <c>not_executed</c>, which matches no expected state. The run does not fail. A reference to an unknown
/// step still fails.
/// </summary>
public sealed class SequenceRunnerUnreachedStepTests {
  private sealed class StubRepo : ISequenceRepository {
    private readonly CommandSequence _sequence;
    public StubRepo(CommandSequence sequence) => _sequence = sequence;
    public Task<CommandSequence?> GetAsync(string id) => Task.FromResult<CommandSequence?>(_sequence);
    public Task<IReadOnlyList<CommandSequence>> ListAsync() => Task.FromResult<IReadOnlyList<CommandSequence>>(new List<CommandSequence> { _sequence });
    public Task<CommandSequence> CreateAsync(CommandSequence sequence) => Task.FromResult(sequence);
    public Task<CommandSequence> UpdateAsync(CommandSequence sequence) => Task.FromResult(sequence);
    public Task<bool> DeleteAsync(string id) => Task.FromResult(true);
  }

  // ── Builders ─────────────────────────────────────────────────────────────

  private static CommandOutcomeStepCondition Outcome(string stepRef, string expectedState, bool negate = false) =>
      new() { StepRef = stepRef, ExpectedState = expectedState, Negate = negate };

  private static SequenceStep Tap(string stepId, SequenceStepCondition? condition = null, bool requireDispatch = false) => new() {
    StepId = stepId,
    StepType = SequenceStepType.Action,
    Action = new SequenceActionPayload { Type = ActionTypes.Tap, Parameters = { ["x"] = 1, ["y"] = 2 } },
    Condition = condition,
    RequireDispatch = requireDispatch
  };

  private static SequenceStep Brk(string stepId, SequenceStepCondition? condition = null) =>
      new() { StepId = stepId, StepType = SequenceStepType.Break, BreakCondition = condition };

  private static SequenceStep If(string stepId, SequenceStepCondition condition, params SequenceStep[] body) => new() {
    StepId = stepId,
    StepType = SequenceStepType.If,
    If = new IfConfig { Condition = condition },
    Body = body
  };

  private static SequenceStep CountLoop(string stepId, int count, params SequenceStep[] body) => new() {
    StepId = stepId,
    StepType = SequenceStepType.Loop,
    Loop = new CountLoopConfig { Count = count, MaxIterations = Math.Max(count, 1) },
    Body = body
  };

  private static SequenceStep[] Ordered(params SequenceStep[] steps) {
    for (var i = 0; i < steps.Length; i++) steps[i].Order = i;
    return steps;
  }

  private static async Task<SequenceExecutionResult> RunAsync(
      IReadOnlyList<SequenceStep> steps,
      Func<int, bool>? imageAnswer = null) {
    var sequence = new CommandSequence { Id = "seq", Name = "Seq" };
    sequence.SetSteps(steps.ToArray());
    var runner = new SequenceRunner(new StubRepo(sequence));
    var imageCalls = 0;

    return await runner.ExecuteAsync(
      sequence.Id,
      (_, _) => Task.CompletedTask,
      conditionEvaluator: (_, _) => Task.FromResult(imageAnswer?.Invoke(++imageCalls) ?? true),
      actionDispatcher: (_, _) => Task.FromResult(new ActionDispatchResult("executed", null)),
      ct: CancellationToken.None);
  }

  private static void ShouldHaveNoUnavailableMessage(SequenceExecutionResult result) =>
      result.Steps.Should().NotContain(s => s.Message != null && s.Message.Contains("is unavailable", StringComparison.Ordinal));

  private static StepResult Step(SequenceExecutionResult result, string id) =>
      result.Steps.Should().ContainSingle(s => s.CommandId == id || s.StepId == id).Subject;

  private static IReadOnlyList<SequenceStep> SkippedByBreak(SequenceStep after) => Ordered(
      CountLoop("loop1", 2, Ordered(Brk("brk"), Tap("ret-ok"))),
      after);

  // ── US1: an Action that a Break skipped ──────────────────────────────────

  [Fact]
  public async Task ActionThatABreakSkippedReadsNotSuccess() {
    var result = await RunAsync(SkippedByBreak(Tap("after", Outcome("ret-ok", "success"))));

    result.Status.Should().Be("Succeeded");
    ShouldHaveNoUnavailableMessage(result);
    var after = Step(result, "after");
    after.Status.Should().Be("Skipped");
    after.ConditionResult.Should().Be("false");
    result.Steps.Should().NotContain(s => s.CommandId == "ret-ok");
  }

  [Fact]
  public async Task NegatedGuardOnAnActionThatABreakSkippedRunsTheStep() {
    var result = await RunAsync(SkippedByBreak(Tap("after", Outcome("ret-ok", "success", negate: true))));

    result.Status.Should().Be("Succeeded");
    ShouldHaveNoUnavailableMessage(result);
    Step(result, "after").Status.Should().Be("Succeeded");
  }

  [Theory]
  [InlineData("success")]
  [InlineData("failed")]
  [InlineData("skipped")]
  [InlineData("break")]
  [InlineData("no_break")]
  [InlineData("restarted")]
  [InlineData("still")]
  [InlineData("timeout_elapsed")]
  [InlineData("pick_2")]
  [InlineData("stored")]
  public async Task ActionThatABreakSkippedMatchesNoExpectedState(string expectedState) {
    var result = await RunAsync(SkippedByBreak(Tap("after", Outcome("ret-ok", expectedState))));

    result.Status.Should().Be("Succeeded");
    ShouldHaveNoUnavailableMessage(result);
    Step(result, "after").Status.Should().Be("Skipped");
  }

  [Fact]
  public async Task Issue450ReproductionRunsTheSafetyStep() {
    var steps = Ordered(
      Tap("probe"),
      CountLoop("lvl-1", 7, Ordered(Brk("brk-empty-1"), Brk("brk-alert-1"), Tap("ret-ok-1"))),
      CountLoop("lvl-2", 1, Ordered(Tap("ret-ok-2", Outcome("probe", "failed")), Brk("brk-alert-2"))),
      Tap("al-open-info", new AllStepCondition {
        Children = new SequenceStepCondition[] {
          new AnyStepCondition {
            Children = new SequenceStepCondition[] { Outcome("brk-alert-1", "break"), Outcome("brk-alert-2", "break") }
          },
          new AnyStepCondition {
            Negate = true,
            Children = new SequenceStepCondition[] { Outcome("ret-ok-1", "success"), Outcome("ret-ok-2", "success") }
          },
          new ImageVisibleStepCondition { ImageId = "pns-gather-troop-icon", MinSimilarity = 0.85 }
        }
      }, requireDispatch: true));

    var result = await RunAsync(steps);

    result.Status.Should().Be("Succeeded");
    ShouldHaveNoUnavailableMessage(result);
    Step(result, "ret-ok-2").Status.Should().Be("Skipped");
    var guarded = Step(result, "al-open-info");
    guarded.Status.Should().Be("Succeeded");
    guarded.ConditionResult.Should().Be("true");
  }

  [Fact]
  public async Task ActionThatRanInIterationOneKeepsItsOutcomeWhenALaterIterationDoesNotReachIt() {
    var steps = Ordered(
      CountLoop("loop1", 3, Ordered(
        If("if1", new ImageVisibleStepCondition { ImageId = "img" }, Brk("brk")),
        Tap("ret-ok"))),
      Tap("after", Outcome("ret-ok", "success")));

    // The image is not visible in iteration 1 (ret-ok runs), and visible in iteration 2 (the Break ends it).
    var result = await RunAsync(steps, imageAnswer: call => call > 1);

    result.Status.Should().Be("Succeeded");
    Step(result, "after").Status.Should().Be("Succeeded");
  }

  // ── US2: an If branch that did not run, a loop with zero iterations ──────

  [Fact]
  public async Task ActionInAnIfBranchThatDidNotRunReadsNotSuccess() {
    var steps = Ordered(
      Tap("probe"),
      If("if1", Outcome("probe", "failed"), Tap("then-tap")),
      Tap("after", Outcome("then-tap", "success")));

    var result = await RunAsync(steps);

    result.Status.Should().Be("Succeeded");
    ShouldHaveNoUnavailableMessage(result);
    Step(result, "after").Status.Should().Be("Skipped");
  }

  [Fact]
  public async Task NegatedGuardOnAnActionInAnIfBranchThatDidNotRunRunsTheStep() {
    var steps = Ordered(
      Tap("probe"),
      If("if1", Outcome("probe", "failed"), Tap("then-tap")),
      Tap("after", Outcome("then-tap", "success", negate: true)));

    var result = await RunAsync(steps);

    result.Status.Should().Be("Succeeded");
    Step(result, "after").Status.Should().Be("Succeeded");
  }

  [Fact]
  public async Task ActionInALoopWithZeroIterationsReadsNotSuccess() {
    var steps = Ordered(
      CountLoop("loop1", 0, Tap("in")),
      Tap("after", Outcome("in", "success", negate: true)));

    var result = await RunAsync(steps);

    result.Status.Should().Be("Succeeded");
    ShouldHaveNoUnavailableMessage(result);
    Step(result, "after").Status.Should().Be("Succeeded");
  }

  [Fact]
  public async Task LoopAndIfStepsThatDidNotRunReadNotSuccess() {
    var steps = Ordered(
      Tap("probe"),
      If("outer", Outcome("probe", "failed"), Ordered(
        If("inner-if", Outcome("probe", "success"), Tap("x")),
        CountLoop("inner-loop", 1, Tap("y")))),
      Tap("after-if", Outcome("inner-if", "success")),
      Tap("after-loop", Outcome("inner-loop", "success")));

    var result = await RunAsync(steps);

    result.Status.Should().Be("Succeeded");
    ShouldHaveNoUnavailableMessage(result);
    Step(result, "after-if").Status.Should().Be("Skipped");
    Step(result, "after-loop").Status.Should().Be("Skipped");
  }
}
