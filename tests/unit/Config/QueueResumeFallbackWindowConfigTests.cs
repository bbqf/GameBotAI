using FluentAssertions;
using GameBot.Domain.Config;
using Xunit;

namespace GameBot.UnitTests.Config;

/// <summary>
/// Feature 226: the rule that reads <c>GAMEBOT_QUEUE_RESUME_FALLBACK_WINDOW_MINUTES</c>.
/// </summary>
public sealed class QueueResumeFallbackWindowConfigTests {
  [Theory]
  [InlineData(-1, 60)]
  [InlineData(0, 0)]
  [InlineData(60, 60)]
  [InlineData(15, 15)]
  [InlineData(1440, 1440)]
  [InlineData(1441, 60)]
  public void ANumberIsKeptInRangeAndTheDefaultIsUsedOutOfRange(int value, int expected) {
    AppConfig.NormalizeQueueResumeFallbackWindowMinutes(value).Should().Be(expected);
  }

  [Fact]
  public void ANullValueGivesTheDefault() {
    // The setup passes null when the text is not a number, for example "abc".
    AppConfig.NormalizeQueueResumeFallbackWindowMinutes(null).Should().Be(60);
  }

  [Fact]
  public void TheDefaultOfTheConfigIs60() {
    new AppConfig().QueueResumeFallbackWindowMinutes.Should().Be(60);
  }
}
