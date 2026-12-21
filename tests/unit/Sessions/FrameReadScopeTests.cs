#pragma warning disable CA2007 // test code: no ConfigureAwait
using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Sessions;
using GameBot.UnitTests.Queues;
using Xunit;

namespace GameBot.UnitTests.Sessions;

/// <summary>Feature 197 (research R-004): the frame freshness gate of a sequence run.</summary>
public sealed class FrameReadScopeTests {
  private static readonly DateTimeOffset T0 = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

  [Fact]
  public void WithNoScopeAdmitIsTrueAndRecordsNothing() {
    using var bmp = new Bitmap(1, 1);
    var old = new CachedFrame(new byte[] { 1 }, bmp, T0.AddHours(-1), 1, 1);

    FrameReadScope.Current.Should().BeNull();
    FrameReadScope.Admit(old).Should().BeTrue();
  }

  [Fact]
  public void AFreshFrameIsAdmittedAndRecorded() {
    var clock = new FakeTimeProvider(T0.AddMilliseconds(400));
    var scope = new FrameReadScope(5000, clock);
    using var bmp = new Bitmap(1, 1);
    var frame = new CachedFrame(new byte[] { 1 }, bmp, T0, 1, 1) { FrameId = "fresh" };

    using (FrameReadScope.Push(scope)) {
      FrameReadScope.Admit(frame).Should().BeTrue();
    }

    scope.LastRead.Should().Be(new FrameReadInfo("fresh", 400, false, T0));
  }

  [Fact]
  public void NotBeforeIsNullUntilTheFirstStepEndsAndThenFollowsTheClock() {
    var clock = new FakeTimeProvider(T0);
    var scope = new FrameReadScope(5000, clock);

    scope.NotBefore.Should().BeNull();

    clock.Advance(TimeSpan.FromSeconds(3));
    scope.MarkStepEnded();

    scope.NotBefore.Should().Be(T0.AddSeconds(3));
  }

  [Fact]
  public void IsBeforeNotBeforeComparesTheCaptureTimeWithNoTolerance() {
    var clock = new FakeTimeProvider(T0);
    var scope = new FrameReadScope(5000, clock);
    var before = new FrameReadInfo("a", 0, false, T0.AddMilliseconds(-1));
    var equal = new FrameReadInfo("b", 0, false, T0);
    var after = new FrameReadInfo("c", 0, false, T0.AddMilliseconds(1));

    scope.IsBeforeNotBefore(before).Should().BeFalse("NotBefore is not set yet");

    scope.MarkStepEnded();

    scope.IsBeforeNotBefore(before).Should().BeTrue();
    scope.IsBeforeNotBefore(equal).Should().BeFalse();
    scope.IsBeforeNotBefore(after).Should().BeFalse();
    scope.IsBeforeNotBefore(new FrameReadInfo("d", 0, false)).Should().BeFalse("the capture time is not known");
    scope.IsBeforeNotBefore(null).Should().BeFalse();
  }

  [Fact]
  public void StaleMessageNamesTheEndOfThePreviousStepForAFrameBeforeNotBefore() {
    var clock = new FakeTimeProvider(T0);
    var scope = new FrameReadScope(5000, clock);
    scope.MarkStepEnded();
    scope.LastRead = new FrameReadInfo("old", 800, false, T0.AddMilliseconds(-800));

    scope.StaleMessage().Should().Be("stale_frame: the frame old is 800 ms old (captured before the end of the previous step).");

    scope.LastRead = new FrameReadInfo("late", 800, true, T0.AddMilliseconds(1));
    scope.StaleMessage().Should().Be("stale_frame: the frame late is 800 ms old (limit 5000 ms).");
  }

  [Fact]
  public void AStaleFrameIsRefusedAndRecorded() {
    var clock = new FakeTimeProvider(T0.AddMilliseconds(7000));
    var scope = new FrameReadScope(5000, clock);
    using var bmp = new Bitmap(1, 1);
    var frame = new CachedFrame(new byte[] { 1 }, bmp, T0, 1, 1) { FrameId = "old" };

    using (FrameReadScope.Push(scope)) {
      FrameReadScope.Admit(frame).Should().BeFalse();
    }

    scope.LastRead!.Stale.Should().BeTrue();
    scope.LastRead.AgeMs.Should().Be(7000);
    scope.StaleMessage().Should().Be("stale_frame: the frame old is 7000 ms old (limit 5000 ms).");
  }

  [Fact]
  public void NestedPushAndDisposeRestoreTheScope() {
    var outer = new FrameReadScope(5000);
    var inner = new FrameReadScope(1000);

    using (FrameReadScope.Push(outer)) {
      using (FrameReadScope.Push(inner)) {
        FrameReadScope.Current.Should().BeSameAs(inner);
      }

      FrameReadScope.Current.Should().BeSameAs(outer);
    }

    FrameReadScope.Current.Should().BeNull();
  }

  [Fact]
  public async Task EnsureFreshWithNoDelegateIsTrue() {
    var scope = new FrameReadScope(5000);

    (await scope.EnsureFreshAsync(CancellationToken.None)).Should().BeTrue();
  }

  [Fact]
  public async Task EnsureFreshCallsTheDelegate() {
    var calls = 0;
    var scope = new FrameReadScope(5000, waitForFresh: _ => {
      calls++;
      return Task.FromResult(false);
    });

    (await scope.EnsureFreshAsync(CancellationToken.None)).Should().BeFalse();
    calls.Should().Be(1);
  }

  // Feature 232: the transparent capture data of the frame gate.

  private static TransparentCaptureState State(long total, int sinceFrame) =>
    new(total, sinceFrame, sinceFrame > 0 ? T0 : null, sinceFrame > 0 ? T0 : null);

  [Fact]
  public void MarkStepEndedStoresTheTotalCountAsTheBase() {
    var state = State(5, 0);
    var scope = new FrameReadScope(5000, new FakeTimeProvider(T0), transparentState: () => state);
    scope.MarkStepEnded();

    scope.TransparentCountSinceStepEnd.Should().Be(0);
    state = State(9, 4);
    scope.TransparentCountSinceStepEnd.Should().Be(4);
  }

  [Fact]
  public void TakeStepTransparencyGivesTheCountAndTheWaitSumAndResetsTheWaitSum() {
    var state = State(0, 0);
    var scope = new FrameReadScope(5000, new FakeTimeProvider(T0), transparentState: () => state);
    scope.MarkStepEnded();
    state = State(3, 3);
    scope.AddTransparentWait(1000);
    scope.AddTransparentWait(500);

    scope.TakeStepTransparency().Should().Be((3, 1500L));
    scope.TakeStepTransparency().Should().Be((3, 0L));
    scope.TransparentCountSinceStepEnd.Should().Be(3);
  }

  [Fact]
  public void AScopeWithNoTransparentStateHasACountOfZero() {
    var scope = new FrameReadScope(5000, new FakeTimeProvider(T0));
    scope.MarkStepEnded();
    scope.AddTransparentWait(0);

    scope.TransparentCountSinceStepEnd.Should().Be(0);
    scope.TakeStepTransparency().Should().Be((0, 0L));
    scope.CurrentTransparentState().Should().BeNull();
  }

  [Fact]
  public void StaleMessageGivesTheTransparentTextsWhenTheScopeIsBlocked() {
    var state = State(4, 4);
    var scope = new FrameReadScope(5000, new FakeTimeProvider(T0), transparentState: () => state, transparentWaitMs: 10000) {
      TransparentBlocked = true
    };

    scope.StaleMessage().Should().Be("capture_transparent: no normal frame, 4 transparent captures (limit 10000 ms).");

    scope.LastRead = new FrameReadInfo("f1", 7000, true, T0);
    scope.StaleMessage().Should().Be(
      "capture_transparent: the newest normal frame f1 is 7000 ms old, and 4 transparent captures came after it (limit 10000 ms).");
  }

  [Fact]
  public void StaleMessageKeepsTheStaleFrameTextWhenTheScopeIsNotBlocked() {
    var scope = new FrameReadScope(5000, new FakeTimeProvider(T0), transparentState: () => State(4, 4), transparentWaitMs: 10000);
    scope.LastRead = new FrameReadInfo("f1", 7000, true, T0);

    scope.StaleMessage().Should().Be("stale_frame: the frame f1 is 7000 ms old (limit 5000 ms).");
  }

  [Fact]
  public void TheLimitOfTheTransparentTextIsTheLargerValue() {
    var scope = new FrameReadScope(5000, new FakeTimeProvider(T0), transparentState: () => State(1, 1), transparentWaitMs: 1000) {
      TransparentBlocked = true
    };

    scope.StaleMessage().Should().Contain("(limit 5000 ms)");
  }

  // ---- Feature 238: the transparent fault callback ----

  private static FrameReadScope FaultScope(Func<FrameReadScope, bool> wait, bool blocked, Action onFault) {
    FrameReadScope? scope = null;
    scope = new FrameReadScope(5000, new FakeTimeProvider(T0), _ => {
      scope!.TransparentBlocked = blocked;
      return Task.FromResult(wait(scope));
    }, onTransparentFault: onFault);
    return scope;
  }

  [Fact]
  public async Task AFailedWaitWithTransparentBlockedCallsTheFaultCallbackOnce() {
    var calls = 0;
    var scope = FaultScope(_ => false, blocked: true, () => calls++);

    (await scope.EnsureFreshAsync(CancellationToken.None)).Should().BeFalse();

    calls.Should().Be(1);
  }

  [Fact]
  public async Task AFailedWaitWithNoTransparentBlockDoesNotCallTheFaultCallback() {
    var calls = 0;
    var scope = FaultScope(_ => false, blocked: false, () => calls++);

    (await scope.EnsureFreshAsync(CancellationToken.None)).Should().BeFalse();

    calls.Should().Be(0);
  }

  [Fact]
  public async Task ASuccessfulWaitDoesNotCallTheFaultCallback() {
    var calls = 0;
    var scope = FaultScope(_ => true, blocked: true, () => calls++);

    (await scope.EnsureFreshAsync(CancellationToken.None)).Should().BeTrue();

    calls.Should().Be(0);
  }

  [Fact]
  public async Task AThrowingFaultCallbackDoesNotChangeTheResult() {
    var scope = FaultScope(_ => false, blocked: true, () => throw new InvalidOperationException("boom"));

    var result = await scope.EnsureFreshAsync(CancellationToken.None);

    result.Should().BeFalse();
  }

  [Fact]
  public async Task AScopeWithNoFaultCallbackWorksAsBefore() {
    FrameReadScope? scope = null;
    scope = new FrameReadScope(5000, new FakeTimeProvider(T0), _ => {
      scope!.TransparentBlocked = true;
      return Task.FromResult(false);
    });

    (await scope.EnsureFreshAsync(CancellationToken.None)).Should().BeFalse();
  }
}
