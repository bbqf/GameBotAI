using System;
using FluentAssertions;
using GameBot.Domain.Commands;
using GameBot.Domain.Queues;
using Xunit;

namespace GameBot.UnitTests.Sequences;

/// <summary>Feature 214: the lastRun condition knows the status goalReached.</summary>
public sealed class GoalReachedLastRunConditionTests {
  [Theory]
  [InlineData("goalReached")]
  [InlineData("GOALREACHED")]
  [InlineData("goalreached")]
  public void TheStatusGoalReachedIsParsedWithNoRegardToCase(string text) {
    LastRunConditionRules.TryParseStatus(text, out var status).Should().BeTrue();
    status.Should().Be(SequenceRunStatus.GoalReached);
  }

  [Fact]
  public void TheErrorTextListsFourValues() {
    LastRunConditionRules.StatusInvalidMessage.Should().Be("lastRun status must be one of success|failure|cancelled|goalReached.");
    LastRunConditionRules.TryParseStatus("other", out _).Should().BeFalse();
  }

  [Fact]
  public void SuccessDoesNotMatchAGoalRunAndGoalReachedDoes() {
    var now = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    var stats = new SequenceRunStatistics();
    stats.Apply(new SequenceRunRecord { StartedAt = now.AddMinutes(-2), EndedAt = now.AddMinutes(-1), Status = SequenceRunStatus.GoalReached, Message = "x" });

    stats.HasRunInWindow(SequenceRunStatus.Success, now.AddHours(-1), now).Should().BeFalse();
    stats.HasRunInWindow(SequenceRunStatus.GoalReached, now.AddHours(-1), now).Should().BeTrue();
  }
}
