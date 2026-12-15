using FluentAssertions;
using GameBot.Domain.Emulators;
using Xunit;

namespace GameBot.UnitTests.Emulators;

public sealed class FileRecommendedSettingsStoreTests : IDisposable {
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-rec-" + Guid.NewGuid().ToString("N"));

  public void Dispose() {
    if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
  }

  [Fact]
  public void AMissingFileGivesTheDefaults() {
    var store = new FileRecommendedSettingsStore(_root);
    store.Read("ldplayer").Should().Be(RecommendedSettings.Defaults);
    store.IsDefault("ldplayer").Should().BeTrue();
  }

  [Fact]
  public void SaveAndLoadGiveTheSameValues() {
    var settings = RecommendedSettings.Defaults with { MemoryMb = 2048, FrameRate = 60 };
    new FileRecommendedSettingsStore(_root).Save("ldplayer", settings);
    var other = new FileRecommendedSettingsStore(_root);
    other.Read("ldplayer").Should().Be(settings);
    other.IsDefault("ldplayer").Should().BeFalse();
    other.Read("other").Should().Be(RecommendedSettings.Defaults);
  }

  [Fact]
  public async Task ADamagedFileGivesTheDefaultsAndDoesNotThrow() {
    Directory.CreateDirectory(Path.Combine(_root, "emulators"));
    await File.WriteAllTextAsync(Path.Combine(_root, "emulators", "recommended-settings.json"), "{ not json");
    var store = new FileRecommendedSettingsStore(_root);
    store.Read("ldplayer").Should().Be(RecommendedSettings.Defaults);
    var save = () => store.Save("ldplayer", RecommendedSettings.Defaults with { Dpi = 320 });
    save.Should().NotThrow();
    store.Read("ldplayer").Dpi.Should().Be(320);
  }
}
