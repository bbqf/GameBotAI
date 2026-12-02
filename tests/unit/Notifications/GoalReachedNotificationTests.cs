using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Notifications;
using GameBot.Domain.Queues;
using GameBot.Service.Services.Notifications;
using GameBot.Service.Services.QueueExecution;
using Xunit;

#pragma warning disable CA2007, CA1861, CA1707

namespace GameBot.UnitTests.Notifications;

/// <summary>Feature 214: the blue message of a goal-reached run, and no change of the failure streaks.</summary>
public sealed class GoalReachedNotificationTests {
  private const string Blue = "\U0001F535";
  private const string Red = "\U0001F534";
  private const string Green = "\U0001F7E2";

  private static Task Goal(NotificationHarness h, string text)
    => h.Worker.HandleAsync(NotificationWork.ForJob(
      new QueueNotificationJob("q1", "s1", NotificationRunStatus.GoalReached, DateTimeOffset.Now, text)));

  [Fact]
  public void TheFormatterGivesTheBlueMessageWithTheText() {
    NotificationMessageFormatter.Format("Q", "q1", "S", "s1", NotificationMessageStatus.GoalReached, "Found quest-b")
      .Should().Be($"Q : S : {Blue} goal reached : Found quest-b");
  }

  [Fact]
  public void ABlankNameUsesTheIdAndTheOtherTextsDoNotChange() {
    NotificationMessageFormatter.Format(null, "q1", null, "s1", NotificationMessageStatus.GoalReached, "x")
      .Should().Be($"q1 : s1 : {Blue} goal reached : x");
    NotificationMessageFormatter.Format("Q", "q1", "S", "s1", NotificationMessageStatus.Success).Should().Be($"Q : S : {Green} success");
    NotificationMessageFormatter.Format("Q", "q1", "S", "s1", NotificationMessageStatus.Failure).Should().Be($"Q : S : {Red} failure");
    NotificationMessageFormatter.Format("Q", "q1", "S", "s1", NotificationMessageStatus.Recovered).Should().Be($"Q : S : {Green} recovered");
  }

  [Theory]
  [InlineData(NotificationLevel.Failure)]
  [InlineData(NotificationLevel.SuccessAndFailure)]
  public async Task AGoalSendsOneBlueMessage(NotificationLevel level) {
    await using var h = new NotificationHarness(level);

    await Goal(h, "Found it");
    await h.WaitIdleAsync();

    h.Channel.Sent.Select(m => m.Text).Should().Equal($"Farm-1 : PNS.Collect : {Blue} goal reached : Found it");
  }

  [Fact]
  public async Task ALevelNoneSendsNothing() {
    await using var h = new NotificationHarness(NotificationLevel.None);

    await Goal(h, "Found it");
    await h.WaitIdleAsync();

    h.Channel.Calls.Should().Be(0);
  }

  [Fact]
  public async Task TwoEqualGoalMessagesInARowAreBothSent() {
    await using var h = new NotificationHarness(NotificationLevel.Failure);

    await Goal(h, "Found it");
    await h.WaitIdleAsync();
    await Goal(h, "Found it");
    await h.WaitIdleAsync();

    h.Channel.Sent.Should().HaveCount(2);
  }

  [Fact]
  public async Task AGoalOpensNoStreakAndSendsNoRecovered() {
    await using var h = new NotificationHarness(NotificationLevel.SuccessAndFailure);

    await Goal(h, "Found it");
    await h.WaitIdleAsync();
    await h.HandleAsync(NotificationRunStatus.Success);
    await h.WaitIdleAsync();

    h.Channel.Sent.Select(m => m.Text).Should().Equal(
      $"Farm-1 : PNS.Collect : {Blue} goal reached : Found it",
      $"Farm-1 : PNS.Collect : {Green} success");
  }

  [Fact]
  public async Task AGoalKeepsAnOpenStreakOpenAndTheNextSuccessSendsRecovered() {
    await using var h = new NotificationHarness(NotificationLevel.Failure);
    await h.HandleAsync(NotificationRunStatus.Failure);
    await h.WaitIdleAsync();

    await Goal(h, "Found it");
    await h.WaitIdleAsync();
    await h.HandleAsync(NotificationRunStatus.Success);
    await h.WaitIdleAsync();

    h.Channel.Sent.Select(m => m.Text).Should().Equal(
      $"Farm-1 : PNS.Collect : {Red} failure",
      $"Farm-1 : PNS.Collect : {Blue} goal reached : Found it",
      $"Farm-1 : PNS.Collect : {Green} recovered");
  }

  [Fact]
  public void TheQueueMapsAGoalRecordToTheGoalNotificationStatus() {
    QueueExecutionService.NotificationStatusFor(SequenceRunStatus.GoalReached, false).Should().Be(NotificationRunStatus.GoalReached);
  }
}
