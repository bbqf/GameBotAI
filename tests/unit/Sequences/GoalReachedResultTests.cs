using FluentAssertions;
using GameBot.Domain.Services;
using Xunit;

namespace GameBot.UnitTests.Sequences;

/// <summary>Feature 214: the status GoalReached of a sequence run result.</summary>
public sealed class GoalReachedResultTests {
  [Fact]
  public void ReachGoalSetsTheStatusAndTheText() {
    var result = SequenceExecutionResult.Start("seq");

    result.ReachGoal("Found quest-b");

    result.Status.Should().Be("GoalReached");
    result.GoalMessage.Should().Be("Found quest-b");
    result.IsGoalReached.Should().BeTrue();
    result.EndedAt.Should().BeOnOrAfter(result.StartedAt);
  }

  [Fact]
  public void CompleteKeepsTheStatusGoalReached() {
    var result = SequenceExecutionResult.Start("seq");
    result.ReachGoal("done");

    result.Complete();

    result.Status.Should().Be("GoalReached");
    result.IsGoalReached.Should().BeTrue();
  }

  [Fact]
  public void ARunWithNoGoalHasNoGoalText() {
    var result = SequenceExecutionResult.Start("seq");
    result.Complete();

    result.Status.Should().Be("Succeeded");
    result.IsGoalReached.Should().BeFalse();
    result.GoalMessage.Should().BeNull();
  }
}
