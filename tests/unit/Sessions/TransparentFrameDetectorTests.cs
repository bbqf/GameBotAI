#pragma warning disable CA2007 // test code: no ConfigureAwait
using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using FluentAssertions;
using GameBot.Domain.Sessions;
using GameBot.UnitTests.Helpers;
using Xunit;

namespace GameBot.UnitTests.Sessions;

/// <summary>Feature 232: the detector of a fully transparent capture.</summary>
public sealed class TransparentFrameDetectorTests {
  [Fact]
  public void ATransparentFrameGivesTrue() {
    TransparentFrameDetector.IsFullyTransparentPng(TransparentPngFactory.Transparent()).Should().BeTrue();
  }

  [Fact]
  public void OnePixelWithAlphaOneGivesFalse() {
    TransparentFrameDetector.IsFullyTransparentPng(TransparentPngFactory.TransparentWithOnePixel(539, 959)).Should().BeFalse();
    TransparentFrameDetector.IsFullyTransparentPng(TransparentPngFactory.TransparentWithOnePixel(0, 0)).Should().BeFalse();
  }

  [Fact]
  public void AnOpaqueFrameGivesFalse() {
    TransparentFrameDetector.IsFullyTransparentPng(TransparentPngFactory.Opaque(Color.Red)).Should().BeFalse();
  }

  [Fact]
  public void AnRgbFrameWithNoAlphaGivesFalse() {
    TransparentFrameDetector.IsFullyTransparentPng(TransparentPngFactory.RgbNoAlpha(64, 64)).Should().BeFalse();
  }

  [Theory]
  [InlineData(1, 1)]
  [InlineData(100, 50)]
  public void TheDecisionUsesThePixelsNotTheSize(int width, int height) {
    TransparentFrameDetector.IsFullyTransparentPng(TransparentPngFactory.Transparent(width, height)).Should().BeTrue();
  }

  [Fact]
  public void EmptyOrBadBytesGiveFalse() {
    TransparentFrameDetector.IsFullyTransparentPng(null).Should().BeFalse();
    TransparentFrameDetector.IsFullyTransparentPng(Array.Empty<byte>()).Should().BeFalse();
    TransparentFrameDetector.IsFullyTransparentPng(new byte[] { 1, 2, 3, 4, 5 }).Should().BeFalse();
  }

  [Fact]
  public void TheCheckOfATransparentFrameTakesLessThanFiveMilliseconds() {
    using var ms = new System.IO.MemoryStream(TransparentPngFactory.Transparent());
    using var bitmap = new Bitmap(ms);
    TransparentFrameDetector.IsFullyTransparent(bitmap).Should().BeTrue(); // warm-up

    var times = new double[20];
    for (var i = 0; i < times.Length; i++) {
      var sw = Stopwatch.StartNew();
      TransparentFrameDetector.IsFullyTransparent(bitmap);
      sw.Stop();
      times[i] = sw.Elapsed.TotalMilliseconds;
    }

    var median = times.OrderBy(t => t).ElementAt(times.Length / 2);
    median.Should().BeLessThan(5);
  }
}
