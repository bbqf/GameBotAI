#pragma warning disable CA2007 // test code: no ConfigureAwait
using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Service.Services.Liveness;
using GameBot.UnitTests.Helpers;
using GameBot.UnitTests.Queues;
using Xunit;

namespace GameBot.UnitTests.Liveness;

/// <summary>Feature 232 (research R-009): a direct capture that captures again after a fully transparent capture.</summary>
public sealed class TransparentCaptureRetryTests {
  private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
  private static readonly byte[] Transparent = TransparentPngFactory.Transparent(8, 8);
  private static readonly byte[] Normal = TransparentPngFactory.Opaque(Color.Green, 8, 8);

  [Fact]
  public async Task ANormalFirstCaptureIsReturnedAtOnce() {
    var calls = 0;

    var result = await TransparentCaptureRetry.CaptureAsync(
      _ => {
        calls++;
        return Task.FromResult(Normal);
      },
      10000, 500, 1000, new FakeTimeProvider(T0), CancellationToken.None);

    result.Png.Should().Equal(Normal);
    result.TransparentCount.Should().Be(0);
    result.AllTransparent.Should().BeFalse();
    calls.Should().Be(1);
  }

  [Fact]
  public async Task ATransparentCaptureIsDiscardedAndCapturedAgain() {
    var clock = new FakeTimeProvider(T0);
    var calls = 0;

    var result = await TransparentCaptureRetry.CaptureAsync(
      _ => {
        calls++;
        clock.Advance(TimeSpan.FromMilliseconds(200));
        return Task.FromResult(calls < 3 ? Transparent : Normal);
      },
      10000, 50, 1000, clock, CancellationToken.None);

    result.Png.Should().Equal(Normal);
    result.TransparentCount.Should().Be(2);
    result.AllTransparent.Should().BeFalse();
    calls.Should().Be(3);
  }

  [Fact]
  public async Task OnlyTransparentCapturesGiveAllTransparentAfterTheLimit() {
    var clock = new FakeTimeProvider(T0);
    var calls = 0;

    var result = await TransparentCaptureRetry.CaptureAsync(
      _ => {
        calls++;
        clock.Advance(TimeSpan.FromMilliseconds(400));
        return Task.FromResult(Transparent);
      },
      1000, 50, 1000, clock, CancellationToken.None);

    result.Png.Should().BeNull();
    result.AllTransparent.Should().BeTrue();
    result.TransparentCount.Should().Be(3);
    calls.Should().Be(3);
  }

  [Fact]
  public async Task AWaitOfZeroGivesOneAttempt() {
    var calls = 0;

    var result = await TransparentCaptureRetry.CaptureAsync(
      _ => {
        calls++;
        return Task.FromResult(Transparent);
      },
      0, 50, 1000, new FakeTimeProvider(T0), CancellationToken.None);

    result.AllTransparent.Should().BeTrue();
    calls.Should().Be(1);
  }

  [Fact]
  public async Task AnAttemptThatTimesOutThrowsOperationCanceled() {
    var act = () => TransparentCaptureRetry.CaptureAsync(
      async token => {
        await Task.Delay(Timeout.Infinite, token);
        return Normal;
      },
      10000, 50, 100, new FakeTimeProvider(T0), CancellationToken.None);

    await act.Should().ThrowAsync<OperationCanceledException>();
  }
}
