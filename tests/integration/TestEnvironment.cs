using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace GameBot.IntegrationTests;

internal static class TestEnvironment {
  private const string OwnerExtension = ".owner";
  private static readonly object SweepLock = new();
  private static bool _swept;

  // Creates a fresh, empty data directory and points the service to it.
  public static string PrepareCleanDataDir() {
    var baseDir = Path.Combine(Path.GetTempPath(), "GameBotTests");
    SweepOnce(baseDir);
    var dir = Path.Combine(baseDir, Guid.NewGuid().ToString("N"));
    if (Directory.Exists(dir)) {
      try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
    }
    Directory.CreateDirectory(dir);
    WriteOwnerFile(dir);
    Environment.SetEnvironmentVariable("GAMEBOT_DATA_DIR", dir);
    // Ensure config precedence cannot override isolation directory
    Environment.SetEnvironmentVariable("Service__Storage__Root", dir);
    return dir;
  }

  // Deletes each folder in baseDir that is older than maxAge, or whose owner process stopped.
  // Returns the number of deleted folders. A locked folder is skipped.
  // The owner file is outside the data folder, because tests read the content of the data folder.
  // Nothing runs at process exit: work at that time can stop the coverage collector from
  // writing its data (feature 213).
  internal static int RemoveOldFolders(string baseDir, DateTime nowUtc, TimeSpan maxAge, Action<string>? deleteFolder = null, Func<string, bool>? ownerIsAlive = null) {
    deleteFolder ??= d => Directory.Delete(d, recursive: true);
    ownerIsAlive ??= OwnerIsAlive;
    if (!Directory.Exists(baseDir)) return 0;
    var removed = 0;
    foreach (var dir in Directory.EnumerateDirectories(baseDir)) {
      var ownerFile = dir + OwnerExtension;
      var tooOld = Directory.GetCreationTimeUtc(dir) + maxAge <= nowUtc;
      var ownerStopped = File.Exists(ownerFile) && !ownerIsAlive(ownerFile);
      if (!tooOld && !ownerStopped) continue;
      try {
        deleteFolder(dir);
        removed++;
        File.Delete(ownerFile);
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
        // A locked folder stays. A later run deletes it.
      }
    }
    return removed;
  }

  private static void SweepOnce(string baseDir) {
    lock (SweepLock) {
      if (_swept) return;
      _swept = true;
      RemoveOldFolders(baseDir, DateTime.UtcNow, TimeSpan.FromDays(1));
    }
  }

  private static void WriteOwnerFile(string dir) {
    using var self = Process.GetCurrentProcess();
    var text = string.Create(CultureInfo.InvariantCulture, $"{self.Id} {self.StartTime.ToUniversalTime().Ticks}");
    try { File.WriteAllText(dir + OwnerExtension, text); }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the 1-day rule still applies */ }
  }

  // An owner file holds "<process id> <process start time in UTC ticks>". The start time
  // prevents a wrong match when the system gives the same process ID to a new process.
  internal static bool OwnerIsAlive(string ownerFile) {
    string[] parts;
    try { parts = File.ReadAllText(ownerFile).Split(' ', StringSplitOptions.RemoveEmptyEntries); }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    if (parts.Length != 2
        || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid)
        || !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks)) {
      return false;
    }
    try {
      using var process = Process.GetProcessById(pid);
      return process.StartTime.ToUniversalTime().Ticks == ticks;
    }
    catch (ArgumentException) {
      return false; // no process with this ID
    }
    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) {
      return true; // cannot read the process: keep the folder
    }
  }
}
