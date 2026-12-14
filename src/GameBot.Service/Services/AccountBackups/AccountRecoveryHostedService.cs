using GameBot.Domain.AccountBackups;

namespace GameBot.Service.Services.AccountBackups;

/// <summary>
/// The recovery at the start of the service (research.md R-003, R-009, FR-048). In this order: it marks the jobs that did
/// not change files as <c>interrupted</c>, puts the old files back for each restore that stopped in <c>writing</c>,
/// <c>verifying</c>, or <c>undoing</c>, sets back the root changes, and removes the temporary folders of ended jobs.
/// </summary>
internal sealed class AccountRecoveryHostedService : IHostedService {
  private static readonly Action<ILogger, Exception?> RecoveryCrashed =
    LoggerMessage.Define(LogLevel.Error, new EventId(23130, nameof(RecoveryCrashed)), "The recovery of the account backups stopped with an error.");

  private readonly IAccountJobStore _jobs;
  private readonly IAccountDeviceShellFactory _shells;
  private readonly IAccountDataDeclarationStore _declarations;
  private readonly IRootControl _root;
  private readonly AccountBackupOptions _options;
  private readonly ILogger _logger;
  private readonly TimeProvider _time;
  private Task? _work;

  public AccountRecoveryHostedService(IAccountJobStore jobs, IAccountDeviceShellFactory shells, IAccountDataDeclarationStore declarations,
    IRootControl root, AccountBackupOptions options, ILogger<AccountRecoveryHostedService> logger, TimeProvider? time = null) {
    _jobs = jobs;
    _shells = shells;
    _declarations = declarations;
    _root = root;
    _options = options;
    _logger = logger;
    _time = time ?? TimeProvider.System;
  }

  public Task StartAsync(CancellationToken cancellationToken) {
    _jobs.MarkInterruptedAtStartup(_time.GetUtcNow());
    if (!_options.IsSupported) {
      CleanTempFolders();
      return Task.CompletedTask;
    }
    // The device work can take minutes. It must not stop the start of the service.
    _work = Task.Run(async () => {
      try {
        await RecoverAsync(CancellationToken.None).ConfigureAwait(false);
      }
      catch (Exception ex) {
        RecoveryCrashed(_logger, ex);
      }
    }, CancellationToken.None);
    return Task.CompletedTask;
  }

  public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

  /// <summary>Waits for the background recovery. For tests only.</summary>
  internal Task WaitAsync() => _work ?? Task.CompletedTask;

  /// <summary>Does the undo of the interrupted restores, the root reset, and the cleanup.</summary>
  internal async Task RecoverAsync(CancellationToken ct) {
    foreach (var job in _jobs.ListActive().Where(j => AccountJobStates.IsFileChange(j.State))) {
      var undone = await UndoAsync(job, ct).ConfigureAwait(false);
      var code = undone ? AccountErrorCodes.Interrupted : AccountErrorCodes.InterruptedNeedsAttention;
      var info = AccountErrorCodes.Describe(code, job.InstanceName);
      _jobs.Save(job with {
        State = undone ? AccountJobStates.Interrupted : AccountJobStates.InterruptedNeedsAttention,
        StateText = null,
        ErrorCode = code,
        UserMessage = info.UserMessage,
        FixSteps = info.FixSteps,
        Actions = info.Actions,
        EndedAtUtc = _time.GetUtcNow()
      });
    }

    await _root.RecoverAsync(ct).ConfigureAwait(false);
    CleanTempFolders();
  }

  private async Task<bool> UndoAsync(AccountJob job, CancellationToken ct) {
    var declaration = _declarations.GetEffective(job.PackageName);
    if (declaration is null) return false;
    try {
      var shell = _shells.Create(job.DeviceSerial);
      if (await shell.GetDeviceStateAsync(ct).ConfigureAwait(false) != "device") return false;
      int? uid = null;
      if (declaration.Paths.Any(p => p.Location == AccountDataLocations.Private)) {
        if (!await shell.HasSuAsync(ct).ConfigureAwait(false)) return false;
        uid = await shell.GetPackageUidAsync(job.PackageName, ct).ConfigureAwait(false);
        if (uid is null) return false;
      }
      var folder = Path.Combine(_options.TempRoot, job.Id);
      return await AccountRestoreJobRunner.UndoAsync(shell, declaration, job.Id, folder, uid, ct).ConfigureAwait(false);
    }
    catch (Exception ex) when (ex is InvalidOperationException or IOException or PlatformNotSupportedException) {
      return false;
    }
  }

  // A folder of a job in interruptedNeedsAttention stays (FR-048).
  private void CleanTempFolders() {
    if (!Directory.Exists(_options.TempRoot)) return;
    foreach (var dir in Directory.EnumerateDirectories(_options.TempRoot)) {
      var job = _jobs.Find(Path.GetFileName(dir));
      if (job is not null && (job.State == AccountJobStates.InterruptedNeedsAttention || AccountJobStates.IsActive(job.State))) continue;
      try { Directory.Delete(dir, recursive: true); }
      catch (IOException) { }
      catch (UnauthorizedAccessException) { }
    }
  }
}
