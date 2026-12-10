using FluentAssertions;
using GameBot.Domain.Config;
using GameBot.Emulator.Session;
using GameBot.Service.Hosted;
using GameBot.Service.Models;
using GameBot.Service.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace GameBot.UnitTests.Config;

/// <summary>Feature 229: the run-time apply of <c>GAMEBOT_CAPTURE_IDLE_STOP_SECONDS</c>.</summary>
public sealed class ConfigApplierCaptureIdleStopTests {
  private const string Key = "GAMEBOT_CAPTURE_IDLE_STOP_SECONDS";

  private static ConfigurationSnapshot BuildSnapshot(object? value) {
    var parameters = new Dictionary<string, ConfigurationParameter>();
    if (value is not null) {
      parameters[Key] = new ConfigurationParameter { Name = Key, Source = "File", Value = value };
    }
    return new ConfigurationSnapshot { GeneratedAtUtc = DateTimeOffset.UtcNow, Parameters = parameters };
  }

  private static int Apply(object? value) {
    var config = new AppConfig { CaptureIdleStopSeconds = 777 };
    new ConfigApplier(new OptionsCache<TriggerWorkerOptions>(), config).Apply(BuildSnapshot(value));
    return config.CaptureIdleStopSeconds;
  }

  [Fact]
  public void AnAbsentKeyGivesTheDefault() {
    Apply(null).Should().Be(60);
  }

  [Theory]
  [InlineData("abc", 60)]
  [InlineData("-1", 60)]
  [InlineData("0", 0)]
  [InlineData("300", 300)]
  public void TheValueIsApplied(string value, int expected) {
    Apply(value).Should().Be(expected);
  }

  [Fact]
  public void TheValueGoesToTheCaptureService() {
    using var capture = new BackgroundScreenCaptureService(_ => null!, 500, NullLogger<BackgroundScreenCaptureService>.Instance, captureIdleStopSeconds: 60);
    var config = new AppConfig();

    var act = () => new ConfigApplier(new OptionsCache<TriggerWorkerOptions>(), config, capture).Apply(BuildSnapshot("0"));

    act.Should().NotThrow();
    config.CaptureIdleStopSeconds.Should().Be(0);
  }
}
