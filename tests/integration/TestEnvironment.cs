using System;
using System.Collections.Concurrent;
using System.IO;

namespace GameBot.IntegrationTests;

internal static class TestEnvironment {
  private static readonly object SweepLock = new();
  private static readonly ConcurrentBag<string> CreatedDirs = new();
  private static bool _swept;
  private static bool _exitHandlerAdded;

  // Creates a fresh, empty data directory and points the service to it.
  public static string PrepareCleanDataDir() {
    var baseDir = Path.Combine(Path.GetTempPath(), "GameBotTests");
    SweepOnce(baseDir);
    var dir = Path.Combine(baseDir, Guid.NewGuid().ToString("N"));
    if (Directory.Exists(dir)) {
      try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
    }
    Directory.CreateDirectory(dir);
    CreatedDirs.Add(dir);
    Environment.SetEnvironmentVariable("GAMEBOT_DATA_DIR", dir);
    // Ensure config precedence cannot override isolation directory
    Environment.SetEnvironmentVariable("Service__Storage__Root", dir);
    return dir;
  }

  // Deletes each folder in baseDir that is older than maxAge. Returns the number of deleted folders.
  // A folder that is locked is skipped.
  internal static int RemoveOldFolders(string baseDir, DateTime nowUtc, TimeSpan maxAge, Action<string>? deleteFolder = null) {
    deleteFolder ??= d => Directory.Delete(d, recursive: true);
    if (!Directory.Exists(baseDir)) return 0;
    var removed = 0;
    foreach (var dir in Directory.EnumerateDirectories(baseDir)) {
      if (Directory.GetCreationTimeUtc(dir) + maxAge > nowUtc) continue;
      try {
        deleteFolder(dir);
        removed++;
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
        // A locked folder stays. A later run deletes it.
      }
    }
    return removed;
  }

  private static void SweepOnce(string baseDir) {
    lock (SweepLock) {
      if (!_exitHandlerAdded) {
        _exitHandlerAdded = true;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => {
          foreach (var dir in CreatedDirs) {
            try { Directory.Delete(dir, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
          }
        };
      }
      if (_swept) return;
      _swept = true;
      RemoveOldFolders(baseDir, DateTime.UtcNow, TimeSpan.FromDays(1));
    }
  }
}
