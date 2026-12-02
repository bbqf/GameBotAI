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

/// <summary>Feature 214: the placeholders in the text of a goal-reached step.</summary>
public sealed class GoalReachedPlaceholderTests {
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

  private static CommandSequence Build(string message) {
    var step = new SequenceStep {
      Order = 0,
      StepId = "goal",
      StepType = SequenceStepType.Action,
      Action = new SequenceActionPayload { Type = ActionTypes.GoalReached }
    };
    step.Action.Parameters["message"] = message;
    var seq = new CommandSequence { Id = "s", Name = "s" };
    seq.SetSteps(new[] { step });
    seq.Parameters.Add(new ParameterDeclaration { Name = "account", Default = "main" });
    return seq;
  }

  [Fact]
  public async Task AParameterIsResolvedInTheText() {
    var runner = new SequenceRunner(new StubRepo(Build("Found quest-b for {{account}}")));

    var result = await runner.ExecuteAsync("s", (_, _) => Task.CompletedTask);

    result.Status.Should().Be("GoalReached");
    result.GoalMessage.Should().Be("Found quest-b for main");
  }

  [Fact]
  public async Task AnUnresolvedStepPlaceholderStaysAsWrittenAndTheRunStillEndsWithAGoal() {
    var runner = new SequenceRunner(new StubRepo(Build("Found {{step.wait-quest.matchedImageId}} for {{account}}")));

    var result = await runner.ExecuteAsync("s", (_, _) => Task.CompletedTask);

    result.Status.Should().Be("GoalReached");
    result.GoalMessage.Should().Be("Found {{step.wait-quest.matchedImageId}} for main");
  }
}
