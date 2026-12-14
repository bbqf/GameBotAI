using System.Globalization;
using System.Security.Cryptography;
using GameBot.Domain.AccountBackups;

namespace GameBot.Service.Services.AccountBackups;

/// <summary>
/// Makes a backup of the account files of one game on one instance (User Story 1, research.md R-001, R-002, R-007). The
/// game stops before the copy. The service starts it again at the end, when it ran before (FR-005).
/// </summary>
internal sealed class AccountBackupJobRunner : IAccountJobRunner {
  /// <summary>The smallest free space on the data disk for a backup.</summary>
  internal const long MinFreeBytes = 10L * 1024 * 1024;

  private readonly IAccountBackupStore _backups;
  private readonly TimeSpan _stopPoll;
  private readonly Func<string, long?> _freeSpace;

  public AccountBackupJobRunner(IAccountBackupStore backups, TimeSpan? stopPoll = null, Func<string, long?>? freeSpace = null) {
    _backups = backups;
    _stopPoll = stopPoll ?? TimeSpan.FromSeconds(1);
    _freeSpace = freeSpace ?? FreeSpaceOf;
  }

  public string Kind => AccountJobKinds.Backup;

  public async Task RunAsync(AccountJobContext context, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(context);
    var job = context.Job;
    var shell = context.Shell;
    try {
      context.SetState(AccountJobStates.StoppingGame);
      var wasRunning = await GameControl.StopAsync(shell, job.PackageName, context.Time, _stopPoll, ct).ConfigureAwait(false);
      context.Update(j => j with { GameWasRunning = wasRunning });

      context.SetState(AccountJobStates.Copying);
      var collection = await AccountFileCollector.CollectAsync(shell, context.Declaration, ct).ConfigureAwait(false);
      if (collection.MissingRequired.Count > 0 || collection.Files.Count == 0) {
        var missing = collection.MissingRequired.Count > 0 ? string.Join(", ", collection.MissingRequired) : "no files";
        throw new AccountJobFailedException(AccountErrorCodes.AccountDataMissing, "Missing account files: " + missing + ".");
      }

      Directory.CreateDirectory(context.TempFolder);
      if (_freeSpace(context.TempFolder) is long free && free < MinFreeBytes) {
        throw new AccountJobFailedException(AccountErrorCodes.StorageFull, $"Free space: {free.ToString(CultureInfo.InvariantCulture)} bytes.");
      }

      var newFolder = Path.Combine(context.TempFolder, "new");
      var files = new List<AccountBackupFile>();
      foreach (var file in collection.Files) {
        ct.ThrowIfCancellationRequested();
        var local = Path.Combine(newFolder, file.Location, file.Path.Replace('/', Path.DirectorySeparatorChar));
        bool ok;
        try {
          ok = await shell.PullAsync(file.Location, job.PackageName, file.Path, local, job.Id, ct).ConfigureAwait(false);
        }
        catch (IOException ex) when (IsDiskFull(ex)) {
          throw new AccountJobFailedException(AccountErrorCodes.StorageFull, ex.Message);
        }
        if (!ok) throw new AccountJobFailedException(AccountErrorCodes.CopyFailed, $"GameBot cannot copy {file.Location}:{file.Path}.");
        files.Add(Describe(file, local));
      }

      var package = await shell.GetInstalledPackageAsync(job.PackageName, ct).ConfigureAwait(false);
      var now = context.Time.GetUtcNow();
      var name = string.IsNullOrWhiteSpace(job.RequestedName) ? DefaultName(job.GameName, now) : job.RequestedName.Trim();
      var backup = new AccountBackup {
        Id = Guid.NewGuid().ToString("N"),
        Name = name,
        GameId = job.GameId,
        GameName = job.GameName,
        PackageName = job.PackageName,
        SourceInstanceName = job.InstanceName,
        SourceInstanceIndex = job.InstanceIndex,
        SourceDeviceSerial = job.DeviceSerial,
        GameVersionName = package?.VersionName,
        GameVersionCode = package?.VersionCode ?? 0,
        CreatedAtUtc = now,
        Reason = AccountBackupReasons.Manual,
        Files = files
      };
      ct.ThrowIfCancellationRequested();
      try {
        _backups.Create(backup, newFolder);
      }
      catch (IOException ex) when (IsDiskFull(ex)) {
        throw new AccountJobFailedException(AccountErrorCodes.StorageFull, ex.Message);
      }
      context.Update(j => j with { BackupId = backup.Id, BackupName = backup.Name });
    }
    finally {
      await CleanStagingAsync(shell, job.Id).ConfigureAwait(false);
    }
  }

  /// <summary>The default name of a backup: <c>&lt;game name&gt; &lt;yyyy-MM-dd HH:mm&gt;</c> in local time.</summary>
  internal static string DefaultName(string gameName, DateTimeOffset now) {
    var text = gameName + " " + now.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    return text.Length <= AccountBackup.MaxNameLength ? text : text[..AccountBackup.MaxNameLength];
  }

  /// <summary>Gives the size and the SHA-256 value of a local file.</summary>
  internal static AccountBackupFile Describe(AccountDeviceFile file, string localPath) {
    using var stream = File.OpenRead(localPath);
    var hash = SHA256.HashData(stream);
    return new AccountBackupFile { Location = file.Location, Path = file.Path, Size = stream.Length, Sha256 = Convert.ToHexStringLower(hash) };
  }

  internal static async Task CleanStagingAsync(IAccountDeviceShell shell, string jobId) {
    try {
      using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
      await shell.CleanStagingAsync(jobId, cts.Token).ConfigureAwait(false);
    }
    catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException or IOException) {
      // The staging folder is in /data/local/tmp. A folder that stays does no harm.
    }
  }

  internal static bool IsDiskFull(IOException ex) => (ex.HResult & 0xFFFF) is 0x70 or 0x27;

  private static long? FreeSpaceOf(string folder) {
    try {
      var root = Path.GetPathRoot(Path.GetFullPath(folder));
      return string.IsNullOrEmpty(root) ? null : new DriveInfo(root).AvailableFreeSpace;
    }
    catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) {
      return null;
    }
  }
}

/// <summary>Stops and starts the game (research.md R-007).</summary>
internal static class GameControl {
  /// <summary>Stops the game with <c>am force-stop</c> and checks that no process stays (3 tries).</summary>
  /// <returns>True when the game ran before.</returns>
  /// <exception cref="AccountJobFailedException"><c>game_stop_failed</c>.</exception>
  public static async Task<bool> StopAsync(IAccountDeviceShell shell, string packageName, TimeProvider time, TimeSpan poll, CancellationToken ct) {
    if (!await shell.IsGameRunningAsync(packageName, ct).ConfigureAwait(false)) return false;
    for (var i = 0; i < 3; i++) {
      await shell.ForceStopAsync(packageName, ct).ConfigureAwait(false);
      if (poll > TimeSpan.Zero) await Task.Delay(poll, time, ct).ConfigureAwait(false);
      if (!await shell.IsGameRunningAsync(packageName, ct).ConfigureAwait(false)) return true;
    }
    throw new AccountJobFailedException(AccountErrorCodes.GameStopFailed, "A process of the game still runs after 3 stops.");
  }
}
