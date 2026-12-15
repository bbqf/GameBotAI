using FluentAssertions;
using GameBot.Emulator.Adb;
using GameBot.Emulator.LdPlayer;
using Xunit;

namespace GameBot.UnitTests.Emulators;

/// <summary>Feature 234 (research.md R-004): the writer changes only <c>basicSettings.fps</c>.</summary>
public sealed class LdInstanceConfigWriterTests : IDisposable {
  private readonly string _folder = Path.Combine(Path.GetTempPath(), "gb-ldwrite-" + Guid.NewGuid().ToString("N"));

  public LdInstanceConfigWriterTests() => Directory.CreateDirectory(Path.Combine(_folder, "vms", "config"));

  public void Dispose() {
    if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
  }

  [Fact]
  public async Task OnlyTheFpsKeyChangesAndTheOtherTextStays() {
    await File.WriteAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 2), LdInstanceSettingsReaderTests.Config);
    LdInstanceConfigWriter.WriteFrameRate(_folder, 2, 30).Should().BeTrue();
    var text = await File.ReadAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 2));
    text.Should().Be(LdInstanceSettingsReaderTests.Config.Replace("\"basicSettings.fps\": 60", "\"basicSettings.fps\": 30", StringComparison.Ordinal));
  }

  [Fact]
  public async Task AMissingKeyIsAddedAndTheOtherKeysKeepTheirOrder() {
    await File.WriteAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 2), """{ "b": 1, "a": 2 }""");
    LdInstanceConfigWriter.WriteFrameRate(_folder, 2, 40).Should().BeTrue();
    var text = await File.ReadAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 2));
    text.IndexOf("\"b\"", StringComparison.Ordinal).Should().BeLessThan(text.IndexOf("\"a\"", StringComparison.Ordinal));
    LdInstanceConfigReader.ParseSettings(text).FrameRate.Should().Be(40);
  }

  [Fact]
  public async Task DamagedJsonLeavesTheFileAsItIs() {
    await File.WriteAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 2), "{ damaged");
    LdInstanceConfigWriter.WriteFrameRate(_folder, 2, 30).Should().BeFalse();
    (await File.ReadAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 2))).Should().Be("{ damaged");
    LdInstanceConfigWriter.WriteFrameRate(_folder, 7, 30).Should().BeFalse();
  }
}
