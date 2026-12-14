using System.Collections.Concurrent;
using System.Globalization;
using GameBot.Domain.AccountBackups;
using GameBot.Domain.Games;
using GameBot.Domain.Installs;
using GameBot.Domain.Logging;
using GameBot.Service.Services.GameInstall;
using GameBot.Service.Services.QueueExecution;

namespace GameBot.Service.Services.AccountBackups;

/// <summary>The options of the account backup service.</summary>
internal sealed class AccountBackupOptions {
  /// <summary>The data folder of the service.</summary>
  public required string StorageRoot { get; init; }

  /// <summary>False when the host is not Windows or <c>GAMEBOT_USE_ADB</c> is <c>false</c>.</summary>
  public bool IsSupported { get; init; }

  /// <summary>The temporary folder of the jobs: <c>&lt;data&gt;\account-backups\tmp</c>.</summary>
  public string TempRoot => Path.Combine(StorageRoot, "account-backups", "tmp");
}

/// <summary>
/// Starts and runs the account jobs (feature 231). One job works on one emulator. The job claims the device with the prefix
/// <c>account-backup:</c> (R-008), starts a stopped instance, turns root on when the user confirmed it (R-003), runs the
/// runner, sets root back, and starts the game (R-007). Each end writes one standard log entry (R-013).
/// </summary>
internal sealed class AccountBackupService : IAccountBackupService, IDisposable {
  /// <summary>The queue ID prefix of the device claim of an account job.</summary>
  public const string ClaimPrefix = "account-backup:";

  /// <summary>The name of the device claim. The busy messages show it.</summary>
  public const string ClaimName = "Account backup";

  private static readonly Action<ILogger, string, Exception?> JobCrashed =
    LoggerMessage.Define<string>(LogLevel.Error, new EventId(23110, nameof(JobCrashed)), "Account job {JobId} stopped with an error.");

  private static readonly Action<ILogger, string, Exception?> LogWriteFailed =
    LoggerMessage.Define<string>(LogLevel.Warning, new EventId(23111, nameof(LogWriteFailed)), "GameBot cannot write the standard log entry of account job {JobId}.");

  private readonly IAccountJobStore _jobs;
  private readonly IAccountBackupStore _backups;
  private readonly IAccountDataDeclarationStore _declarations;
  private readonly IGameRepository _games;
  private readonly IInstallEmulatorLocator _locator;
  private readonly IAccountDeviceShellFactory _shells;
  private readonly IRootControl _root;
  private readonly IDeviceClaimRegistry _claims;
  private readonly Dictionary<string, IAccountJobRunner> _runners;
  private readonly IStandardLogRepository _log;
  private readonly AccountBackupOptions _options;
  private readonly ILogger _logger;
  private readonly TimeProvider _time;
  private readonly IDeviceActivityProbe? _activity;

  private readonly ConcurrentDictionary<string, JobHandle> _handles = new(StringComparer.Ordinal);
  private readonly object _startLock = new();
  private int _disposed;

  public AccountBackupService(
    IAccountJobStore jobs,
    IAccountBackupStore backups,
    IAccountDataDeclarationStore declarations,
    IGameRepository games,
    IInstallEmulatorLocator locator,
    IAccountDeviceShellFactory shells,
    IRootControl root,
    IDeviceClaimRegistry claims,
    IEnumerable<IAccountJobRunner> runners,
    IStandardLogRepository log,
    AccountBackupOptions options,
    ILogger<AccountBackupService> logger,
    TimeProvider? time = null,
    IDeviceActivityProbe? activity = null) {
    _jobs = jobs;
    _backups = backups;
    _declarations = declarations;
    _games = games;
    _locator = locator;
    _shells = shells;
    _root = root;
    _claims = claims;
    _runners = new Dictionary<string, IAccountJobRunner>(StringComparer.Ordinal);
    foreach (var runner in runners ?? []) _runners[runner.Kind] = runner;
    _log = log;
    _options = options;
    _logger = logger;
    _time = time ?? TimeProvider.System;
    _activity = activity;
  }

  public bool IsSupported => _options.IsSupported;

  // ---------------------------------------------------------------- read

  public AccountJob? FindJob(string id) => _jobs.Find(id);

  public IReadOnlyList<AccountJob> ListJobs(int limit) => _jobs.List(limit);

  public bool IsBackupInUse(string backupId) =>
    _handles.Values.Any(h => h.Job.Kind == AccountJobKinds.Restore && string.Equals(h.Job.BackupId, backupId, StringComparison.Ordinal) && !h.IsFinished);

  public async Task<(bool LdPlayerFound, IReadOnlyList<AccountEmulator> Items)> ListEmulatorsAsync(CancellationToken ct) {
    var list = await _locator.ListAsync(ct).ConfigureAwait(false);
    var items = list.Items
      .Select(i => new AccountEmulator(i.Index, i.Name, i.State, i.DeviceSerial, i.BusyBy, i.Index is int index ? _root.ReadRootMode(index) : null))
      .ToList();
    return (list.LdPlayerFound, items);
  }

  // ---------------------------------------------------------------- precheck

  public async Task<AccountResult<PrecheckResult>> PrecheckAsync(PrecheckRequest request, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(request);
    if (request.Kind is not (AccountJobKinds.Backup or AccountJobKinds.Restore)) return Fail<PrecheckResult>(Validation("The field kind must be backup or restore."));
    var targetError = ValidateTarget(request.InstanceIndex, request.DeviceSerial);
    if (targetError is not null) return Fail<PrecheckResult>(targetError);
    if (!IsSupported) return Fail<PrecheckResult>(AccountApiError.FromCode(501, AccountErrorCodes.NotSupported));

    AccountBackup? backup = null;
    string? package;
    if (request.Kind == AccountJobKinds.Backup) {
      if (string.IsNullOrWhiteSpace(request.GameId)) return Fail<PrecheckResult>(Validation("The field gameId is required for a backup."));
      var game = await _games.GetAsync(request.GameId, ct).ConfigureAwait(false);
      if (game is null) return Fail<PrecheckResult>(AccountApiError.FromCode(404, AccountErrorCodes.GameNotFound));
      package = game.PackageName;
    }
    else {
      if (string.IsNullOrWhiteSpace(request.BackupId)) return Fail<PrecheckResult>(Validation("The field backupId is required for a restore."));
      backup = _backups.Find(request.BackupId);
      if (backup is null) return Fail<PrecheckResult>(AccountApiError.FromCode(404, AccountErrorCodes.AccountBackupNotFound));
      package = backup.PackageName;
    }

    var target = await ResolveTargetAsync(request.InstanceIndex, request.DeviceSerial, ct).ConfigureAwait(false);
    if (target.Error is not null) return Fail<PrecheckResult>(target.Error);
    var (index, name, serial, stopped) = target.Value!;
    var result = new PrecheckResult { InstanceName = name, InstanceStopped = stopped, BackupVersionName = backup?.GameVersionName };

    if (!AndroidPackageRules.IsSafePackageName(package)) return Ok(result with { BlockingError = AccountErrorCodes.GamePackageMissing });
    var declaration = _declarations.GetEffective(package);
    if (declaration is null) return Ok(result with { BlockingError = AccountErrorCodes.GameNotSupported });
    if (FindActiveJob(serial) is not null) return Ok(result with { BlockingError = AccountErrorCodes.AccountJobInProgress });
    if (_claims.TryGetHolder(serial, out _) || _activity?.HasActivity(serial) == true) return Ok(result with { BlockingError = AccountErrorCodes.EmulatorBusy });

    var needsRoot = declaration.Paths.Any(p => p.Location == AccountDataLocations.Private);
    var needs = new List<string>();
    if (stopped) {
      // U1: the device cannot be read. Give all confirmations that the job can need.
      if (needsRoot && index is int i && _root.ReadRootMode(i) != true) needs.Add(AccountConfirmations.RootRestart);
      if (request.Kind == AccountJobKinds.Restore) needs.Add(AccountConfirmations.ReplaceAccount);
      return Ok(result with { NeedsConfirmation = needs });
    }

    var shell = _shells.Create(serial);
    if (await shell.GetDeviceStateAsync(ct).ConfigureAwait(false) != "device") return Ok(result with { BlockingError = AccountErrorCodes.EmulatorNotAvailable });
    var installed = await shell.GetInstalledPackageAsync(package!, ct).ConfigureAwait(false);
    result = result with { GameInstalled = installed is not null, TargetVersionName = installed?.VersionName };
    if (installed is null) return Ok(result with { BlockingError = AccountErrorCodes.GameNotInstalled });

    var rootReady = true;
    if (needsRoot) {
      var state = await _root.GetStateAsync(index, shell, ct).ConfigureAwait(false);
      rootReady = state.SuAvailable;
      if (!state.SuAvailable) {
        if (!state.CanChange) return Ok(result with { BlockingError = AccountErrorCodes.RootNotAvailable });
        needs.Add(AccountConfirmations.RootRestart);
      }
    }

    if (backup is not null) {
      // Without root, the private files cannot be read: ask the confirmation to be safe.
      var hasAccount = !rootReady || (await AccountFileCollector.CollectAsync(shell, declaration, ct).ConfigureAwait(false)).Files.Count > 0;
      if (hasAccount) needs.Add(AccountConfirmations.ReplaceAccount);
      if (backup.GameVersionCode > installed.VersionCode) needs.Add(AccountConfirmations.NewerVersion);
    }
    return Ok(result with { NeedsConfirmation = needs });
  }

  // ---------------------------------------------------------------- start

  public async Task<AccountResult<AccountJob>> StartBackupAsync(StartBackupRequest request, string? startedBy, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(request);
    if (string.IsNullOrWhiteSpace(request.GameId)) return Fail<AccountJob>(Validation("The field gameId is required."));
    var shapeError = ValidateTarget(request.InstanceIndex, request.DeviceSerial) ?? ValidateConfirmations(request.Confirmations);
    if (shapeError is not null) return Fail<AccountJob>(shapeError);
    if (request.Name is not null && AccountBackup.ValidateName(request.Name) is { } nameProblem) return Fail<AccountJob>(Validation(nameProblem));

    var game = await _games.GetAsync(request.GameId, ct).ConfigureAwait(false);
    if (game is null) return Fail<AccountJob>(AccountApiError.FromCode(404, AccountErrorCodes.GameNotFound));
    if (!AndroidPackageRules.IsSafePackageName(game.PackageName)) return Fail<AccountJob>(AccountApiError.FromCode(409, AccountErrorCodes.GamePackageMissing));
    if (_declarations.GetEffective(game.PackageName) is null) return Fail<AccountJob>(AccountApiError.FromCode(409, AccountErrorCodes.GameNotSupported));
    if (!IsSupported) return Fail<AccountJob>(AccountApiError.FromCode(501, AccountErrorCodes.NotSupported));

    var target = await ResolveTargetAsync(request.InstanceIndex, request.DeviceSerial, ct).ConfigureAwait(false);
    if (target.Error is not null) return Fail<AccountJob>(target.Error);
    var (index, name, serial, _) = target.Value!;
    return Start(new AccountJob {
      Id = Guid.NewGuid().ToString("N"),
      Kind = AccountJobKinds.Backup,
      GameId = game.Id,
      GameName = game.Name,
      PackageName = game.PackageName!,
      InstanceName = name,
      InstanceIndex = index,
      DeviceSerial = serial,
      RequestedName = request.Name?.Trim(),
      Confirmations = request.Confirmations ?? [],
      StartedBy = startedBy,
      State = AccountJobStates.Queued,
      StateText = AccountJobStates.Text(AccountJobStates.Queued),
      CreatedAtUtc = _time.GetUtcNow()
    });
  }

  public async Task<AccountResult<AccountJob>> StartRestoreAsync(StartRestoreRequest request, string? startedBy, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(request);
    if (string.IsNullOrWhiteSpace(request.BackupId)) return Fail<AccountJob>(Validation("The field backupId is required."));
    var shapeError = ValidateTarget(request.InstanceIndex, request.DeviceSerial) ?? ValidateConfirmations(request.Confirmations);
    if (shapeError is not null) return Fail<AccountJob>(shapeError);

    var backup = _backups.Find(request.BackupId);
    if (backup is null) return Fail<AccountJob>(AccountApiError.FromCode(404, AccountErrorCodes.AccountBackupNotFound));
    if (_declarations.GetEffective(backup.PackageName) is null) return Fail<AccountJob>(AccountApiError.FromCode(409, AccountErrorCodes.GameNotSupported));
    if (!IsSupported) return Fail<AccountJob>(AccountApiError.FromCode(501, AccountErrorCodes.NotSupported));

    var target = await ResolveTargetAsync(request.InstanceIndex, request.DeviceSerial, ct).ConfigureAwait(false);
    if (target.Error is not null) return Fail<AccountJob>(target.Error);
    var (index, name, serial, _) = target.Value!;
    return Start(new AccountJob {
      Id = Guid.NewGuid().ToString("N"),
      Kind = AccountJobKinds.Restore,
      GameId = backup.GameId,
      GameName = backup.GameName,
      PackageName = backup.PackageName,
      InstanceName = name,
      InstanceIndex = index,
      DeviceSerial = serial,
      BackupId = backup.Id,
      BackupName = backup.Name,
      Confirmations = request.Confirmations ?? [],
      StartedBy = startedBy,
      State = AccountJobStates.Queued,
      StateText = AccountJobStates.Text(AccountJobStates.Queued),
      CreatedAtUtc = _time.GetUtcNow()
    });
  }

  private AccountResult<AccountJob> Start(AccountJob job) {
    JobHandle handle;
    lock (_startLock) {
      if (FindActiveJob(job.DeviceSerial) is { } active) {
        return Fail<AccountJob>(AccountApiError.FromCode(409, AccountErrorCodes.AccountJobInProgress, active.Job.Id));
      }
      _jobs.Save(job);
      handle = new JobHandle(job);
      _handles[job.Id] = handle;
    }
    handle.Task = Task.Run(() => ExecuteAsync(handle), CancellationToken.None);
    return AccountResult<AccountJob>.Ok(job);
  }

  private JobHandle? FindActiveJob(string serial) =>
    _handles.Values.FirstOrDefault(h => !h.IsFinished && string.Equals(h.Job.DeviceSerial, serial, StringComparison.OrdinalIgnoreCase));

  // ---------------------------------------------------------------- run

  private async Task ExecuteAsync(JobHandle handle) {
    var job = handle.Job;
    var tempFolder = Path.Combine(_options.TempRoot, job.Id);
    var declaration = _declarations.GetEffective(job.PackageName);
    var backup = job.BackupId is null || job.Kind != AccountJobKinds.Restore ? null : _backups.Find(job.BackupId);
    var shell = _shells.Create(job.DeviceSerial);
    var context = new AccountJobContext(job, shell, declaration ?? new AccountDataDeclaration { PackageName = job.PackageName },
      backup, _jobs, tempFolder, _time);
    handle.Context = context;
    var ct = handle.Cts.Token;
    var claimId = ClaimPrefix + job.Id;
    var claimed = false;
    var success = false;
    try {
      if (declaration is null) throw new AccountJobFailedException(AccountErrorCodes.GameNotSupported, "No declaration for " + job.PackageName + ".");
      if (job.Kind == AccountJobKinds.Restore && backup is null) throw new AccountJobFailedException(AccountErrorCodes.AccountBackupNotFound, "Backup " + job.BackupId + ".");
      if (!_runners.TryGetValue(job.Kind, out var runner)) throw new AccountJobFailedException(AccountErrorCodes.NotSupported, "No runner for " + job.Kind + ".");

      // FR-004: the busy checks run when the job starts.
      if (_claims.TryGetHolder(job.DeviceSerial, out var holder)) {
        throw new AccountJobFailedException(AccountErrorCodes.EmulatorBusy, "Device claim: " + holder.QueueId, GameInstallService.BusyName(holder));
      }
      if (_activity?.HasActivity(job.DeviceSerial) == true) {
        throw new AccountJobFailedException(AccountErrorCodes.EmulatorBusy, "Activity lease on the device.", "A sequence run or a step-through");
      }
      if (!_claims.TryClaim(job.DeviceSerial, claimId, ClaimName)) {
        var name = _claims.TryGetHolder(job.DeviceSerial, out var other) ? GameInstallService.BusyName(other) : "Another task";
        throw new AccountJobFailedException(AccountErrorCodes.EmulatorBusy, "Device claim refused.", name);
      }
      claimed = true;

      if (job.InstanceIndex is int index && IsStopped(job.DeviceSerial, await _locator.ListAsync(ct).ConfigureAwait(false))) {
        context.SetState(AccountJobStates.StartingEmulator);
        if (await _locator.EnsureStartedAsync(index, job.DeviceSerial, ct).ConfigureAwait(false) is { } startError) {
          throw new AccountJobFailedException(AccountErrorCodes.EmulatorStartFailed, startError.Details);
        }
      }

      context.SetState(AccountJobStates.Checking);
      var deviceState = await shell.GetDeviceStateAsync(ct).ConfigureAwait(false);
      if (deviceState != "device") throw new AccountJobFailedException(AccountErrorCodes.EmulatorNotAvailable, "adb state: " + deviceState);
      var installed = await shell.GetInstalledPackageAsync(job.PackageName, ct).ConfigureAwait(false)
        ?? throw new AccountJobFailedException(AccountErrorCodes.GameNotInstalled, job.PackageName + " is not installed on " + job.DeviceSerial + ".");

      if (declaration.Paths.Any(p => p.Location == AccountDataLocations.Private)) {
        await EnsureRootAsync(context, ct).ConfigureAwait(false);
        context.PackageUid = await shell.GetPackageUidAsync(job.PackageName, ct).ConfigureAwait(false);
      }

      if (job.Kind == AccountJobKinds.Restore) {
        // R-012: the job checks the confirmations again on the running device.
        var current = await AccountFileCollector.CollectAsync(shell, declaration, ct).ConfigureAwait(false);
        if (current.Files.Count > 0) RequireConfirmation(context, AccountConfirmations.ReplaceAccount);
        if (backup!.GameVersionCode > installed.VersionCode) RequireConfirmation(context, AccountConfirmations.NewerVersion);
      }

      Directory.CreateDirectory(tempFolder);
      await runner.RunAsync(context, ct).ConfigureAwait(false);
      success = true;
    }
    catch (AccountJobFailedException ex) {
      Fail(context, ex.ErrorCode, ex.Details, ex.Values, ex.EndState);
    }
    catch (OperationCanceledException) when (handle.Cts.IsCancellationRequested || context.CancelRequested) {
      End(context, AccountJobStates.Cancelled, AccountErrorCodes.Cancelled, null, []);
    }
    catch (Exception ex) {
      JobCrashed(_logger, job.Id, ex);
      Fail(context, context.Job.Kind == AccountJobKinds.Restore ? AccountErrorCodes.RestoreUndoFailed : AccountErrorCodes.CopyFailed,
        ex.GetType().Name + ": " + ex.Message, [job.InstanceName], AccountJobStates.Failed);
    }

    try {
      await FinishAsync(context, success).ConfigureAwait(false);
    }
    catch (Exception ex) {
      JobCrashed(_logger, job.Id, ex);
    }
    finally {
      if (claimed) _claims.Release(job.DeviceSerial, claimId);
      if (!context.KeepTempFolder) TryDeleteFolder(tempFolder);
      handle.IsFinished = true;
      await WriteLogAsync(context.Job).ConfigureAwait(false);
    }
  }

  // FR-012: root is turned on only with the confirmation rootRestart, and only when GameBot can set it back.
  private async Task EnsureRootAsync(AccountJobContext context, CancellationToken ct) {
    var job = context.Job;
    var state = await _root.GetStateAsync(job.InstanceIndex, context.Shell, ct).ConfigureAwait(false);
    if (state.SuAvailable) return;
    if (!state.CanChange || job.InstanceIndex is not int index) {
      throw new AccountJobFailedException(AccountErrorCodes.RootNotAvailable,
        job.InstanceIndex is null ? "Only the device serial is known." : "Root mode: " + (state.RootMode?.ToString() ?? "unknown") + ".");
    }
    RequireConfirmation(context, AccountConfirmations.RootRestart);

    context.SetState(AccountJobStates.EnablingRoot);
    context.Update(j => j with { RootChanged = true });
    var error = await _root.EnableAsync(index, job.InstanceName, job.DeviceSerial, job.Id, ct).ConfigureAwait(false);
    if (error is not null) {
      if (error == AccountErrorCodes.RootChangeFailed) context.Update(j => j with { RootChanged = false });
      throw new AccountJobFailedException(error, "The root change of instance " + index.ToString(CultureInfo.InvariantCulture) + " failed.");
    }
  }

  private static void RequireConfirmation(AccountJobContext context, string confirmation) {
    if (!context.Job.Confirmations.Contains(confirmation, StringComparer.Ordinal)) {
      throw new AccountJobFailedException(AccountErrorCodes.ConfirmationRequired, "Missing confirmation: " + confirmation + ".");
    }
  }

  // Sets root back (also after a failure or a cancel), starts the game, and ends the job.
  private async Task FinishAsync(AccountJobContext context, bool success) {
    var job = context.Job;
    string? rootError = null;
    if (job.RootChanged && job.InstanceIndex is int index) {
      context.Update(j => j with { State = AccountJobStates.IsEnd(j.State) ? j.State : AccountJobStates.DisablingRoot, StateText = AccountJobStates.Text(AccountJobStates.DisablingRoot) });
      rootError = await _root.RestoreAsync(index, job.DeviceSerial, CancellationToken.None).ConfigureAwait(false);
      context.Update(j => j with { RootChanged = rootError is not null });
    }

    if (success) {
      var start = job.Kind == AccountJobKinds.Restore || context.Job.GameWasRunning;
      if (start) {
        context.SetState(AccountJobStates.StartingGame);
        try {
          using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
          await context.Shell.LaunchGameAsync(job.PackageName, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) {
          // The game start is not part of the result.
        }
      }
      End(context, AccountJobStates.Done, null, null, []);
    }

    if (rootError is not null) {
      // The work result stays. The message tells that root is still on.
      var info = AccountErrorCodes.Describe(rootError);
      context.Update(j => j with {
        State = AccountJobStates.IsEnd(j.State) ? j.State : AccountJobStates.Failed,
        ErrorCode = j.ErrorCode ?? rootError,
        UserMessage = j.ErrorCode is null ? info.UserMessage : j.UserMessage + " " + info.UserMessage,
        FixSteps = j.FixSteps.Concat(info.FixSteps).ToList(),
        EndedAtUtc = j.EndedAtUtc ?? _time.GetUtcNow()
      });
    }
  }

  private void Fail(AccountJobContext context, string code, string? details, IReadOnlyList<string> values, string endState) =>
    End(context, endState, code, details, values);

  private void End(AccountJobContext context, string state, string? code, string? details, IReadOnlyList<string> values) {
    var info = code is null ? null : AccountErrorCodes.Describe(code, values.ToArray());
    context.Update(j => j with {
      State = state,
      StateText = null,
      ErrorCode = code == AccountErrorCodes.Cancelled ? null : code,
      UserMessage = info?.UserMessage,
      FixSteps = info?.FixSteps ?? [],
      Actions = info?.Actions ?? [],
      Details = details,
      EndedAtUtc = _time.GetUtcNow()
    });
  }

  private async Task WriteLogAsync(AccountJob job) {
    try {
      await _log.UpsertAsync(new StandardLogEntry {
        Id = "account-" + job.Id,
        Kind = StandardLogKinds.AccountBackup,
        StartedAtUtc = job.CreatedAtUtc,
        EndedAtUtc = job.EndedAtUtc ?? _time.GetUtcNow(),
        Result = job.State == AccountJobStates.Done ? StandardLogResults.Success
          : job.State == AccountJobStates.Cancelled ? StandardLogResults.Cancelled : StandardLogResults.Failure,
        Message = BuildLogMessage(job)
      }).ConfigureAwait(false);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) {
      LogWriteFailed(_logger, job.Id, ex);
    }
  }

  /// <summary>Builds the log message of a job (R-013). It has no file contents and no SHA-256 values.</summary>
  internal static string BuildLogMessage(AccountJob job) {
    ArgumentNullException.ThrowIfNull(job);
    var what = job.Kind == AccountJobKinds.Backup ? "Backup" : "Restore";
    var direction = job.Kind == AccountJobKinds.Backup ? "from" : "to";
    var result = job.State + (job.ErrorCode is null ? string.Empty : ": " + job.ErrorCode);
    var text = $"{what} of {job.GameName} {direction} {job.InstanceName} ({job.DeviceSerial}), backup \"{job.BackupName ?? "-"}\": {result}";
    if (job.RootChanged) text += "; root access is still on";
    return text.Length <= 500 ? text : text[..500];
  }

  /// <summary>Writes one log entry for a change of a backup: rename, note, delete, or import (R-013, FR-008).</summary>
  internal async Task WriteChangeLogAsync(string action, AccountBackup? backup, string result, string? errorCode = null) {
    var now = _time.GetUtcNow();
    var text = $"{action} of backup \"{backup?.Name ?? "-"}\" ({backup?.GameName ?? "-"}, {backup?.SourceInstanceName ?? "-"}): {result}"
      + (errorCode is null ? string.Empty : ": " + errorCode);
    try {
      await _log.UpsertAsync(new StandardLogEntry {
        Id = "account-" + Guid.NewGuid().ToString("N"),
        Kind = StandardLogKinds.AccountBackup,
        StartedAtUtc = now,
        EndedAtUtc = now,
        Result = errorCode is null ? StandardLogResults.Success : StandardLogResults.Failure,
        Message = text.Length <= 500 ? text : text[..500]
      }).ConfigureAwait(false);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) {
      LogWriteFailed(_logger, action, ex);
    }
  }

  // ---------------------------------------------------------------- cancel

  public async Task<AccountResult<AccountJob>> CancelAsync(string id, CancellationToken ct) {
    var job = _jobs.Find(id);
    if (job is null) return Fail<AccountJob>(AccountApiError.FromCode(404, AccountErrorCodes.AccountJobNotFound));
    if (!AccountJobStates.IsActive(job.State) || !_handles.TryGetValue(id, out var handle) || handle.IsFinished) {
      return Fail<AccountJob>(AccountApiError.FromCode(409, AccountErrorCodes.AccountJobEnded));
    }

    if (handle.Context is { } context) {
      context.CancelRequested = true;
      // A job in writing, verifying, or undoing ends after the files are complete (data-model.md).
      if (!AccountJobStates.IsFileChange(context.Job.State)) await handle.Cts.CancelAsync().ConfigureAwait(false);
    }
    else {
      await handle.Cts.CancelAsync().ConfigureAwait(false);
    }
    if (handle.Task is { } task) {
      try { await task.WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false); }
      catch (TimeoutException) { }
    }
    return AccountResult<AccountJob>.Ok(_jobs.Find(id) ?? job);
  }

  /// <summary>Waits until all jobs end. For tests only.</summary>
  internal async Task WaitForAllJobsAsync() {
    foreach (var handle in _handles.Values) {
      if (handle.Task is { } task) await task.ConfigureAwait(false);
    }
  }

  // ---------------------------------------------------------------- helpers

  private async Task<AccountResult<TargetInfo>> ResolveTargetAsync(int? instanceIndex, string? deviceSerial, CancellationToken ct) {
    var list = await _locator.ListAsync(ct).ConfigureAwait(false);
    if (instanceIndex is int index) {
      if (!list.LdPlayerFound) return Fail<TargetInfo>(AccountApiError.FromCode(409, AccountErrorCodes.LdPlayerNotFound));
      var item = list.Items.FirstOrDefault(i => i.Index == index);
      if (item is null) {
        return Fail<TargetInfo>(AccountApiError.Plain(404, AccountErrorCodes.EmulatorInstanceNotFound,
          $"No emulator has the number {index.ToString(CultureInfo.InvariantCulture)}."));
      }
      return AccountResult<TargetInfo>.Ok(new TargetInfo(index, item.Name, item.DeviceSerial, item.State == EmulatorInstanceStates.Stopped));
    }

    var serial = deviceSerial!.Trim();
    var known = list.Items.FirstOrDefault(i => string.Equals(i.DeviceSerial, serial, StringComparison.OrdinalIgnoreCase));
    // U2: with only a serial, GameBot does not use the LDPlayer index and cannot change root.
    return AccountResult<TargetInfo>.Ok(new TargetInfo(null, known?.Name ?? serial, serial, false));
  }

  private static AccountApiError? ValidateTarget(int? instanceIndex, string? deviceSerial) {
    var hasIndex = instanceIndex is not null;
    var hasSerial = !string.IsNullOrWhiteSpace(deviceSerial);
    if (hasIndex == hasSerial) return Validation("Give instanceIndex or deviceSerial, not both and not none.");
    if (instanceIndex is < 0 or > 255) return Validation("instanceIndex must be 0 to 255.");
    return null;
  }

  private static AccountApiError? ValidateConfirmations(IReadOnlyList<string>? confirmations) =>
    confirmations is not null && confirmations.Any(c => !AccountConfirmations.IsValid(c))
      ? Validation("confirmations can have only rootRestart, replaceAccount, and newerVersion.")
      : null;

  private static bool IsStopped(string serial, EmulatorList list) =>
    list.Items.Any(i => string.Equals(i.DeviceSerial, serial, StringComparison.OrdinalIgnoreCase) && i.State == EmulatorInstanceStates.Stopped);

  private static AccountApiError Validation(string detail) => AccountApiError.Plain(400, AccountErrorCodes.ValidationError, detail);

  private static AccountResult<T> Fail<T>(AccountApiError error) where T : class => AccountResult<T>.Fail(error);

  private static AccountResult<PrecheckResult> Ok(PrecheckResult value) => AccountResult<PrecheckResult>.Ok(value);

  private static void TryDeleteFolder(string path) {
    try {
      if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
    }
    catch (IOException) { }
    catch (UnauthorizedAccessException) { }
  }

  public void Dispose() {
    if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
    foreach (var handle in _handles.Values) {
      handle.Cts.Cancel();
      handle.Cts.Dispose();
    }
  }

  private sealed record TargetInfo(int? Index, string Name, string Serial, bool Stopped);

  private sealed class JobHandle(AccountJob job) {
    public AccountJob Job { get; } = job;
    public CancellationTokenSource Cts { get; } = new();
    public AccountJobContext? Context { get; set; }
    public Task? Task { get; set; }
    private volatile bool _finished;
    public bool IsFinished { get => _finished; set => _finished = value; }
  }
}
