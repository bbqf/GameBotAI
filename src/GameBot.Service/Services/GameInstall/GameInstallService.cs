using System.Collections.Concurrent;
using System.Globalization;
using GameBot.Domain.Games;
using GameBot.Domain.Installs;
using GameBot.Domain.Logging;
using GameBot.Emulator.Adb;
using GameBot.Service.Services.EnsureGameRunning;
using GameBot.Service.Services.QueueExecution;

namespace GameBot.Service.Services.GameInstall;

/// <summary>Tells whether a sequence run or a step-through uses a device (feature 229 activity lease).</summary>
internal interface IDeviceActivityProbe {
  /// <summary>True when a session on the device has an open activity lease.</summary>
  bool HasActivity(string deviceSerial);
}

/// <summary>The options of the game install service.</summary>
internal sealed class GameInstallOptions {
  /// <summary>The data folder of the service.</summary>
  public required string StorageRoot { get; init; }

  /// <summary>False when the host is not Windows or <c>GAMEBOT_USE_ADB</c> is <c>false</c>.</summary>
  public bool IsSupported { get; init; }

  /// <summary>The temporary folder of the jobs: <c>&lt;data&gt;\installs\tmp</c>.</summary>
  public string TempRoot => Path.Combine(StorageRoot, "installs", "tmp");
}

/// <summary>
/// Starts and runs the install jobs (feature 230). One run has one job for each emulator. One background task for each
/// run starts the jobs one after another (research.md R-008a). Each job claims its device only when it starts (R-007).
/// </summary>
internal sealed class GameInstallService : IGameInstallService, IDisposable {
  /// <summary>The queue ID prefix of the device claim of an install.</summary>
  public const string ClaimPrefix = "install:";

  /// <summary>The name of the device claim of an install. The queue start refusal shows it.</summary>
  public const string ClaimName = "Game install";

  private const int MaxDevices = 10;
  private const string CancelledMessage = "You cancelled the install.";

  private static readonly Action<ILogger, string, Exception?> JobCrashed =
    LoggerMessage.Define<string>(LogLevel.Error, new EventId(23010, nameof(JobCrashed)), "Install job {JobId} stopped with an error.");

  private static readonly Action<ILogger, string, Exception?> LogWriteFailed =
    LoggerMessage.Define<string>(LogLevel.Warning, new EventId(23011, nameof(LogWriteFailed)), "GameBot cannot write the standard log entry of install job {JobId}.");

  private readonly IInstallJobStore _store;
  private readonly IInstalledGameStore _installed;
  private readonly IGameRepository _games;
  private readonly IInstallEmulatorLocator _locator;
  private readonly IDeviceInstallShellFactory _shells;
  private readonly IDeviceClaimRegistry _claims;
  private readonly Dictionary<string, IInstallSourceRunner> _runners;
  private readonly IStandardLogRepository _standardLog;
  private readonly GameInstallOptions _options;
  private readonly ILogger<GameInstallService> _logger;
  private readonly TimeProvider _time;
  private readonly IDeviceActivityProbe? _activity;
  private readonly ITrustedGameCertificateStore? _trusted;

  private readonly ConcurrentDictionary<string, RunHandle> _runs = new(StringComparer.Ordinal);
  private readonly ConcurrentDictionary<string, InstallJobContext> _contexts = new(StringComparer.Ordinal);
  private readonly object _startLock = new();

  public GameInstallService(
    IInstallJobStore store,
    IInstalledGameStore installed,
    IGameRepository games,
    IInstallEmulatorLocator locator,
    IDeviceInstallShellFactory shells,
    IDeviceClaimRegistry claims,
    IEnumerable<IInstallSourceRunner> runners,
    IStandardLogRepository standardLog,
    GameInstallOptions options,
    ILogger<GameInstallService> logger,
    TimeProvider? time = null,
    IDeviceActivityProbe? activity = null,
    ITrustedGameCertificateStore? trusted = null) {
    _store = store;
    _installed = installed;
    _games = games;
    _locator = locator;
    _shells = shells;
    _claims = claims;
    // The last runner of a source type wins, so a later registration (for example a test fake) replaces it.
    _runners = new Dictionary<string, IInstallSourceRunner>(StringComparer.Ordinal);
    foreach (var runner in runners ?? []) _runners[runner.SourceType] = runner;
    _standardLog = standardLog;
    _options = options;
    _logger = logger;
    _time = time ?? TimeProvider.System;
    _activity = activity;
    _trusted = trusted;
  }

  public bool IsSupported => _options.IsSupported;

  /// <summary>
  /// Changes the active jobs of the last service run to <c>interrupted</c> and deletes the old temporary folders
  /// (research.md R-003, R-008). The service setup calls it one time at start.
  /// </summary>
  public int InitializeAtStartup() {
    var changed = _store.MarkInterruptedAtStartup(_time.GetUtcNow());
    if (Directory.Exists(_options.TempRoot)) {
      foreach (var dir in Directory.EnumerateDirectories(_options.TempRoot)) TryDeleteFolder(dir);
    }
    return changed;
  }

  // ---------------------------------------------------------------- start

  public async Task<InstallResult<InstallRunView>> StartAsync(StartInstallRequest request, string? startedBy, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(request);
    var shape = ValidateShape(request);
    if (shape is not null) return InstallResult<InstallRunView>.Fail(shape);

    var game = await _games.GetAsync(request.GameId!, ct).ConfigureAwait(false);
    if (game is null) return InstallResult<InstallRunView>.Fail(InstallApiError.Plain(404, "game_not_found", "The game does not exist."));
    if (!AdbGameOperations.IsSafePackageName(game.PackageName)) {
      return InstallResult<InstallRunView>.Fail(InstallApiError.FromCode(409, InstallErrorCodes.GamePackageMissing));
    }

    if (!IsSupported) return InstallResult<InstallRunView>.Fail(NotSupported());

    if (!_runners.TryGetValue(request.SourceType!, out var runner)) return InstallResult<InstallRunView>.Fail(NotSupported());
    var sourceError = await runner.ValidateRequestAsync(request, ct).ConfigureAwait(false);
    if (sourceError is not null) return InstallResult<InstallRunView>.Fail(sourceError);

    // The devices of the run, in the order of the request.
    var targets = new List<(int? Index, string? Name, string Serial)>();
    var list = await _locator.ListAsync(ct).ConfigureAwait(false);
    if (request.InstanceIndexes is { Count: > 0 } indexes) {
      foreach (var index in indexes) {
        var item = list.Items.FirstOrDefault(i => i.Index == index);
        if (item is null) {
          return InstallResult<InstallRunView>.Fail(InstallApiError.Plain(404, "emulator_instance_not_found",
            $"No emulator has the number {index.ToString(CultureInfo.InvariantCulture)}."));
        }
        targets.Add((item.Index, item.Name, item.DeviceSerial));
      }
    }
    else {
      foreach (var raw in request.DeviceSerials!) {
        var serial = raw.Trim();
        var state = await _shells.Create(serial).GetDeviceStateAsync(ct).ConfigureAwait(false);
        if (state != "device") return InstallResult<InstallRunView>.Fail(InstallApiError.FromCode(409, InstallErrorCodes.EmulatorNotAvailable));
        var item = list.Items.FirstOrDefault(i => string.Equals(i.DeviceSerial, serial, StringComparison.OrdinalIgnoreCase));
        targets.Add((item?.Index, item?.Name, serial));
      }
    }

    var now = _time.GetUtcNow();
    var runId = Guid.NewGuid().ToString("N");
    var jobs = targets.Select((t, n) => new InstallJob {
      Id = Guid.NewGuid().ToString("N"),
      RunId = runId,
      Order = n + 1,
      GameId = game.Id,
      GameName = game.Name,
      PackageName = game.PackageName!,
      InstanceIndex = t.Index,
      InstanceName = t.Name,
      DeviceSerial = t.Serial,
      SourceType = request.SourceType!,
      FileNames = request.FileNames ?? [],
      SavedSourceId = request.SavedSourceId,
      TimeoutMinutes = request.TimeoutMinutes ?? 30,
      State = InstallStates.Queued,
      StartedBy = startedBy,
      CreatedAtUtc = now
    }).ToList();
    var run = new InstallRun {
      Id = runId,
      GameId = game.Id,
      SourceType = request.SourceType!,
      JobIds = jobs.Select(j => j.Id).ToList(),
      Summary = InstallRunSummary.From(jobs),
      CreatedAtUtc = now
    };

    RunHandle handle;
    lock (_startLock) {
      foreach (var (_, _, serial) in targets) {
        var active = FindActiveRun(serial);
        if (active is not null) {
          return InstallResult<InstallRunView>.Fail(InstallApiError.FromCode(409, InstallErrorCodes.InstallInProgress, active.RunId));
        }
      }
      foreach (var job in jobs) _store.SaveJob(job);
      _store.SaveRun(run);
      handle = new RunHandle(run, jobs);
      _runs[runId] = handle;
    }

    handle.RunTask = Task.Run(() => RunLoopAsync(handle), CancellationToken.None);
    return InstallResult<InstallRunView>.Ok(new InstallRunView(run, jobs));
  }

  private static InstallApiError? ValidateShape(StartInstallRequest r) {
    if (string.IsNullOrWhiteSpace(r.GameId)) return Validation("The field gameId is required.");
    if (!InstallSourceTypes.IsValid(r.SourceType)) return Validation("The field sourceType must be googlePlay, apkPure, local, or savedSource.");
    var hasIndexes = r.InstanceIndexes is not null;
    var hasSerials = r.DeviceSerials is not null;
    if (hasIndexes == hasSerials) return Validation("Give instanceIndexes or deviceSerials, not both and not none.");
    if (hasIndexes) {
      var values = r.InstanceIndexes!;
      if (values.Count is < 1 or > MaxDevices) return Validation("instanceIndexes must have 1 to 10 values.");
      if (values.Any(i => i is < 0 or > 255)) return Validation("Each instance index must be 0 to 255.");
      if (values.Distinct().Count() != values.Count) return Validation("instanceIndexes must have no duplicates.");
    }
    else {
      var values = r.DeviceSerials!;
      if (values.Count is < 1 or > MaxDevices) return Validation("deviceSerials must have 1 to 10 values.");
      if (values.Any(string.IsNullOrWhiteSpace)) return Validation("A device serial is empty.");
      if (values.Select(s => s.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != values.Count) return Validation("deviceSerials must have no duplicates.");
    }

    var isLocal = r.SourceType == InstallSourceTypes.Local;
    if (isLocal && (r.FileNames is null || r.FileNames.Count is < 1 or > 50)) return Validation("fileNames must have 1 to 50 names for the source type local.");
    if (!isLocal && r.FileNames is not null) return Validation("fileNames is permitted only for the source type local.");
    var isSaved = r.SourceType == InstallSourceTypes.SavedSource;
    if (isSaved && string.IsNullOrWhiteSpace(r.SavedSourceId)) return Validation("savedSourceId is required for the source type savedSource.");
    if (!isSaved && r.SavedSourceId is not null) return Validation("savedSourceId is permitted only for the source type savedSource.");
    var isPlay = r.SourceType == InstallSourceTypes.GooglePlay;
    if (r.TimeoutMinutes is not null && (!isPlay || r.TimeoutMinutes is < 1 or > 180)) {
      return Validation("timeoutMinutes is permitted only for googlePlay, with a value of 1 to 180.");
    }
    return null;
  }

  private static InstallApiError Validation(string detail) => InstallApiError.Plain(400, "validation_error", detail);

  private static InstallApiError NotSupported() => InstallApiError.FromCode(501, InstallErrorCodes.NotSupported);

  private RunHandle? FindActiveRun(string serial) =>
    _runs.Values.FirstOrDefault(h => !h.IsFinished && h.Jobs.Any(j => string.Equals(j.DeviceSerial, serial, StringComparison.OrdinalIgnoreCase)));

  // ---------------------------------------------------------------- run loop

  private async Task RunLoopAsync(RunHandle handle) {
    try {
      foreach (var queued in handle.Jobs) {
        var job = _store.GetJob(queued.Id) ?? queued;
        if (!InstallStates.IsActive(job.State)) continue;
        if (handle.Cts.IsCancellationRequested) {
          EndQueuedJob(job);
          continue;
        }
        await ExecuteJobAsync(handle, job).ConfigureAwait(false);
      }
    }
    finally {
      FinishRun(handle);
    }
  }

  private void EndQueuedJob(InstallJob job) {
    var ended = job with { State = InstallStates.Cancelled, StateText = null, UserMessage = CancelledMessage, EndedAtUtc = _time.GetUtcNow() };
    _store.SaveJob(ended);
    _ = WriteLogAsync(ended);
  }

  private async Task ExecuteJobAsync(RunHandle handle, InstallJob job) {
    var tempFolder = Path.Combine(_options.TempRoot, job.Id);
    var context = new InstallJobContext(job, _shells.Create(job.DeviceSerial), _store, handle.Shared, tempFolder, _time);
    using var jobCts = CancellationTokenSource.CreateLinkedTokenSource(handle.Cts.Token);
    handle.CurrentJobCts = jobCts;
    _contexts[job.Id] = context;
    var claimId = ClaimPrefix + job.Id;
    var claimed = false;
    try {
      // FR-004: the busy check runs when the job starts. A busy device fails only this job.
      if (_claims.TryGetHolder(job.DeviceSerial, out var holder)) {
        throw new InstallJobFailedException(InstallErrorCodes.EmulatorBusy, "Device claim: " + holder.QueueId, BusyName(holder));
      }
      if (_activity?.HasActivity(job.DeviceSerial) == true) {
        throw new InstallJobFailedException(InstallErrorCodes.EmulatorBusy, "Activity lease on the device.", "A sequence run or a step-through");
      }
      if (!_claims.TryClaim(job.DeviceSerial, claimId, ClaimName)) {
        var name = _claims.TryGetHolder(job.DeviceSerial, out var other) ? BusyName(other) : "Another task";
        throw new InstallJobFailedException(InstallErrorCodes.EmulatorBusy, "Device claim refused.", name);
      }
      claimed = true;

      var runner = _runners.TryGetValue(job.SourceType, out var r) ? r : null;
      if (runner is null) throw new InstallJobFailedException(InstallErrorCodes.NotSupported, "No runner for " + job.SourceType + ".");

      if (job.InstanceIndex is int index && IsStopped(job.DeviceSerial, await _locator.ListAsync(jobCts.Token).ConfigureAwait(false))) {
        context.SetState(InstallStates.StartingEmulator, "Starting the emulator…");
        var startError = await _locator.EnsureStartedAsync(index, job.DeviceSerial, jobCts.Token).ConfigureAwait(false);
        if (startError is { } e) throw new InstallJobFailedException(e.Code, e.Details);
      }

      context.SetState(InstallStates.Checking, "Checking the emulator…");
      var state = await context.Shell.GetDeviceStateAsync(jobCts.Token).ConfigureAwait(false);
      if (state != "device") throw new InstallJobFailedException(InstallErrorCodes.EmulatorNotAvailable, "adb state: " + state);

      Directory.CreateDirectory(tempFolder);
      await runner.RunAsync(context, jobCts.Token).ConfigureAwait(false);
      if (InstallStates.IsActive(context.Job.State)) {
        throw new InstallJobFailedException(InstallErrorCodes.InstallFailed, "The runner ended with no result.");
      }
    }
    catch (InstallJobFailedException ex) {
      context.Fail(ex.EndState, ex.ErrorCode, ex.Details, ex.Values);
    }
    catch (OperationCanceledException) when (jobCts.IsCancellationRequested) {
      context.Update(j => j with {
        State = InstallStates.Cancelled,
        StateText = null,
        UserMessage = CancelledMessage,
        DecisionDeadlineUtc = null,
        SignInDeadlineUtc = null,
        EndedAtUtc = _time.GetUtcNow()
      });
    }
    catch (Exception ex) {
      JobCrashed(_logger, job.Id, ex);
      context.Fail(InstallStates.Failed, InstallErrorCodes.InstallFailed, ex.GetType().Name + ": " + ex.Message, []);
    }
    finally {
      handle.CurrentJobCts = null;
      _contexts.TryRemove(job.Id, out _);
      if (claimed) _claims.Release(job.DeviceSerial, claimId);
      TryDeleteFolder(tempFolder);
      var final = context.Job;
      if (InstallStates.IsSuccess(final.State)) _installed.RecordSuccess(final);
      await WriteLogAsync(final).ConfigureAwait(false);
      UpdateRunSummary(handle);
    }
  }

  /// <summary>The name of a device claim for a busy message. The account backups (feature 231) use the same names.</summary>
  internal static string BusyName(DeviceClaim claim) =>
    claim.QueueId.StartsWith(ClaimPrefix, StringComparison.Ordinal) ? ClaimName
    : claim.QueueId.StartsWith(AccountBackups.AccountBackupService.ClaimPrefix, StringComparison.Ordinal) ? AccountBackups.AccountBackupService.ClaimName
    : claim.QueueId.StartsWith(Emulators.EmulatorUsage.ClaimPrefix, StringComparison.Ordinal) ? Emulators.EmulatorUsage.ClaimName
    : "Queue \"" + claim.QueueName + "\"";

  private static bool IsStopped(string serial, EmulatorList list) =>
    list.Items.Any(i => string.Equals(i.DeviceSerial, serial, StringComparison.OrdinalIgnoreCase) && i.State == EmulatorInstanceStates.Stopped);

  private void UpdateRunSummary(RunHandle handle) {
    var jobs = handle.Jobs.Select(j => _store.GetJob(j.Id) ?? j).ToList();
    lock (handle.Lock) {
      handle.Run = handle.Run with { Summary = InstallRunSummary.From(jobs) };
      _store.SaveRun(handle.Run);
    }
  }

  private void FinishRun(RunHandle handle) {
    var jobs = handle.Jobs.Select(j => _store.GetJob(j.Id) ?? j).ToList();
    lock (handle.Lock) {
      handle.Run = handle.Run with {
        State = handle.Cts.IsCancellationRequested ? InstallRunStates.Cancelled : InstallRunStates.Completed,
        Summary = InstallRunSummary.From(jobs),
        SharedFileFolder = handle.Shared.SharedFileFolder,
        SharedCertificateCheck = handle.Shared.SharedCertificateCheck,
        GamepackDecision = handle.Shared.GamepackDecision,
        RiskAcceptance = handle.Shared.RiskAcceptance,
        EndedAtUtc = _time.GetUtcNow()
      };
      _store.SaveRun(handle.Run);
      handle.IsFinished = true;
    }
    if (handle.Shared.SharedFileFolder is { } folder) TryDeleteFolder(folder);
  }

  private async Task WriteLogAsync(InstallJob job) {
    try {
      await _standardLog.UpsertAsync(new StandardLogEntry {
        Id = "install-" + job.Id,
        Kind = StandardLogKinds.Install,
        StartedAtUtc = job.CreatedAtUtc,
        EndedAtUtc = job.EndedAtUtc ?? _time.GetUtcNow(),
        Result = InstallStates.IsSuccess(job.State) ? StandardLogResults.Success
          : job.State == InstallStates.Cancelled ? StandardLogResults.Cancelled : StandardLogResults.Failure,
        Message = BuildLogMessage(job)
      }).ConfigureAwait(false);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) {
      LogWriteFailed(_logger, job.Id, ex);
    }
  }

  /// <summary>Builds the message of the standard log entry of a job (data-model.md, FR-008).</summary>
  internal static string BuildLogMessage(InstallJob job) {
    ArgumentNullException.ThrowIfNull(job);
    var result = InstallStates.IsSuccess(job.State)
      ? (job.State == InstallStates.AlreadyCurrent ? "already up to date " : "installed ") + (job.InstalledVersionName ?? job.InstalledVersionCode?.ToString(CultureInfo.InvariantCulture) ?? "?")
      : job.State + (job.ErrorCode is null ? string.Empty : ": " + job.ErrorCode);
    var text = $"{job.GameName} on {job.DeviceSerial} ({job.SourceType}): {result}";
    if (job.RiskAcceptance is { } risk) {
      text += $"; risk accepted by {risk.AcceptedBy ?? "(no user)"}, check {risk.CheckResult}, file {risk.FileSha256}, trusted [{string.Join(", ", risk.TrustedSha256)}]";
    }
    return text.Length <= 500 ? text : text[..500];
  }

  // ---------------------------------------------------------------- read

  public InstallJob? Get(string id) => _store.GetJob(id);

  public IReadOnlyList<InstallJob> List(int limit, string? deviceSerial, string? gameId, string? runId) =>
    _store.ListJobs(limit, deviceSerial, gameId, runId);

  public InstallRunView? GetRun(string runId) {
    var run = _runs.TryGetValue(runId, out var handle) ? handle.Run : _store.GetRun(runId);
    if (run is null) return null;
    var jobs = run.JobIds.Select(_store.GetJob).OfType<InstallJob>().OrderBy(j => j.Order).ToList();
    return new InstallRunView(run, jobs);
  }

  public Task<EmulatorList> ListEmulatorsAsync(CancellationToken ct) => _locator.ListAsync(ct);

  public async Task<InstallResult<InstallStatus>> GetStatusAsync(string? gameId, int? instanceIndex, string? deviceSerial, CancellationToken ct) {
    if (string.IsNullOrWhiteSpace(gameId) || (instanceIndex is null == string.IsNullOrWhiteSpace(deviceSerial))) {
      return InstallResult<InstallStatus>.Fail(Validation("Give gameId and one of instanceIndex or deviceSerial."));
    }
    var game = await _games.GetAsync(gameId, ct).ConfigureAwait(false);
    if (game is null) return InstallResult<InstallStatus>.Fail(InstallApiError.Plain(404, "game_not_found", "The game does not exist."));
    if (!AdbGameOperations.IsSafePackageName(game.PackageName)) return InstallResult<InstallStatus>.Fail(InstallApiError.FromCode(409, InstallErrorCodes.GamePackageMissing));
    if (!IsSupported) return InstallResult<InstallStatus>.Fail(NotSupported());

    var pkg = game.PackageName!;
    var list = await _locator.ListAsync(ct).ConfigureAwait(false);
    EmulatorInstance? item;
    string serial;
    if (instanceIndex is int index) {
      item = list.Items.FirstOrDefault(i => i.Index == index);
      if (item is null) {
        return InstallResult<InstallStatus>.Fail(InstallApiError.Plain(404, "emulator_instance_not_found",
          $"No emulator has the number {index.ToString(CultureInfo.InvariantCulture)}."));
      }
      serial = item.DeviceSerial;
    }
    else {
      serial = deviceSerial!.Trim();
      item = list.Items.FirstOrDefault(i => string.Equals(i.DeviceSerial, serial, StringComparison.OrdinalIgnoreCase));
    }

    var record = _installed.Find(serial, pkg);
    var active = FindActiveRun(serial);
    var activeJob = active?.Jobs.Select(j => _store.GetJob(j.Id) ?? j)
      .FirstOrDefault(j => string.Equals(j.DeviceSerial, serial, StringComparison.OrdinalIgnoreCase) && InstallStates.IsActive(j.State));
    var status = new InstallStatus {
      GameId = game.Id,
      InstanceIndex = item?.Index,
      InstanceName = item?.Name,
      DeviceSerial = serial,
      DeviceState = "stopped",
      InstallSource = record?.SourceType ?? "unknown",
      InstalledAtUtc = record?.InstalledAtUtc,
      HasTrustedCertificate = _trusted?.List(pkg).Any(c => c.IsTrusted) == true,
      ActiveJobId = activeJob?.Id,
      ActiveRunId = active?.RunId
    };
    if (item?.State == EmulatorInstanceStates.Stopped) return InstallResult<InstallStatus>.Ok(status);

    var shell = _shells.Create(serial);
    var state = await shell.GetDeviceStateAsync(ct).ConfigureAwait(false);
    if (state != "device") return InstallResult<InstallStatus>.Fail(InstallApiError.FromCode(409, InstallErrorCodes.EmulatorNotAvailable));
    var package = await shell.GetInstalledPackageAsync(pkg, ct).ConfigureAwait(false);
    var hasPlay = await shell.HasPlayStoreAsync(ct).ConfigureAwait(false);
    var hasAccount = hasPlay && await shell.HasGoogleAccountAsync(ct).ConfigureAwait(false);
    return InstallResult<InstallStatus>.Ok(status with {
      DeviceState = state,
      Installed = package is not null,
      InstalledVersionName = package?.VersionName,
      InstalledVersionCode = package?.VersionCode,
      HasPlayStore = hasPlay,
      HasGoogleAccount = hasAccount
    });
  }

  public async Task<InstallResult<byte[]>> GetScreenAsync(string id, CancellationToken ct) {
    var job = _store.GetJob(id);
    if (job is null) return InstallResult<byte[]>.Fail(InstallApiError.Plain(404, "install_not_found", "The install does not exist."));
    if (!InstallStates.IsActive(job.State)) return InstallResult<byte[]>.Fail(InstallApiError.Plain(409, "install_not_active", "The install has ended."));
    var png = await _shells.Create(job.DeviceSerial).GetScreenshotPngAsync(ct).ConfigureAwait(false);
    return png is null
      ? InstallResult<byte[]>.Fail(InstallApiError.Plain(503, "screen_unavailable", "GameBot cannot get a picture of the emulator now."))
      : InstallResult<byte[]>.Ok(png);
  }

  // ---------------------------------------------------------------- change

  public async Task<InstallResult<InstallJob>> CancelAsync(string id, CancellationToken ct) {
    var job = _store.GetJob(id);
    if (job is null) return InstallResult<InstallJob>.Fail(InstallApiError.Plain(404, "install_not_found", "The install does not exist."));
    if (!InstallStates.IsActive(job.State)) return InstallResult<InstallJob>.Fail(InstallApiError.Plain(409, "install_not_active", "The install has ended."));

    if (_runs.TryGetValue(job.RunId, out var handle)) {
      if (_contexts.ContainsKey(job.Id) && handle.CurrentJobCts is { } jobCts) {
        await jobCts.CancelAsync().ConfigureAwait(false);
        await WaitUntilEndedAsync(id, ct).ConfigureAwait(false);
      }
      else if (job.State == InstallStates.Queued) {
        lock (handle.Lock) {
          var current = _store.GetJob(id);
          if (current is not null && current.State == InstallStates.Queued) EndQueuedJob(current);
        }
      }
    }
    else {
      // A job with no run handle cannot run. Close it.
      EndQueuedJob(job);
    }
    return InstallResult<InstallJob>.Ok(_store.GetJob(id) ?? job);
  }

  public async Task<InstallResult<InstallRunView>> CancelRunAsync(string runId, CancellationToken ct) {
    if (!_runs.TryGetValue(runId, out var handle)) {
      var stored = _store.GetRun(runId);
      return stored is null
        ? InstallResult<InstallRunView>.Fail(InstallApiError.Plain(404, "install_run_not_found", "The install run does not exist."))
        : InstallResult<InstallRunView>.Fail(InstallApiError.Plain(409, "install_run_not_active", "The install run has ended."));
    }
    if (handle.IsFinished) {
      return InstallResult<InstallRunView>.Fail(InstallApiError.Plain(409, "install_run_not_active", "The install run has ended."));
    }
    await handle.Cts.CancelAsync().ConfigureAwait(false);
    if (handle.RunTask is { } task) {
      try { await task.WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false); }
      catch (TimeoutException) { }
    }
    return InstallResult<InstallRunView>.Ok(GetRun(runId)!);
  }

  // Waits a short time, so that the answer of a cancel shows the end state.
  private async Task WaitUntilEndedAsync(string id, CancellationToken ct) {
    for (var i = 0; i < 50 && _contexts.ContainsKey(id); i++) {
      await Task.Delay(TimeSpan.FromMilliseconds(100), _time, ct).ConfigureAwait(false);
    }
  }

  public Task<InstallResult<InstallJob>> AcceptRiskAsync(string id, string? acceptedBy, CancellationToken ct) =>
    Task.FromResult(CompleteDecision(id, InstallStates.AwaitingRiskDecision, new InstallDecision(true, acceptedBy)));

  public Task<InstallResult<InstallJob>> AnswerGamepackOfferAsync(string id, bool getGamepack, string? answeredBy, CancellationToken ct) =>
    Task.FromResult(CompleteDecision(id, InstallStates.AwaitingGamepackDecision, new InstallDecision(getGamepack, answeredBy)));

  private InstallResult<InstallJob> CompleteDecision(string id, string state, InstallDecision decision) {
    var job = _store.GetJob(id);
    if (job is null) return InstallResult<InstallJob>.Fail(InstallApiError.Plain(404, "install_not_found", "The install does not exist."));
    if (!_contexts.TryGetValue(id, out var context) || !context.TryCompleteDecision(state, decision)) {
      return InstallResult<InstallJob>.Fail(InstallApiError.Plain(409, "install_not_awaiting_decision", "The install does not wait for this decision."));
    }
    return InstallResult<InstallJob>.Ok(context.Job);
  }

  /// <summary>Waits until all runs end. For tests only.</summary>
  internal async Task WaitForAllRunsAsync() {
    foreach (var handle in _runs.Values) {
      if (handle.RunTask is { } task) await task.ConfigureAwait(false);
    }
  }

  public void Dispose() {
    // Two DI entries give this object, so the container can call Dispose two times.
    if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
    foreach (var handle in _runs.Values) {
      handle.Cts.Cancel();
      handle.Cts.Dispose();
    }
  }

  private int _disposed;

  private static void TryDeleteFolder(string path) {
    try {
      if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
    }
    catch (IOException) { }
    catch (UnauthorizedAccessException) { }
  }

  private sealed class RunHandle {
    public RunHandle(InstallRun run, IReadOnlyList<InstallJob> jobs) {
      Run = run;
      Jobs = jobs;
    }

    public object Lock { get; } = new();
    public InstallRun Run { get; set; }
    public string RunId => Run.Id;
    public IReadOnlyList<InstallJob> Jobs { get; }
    public CancellationTokenSource Cts { get; } = new();
    public InstallRunShared Shared { get; } = new();
    private volatile bool _finished;
    public bool IsFinished { get => _finished; set => _finished = value; }
    public CancellationTokenSource? CurrentJobCts { get; set; }
    public Task? RunTask { get; set; }
  }
}
