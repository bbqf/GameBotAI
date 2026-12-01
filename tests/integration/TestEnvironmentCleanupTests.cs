using FluentAssertions;
using Xunit;

namespace GameBot.IntegrationTests;

public sealed class TestEnvironmentCleanupTests {
  [Fact]
  public void RemoveOldFoldersDeletesOnlyOldFolders() {
    var baseDir = NewBase();
    try {
      var oldDir = Directory.CreateDirectory(Path.Combine(baseDir, "old")).FullName;
      var newDir = Directory.CreateDirectory(Path.Combine(baseDir, "new")).FullName;
      Directory.SetCreationTimeUtc(oldDir, DateTime.UtcNow.AddDays(-2));

      var count = TestEnvironment.RemoveOldFolders(baseDir, DateTime.UtcNow, TimeSpan.FromDays(1));

      count.Should().Be(1);
      Directory.Exists(oldDir).Should().BeFalse();
      Directory.Exists(newDir).Should().BeTrue();
    }
    finally {
      Directory.Delete(baseDir, recursive: true);
    }
  }

  [Fact]
  public void RemoveOldFoldersSkipsLockedFolder() {
    var baseDir = NewBase();
    try {
      var first = Directory.CreateDirectory(Path.Combine(baseDir, "a")).FullName;
      var second = Directory.CreateDirectory(Path.Combine(baseDir, "b")).FullName;
      Directory.SetCreationTimeUtc(first, DateTime.UtcNow.AddDays(-2));
      Directory.SetCreationTimeUtc(second, DateTime.UtcNow.AddDays(-2));
      var calls = 0;

      var count = TestEnvironment.RemoveOldFolders(baseDir, DateTime.UtcNow, TimeSpan.FromDays(1), d => {
        if (calls++ == 0) throw new IOException("locked");
        Directory.Delete(d, recursive: true);
      });

      count.Should().Be(1);
      Directory.GetDirectories(baseDir).Should().HaveCount(1);
    }
    finally {
      Directory.Delete(baseDir, recursive: true);
    }
  }

  private static string NewBase() {
    var path = Path.Combine(Path.GetTempPath(), "GameBotCleanupTests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(path);
    return path;
  }
}
