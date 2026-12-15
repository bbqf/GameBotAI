using FluentAssertions;
using GameBot.Domain.Emulators;
using Xunit;

namespace GameBot.UnitTests.Emulators;

/// <summary>Feature 234 (research.md R-007): the rules for the name of an emulator instance.</summary>
public sealed class EmulatorNameRulesTests {
  private static readonly EmulatorLimits Limits = EmulatorLimits.LdPlayer;

  [Theory]
  [InlineData("")]
  [InlineData("   ")]
  public void AnEmptyNameGivesAProblem(string name) =>
    EmulatorNameRules.Validate(name, [], Limits).Should().Be("Type a name.");

  [Fact]
  public void ANameWith41CharactersGivesAProblem() {
    EmulatorNameRules.Validate(new string('a', 41), [], Limits).Should().Be("Use 40 characters or fewer.");
    EmulatorNameRules.Validate(new string('a', 40), [], Limits).Should().BeNull();
  }

  [Theory]
  [InlineData(",")]
  [InlineData("\"")]
  [InlineData("\\")]
  [InlineData("/")]
  [InlineData(":")]
  [InlineData("*")]
  [InlineData("?")]
  [InlineData("<")]
  [InlineData(">")]
  [InlineData("|")]
  [InlineData("\t")]
  public void AForbiddenCharacterGivesAProblem(string character) =>
    EmulatorNameRules.Validate("Farm" + character + "3", [], Limits).Should().StartWith("Do not use these characters");

  [Fact]
  public void ADuplicateWithOtherCaseGivesAProblem() =>
    EmulatorNameRules.Validate("farm-3", ["Farm-3"], Limits).Should().Be("An emulator with this name exists.");

  [Fact]
  public void AValidNameWithSpacesAndADashIsGood() =>
    EmulatorNameRules.Validate("  Farm 3 - test ", ["Farm-1"], Limits).Should().BeNull();
}
