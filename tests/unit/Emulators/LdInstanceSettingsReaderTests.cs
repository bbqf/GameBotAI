using FluentAssertions;
using GameBot.Domain.Emulators;
using GameBot.Emulator.Adb;
using Xunit;

namespace GameBot.UnitTests.Emulators;

/// <summary>Feature 234 (research.md R-003, R-004): read the settings from the LDPlayer configuration files.</summary>
public sealed class LdInstanceSettingsReaderTests {
  internal const string Config = """
    {
        "propertySettings.phoneIMEI": "010067022063744",
        "basicSettings.rootMode": false,
        "advancedSettings.resolution": { "width": 540, "height": 960 },
        "advancedSettings.resolutionDpi": 240,
        "advancedSettings.cpuCount": 4,
        "advancedSettings.memorySize": 4096,
        "basicSettings.autoRotate": true,
        "basicSettings.lockWindow": false,
        "basicSettings.fps": 60
    }
    """;

  [Fact]
  public void AllNineValuesAreRead() {
    var s = LdInstanceConfigReader.ParseSettings(Config);
    (s.Width, s.Height, s.Dpi, s.CpuCores, s.MemoryMb, s.FrameRate, s.LockWindow, s.AutoRotate, s.Root)
      .Should().Be((540, 960, 240, 4, 4096, 60, false, true, false));
  }

  [Fact]
  public void AMissingFpsKeyGivesNull() =>
    LdInstanceConfigReader.ParseSettings("""{ "advancedSettings.cpuCount": 2 }""").Should().Match<EmulatorSettings>(s => s.FrameRate == null && s.CpuCores == 2);

  [Fact]
  public void DamagedJsonGivesOnlyNullValues() {
    LdInstanceConfigReader.ParseSettings("{ nope").IsUnknown.Should().BeTrue();
    LdInstanceConfigReader.ParseSettings(null).IsUnknown.Should().BeTrue();
    LdInstanceConfigReader.ParseSettings("[1]").IsUnknown.Should().BeTrue();
  }

  [Fact]
  public void TheGlobalFrameRateIsRead() {
    LdInstanceConfigReader.ParseGlobalFrameRate("""{ "framesPerSecond": 30 }""").Should().Be(30);
    LdInstanceConfigReader.ParseGlobalFrameRate("""{ "x": 1 }""").Should().BeNull();
    LdInstanceConfigReader.ParseGlobalFrameRate("nope").Should().BeNull();
  }

  [Fact]
  public async Task ReadSettingsReadsTheFilesOfTheFolder() {
    var folder = Path.Combine(Path.GetTempPath(), "gb-ldread-" + Guid.NewGuid().ToString("N"));
    try {
      Directory.CreateDirectory(Path.Combine(folder, "vms", "config"));
      await File.WriteAllTextAsync(LdInstanceConfigReader.ConfigPath(folder, 4), Config);
      await File.WriteAllTextAsync(Path.Combine(folder, "vms", "config", "leidians.config"), """{ "framesPerSecond": 30 }""");
      var settings = LdInstanceConfigReader.ReadSettings(folder, 4);
      settings.FrameRate.Should().Be(60);
      settings.GlobalFrameRate.Should().Be(30);
      LdInstanceConfigReader.ReadSettings(folder, 9).IsUnknown.Should().BeTrue();
      LdInstanceConfigReader.ReadSettings(null, 4).IsUnknown.Should().BeTrue();
      LdInstanceConfigReader.ReadIdentityFingerprint(folder, 4).Should().NotBeNull().And.NotContain("010067022063744");
    }
    finally {
      if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }
  }
}
