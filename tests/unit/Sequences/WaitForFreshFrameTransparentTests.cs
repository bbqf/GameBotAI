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
/// Feature 232: the wait of the service frame gate also waits through a transparent period. The wait ends at
/// <c>max(MaxAgeMs, TransparentWaitMs)</c> and then fails with <c>TransparentBlocked</c>.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WaitForFreshFrameTransparentTests : IDisposable {
  private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
  private readonly Bitmap _bitmap = new(1, 1);

  public void Dispose() => _bitmap.Dispose();

  private CachedFrame Frame(string id, double offsetMs) =>
    new(new byte[] { 1 }, _bitmap, T0.AddMilliseconds(offsetMs), 1, 1) { FrameId = id };

  private static TransparentCaptureState Transparent(int count = 3) =>
    new(count, count, T0.AddMilliseconds(100), T0.AddMilliseconds(500));

  [Fact]
  public async Task AnAdmissibleFrameAndANewerTransparentCaptureGiveTrueAtOnce() {
    var scope = new FrameReadScope(5000, new FakeTimeProvider(T0), transparentWaitMs: 10000);
    scope.MarkStepEnded();
    var calls = 0;

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        calls++;
        return Frame("ok", 0);
      },
      scope,
      50,
      CancellationToken.None,
      () => Transparent());

    ready.Should().BeTrue();
    calls.Should().Be(1);
    scope.TransparentBlocked.Should().BeFalse();
  }

  [Fact]
  public async Task ATransparentPeriodEndsWithANewNormalFrameAndTheWaitSumIsRecorded() {
    var clock = new FakeTimeProvider(T0);
    var scope = new FrameReadScope(5000, clock, transparentWaitMs: 10000);
    scope.MarkStepEnded();
    var calls = 0;

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        calls++;
        clock.Advance(TimeSpan.FromMilliseconds(1000));
        return calls < 4 ? Frame("old", -200) : Frame("new", 3900);
      },
      scope,
      50,
      CancellationToken.None,
      () => Transparent());

    ready.Should().BeTrue();
    calls.Should().Be(4);
    scope.TransparentBlocked.Should().BeFalse();
    scope.TakeStepTransparency().WaitMs.Should().BeInRange(2900, 3100);
  }

  [Fact]
  public async Task TransparentCapturesForLongerThanTheLimitGiveFalseAndBlocked() {
    var clock = new FakeTimeProvider(T0);
    var scope = new FrameReadScope(5000, clock, transparentWaitMs: 10000);
    scope.MarkStepEnded();

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        clock.Advance(TimeSpan.FromMilliseconds(4000));
        return Frame("old", -200);
      },
      scope,
      50,
      CancellationToken.None,
      () => Transparent());

    ready.Should().BeFalse();
    scope.TransparentBlocked.Should().BeTrue();
    scope.StaleMessage().Should().StartWith("capture_transparent:");
  }

  [Fact]
  public async Task NoFrameAndNoTransparentCaptureGiveTrueAtOnce() {
    var scope = new FrameReadScope(1000, new FakeTimeProvider(T0), transparentWaitMs: 10000);

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => null, scope, 50, CancellationToken.None, () => TransparentCaptureState.Empty);

    ready.Should().BeTrue();
    scope.TransparentBlocked.Should().BeFalse();
  }

  [Fact]
  public async Task NoFrameAndTransparentCapturesGiveAWaitAndThenTheFrame() {
    var clock = new FakeTimeProvider(T0);
    var scope = new FrameReadScope(1000, clock, transparentWaitMs: 10000);
    var calls = 0;

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        calls++;
        clock.Advance(TimeSpan.FromMilliseconds(500));
        return calls < 3 ? null : Frame("first", 1450);
      },
      scope,
      50,
      CancellationToken.None,
      () => Transparent());

    ready.Should().BeTrue();
    calls.Should().Be(3);
  }

  [Fact]
  public async Task NoFrameForLongerThanTheLimitGivesBlockedWithNoFrameText() {
    var clock = new FakeTimeProvider(T0);
    var scope = new FrameReadScope(1000, clock, transparentWaitMs: 2000);

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        clock.Advance(TimeSpan.FromMilliseconds(1500));
        return null;
      },
      scope,
      50,
      CancellationToken.None,
      () => Transparent(4));

    ready.Should().BeFalse();
    scope.TransparentBlocked.Should().BeTrue();
    scope.StaleMessage().Should().Be("capture_transparent: no normal frame, 0 transparent captures (limit 2000 ms).");
  }

  [Fact]
  public async Task AWaitOfZeroFailsAtOnceWhenTheNewestCaptureIsTransparent() {
    var scope = new FrameReadScope(5000, new FakeTimeProvider(T0), transparentWaitMs: 0);
    scope.MarkStepEnded();
    var calls = 0;

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        calls++;
        return Frame("old", -200);
      },
      scope,
      50,
      CancellationToken.None,
      () => Transparent());

    ready.Should().BeFalse();
    calls.Should().Be(1);
    scope.TransparentBlocked.Should().BeTrue();
  }
}
