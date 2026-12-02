using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Actions;
using GameBot.Domain.Commands;
using GameBot.Domain.Services.StepThrough;
using Xunit;
using static GameBot.UnitTests.StepThrough.StepperTestKit;

#pragma warning disable CA2007, CA1861, CA1859, CA1849

namespace GameBot.UnitTests.StepThrough;

/// <summary>Feature 214: a goal-reached step ends the step-through.</summary>
public sealed class GoalReachedStepThroughTests {
  private static SequenceStep Goal(int order, string id, string text) {
    var step = new SequenceStep {
      Order = order,
      StepId = id,
      StepType = SequenceStepType.Action,
      Action = new SequenceActionPayload { Type = ActionTypes.GoalReached }
    };
    step.Action.Parameters["message"] = text;
    return step;
  }

  [Fact]
  public async Task TheEntryHasTheGoalOutcomeAndTheTextAndTheSessionIsFinished() {
    var sequence = Sequence(Cmd(0, "a"), Goal(1, "goal", "Found it"), Cmd(2, "after"));
    var state = Start(sequence);
    var stepper = new SequenceStepper(Runner(sequence));
    var visited = new List<string>();

    await stepper.RunNextAsync(sequence, state, Deps(visited));
    var produced = await stepper.RunNextAsync(sequence, state, Deps(visited));

    var entry = produced.Should().ContainSingle().Subject;
    entry.Outcome.Should().Be("goal_reached");
    entry.Message.Should().Be("Found it");
    entry.Status.Should().Be("Succeeded");
    state.Cursor.Should().BeNull();
  }

  [Fact]
  public async Task ALaterRunNextRunsNoStep() {
    var sequence = Sequence(Goal(0, "goal", "Found it"), Cmd(1, "after"));
    var state = Start(sequence);
    var stepper = new SequenceStepper(Runner(sequence));
    var visited = new List<string>();

    await stepper.RunNextAsync(sequence, state, Deps(visited));
    var again = await stepper.RunNextAsync(sequence, state, Deps(visited));

    again.Should().BeEmpty();
    visited.Should().BeEmpty();
  }
}
