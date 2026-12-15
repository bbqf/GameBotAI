using System;
using FluentAssertions;
using GameBot.Domain.Sessions;
using GameBot.UnitTests.Queues;
using Xunit;

namespace GameBot.UnitTests.Sessions;

/// <summary>Feature 234 (contract section 4): the text of a <c>stale_frame</c> failure after a wait.</summary>
public sealed class FrameReadScopeStaleMessageTests {
  private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
  private const string Hint = "Check the screen capture of the device, or increase Service:DeviceLiveness:StaleFrameWaitMs.";

  private static FrameReadScope Scope(FakeTimeProvider clock) => new(5000, clock, staleFrameWaitMs: 10000);

  [Fact]
  public void ABeforeNotBeforeFrameWithAWaitHasTheWaitAndTheHint() {
    var clock = new FakeTimeProvider(T0);
    var scope = Scope(clock);
    scope.MarkStepEnded();
    scope.BeginCheck();
    scope.AddFrameWait(3012);
    scope.LastRead = new FrameReadInfo("f1", 800, false, T0.AddMilliseconds(-800));

    scope.StaleMessage().Should().Be(
      "stale_frame: the frame f1 is 800 ms old (captured before the end of the previous step); no new frame in 3012 ms (limit 10000 ms). " + Hint);
  }

  [Fact]
  public void ABeforeNotBeforeFrameWithNoWaitHasTheOldText() {
    var scope = Scope(new FakeTimeProvider(T0));
    scope.MarkStepEnded();
    scope.LastRead = new FrameReadInfo("f1", 800, false, T0.AddMilliseconds(-800));

    scope.StaleMessage().Should().Be("stale_frame: the frame f1 is 800 ms old (captured before the end of the previous step).");
  }

  [Fact]
  public void ATooOldFrameWithAWaitHasTheWaitAndTheHint() {
    var scope = Scope(new FakeTimeProvider(T0));
    scope.BeginCheck();
    scope.AddFrameWait(9000);
    scope.LastRead = new FrameReadInfo("f2", 9500, true);

    scope.StaleMessage().Should().Be(
      "stale_frame: the frame f2 is 9500 ms old (limit 5000 ms); no new frame in 9000 ms (limit 10000 ms). " + Hint);
  }

  [Fact]
  public void ATooOldFrameWithNoWaitHasTheOldText() {
    var scope = Scope(new FakeTimeProvider(T0));
    scope.LastRead = new FrameReadInfo("f2", 9500, true);

    scope.StaleMessage().Should().Be("stale_frame: the frame f2 is 9500 ms old (limit 5000 ms).");
  }

  [Fact]
  public void NoFrameShowsNoneAndZero() {
    var scope = Scope(new FakeTimeProvider(T0));
    scope.BeginCheck();
    scope.AddFrameWait(10000);

    scope.StaleMessage().Should().Be(
      "stale_frame: the frame none is 0 ms old (limit 5000 ms); no new frame in 10000 ms (limit 10000 ms). " + Hint);
  }

  [Fact]
  public void WaitLimitIsTheLongestLimitAndTransparentZeroGivesZero() {
    var scope = new FrameReadScope(5000, new FakeTimeProvider(T0), transparentWaitMs: 20000, staleFrameWaitMs: 10000);

    scope.WaitLimitMs(false).Should().Be(10000);
    scope.WaitLimitMs(true).Should().Be(20000);
    new FrameReadScope(5000, new FakeTimeProvider(T0), transparentWaitMs: 0, staleFrameWaitMs: 10000).WaitLimitMs(true).Should().Be(0);
    new FrameReadScope(5000, new FakeTimeProvider(T0), staleFrameWaitMs: 1000).WaitLimitMs(false).Should().Be(5000);
  }

  [Fact]
  public void BeginCheckResetsTheWaitAndWaitTimeLeftFollowsTheLimit() {
    var clock = new FakeTimeProvider(T0);
    var scope = Scope(clock);

    scope.WaitTimeLeft().Should().BeFalse("no check started");
    scope.AddFrameWait(5);
    scope.BeginCheck();
    scope.FrameWaitMs.Should().Be(0);
    scope.FrameWaitLimitMs.Should().Be(10000);
    scope.CheckStartedAt.Should().Be(T0);
    scope.WaitTimeLeft().Should().BeTrue();

    clock.Advance(TimeSpan.FromMilliseconds(10000));
    scope.WaitTimeLeft().Should().BeFalse();
  }

  [Fact]
  public void RequestCaptureUsesTheDelegateAndIsFalseWithNone() {
    new FrameReadScope(5000).RequestCapture().Should().BeFalse();
    new FrameReadScope(5000, requestCapture: () => true).RequestCapture().Should().BeTrue();
  }
}
