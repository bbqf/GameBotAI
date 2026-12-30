using FluentAssertions;
using GameBot.Domain.Emulators;
using Xunit;

namespace GameBot.UnitTests.Emulators;

/// <summary>Feature 240: the stored close limit of the idle close.</summary>
public sealed class FileIdleCloseSettingsStoreTests : IDisposable {
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-idle-" + Guid.NewGuid().ToString("N"));

  public void Dispose() {
    if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
  }

  private string FilePath => Path.Combine(_root, "emulators", "idle-close.json");

  private async Task WriteFileAsync(string text) {
    Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
    await File.WriteAllTextAsync(FilePath, text).ConfigureAwait(true);
  }

  [Fact]
  public void AMissingFileGivesTheDefault() {
    new FileIdleCloseSettingsStore(_root).ReadMinutes().Should().Be(20);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(45)]
  [InlineData(1440)]
  public void ASavedValueComesBackFromANewStore(int minutes) {
    new FileIdleCloseSettingsStore(_root).SaveMinutes(minutes);

    new FileIdleCloseSettingsStore(_root).ReadMinutes().Should().Be(minutes);
  }

  [Theory]
  [InlineData("{ not json")]
  [InlineData("{\"idleCloseMinutes\": -1}")]
  [InlineData("{\"idleCloseMinutes\": 1441}")]
  [InlineData("{\"idleCloseMinutes\": \"45\"}")]
  [InlineData("{}")]
  [InlineData("null")]
  public async Task ADamagedFileOrAWrongValueGivesTheDefault(string text) {
    await WriteFileAsync(text).ConfigureAwait(true);

    new FileIdleCloseSettingsStore(_root).ReadMinutes().Should().Be(20);
  }

  [Fact]
  public async Task AFileWithNoReadAccessGivesTheDefault() {
    await WriteFileAsync("{\"idleCloseMinutes\": 45}").ConfigureAwait(true);
    var store = new FileIdleCloseSettingsStore(_root, null, _ => throw new UnauthorizedAccessException("no access"));

    store.ReadMinutes().Should().Be(20);
  }

  [Fact]
  public async Task ASaveAfterADamagedFileWritesACorrectFile() {
    await WriteFileAsync("{ not json").ConfigureAwait(true);
    var store = new FileIdleCloseSettingsStore(_root);

    store.SaveMinutes(30);

    new FileIdleCloseSettingsStore(_root).ReadMinutes().Should().Be(30);
  }

  [Theory]
  [InlineData(-1)]
  [InlineData(1441)]
  public void ASaveRefusesAValueOutOfTheRange(int minutes) {
    var store = new FileIdleCloseSettingsStore(_root);

    var save = () => store.SaveMinutes(minutes);

    save.Should().Throw<ArgumentOutOfRangeException>();
  }

  [Theory]
  [InlineData(-1, false)]
  [InlineData(0, true)]
  [InlineData(1440, true)]
  [InlineData(1441, false)]
  public void IsValidAcceptsOnlyTheRange(int minutes, bool expected) {
    IdleCloseSettings.IsValid(minutes).Should().Be(expected);
  }
}
