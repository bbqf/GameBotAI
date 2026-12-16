using FluentAssertions;
using GameBot.Emulator.Adb;
using GameBot.Emulator.LdPlayer;
using Xunit;

namespace GameBot.UnitTests.Emulators;

/// <summary>Feature 234 (research.md R-004): the writer changes only <c>basicSettings.fps</c> and <c>basicSettings.adbDebug</c>.</summary>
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

  [Fact]
  public async Task AdbDebugIsAddedToTheFileOfANewInstance() {
    // A file like the one that "ldconsole add" makes: it has no ADB key.
    await File.WriteAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 5), """{ "statusSettings.playerName": "Ready 1", "basicSettings.width": 0 }""");
    LdInstanceConfigWriter.IsAdbDebugOn(_folder, 5).Should().BeFalse();
    LdInstanceConfigWriter.EnableAdbDebug(_folder, 5).Should().BeTrue();
    LdInstanceConfigWriter.IsAdbDebugOn(_folder, 5).Should().BeTrue();
    var text = await File.ReadAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 5));
    text.Should().Contain("\"statusSettings.playerName\": \"Ready 1\"").And.Contain("\"basicSettings.adbDebug\": 1");
  }

  [Fact]
  public async Task AdbDebugZeroIsChangedToOneAndOtherTextStays() {
    const string config = "{\n    \"basicSettings.adbDebug\": 0,\n    \"basicSettings.fps\": 60\n}";
    await File.WriteAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 3), config);
    LdInstanceConfigWriter.IsAdbDebugOn(_folder, 3).Should().BeFalse();
    LdInstanceConfigWriter.EnableAdbDebug(_folder, 3).Should().BeTrue();
    (await File.ReadAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 3))).Should().Be(config.Replace("\"basicSettings.adbDebug\": 0", "\"basicSettings.adbDebug\": 1", StringComparison.Ordinal));
  }

  [Fact]
  public async Task ResetWindowSizeChangesOnlyNegativeWindowKeys() {
    // The keys as "ldconsole modify --resolution" writes them.
    const string config = "{\n    \"basicSettings.realHeigh\": -1,\n    \"basicSettings.realWidth\": -1,\n    \"basicSettings.height\": -1,\n    \"basicSettings.width\": -1,\n    \"basicSettings.left\": -1,\n    \"advancedSettings.resolutionDpi\": 240\n}";
    await File.WriteAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 4), config);
    LdInstanceConfigWriter.ResetWindowSize(_folder, 4).Should().BeTrue();
    var text = await File.ReadAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 4));
    text.Should().Be(config
      .Replace("\"basicSettings.realHeigh\": -1", "\"basicSettings.realHeigh\": 0", StringComparison.Ordinal)
      .Replace("\"basicSettings.realWidth\": -1", "\"basicSettings.realWidth\": 0", StringComparison.Ordinal)
      .Replace("\"basicSettings.height\": -1", "\"basicSettings.height\": 0", StringComparison.Ordinal)
      .Replace("\"basicSettings.width\": -1", "\"basicSettings.width\": 0", StringComparison.Ordinal));
  }

  [Fact]
  public async Task ResetWindowSizeKeepsAFileWithoutNegativeKeys() {
    const string config = "{ \"basicSettings.width\": 900, \"basicSettings.fsAutoSize\": 1 }";
    await File.WriteAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 4), config);
    LdInstanceConfigWriter.ResetWindowSize(_folder, 4).Should().BeTrue();
    (await File.ReadAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 4))).Should().Be(config);
    LdInstanceConfigWriter.ResetWindowSize(_folder, 9).Should().BeFalse();
    LdInstanceConfigWriter.ResetWindowSize("{ damaged").Should().BeNull();
    LdInstanceConfigWriter.ResetWindowSize("[1]").Should().BeNull();
  }

  [Fact]
  public async Task AdbDebugStateIsNotKnownForAMissingOrDamagedFile() {
    LdInstanceConfigWriter.IsAdbDebugOn(_folder, 9).Should().BeNull();
    LdInstanceConfigWriter.EnableAdbDebug(_folder, 9).Should().BeFalse();
    await File.WriteAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 8), "{ damaged");
    LdInstanceConfigWriter.IsAdbDebugOn(_folder, 8).Should().BeNull();
    await File.WriteAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 8), "[1]");
    LdInstanceConfigWriter.IsAdbDebugOn(_folder, 8).Should().BeNull();
    LdInstanceConfigWriter.ChangeInt("[1]", "a", 1).Should().BeNull();
  }
}
