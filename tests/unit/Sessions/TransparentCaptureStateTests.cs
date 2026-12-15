using System;
using System.Drawing;
using FluentAssertions;
using GameBot.Domain.Sessions;
using Xunit;

namespace GameBot.UnitTests.Sessions;

/// <summary>Feature 232: the state transitions of the transparent capture record.</summary>
public sealed class TransparentCaptureStateTests {
  private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

  [Fact]
  public void EmptyHasNoValues() {
    var s = TransparentCaptureState.Empty;

    s.TotalCount.Should().Be(0);
    s.CountSinceFrame.Should().Be(0);
    s.FirstAt.Should().BeNull();
    s.LastAt.Should().BeNull();
  }

  [Fact]
  public void ATransparentCaptureCountsAndKeepsTheFirstTime() {
    var s = TransparentCaptureState.Empty.WithTransparent(T0).WithTransparent(T0.AddSeconds(1));

    s.TotalCount.Should().Be(2);
    s.CountSinceFrame.Should().Be(2);
    s.FirstAt.Should().Be(T0);
    s.LastAt.Should().Be(T0.AddSeconds(1));
  }

  [Fact]
  public void ANormalCaptureResetsTheRunAndKeepsTheTotal() {
    var s = TransparentCaptureState.Empty.WithTransparent(T0).WithTransparent(T0.AddSeconds(1)).WithNormal();

    s.TotalCount.Should().Be(2);
    s.CountSinceFrame.Should().Be(0);
    s.FirstAt.Should().BeNull();
    s.LastAt.Should().BeNull();
  }

  [Fact]
  public void IsNewerThanIsFalseWithNoTransparentCapture() {
    TransparentCaptureState.Empty.IsNewerThan(null).Should().BeFalse();
    TransparentCaptureState.Empty.IsNewerThan(Frame(T0)).Should().BeFalse();
  }

  [Fact]
  public void IsNewerThanIsTrueWithNoFrame() {
    TransparentCaptureState.Empty.WithTransparent(T0).IsNewerThan(null).Should().BeTrue();
  }

  [Fact]
  public void IsNewerThanComparesWithTheFrameTime() {
    var s = TransparentCaptureState.Empty.WithTransparent(T0.AddSeconds(5));

    s.IsNewerThan(Frame(T0)).Should().BeTrue();
    s.IsNewerThan(Frame(T0.AddSeconds(5))).Should().BeFalse();
    s.IsNewerThan(Frame(T0.AddSeconds(6))).Should().BeFalse();
  }

  private static readonly Bitmap SharedBitmap = new(1, 1);

  private static CachedFrame Frame(DateTimeOffset at) =>
    new(Array.Empty<byte>(), SharedBitmap, at, 1, 1);
}
