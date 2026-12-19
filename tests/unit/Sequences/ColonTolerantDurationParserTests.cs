using System;
using System.Linq;
using FluentAssertions;
using GameBot.Domain.Commands.SelfReschedule;
using Xunit;

namespace GameBot.UnitTests.Sequences;

/// <summary>Issues #442, #444, #447, #454, #463, and #480: the rules of the hh:mm:ss-lenient parser.</summary>
public sealed class ColonTolerantDurationParserTests {
  [Theory]
  [InlineData("OIE22E26", 1, 22, 26)]
  [InlineData("o1:22:26", 1, 22, 26)]
  [InlineData("0l:22:26", 1, 22, 26)]
  [InlineData("|0E22E26", 10, 22, 26)]
  [InlineData("01E2OE26", 1, 20, 26)]
  [InlineData("01E22EI6", 1, 22, 16)]
  [InlineData("01O22O26", 1, 22, 26)]
  public void ReadsLetterDigitsAtADigitPosition(string text, int hours, int minutes, int seconds) {
    ColonTolerantDurationParser.TryParse(text, out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(hours, minutes, seconds));
  }

  [Theory]
  [InlineData("OO7227317", 0, 22, 31)]
  [InlineData("7OO72273I", 0, 22, 31)]
  public void ReadsLetterDigitsInANineCharacterWindow(string text, int hours, int minutes, int seconds) {
    ColonTolerantDurationParser.TryParse(text, out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(hours, minutes, seconds));
  }

  [Theory]
  [InlineData("OIE2DE22")]
  [InlineData("(Onm22m49")]
  [InlineData("OIEQNES6")]
  [InlineData("OIE2nEISo")]
  public void GivesNoValueForTheGarbledToDoReads(string text) {
    ColonTolerantDurationParser.TryParse(text, out _).Should().BeFalse();
  }

  [Theory]
  [InlineData("00721720)", 0, 21, 20)]
  [InlineData("(00722700)", 0, 22, 0)]
  [InlineData("01705705)", 1, 5, 5)]
  [InlineData("00745719)", 0, 45, 19)]
  [InlineData("02:39:34", 2, 39, 34)]
  [InlineData("  00721720)  ", 0, 21, 20)]
  [InlineData("O0721720)", 0, 21, 20)]
  [InlineData("00a21b20", 0, 21, 20)]
  [InlineData("00705748)", 0, 5, 48)]
  [InlineData("01705704)", 1, 5, 4)]
  [InlineData("01705702)", 1, 5, 2)]
  [InlineData("01704759)", 1, 4, 59)]
  [InlineData("01704732)", 1, 4, 32)]
  [InlineData("01704729)", 1, 4, 29)]
  [InlineData("01704744)", 1, 4, 44)]
  [InlineData("01704747", 1, 4, 47)]
  public void ReadsTheValue(string text, int hours, int minutes, int seconds) {
    ColonTolerantDurationParser.TryParse(text, out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(hours, minutes, seconds));
  }

  [Theory]
  [InlineData("00708228)", 0, 8, 28)]
  [InlineData("00705228)", 0, 5, 28)]
  [InlineData("00706709!", 0, 6, 9)]
  [InlineData("901:47:53", 1, 47, 53)]
  [InlineData("01206722)", 1, 6, 22)]
  [InlineData("01704735\"", 1, 4, 35)]
  [InlineData("01704750!", 1, 4, 50)]
  [InlineData("1901:47:53", 1, 47, 53)]
  public void ReadsTheNewForms(string text, int hours, int minutes, int seconds) {
    ColonTolerantDurationParser.TryParse(text, out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(hours, minutes, seconds));
  }

  [Fact]
  public void ReadsTheHoursBeforeAFragment() {
    ColonTolerantDurationParser.TryParse("01=06:22", out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(1, 6, 22));
    value.Should().NotBe(new TimeSpan(0, 6, 22));
  }

  [Theory]
  [InlineData("00121720", 0, 21, 20)]
  [InlineData("00:21720", 0, 21, 20)]
  [InlineData("01%30:57", 1, 30, 57)]
  [InlineData("01311:20", 1, 11, 20)]
  public void ChangesTheFragmentValueOnPurpose(string text, int hours, int minutes, int seconds) {
    ColonTolerantDurationParser.TryParse(text, out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(hours, minutes, seconds));
  }

  [Theory]
  [InlineData("02:39:34")]
  [InlineData("1d 23:29:10")]
  [InlineData("00799700")]
  [InlineData("((00721720)")]
  [InlineData("0072172")]
  [InlineData("")]
  [InlineData("   ")]
  [InlineData("05:30")]
  [InlineData("1d 02:00:00")]
  [InlineData("x01:47:53")]
  [InlineData("901:47:75")]
  public void GivesTheValueOfTheDefaultParserWhenItHasOne(string text) {
    var expected = CooldownDurationParser.TryParse(text, out var expectedValue);
    var actual = ColonTolerantDurationParser.TryParse(text, out var actualValue);
    actual.Should().Be(expected);
    actualValue.Should().Be(expectedValue);
  }

  [Theory]
  [InlineData("00799700")]
  [InlineData("((00721720)")]
  [InlineData("0072172")]
  [InlineData("01=06:75")]
  [InlineData("01704735\")")]
  [InlineData("01704735a")]
  [InlineData("")]
  [InlineData("   ")]
  [InlineData(null)]
  [InlineData("\t \n")]
  [InlineData("0175:11")]
  [InlineData("0156:75")]
  [InlineData("0156711")]
  [InlineData("0156a11")]
  [InlineData("75:00")]
  [InlineData("00:75:00")]
  [InlineData("0156:11 x")]
  [InlineData("1d 130:35")]
  public void GivesNoValueForOtherText(string? text) {
    ColonTolerantDurationParser.TryParse(text, out _).Should().BeFalse();
  }

  [Theory]
  [InlineData("mmO300:26", 3, 0, 26)]
  [InlineData("0156:11", 1, 56, 11)]
  [InlineData("300:26", 3, 0, 26)]
  [InlineData("0300:26", 3, 0, 26)]
  [InlineData("(0156:11", 1, 56, 11)]
  [InlineData("ml56:11", 1, 56, 11)]
  [InlineData("0156.11", 1, 56, 11)]
  [InlineData("d 130:35", 1, 30, 35)]
  [InlineData("2158:20", 21, 58, 20)]
  public void ReadsTheHoursAndMinutesForm(string text, int hours, int minutes, int seconds) {
    ColonTolerantDurationParser.TryParse(text, out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(hours, minutes, seconds));
  }

  [Fact]
  public void ReadsEightCharactersByPositionBeforeTheNewRule() {
    // 8 characters: the positional rule of feature 220 runs first (03?00?27), as before.
    ColonTolerantDurationParser.TryParse("03200:27", out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(3, 0, 27));
  }

  [Fact]
  public void ReadsTheHoursAndMinutesOnPurpose() {
    ColonTolerantDurationParser.TryParse("0130:35", out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(1, 30, 35));
  }

  [Fact]
  public void RemovesOneBracketAtEachEnd() {
    ColonTolerantDurationParser.TryParse("(00722700)", out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(0, 22, 0));
  }

  [Theory]
  [InlineData("701: 24:27", 1, 24, 27)]
  [InlineData("701: 24:48", 1, 24, 48)]
  [InlineData("01 : 47 : 53", 1, 47, 53)]
  [InlineData("0 1:47:53", 1, 47, 53)]
  [InlineData("701:\t24:27", 1, 24, 27)]
  [InlineData("701:\n24:27", 1, 24, 27)]
  [InlineData("701: 24:27", 1, 24, 27)]
  [InlineData("3 01:47:53", 1, 47, 53)]
  [InlineData("03200: 27", 3, 0, 27)]
  [InlineData("2158: 20", 21, 58, 20)]
  public void ReadsTheTextWithNoWhiteSpace(string text, int hours, int minutes, int seconds) {
    ColonTolerantDurationParser.TryParse(text, out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(hours, minutes, seconds));
  }

  [Theory]
  [InlineData("701: 24:27")]
  [InlineData("701: 24:48")]
  [InlineData("2158: 20")]
  [InlineData("03200: 27")]
  [InlineData("032000: 27")]
  [InlineData("1d 02:00:00")]
  [InlineData("1d 23:29:10")]
  [InlineData("d 130:35")]
  [InlineData("0156:11 x")]
  [InlineData("1d 130:35")]
  [InlineData("in 1d 02:00:00")]
  [InlineData("  00721720)  ")]
  [InlineData("01 : 47 : 53")]
  [InlineData("701:\t24:27")]
  [InlineData("\t \n")]
  public void GivesTheResultOfTheTextWithNoWhiteSpace(string text) {
    var compact = string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
    var expected = ColonTolerantDurationParser.TryParse(compact, out var expectedValue);
    var actual = ColonTolerantDurationParser.TryParse(text, out var actualValue);
    actual.Should().Be(expected);
    actualValue.Should().Be(expectedValue);
  }

  [Fact]
  public void ReadsNoDayPartAfterALetter() {
    ColonTolerantDurationParser.TryParse("in 1d 02:00:00", out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(2, 0, 0));
  }

  [Theory]
  [InlineData("007227317", 0, 22, 31)]
  [InlineData("700722731", 0, 22, 31)]
  public void ReadsNineCharactersByPosition(string text, int hours, int minutes, int seconds) {
    ColonTolerantDurationParser.TryParse(text, out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(hours, minutes, seconds));
  }

  [Theory]
  [InlineData("ON207:41", 0, 7, 41)]
  public void ReadsNAsZeroAtADigitPosition(string text, int hours, int minutes, int seconds) {
    ColonTolerantDurationParser.TryParse(text, out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(hours, minutes, seconds));
  }

  [Theory]
  [InlineData("012918737)")]
  [InlineData("000000000")]
  [InlineData("((00721720)")]
  [InlineData("01704735\")")]
  [InlineData("01704735a")]
  [InlineData("032000: 27")]
  public void GivesNoValueForNineCharactersWithNoSingleWindow(string text) {
    ColonTolerantDurationParser.TryParse(text, out _).Should().BeFalse();
  }

  [Theory]
  [InlineData("OORI8AT8)")]
  [InlineData("On207:41")]
  public void GivesNoValueForOtherLettersAtADigitPosition(string text) {
    ColonTolerantDurationParser.TryParse(text, out _).Should().BeFalse();
  }

  [Fact]
  public void ReadsNAtADigitPositionOfANineCharacterWindow() {
    ColonTolerantDurationParser.TryParse("0N7227317", out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(0, 22, 31));
  }

  [Theory]
  [InlineData("00722731N")]
  [InlineData("00N220317")]
  public void ReadsNOnlyAtADigitPositionOfANineCharacterWindow(string text) {
    ColonTolerantDurationParser.TryParse(text, out _).Should().BeFalse();
  }

  [Theory]
  [InlineData("(00700726)", 0, 0, 26)]
  [InlineData("00721720)", 0, 21, 20)]
  [InlineData("01206722)", 1, 6, 22)]
  [InlineData("01=06:22", 1, 6, 22)]
  [InlineData("901:47:53", 1, 47, 53)]
  [InlineData("701: 24:27", 1, 24, 27)]
  [InlineData("0156:11", 1, 56, 11)]
  [InlineData("mmO300:26", 3, 0, 26)]
  [InlineData("03200: 27", 3, 0, 27)]
  [InlineData("2158: 20", 21, 58, 20)]
  [InlineData("(00700513)", 0, 0, 13)]
  public void KeepsTheValuesOfTheDocExamples(string text, int hours, int minutes, int seconds) {
    ColonTolerantDurationParser.TryParse(text, out var value).Should().BeTrue();
    value.Should().Be(new TimeSpan(hours, minutes, seconds));
  }
}
