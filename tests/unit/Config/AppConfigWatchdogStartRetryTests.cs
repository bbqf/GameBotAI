using FluentAssertions;
using GameBot.Domain.Config;
using Xunit;

namespace GameBot.UnitTests.Config;

/// <summary>Issue #474: the clamp of the two start retry settings of the device watchdog.</summary>
public sealed class AppConfigWatchdogStartRetryTests {
  [Theory]
  [InlineData(null, 3)]
  [InlineData(-1, 3)]
  [InlineData(0, 3)]
  [InlineData(1, 1)]
  [InlineData(3, 3)]
  [InlineData(10, 10)]
  [InlineData(11, 10)]
  public void NormalizeStartAttemptsGivesAValueInTheRange(int? value, int expected) {
    AppConfig.NormalizeQueueDeviceWatchdogStartAttempts(value).Should().Be(expected);
  }

  [Theory]
  [InlineData(null, 60000)]
  [InlineData(-1, 0)]
  [InlineData(0, 0)]
  [InlineData(1, 1)]
  [InlineData(60000, 60000)]
  [InlineData(600000, 600000)]
  [InlineData(600001, 600000)]
  public void NormalizeStartRetryDelayGivesAValueInTheRange(int? value, int expected) {
    AppConfig.NormalizeQueueDeviceWatchdogStartRetryDelayMs(value).Should().Be(expected);
  }

  [Fact]
  public void ANewAppConfigHasTheDefaults() {
    var config = new AppConfig();
    config.QueueDeviceWatchdogStartAttempts.Should().Be(3);
    config.QueueDeviceWatchdogStartRetryDelayMs.Should().Be(60000);
  }
}
