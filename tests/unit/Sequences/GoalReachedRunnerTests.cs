using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Actions;
using GameBot.Domain.Commands;
using GameBot.Domain.Parameters;
using GameBot.Domain.Services;
using Xunit;

#pragma warning disable CA2007, CA1861

namespace GameBot.UnitTests.Sequences;

/// <summary>Feature 214: the runner ends the run at a goal-reached step.</summary>
public sealed class GoalReachedRunnerTests {
  private sealed class StubRepo : ISequenceRepository {
    private readonly CommandSequence _seq;
    public StubRepo(CommandSequence seq) { _seq = seq; }
    public Task<CommandSequence?> GetAsync(string id) => Task.FromResult<CommandSequence?>(_seq);
    public Task<IReadOnlyList<CommandSequence>> ListAsync() =>
        Task.FromResult<IReadOnlyList<CommandSequence>>(new[] { _seq }.ToList().AsReadOnly());
    public Task<CommandSequence> CreateAsync(CommandSequence s) => Task.FromResult(s);
    public Task<CommandSequence> UpdateAsync(CommandSequence s) => Task.FromResult(s);
    public Task<bool> DeleteAsync(string id) => Task.FromResult(true);
  }

  private static CommandSequence Sequence(IEnumerable<SequenceStep> steps, params ParameterDeclaration[] parameters) {
    var seq = new CommandSequence { Id = "s", Name = "s" };
    seq.SetSteps(steps.ToList());
    foreach (var parameter in parameters) seq.Parameters.Add(parameter);
    return seq;
  }

  private static SequenceStep Command(int order, string stepId, string commandId)
      => new() {
        Order = order,
        StepId = stepId,
        CommandId = commandId,
        StepType = SequenceStepType.Action,
        Action = new SequenceActionPayload { Type = "tap" }
      };

  private static SequenceStep Goal(int order, string stepId, string message, SequenceStepCondition? condition = null) {
    var step = new SequenceStep {
      Order = order,
      StepId = stepId,
      StepType = SequenceStepType.Action,
      Action = new SequenceActionPayload { Type = ActionTypes.GoalReached },
      Condition = condition
    };
    step.Action.Parameters["message"] = message;
    return step;
  }

  private static SequenceStep CountLoop(string stepId, int count, params SequenceStep[] body)
      => new() {
        Order = 0,
        StepId = stepId,
        StepType = SequenceStepType.Loop,
        Loop = new CountLoopConfig { Count = count },
        Body = body
      };

  private static SequenceStep IfStep(string stepId, int order, SequenceStep[] thenBranch)
      => new() {
        Order = order,
        StepId = stepId,
        StepType = SequenceStepType.If,
        If = new IfConfig { Condition = new ImageVisibleStepCondition { ImageId = "img" } },
        Body = thenBranch
      };

  private static async Task<(SequenceExecutionResult Result, List<string> Executed)> RunAsync(CommandSequence sequence, bool dryRun = false) {
    var executed = new List<string>();
    var runner = new SequenceRunner(new StubRepo(sequence));
    var result = await runner.ExecuteAsync(
        "s",
        (id, _) => { executed.Add(id); return Task.CompletedTask; },
        conditionEvaluator: (_, _) => Task.FromResult(true),
        dryRun: dryRun);
    return (result, executed);
  }

  [Fact]
  public async Task ATopLevelGoalStopsTheLaterSteps() {
    var (result, executed) = await RunAsync(Sequence(new[] { Command(0, "a", "cmd-a"), Goal(1, "goal", "Found it"), Command(2, "c", "cmd-c") }));

    result.Status.Should().Be("GoalReached");
    result.GoalMessage.Should().Be("Found it");
    executed.Should().Equal("cmd-a");
    var entry = result.Steps.Single(s => s.StepId == "goal");
    entry.Status.Should().Be("Succeeded");
    entry.ActionOutcome.Should().Be("goal_reached");
    entry.Message.Should().Be("Found it");
  }

  [Fact]
  public async Task AGoalInALoopBodyStopsTheLoopAndTheSequenceWithNoFailure() {
    var loop = CountLoop("loop", 3, Command(0, "a", "cmd-a"), Goal(1, "goal", "Found it"));
    var (result, executed) = await RunAsync(Sequence(new[] { loop, Command(1, "after", "cmd-after") }));

    result.Status.Should().Be("GoalReached");
    executed.Should().Equal("cmd-a");
    var loopEntry = result.Steps.Single(s => s.StepId == "loop" || s.CommandId == "loop");
    loopEntry.Status.Should().Be("Succeeded");
    result.Steps.Should().NotContain(s => s.Status == "Failed");
  }

  [Fact]
  public async Task AGoalInAnIfBranchStopsTheSequence() {
    var (result, executed) = await RunAsync(Sequence(new[] {
      IfStep("if1", 0, new[] { Command(0, "a", "cmd-a"), Goal(1, "goal", "Found it") }),
      Command(1, "after", "cmd-after")
    }));

    result.Status.Should().Be("GoalReached");
    executed.Should().Equal("cmd-a");
    result.Steps.Should().NotContain(s => s.Status == "Failed");
  }

  [Fact]
  public async Task AGoalInAnIfBranchInALoopStopsTheLoop() {
    var loop = CountLoop("loop", 3, IfStep("if1", 0, new[] { Goal(0, "goal", "Found it") }));
    var (result, executed) = await RunAsync(Sequence(new[] { loop, Command(1, "after", "cmd-after") }));

    result.Status.Should().Be("GoalReached");
    executed.Should().BeEmpty();
    result.Steps.Should().NotContain(s => s.Status == "Failed");
  }

  [Fact]
  public async Task AFalseStepConditionSkipsTheGoalStepAndTheRunContinues() {
    var condition = new ImageVisibleStepCondition { ImageId = "img" };
    var sequence = Sequence(new[] { Goal(0, "goal", "Found it", condition), Command(1, "after", "cmd-after") });
    var executed = new List<string>();
    var runner = new SequenceRunner(new StubRepo(sequence));

    var result = await runner.ExecuteAsync(
        "s",
        (id, _) => { executed.Add(id); return Task.CompletedTask; },
        conditionEvaluator: (_, _) => Task.FromResult(false));

    result.Status.Should().Be("Succeeded");
    executed.Should().Equal("cmd-after");
  }

  [Fact]
  public async Task ADryRunAlsoEndsWithGoalReached() {
    var (result, executed) = await RunAsync(Sequence(new[] { Goal(0, "goal", "Found it"), Command(1, "after", "cmd-after") }), dryRun: true);

    result.Status.Should().Be("GoalReached");
    result.GoalMessage.Should().Be("Found it");
    executed.Should().BeEmpty();
  }

  [Fact]
  public async Task ATextOf1200ResolvedCharactersIsCutTo1000() {
    var (result, _) = await RunAsync(Sequence(
      new[] { Goal(0, "goal", "{{big}}") },
      new ParameterDeclaration { Name = "big", Default = new string('x', 1200) }));

    result.Status.Should().Be("GoalReached");
    result.GoalMessage.Should().HaveLength(1000);
  }
}
