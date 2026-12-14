using FluentAssertions;
using GameBot.Domain.AccountBackups;
using Xunit;

namespace GameBot.UnitTests.AccountBackups;

public sealed class AccountDataPathRulesTests {
  [Theory]
  [InlineData("shared_prefs/RIVERSDK_LOGIN_SP_STORAGE.xml")]
  [InlineData("files/river_sdk/river_login_cache_*")]
  [InlineData("files/river_sdk/")]
  [InlineData("a.b-c_d")]
  public void AcceptsAValidPath(string path) => AccountDataPathRules.Validate(path).Should().BeNull();

  [Theory]
  [InlineData("/data/data/x")]
  [InlineData("files/../secret")]
  [InlineData("files\\x")]
  [InlineData("files//x")]
  [InlineData("fi*les/x")]
  [InlineData("files/x y")]
  [InlineData("files/x'y")]
  [InlineData("")]
  [InlineData(null)]
  public void RefusesAnInvalidPath(string? path) => AccountDataPathRules.Validate(path).Should().NotBeNull();

  [Fact]
  public void RefusesAPathOver200Characters() => AccountDataPathRules.Validate(new string('a', 201)).Should().NotBeNull();

  [Fact]
  public void AFilePathHasNoPatternAndNoFolder() {
    AccountDataPathRules.ValidateFilePath("files/x*").Should().NotBeNull();
    AccountDataPathRules.ValidateFilePath("files/").Should().NotBeNull();
    AccountDataPathRules.ValidateFilePath("files/x").Should().BeNull();
  }

  [Theory]
  [InlineData("river_login_cache_*", "river_login_cache_GOOGLE_TYPE", true)]
  [InlineData("river_login_cache_*", "river_logs", false)]
  [InlineData("*.xml", "a.xml", true)]
  [InlineData("a*b*c", "aXXbYYc", true)]
  [InlineData("a*b", "ab", true)]
  [InlineData("ab", "abc", false)]
  public void MatchesAPattern(string pattern, string name, bool expected) =>
    AccountDataPathRules.MatchesPattern(pattern, name).Should().Be(expected);
}
