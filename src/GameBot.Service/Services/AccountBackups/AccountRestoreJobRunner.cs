using System.Text.Json;
using GameBot.Domain.AccountBackups;
using GameBot.Domain.Logging;

namespace GameBot.Service.Services.AccountBackups;

/// <summary>
/// Writes a backup to an instance (User Story 2, research.md R-009, R-010). Before the first write, the old account files of
/// the target go to <c>tmp\&lt;jobId&gt;\old\</c> with <c>old.json</c>. A failed write or check puts them back (FR-044).
/// GameBot keeps no backup of the target account (FR-040).
/// </summary>
internal sealed class AccountRestoreJobRunner : IAccountJobRunner {
  /// <summary>The name of the list of the old files in the temporary folder.</summary>
  public const string OldListFile = "old.json";

  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

  private readonly IAccountBackupStore _backups;
  private readonly IRestoreRecordStore _records;
  private readonly TimeSpan _stopPoll;

  public AccountRestoreJobRunner(IAccountBackupStore backups, IRestoreRecordStore records, TimeSpan? stopPoll = null) {
    _backups = backups;
    _records = records;
    _stopPoll = stopPoll ?? TimeSpan.FromSeconds(1);
  }

  public string Kind => AccountJobKinds.Restore;

  public async Task RunAsync(AccountJobContext context, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(context);
    var job = context.Job;
    var backup = context.Backup ?? throw new AccountJobFailedException(AccountErrorCodes.AccountBackupNotFound, "The restore has no backup.");
    var shell = context.Shell;
    var package = job.PackageName;
    try {
      if (!string.Equals(backup.PackageName, package, StringComparison.Ordinal)) {
        throw new AccountJobFailedException(AccountErrorCodes.PackageMismatch, $"Backup package {backup.PackageName}, target package {package}.");
      }
      var hasPrivate = backup.Files.Any(f => f.Location == AccountDataLocations.Private) || context.Declaration.Paths.Any(p => p.Location == AccountDataLocations.Private);
      if (hasPrivate && context.PackageUid is null) {
        throw new AccountJobFailedException(AccountErrorCodes.CopyFailed, "GameBot cannot read the uid of the game on the target.");
      }

      context.SetState(AccountJobStates.StoppingGame);
      await GameControl.StopAsync(shell, package, context.Time, _stopPoll, ct).ConfigureAwait(false);

      // FR-040: a temporary copy of the old files, only for the undo. It is not a backup.
      context.SetState(AccountJobStates.SavingOldFiles);
      var current = await AccountFileCollector.CollectAsync(shell, context.Declaration, ct).ConfigureAwait(false);
      await SaveOldFilesAsync(shell, package, job.Id, context.TempFolder, current.Files, ct).ConfigureAwait(false);

      ct.ThrowIfCancellationRequested();

      // From here, a cancel waits until the files are complete (data-model.md).
      string? failure = null;
      context.SetState(AccountJobStates.Writing);
      try {
        failure = await WriteAsync(context, backup, current.Files).ConfigureAwait(false);
        if (failure is null && !context.CancelRequested) {
          context.SetState(AccountJobStates.Verifying);
          failure = await VerifyAsync(shell, package, backup).ConfigureAwait(false);
        }
      }
      catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException) {
        failure = ex.GetType().Name + ": " + ex.Message;
      }

      if (failure is not null || context.CancelRequested) {
        context.SetState(AccountJobStates.Undoing);
        var undone = await UndoAsync(shell, context.Declaration, job.Id, context.TempFolder, context.PackageUid, CancellationToken.None).ConfigureAwait(false);
        if (!undone) {
          context.KeepTempFolder = true;
          throw new AccountJobFailedException(AccountErrorCodes.RestoreUndoFailed, failure ?? "Cancelled during the write.", job.InstanceName);
        }
        if (context.CancelRequested && failure is null) throw new OperationCanceledException();
        throw new AccountJobFailedException(AccountErrorCodes.RestoreFailedUndone, failure);
      }

      _records.Upsert(new RestoreRecord {
        InstanceName = job.InstanceName,
        PackageName = package,
        BackupId = backup.Id,
        BackupName = backup.Name,
        RestoredAtUtc = context.Time.GetUtcNow(),
        JobId = job.Id
      });
    }
    finally {
      await AccountBackupJobRunner.CleanStagingAsync(shell, job.Id).ConfigureAwait(false);
    }
  }

  private async Task<string?> WriteAsync(AccountJobContext context, AccountBackup backup, IReadOnlyList<AccountDeviceFile> current) {
    var shell = context.Shell;
    var job = context.Job;
    // FR-042: a declared file on the target that is not in the backup is removed.
    foreach (var file in current.Where(c => !backup.Files.Any(b => b.Location == c.Location && b.Path == c.Path))) {
      if (!await shell.DeleteAsync(file.Location, job.PackageName, file.Path, CancellationToken.None).ConfigureAwait(false)) {
        return $"GameBot cannot delete {file.Location}:{file.Path}.";
      }
    }
    foreach (var file in backup.Files) {
      var local = _backups.GetFilePath(backup.Id, file);
      if (!File.Exists(local)) return $"The backup file {file.Location}:{file.Path} is missing.";
      var uid = file.Location == AccountDataLocations.Private ? context.PackageUid : null;
      if (!await shell.PushAsync(file.Location, job.PackageName, file.Path, local, job.Id, uid, CancellationToken.None).ConfigureAwait(false)) {
        return $"GameBot cannot write {file.Location}:{file.Path}.";
      }
    }
    return null;
  }

  private static async Task<string?> VerifyAsync(IAccountDeviceShell shell, string package, AccountBackup backup) {
    foreach (var file in backup.Files) {
      var sha = await shell.GetSha256Async(file.Location, package, file.Path, CancellationToken.None).ConfigureAwait(false);
      if (!string.Equals(sha, file.Sha256, StringComparison.OrdinalIgnoreCase)) return $"The check of {file.Location}:{file.Path} failed.";
    }
    return null;
  }

  private static async Task SaveOldFilesAsync(IAccountDeviceShell shell, string package, string jobId, string tempFolder, IReadOnlyList<AccountDeviceFile> files, CancellationToken ct) {
    var oldFolder = Path.Combine(tempFolder, "old");
    Directory.CreateDirectory(oldFolder);
    var saved = new List<AccountBackupFile>();
    foreach (var file in files) {
      var local = LocalPath(oldFolder, file.Location, file.Path);
      if (!await shell.PullAsync(file.Location, package, file.Path, local, jobId, ct).ConfigureAwait(false)) {
        throw new AccountJobFailedException(AccountErrorCodes.CopyFailed, $"GameBot cannot copy the old file {file.Location}:{file.Path}.");
      }
      saved.Add(AccountBackupJobRunner.Describe(file, local));
    }
    AtomicFileWriter.WriteAllBytesAtomic(Path.Combine(tempFolder, OldListFile), JsonSerializer.SerializeToUtf8Bytes(saved, JsonOptions));
  }

  /// <summary>
  /// Puts the old account files back (R-009): removes the declared files on the target, writes the files of
  /// <c>old.json</c>, and checks them. The service recovery uses it too.
  /// </summary>
  /// <returns>True when the target has its old files again.</returns>
  public static async Task<bool> UndoAsync(IAccountDeviceShell shell, AccountDataDeclaration declaration, string jobId, string tempFolder, int? uid, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(shell);
    ArgumentNullException.ThrowIfNull(declaration);
    var listPath = Path.Combine(tempFolder, OldListFile);
    if (!File.Exists(listPath)) return false;
    List<AccountBackupFile>? old;
    try {
      old = JsonSerializer.Deserialize<List<AccountBackupFile>>(await File.ReadAllBytesAsync(listPath, ct).ConfigureAwait(false), JsonOptions);
    }
    catch (JsonException) {
      return false;
    }
    if (old is null) return false;

    try {
      var package = declaration.PackageName;
      var current = await AccountFileCollector.CollectAsync(shell, declaration, ct).ConfigureAwait(false);
      foreach (var file in current.Files) {
        if (!await shell.DeleteAsync(file.Location, package, file.Path, ct).ConfigureAwait(false)) return false;
      }
      var oldFolder = Path.Combine(tempFolder, "old");
      foreach (var file in old) {
        if (AccountDataPathRules.ValidateFilePath(file.Path) is not null || !AccountDataLocations.IsValid(file.Location)) return false;
        var fileUid = file.Location == AccountDataLocations.Private ? uid : null;
        if (!await shell.PushAsync(file.Location, package, file.Path, LocalPath(oldFolder, file.Location, file.Path), jobId, fileUid, ct).ConfigureAwait(false)) return false;
        var sha = await shell.GetSha256Async(file.Location, package, file.Path, ct).ConfigureAwait(false);
        if (!string.Equals(sha, file.Sha256, StringComparison.OrdinalIgnoreCase)) return false;
      }
      return true;
    }
    catch (AccountJobFailedException) {
      return false;
    }
    finally {
      await AccountBackupJobRunner.CleanStagingAsync(shell, jobId).ConfigureAwait(false);
    }
  }

  private static string LocalPath(string folder, string location, string path) =>
    Path.Combine(folder, location, path.Replace('/', Path.DirectorySeparatorChar));
}
