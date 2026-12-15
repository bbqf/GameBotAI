using FluentAssertions;
using GameBot.Domain.Emulators;
using Xunit;

namespace GameBot.UnitTests.Emulators;

/// <summary>Feature 234 (research.md R-011): the recommended settings and the comparison.</summary>
public sealed class RecommendedSettingsTests {
  private const EmulatorCapabilities All = EmulatorCapabilities.ReadSettings | EmulatorCapabilities.FrameRate | EmulatorCapabilities.Root | EmulatorCapabilities.WriteSettings;

  [Fact]
  public void TheDefaultsAreTheValuesOfTheSpec() {
    var d = RecommendedSettings.Defaults;
    (d.Width, d.Height, d.Dpi, d.CpuCores, d.MemoryMb, d.FrameRate, d.LockWindow, d.AutoRotate, d.Root)
      .Should().Be((540, 960, 240, 4, 4096, 30, true, true, false));
  }

  [Fact]
  public void EqualValuesGiveNoDifference() =>
    RecommendedSettings.Compare(RecommendedSettings.Defaults, RecommendedSettings.Defaults, All).Should().BeEmpty();

  [Fact]
  public void AMemoryOf3072GivesOneDifference() {
    var actual = RecommendedSettings.Defaults with { MemoryMb = 3072 };
    var diff = RecommendedSettings.Compare(actual, RecommendedSettings.Defaults, All);
    diff.Should().ContainSingle().Which.Should().Be(new SettingDifference("memory", "3072", "4096"));
  }

  [Fact]
  public void ANullValueIsNotKnown() {
    var actual = RecommendedSettings.Defaults with { Dpi = null };
    RecommendedSettings.Compare(actual, RecommendedSettings.Defaults, All).Should().ContainSingle().Which.Actual.Should().Be("not known");
  }

  [Fact]
  public void AFrameRateOfZeroUsesTheGlobalValue() {
    var actual = RecommendedSettings.Defaults with { FrameRate = 0, GlobalFrameRate = 30 };
    actual.EffectiveFrameRate.Should().Be(30);
    RecommendedSettings.Compare(actual, RecommendedSettings.Defaults, All).Should().BeEmpty();
    (actual with { GlobalFrameRate = 60 }).EffectiveFrameRate.Should().Be(60);
  }

  [Fact]
  public void ASettingThatTheTypeDoesNotSupportIsNotCompared() {
    var actual = RecommendedSettings.Defaults with { Root = true, FrameRate = 60 };
    RecommendedSettings.Compare(actual, RecommendedSettings.Defaults, EmulatorCapabilities.ReadSettings).Should().BeEmpty();
  }

  [Fact]
  public void ValidateGivesFieldSentences() {
    var errors = RecommendedSettings.Validate(new EmulatorSettings { Width = 10, Dpi = 5000, CpuCores = 9, MemoryMb = 3000, FrameRate = 45 }, EmulatorLimits.LdPlayer);
    errors.Keys.Should().BeEquivalentTo("width", "dpi", "cpuCores", "memoryMb", "frameRate");
    RecommendedSettings.Validate(new EmulatorSettings { FrameRate = 0 }, EmulatorLimits.LdPlayer).Should().ContainKey("frameRate");
    RecommendedSettings.Validate(new EmulatorSettings { FrameRate = 0 }, EmulatorLimits.LdPlayer, allowGlobalFrameRate: true).Should().BeEmpty();
    RecommendedSettings.Validate(RecommendedSettings.Defaults, EmulatorLimits.LdPlayer).Should().BeEmpty();
  }
}
