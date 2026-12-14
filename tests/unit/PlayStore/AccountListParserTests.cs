using FluentAssertions;
using GameBot.Emulator.PlayStore;
using Xunit;

namespace GameBot.UnitTests.PlayStore;

public class AccountListParserTests {
  // Hand-made outputs in the shape of "dumpsys account". The names are not real.
  private const string WithGoogle = "Accounts: 1\n    Account {name=player@example.com, type=com.google}\n";
  private const string OtherTypes = "Accounts: 2\n    Account {name=x, type=com.example.chat}\n    Account {name=y, type=com.google.work.other}\n";

  [Fact]
  public void AGoogleAccountGivesTrue() => AccountListParser.HasGoogleAccount(WithGoogle).Should().BeTrue();

  [Fact]
  public void OtherAccountTypesGiveFalse() => AccountListParser.HasGoogleAccount(OtherTypes).Should().BeFalse();

  [Theory]
  [InlineData("")]
  [InlineData(null)]
  [InlineData("Accounts: 0\n")]
  public void AnEmptyOutputGivesFalse(string? output) => AccountListParser.HasGoogleAccount(output).Should().BeFalse();
}
