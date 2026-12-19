using System;
using FluentAssertions;
using GameBot.Domain.Commands.SelfReschedule;
using Xunit;

namespace GameBot.UnitTests.Sequences;

/// <summary>Issue #442: the registry of the OCR duration parser names.</summary>
public sealed class OcrDurationParsersTests {
  [Fact]
  public void NamesAreInOrder() {
    OcrDurationParsers.Names.Should().Equal("hh:mm:ss", "hh:mm:ss-lenient");
  }

  [Fact]
  public void TryGetNameAcceptsAnyCaseAndWhiteSpace() {
    OcrDurationParsers.TryGetName(" HH:MM:SS-LENIENT ", out var canonical).Should().BeTrue();
    canonical.Should().Be("hh:mm:ss-lenient");
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("hh:mm")]
  public void TryGetNameRefusesUnknownNames(string? name) {
    OcrDurationParsers.TryGetName(name, out _).Should().BeFalse();
  }

  [Fact]
  public void DefaultParserDoesNotReadMisreadColons() {
    OcrDurationParsers.TryParse("hh:mm:ss", "00721720)", out _).Should().BeFalse();
  }

  [Fact]
  public void LenientParserReadsMisreadColons() {
    OcrDurationParsers.TryParse("hh:mm:ss-lenient", "00721720)", out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(0, 21, 20));
  }

  [Fact]
  public void LenientParserReadsTheHoursBeforeAFragment() {
    OcrDurationParsers.TryParse("hh:mm:ss-lenient", "01=06:22", out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(1, 6, 22));
    OcrDurationParsers.TryParse("hh:mm:ss", "01=06:22", out var plain).Should().BeTrue();
    plain.Should().Be(new TimeSpan(0, 6, 22));
  }

  [Fact]
  public void LenientParserReadsTheHoursAndMinutesForm() {
    OcrDurationParsers.TryParse("hh:mm:ss-lenient", "0156:11", out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(1, 56, 11));
    OcrDurationParsers.TryParse("hh:mm:ss", "0156:11", out var plain).Should().BeTrue();
    plain.Should().Be(new TimeSpan(2, 36, 11));
    OcrDurationParsers.TryParse("hh:mm:ss-lenient", "03200: 27", out var spaced).Should().BeTrue();
    spaced.Should().Be(new TimeSpan(3, 0, 27));
  }

  [Fact]
  public void LenientParserRemovesWhiteSpace() {
    OcrDurationParsers.TryParse("hh:mm:ss-lenient", "701: 24:27", out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(1, 24, 27));
  }

  [Fact]
  public void LenientParserReadsNineCharactersByPosition() {
    OcrDurationParsers.TryParse("hh:mm:ss-lenient", "007227317", out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(0, 22, 31));
  }

  [Fact]
  public void LenientParserReadsLetterDigits() {
    OcrDurationParsers.TryParse("hh:mm:ss-lenient", "OIE22E26", out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(1, 22, 26));
  }

  [Fact]
  public void NameThatIsNotCanonicalGivesNoValue() {
    OcrDurationParsers.TryParse("HH:MM:SS-LENIENT", "00721720)", out _).Should().BeFalse();
  }
}
