using System;
using System.Drawing;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Sessions;
using GameBot.Service.Services.SequenceExecution;
using GameBot.UnitTests.Queues;
using Xunit;

#pragma warning disable CA2007

namespace GameBot.UnitTests.Sequences;

/// <summary>
/// Feature 234 (B-053): the wait of the service frame gate for a usable frame. The wait ends at
/// <c>max(MaxAgeMs, StaleFrameWaitMs)</c>, asks for a new capture one time, and records its wait sum.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class StaleFrameWaitTests : IDisposable {
  private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
  private readonly Bitmap _bitmap = new(1, 1);

  public void Dispose() => _bitmap.Dispose();

  private CachedFrame Frame(string id, DateTimeOffset capturedAt) =>
    new(new byte[] { 1 }, _bitmap, capturedAt, 1, 1) { FrameId = id };

  private static FrameReadScope Scope(
      FakeTimeProvider clock,
      int staleFrameWaitMs = 10000,
      int transparentWaitMs = 10000,
      Func<bool>? request = null) {
    var scope = new FrameReadScope(
      5000, clock, transparentWaitMs: transparentWaitMs, requestCapture: request, staleFrameWaitMs: staleFrameWaitMs);
    scope.MarkStepEnded();
    return scope;
  }

  [Fact]
  public async Task AFrameFromBeforeTheStepEndAndANewFrameAfterSevenSecondsGiveTrue() {
    var clock = new FakeTimeProvider(T0);
    var scope = Scope(clock, request: () => true);
    var oldFrame = Frame("A", T0.AddMilliseconds(-500));
    var polls = 0;

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        polls++;
        clock.Advance(TimeSpan.FromMilliseconds(1000));
        return polls <= 6 ? oldFrame : Frame("B", clock.GetUtcNow());
      },
      scope, 50, CancellationToken.None);

    ready.Should().BeTrue();
    polls.Should().Be(7);
  }

  [Fact]
  public async Task TheCaptureRequestIsSentOneTimeForEachWaitAtTheFirstRefusedPoll() {
    var clock = new FakeTimeProvider(T0);
    var requests = 0;
    var scope = Scope(clock, request: () => {
      requests++;
      return true;
    });
    var oldFrame = Frame("A", T0.AddMilliseconds(-500));
    var polls = 0;

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        polls++;
        clock.Advance(TimeSpan.FromMilliseconds(1000));
        return polls <= 8 ? oldFrame : Frame("B", clock.GetUtcNow());
      },
      scope, 50, CancellationToken.None);

    ready.Should().BeTrue();
    requests.Should().Be(1);
    scope.FrameWaitMs.Should().Be(8000);
    scope.FrameWaitLimitMs.Should().Be(10000);
  }

  [Fact]
  public async Task NoFrameAndALoopWaitUntilAFrameComes() {
    var clock = new FakeTimeProvider(T0);
    var scope = Scope(clock, request: () => true);
    var polls = 0;

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        polls++;
        clock.Advance(TimeSpan.FromMilliseconds(1000));
        return polls < 4 ? null : Frame("first", clock.GetUtcNow());
      },
      scope, 50, CancellationToken.None);

    ready.Should().BeTrue();
    polls.Should().Be(4);
  }

  [Fact]
  public async Task NoFrameAndNoLoopGiveTrueAtOnce() {
    var scope = Scope(new FakeTimeProvider(T0), request: () => false);
    var polls = 0;

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        polls++;
        return null;
      },
      scope, 50, CancellationToken.None);

    ready.Should().BeTrue();
    polls.Should().Be(1);
    scope.FrameWaitMs.Should().Be(0);
  }

  [Fact]
  public async Task TheWaitStartsAtTheStartOfTheCheckSoASecondWaitHasOnlyTheRestOfTheLimit() {
    var clock = new FakeTimeProvider(T0);
    var scope = Scope(clock, request: () => true);
    scope.BeginCheck();
    clock.Advance(TimeSpan.FromMilliseconds(6000));
    var oldFrame = Frame("A", T0.AddMilliseconds(-500));
    var polls = 0;

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        polls++;
        clock.Advance(TimeSpan.FromMilliseconds(1000));
        return oldFrame;
      },
      scope, 50, CancellationToken.None);

    ready.Should().BeFalse();
    polls.Should().BeLessThanOrEqualTo(4);
  }

  [Fact]
  public async Task AnAdmissibleFrameAtTheFirstPollHasNoWaitAndSendsNoRequest() {
    var clock = new FakeTimeProvider(T0);
    var requests = 0;
    var scope = Scope(clock, request: () => {
      requests++;
      return true;
    });

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => Frame("ok", T0.AddMilliseconds(10)), scope, 50, CancellationToken.None);

    ready.Should().BeTrue();
    scope.FrameWaitMs.Should().Be(0);
    requests.Should().Be(0);
  }

  [Fact]
  public async Task NoNewFrameGivesFalseAtTheWaitLimitAndNotBefore() {
    var clock = new FakeTimeProvider(T0);
    var scope = Scope(clock, request: () => true);
    var oldFrame = Frame("A", T0.AddMilliseconds(-500));
    var polls = 0;

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        polls++;
        clock.Advance(TimeSpan.FromMilliseconds(1000));
        return oldFrame;
      },
      scope, 50, CancellationToken.None);

    ready.Should().BeFalse();
    polls.Should().Be(10);
    scope.FrameWaitMs.Should().Be(9000);
    scope.FrameWaitLimitMs.Should().Be(10000);
    scope.StaleMessage().Should().Contain("no new frame in 9000 ms (limit 10000 ms)");
  }

  [Fact]
  public async Task AStaleFrameWaitOfZeroEndsAtTheAgeLimitAsBefore() {
    var clock = new FakeTimeProvider(T0);
    var scope = Scope(clock, staleFrameWaitMs: 0, request: () => true);
    var oldFrame = Frame("A", T0.AddMilliseconds(-500));
    var polls = 0;

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        polls++;
        clock.Advance(TimeSpan.FromMilliseconds(1000));
        return oldFrame;
      },
      scope, 50, CancellationToken.None);

    ready.Should().BeFalse();
    polls.Should().Be(5);
  }

  [Fact]
  public async Task ATransparentNewestCaptureUsesTheTransparentLimit() {
    var clock = new FakeTimeProvider(T0);
    var scope = Scope(clock, transparentWaitMs: 20000, request: () => true);
    var oldFrame = Frame("A", T0.AddMilliseconds(-500));
    var polls = 0;

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        polls++;
        clock.Advance(TimeSpan.FromMilliseconds(1000));
        return oldFrame;
      },
      scope, 50, CancellationToken.None,
      () => new TransparentCaptureState(3, 3, T0.AddMilliseconds(100), T0.AddMilliseconds(500)));

    ready.Should().BeFalse();
    polls.Should().Be(20);
    scope.TransparentBlocked.Should().BeTrue();
    scope.FrameWaitLimitMs.Should().Be(20000);
  }

  [Fact]
  public async Task ATransparentWaitOfZeroFailsAtOnce() {
    var clock = new FakeTimeProvider(T0);
    var scope = Scope(clock, transparentWaitMs: 0, request: () => true);
    var oldFrame = Frame("A", T0.AddMilliseconds(-500));

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => oldFrame, scope, 50, CancellationToken.None,
      () => new TransparentCaptureState(3, 3, T0.AddMilliseconds(100), T0.AddMilliseconds(500)));

    ready.Should().BeFalse();
    scope.TransparentBlocked.Should().BeTrue();
  }

  [Fact]
  public async Task ACancelDuringTheWaitThrowsAndDoesNotGiveFalse() {
    var clock = new FakeTimeProvider(T0);
    var scope = Scope(clock, request: () => true);
    var oldFrame = Frame("A", T0.AddMilliseconds(-500));
    using var cts = new CancellationTokenSource();
    var polls = 0;

    var act = () => SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        if (++polls == 2) cts.Cancel();
        return oldFrame;
      },
      scope, 50, cts.Token);

    await act.Should().ThrowAsync<OperationCanceledException>();
  }

  [Fact]
  public async Task AStaleRepeatFrameWithTheSameCaptureTimeStaysRefusedForTheFullLimit() {
    var clock = new FakeTimeProvider(T0);
    var scope = Scope(clock, request: () => true);
    var repeat = Frame("A", T0.AddMilliseconds(-500)) with { StaleRepeat = true, StaleRepeatSince = T0.AddMilliseconds(-400) };
    var polls = 0;

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        polls++;
        clock.Advance(TimeSpan.FromMilliseconds(1000));
        return repeat;
      },
      scope, 50, CancellationToken.None);

    ready.Should().BeFalse();
    polls.Should().Be(10);
  }
}
