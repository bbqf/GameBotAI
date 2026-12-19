using System;
using System.Drawing;
using FluentAssertions;
using GameBot.Domain.Commands.SelfReschedule;
using GameBot.Domain.Triggers.Evaluators;
using GameBot.Service.Services.SequenceExecution;
using Xunit;

#pragma warning disable CA2007, CA1861, CA1859

namespace GameBot.UnitTests.Sequences;

/// <summary>
/// Feature 068: the OCR-offset resolver's decision logic (capture → crop → OCR → parse →
/// bounds-check → source), exercised deterministically with a fake frame source and fake OCR.
/// </summary>
public sealed class OcrOffsetResolverTests {
  private sealed class FakeFrameSource : ISessionFrameSource {
    private readonly int _width;
    private readonly int _height;
    private readonly bool _returnNull;
    public FakeFrameSource(int width = 200, int height = 100, bool returnNull = false) {
      _width = width; _height = height; _returnNull = returnNull;
    }
    public Bitmap? Capture(string sessionId) => _returnNull ? null : new Bitmap(_width, _height);
  }

  private sealed class FakeOcr : ITextOcr {
    private readonly string _text;
    private readonly bool _throw;
    public FakeOcr(string text, bool @throw = false) { _text = text; _throw = @throw; }
    public OcrResult Recognize(Bitmap image) =>
      _throw ? throw new InvalidOperationException("ocr boom") : new OcrResult(_text, 0.99);
    public OcrResult Recognize(Bitmap image, string? language) => Recognize(image);
  }

  private static SelfRescheduleOcrOffset Spec(
      TimeSpan? min = null, TimeSpan? max = null, TimeSpan? fallback = null,
      int x = 0, int y = 0, int w = 120, int h = 40, string? parser = null) =>
    new() {
      Region = new OcrOffsetRegion(x, y, w, h),
      Fallback = fallback ?? TimeSpan.FromMinutes(6),
      Min = min ?? TimeSpan.FromSeconds(1),
      Max = max ?? TimeSpan.FromHours(24),
      Parser = parser
    };

  private static OcrOffsetResolver Resolver(ISessionFrameSource frames, ITextOcr ocr) =>
    new(frames, ocr);

  [Fact]
  public void GoodTimerReadUsesOcrOffset() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("00:05:42")).Resolve("sess", Spec());
    res.Source.Should().Be(OcrOffsetSource.Ocr);
    res.EffectiveOffset.Should().Be(new TimeSpan(0, 5, 42));
    res.RecognizedText.Should().Be("00:05:42");
    res.Reason.Should().BeNull();
  }

  [Fact]
  public void EmptyOcrFallsBack() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("   ")).Resolve("sess", Spec());
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.EffectiveOffset.Should().Be(TimeSpan.FromMinutes(6));
    res.Reason.Should().Be("ocr-empty");
  }

  [Fact]
  public void GarbageOcrFallsBack() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("no timer")).Resolve("sess", Spec());
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("parse-failed");
    res.RecognizedText.Should().Be("no timer");
  }

  [Fact]
  public void ZeroReadIsBelowMinAndFallsBack() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("00:00:00")).Resolve("sess", Spec());
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("out-of-bounds");
  }

  [Fact]
  public void AboveMaxFallsBack() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("23:00:00"))
      .Resolve("sess", Spec(max: TimeSpan.FromHours(1)));
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("out-of-bounds");
  }

  [Fact]
  public void NoCaptureFallsBack() {
    var res = Resolver(new FakeFrameSource(returnNull: true), new FakeOcr("00:05:42")).Resolve("sess", Spec());
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("no-capture");
  }

  [Fact]
  public void NoSessionFallsBack() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("00:05:42")).Resolve(null, Spec());
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("no-session");
  }

  [Fact]
  public void OcrErrorFallsBackWithoutThrowing() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("x", @throw: true)).Resolve("sess", Spec());
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("ocr-error");
  }

  [Fact]
  public void RegionEntirelyOffFrameFallsBack() {
    // Frame is 200x100; region starts at x=500 which is off-frame.
    var res = Resolver(new FakeFrameSource(200, 100), new FakeOcr("00:05:42"))
      .Resolve("sess", Spec(x: 500, y: 10, w: 50, h: 20));
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("region-invalid");
  }

  [Fact]
  public void LogLineShowsTheDayPart() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("1d 23:29:10"))
      .Resolve("sess", Spec(max: TimeSpan.FromDays(2)));
    SequenceExecutionService.DescribeOcrOffset(res).Should().Contain("1.23:29:10");
  }

  [Fact]
  public void DayRangeOverflowFallsBackAsParseFailed() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("2147483647d 00:00:01")).Resolve("sess", Spec());
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("parse-failed");
  }

  [Fact]
  public void DayPartWithinMaxUsesOcrOffset() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("Free in 1d 23:29:10"))
      .Resolve("sess", Spec(max: TimeSpan.FromDays(2)));
    res.Source.Should().Be(OcrOffsetSource.Ocr);
    res.EffectiveOffset.Should().Be(new TimeSpan(1, 23, 29, 10));
  }

  [Fact]
  public void DayPartAboveMaxFallsBack() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("1d 23:29:10"))
      .Resolve("sess", Spec(max: TimeSpan.FromDays(1)));
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("out-of-bounds");
  }

  [Fact]
  public void ReadBelowMinFallsBack() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("23:29:10"))
      .Resolve("sess", Spec(min: TimeSpan.FromDays(1), max: TimeSpan.FromDays(2)));
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("out-of-bounds");
  }

  [Fact]
  public void DayPartAboveDefaultMaxFallsBack() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("1d 23:29:10")).Resolve("sess", Spec());
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("out-of-bounds");
  }

  [Theory]
  [InlineData("00721720)", 0, 21, 20)]
  [InlineData("(00722700)", 0, 22, 0)]
  [InlineData("01705705)", 1, 5, 5)]
  [InlineData("00745719)", 0, 45, 19)]
  [InlineData("02:39:34", 2, 39, 34)]
  [InlineData("01206722)", 1, 6, 22)]
  [InlineData("00706709!", 0, 6, 9)]
  [InlineData("901:47:53", 1, 47, 53)]
  [InlineData("0156:11", 1, 56, 11)]
  [InlineData("mmO300:26", 3, 0, 26)]
  [InlineData("701: 24:27", 1, 24, 27)]
  [InlineData("701: 24:48", 1, 24, 48)]
  [InlineData("007227317", 0, 22, 31)]
  [InlineData("ON207:41", 0, 7, 41)]
  [InlineData("OIE22E26", 1, 22, 26)]
  public void LenientParserReadsMisreadColons(string text, int hours, int minutes, int seconds) {
    var res = Resolver(new FakeFrameSource(), new FakeOcr(text))
      .Resolve("sess", Spec(parser: "hh:mm:ss-lenient"));
    res.Source.Should().Be(OcrOffsetSource.Ocr);
    res.EffectiveOffset.Should().Be(new TimeSpan(hours, minutes, seconds));
  }

  [Fact]
  public void LenientParserRefusesAGarbledNineCharacterRead() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("012918737)"))
      .Resolve("sess", Spec(parser: "hh:mm:ss-lenient"));
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("parse-failed");
  }

  [Fact]
  public void LenientParserRefusesMinutesAbove59() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("00799700"))
      .Resolve("sess", Spec(parser: "hh:mm:ss-lenient"));
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("parse-failed");
  }

  [Fact]
  public void LenientParserRefusesSixDigitsBeforeTheColon() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("032000: 27"))
      .Resolve("sess", Spec(parser: "hh:mm:ss-lenient"));
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("parse-failed");
  }

  [Fact]
  public void LenientWhiteSpaceValueAboveMaxFallsBack() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("701: 24:27"))
      .Resolve("sess", Spec(max: TimeSpan.FromHours(1), parser: "hh:mm:ss-lenient"));
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("out-of-bounds");
  }

  [Fact]
  public void LenientHoursAndMinutesValueAboveMaxFallsBack() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("0156:11"))
      .Resolve("sess", Spec(max: TimeSpan.FromHours(1), parser: "hh:mm:ss-lenient"));
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("out-of-bounds");
  }

  [Fact]
  public void LenientValueAboveMaxFallsBack() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("01705705)"))
      .Resolve("sess", Spec(max: TimeSpan.FromHours(1), parser: "hh:mm:ss-lenient"));
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("out-of-bounds");
  }

  [Fact]
  public void LenientStrayDigitValueAboveMaxFallsBack() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("901:47:53"))
      .Resolve("sess", Spec(max: TimeSpan.FromHours(1), parser: "hh:mm:ss-lenient"));
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("out-of-bounds");
  }

  [Fact]
  public void DefaultParserDoesNotReadMisreadColons() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("00721720)")).Resolve("sess", Spec());
    res.Source.Should().Be(OcrOffsetSource.Fallback);
    res.Reason.Should().Be("parse-failed");
  }

  [Fact]
  public void MmSsReadUsesOcrOffset() {
    var res = Resolver(new FakeFrameSource(), new FakeOcr("01:20")).Resolve("sess", Spec());
    res.Source.Should().Be(OcrOffsetSource.Ocr);
    res.EffectiveOffset.Should().Be(new TimeSpan(0, 1, 20));
  }
}
