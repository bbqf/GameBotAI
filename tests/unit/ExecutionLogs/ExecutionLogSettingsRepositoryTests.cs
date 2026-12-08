using FluentAssertions;
using GameBot.Domain.Logging;
using Xunit;

namespace GameBot.UnitTests.ExecutionLogs;

public sealed class ExecutionLogSettingsRepositoryTests {
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task MissingFileGivesTheDefault(bool verboseDefault) {
    using var repository = new ExecutionLogSettingsRepository(CreateTempRoot(), verboseDefault);

    var settings = await repository.GetAsync().ConfigureAwait(false);

    settings.VerboseEnabled.Should().Be(verboseDefault);
    settings.UpdatedAtUtc.Should().BeNull();
  }

  [Fact]
  public async Task SaveWritesTheFileAndANewRepositoryReadsTheValue() {
    var root = CreateTempRoot();
    using (var first = new ExecutionLogSettingsRepository(root, false)) {
      var saved = await first.SaveAsync(true).ConfigureAwait(false);
      saved.VerboseEnabled.Should().BeTrue();
      saved.UpdatedAtUtc.Should().NotBeNull();
      (await first.GetAsync().ConfigureAwait(false)).VerboseEnabled.Should().BeTrue();
    }

    File.Exists(Path.Combine(root, "config", "execution-log-settings.json")).Should().BeTrue();

    using var second = new ExecutionLogSettingsRepository(root, false);
    var read = await second.GetAsync().ConfigureAwait(false);
    read.VerboseEnabled.Should().BeTrue();
    read.UpdatedAtUtc.Should().NotBeNull();
  }

  [Fact]
  public async Task BrokenFileGivesTheDefault() {
    var root = CreateTempRoot();
    Directory.CreateDirectory(Path.Combine(root, "config"));
    await File.WriteAllTextAsync(Path.Combine(root, "config", "execution-log-settings.json"), "{ not json").ConfigureAwait(false);

    using var repository = new ExecutionLogSettingsRepository(root, true);

    (await repository.GetAsync().ConfigureAwait(false)).VerboseEnabled.Should().BeTrue();
  }

  private static string CreateTempRoot() {
    var root = Path.Combine(Path.GetTempPath(), "gamebot-log-settings-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    return root;
  }
}
