using System;
using FluentAssertions;
using GameBot.Domain.Commands.SelfReschedule;
using Xunit;

namespace GameBot.UnitTests.Sequences;

/// <summary>Issue #442: the colon rule of the hh:mm:ss-lenient parser.</summary>
public sealed class ColonTolerantDurationParserTests {
  [Theory]
  [InlineData("00721720)", 0, 21, 20)]
  [InlineData("(00722700)", 0, 22, 0)]
  [InlineData("01705705)", 1, 5, 5)]
  [InlineData("00745719)", 0, 45, 19)]
  [InlineData("02:39:34", 2, 39, 34)]
  [InlineData("  00721720)  ", 0, 21, 20)]
  [InlineData("O0721720)", 0, 21, 20)]
  [InlineData("00a21b20", 0, 21, 20)]
  public void ReadsTheValue(string text, int hours, int minutes, int seconds) {
    ColonTolerantDurationParser.TryParse(text, out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(hours, minutes, seconds));
  }

  [Theory]
  [InlineData("00:21720")]
  [InlineData("0130:35")]
  [InlineData("01%30:57")]
  [InlineData("01311:20")]
  [InlineData("02:39:34")]
  [InlineData("1d 23:29:10")]
  [InlineData("00121720")]
  [InlineData("00799700")]
  [InlineData("((00721720)")]
  [InlineData("0072172")]
  [InlineData("")]
  [InlineData("   ")]
  public void GivesTheValueOfTheDefaultParserWhenItHasOne(string text) {
    var expected = CooldownDurationParser.TryParse(text, out var expectedValue);
    var actual = ColonTolerantDurationParser.TryParse(text, out var actualValue);
    actual.Should().Be(expected);
    actualValue.Should().Be(expectedValue);
  }

  [Theory]
  [InlineData("00121720")]
  [InlineData("00799700")]
  [InlineData("((00721720)")]
  [InlineData("0072172")]
  [InlineData("")]
  [InlineData("   ")]
  [InlineData(null)]
  public void GivesNoValueForOtherText(string? text) {
    ColonTolerantDurationParser.TryParse(text, out _).Should().BeFalse();
  }

  [Fact]
  public void RemovesOneBracketAtEachEnd() {
    ColonTolerantDurationParser.TryParse("(00722700)", out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(0, 22, 0));
  }
}
