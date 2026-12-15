using System.Globalization;
using GameBot.Domain.AccountBackups;
using GameBot.Domain.Emulators;
using GameBot.Domain.Games;
using GameBot.Domain.Queues;
using GameBot.Emulator.Management;
using GameBot.Service.Services.AccountBackups;
using GameBot.Service.Services.GameInstall;

namespace GameBot.Service.Services.Emulators;

/// <summary>Runs one emulator job: create, copy, delete with backup, or apply the recommended settings (research.md R-006, R-010).</summary>
internal sealed class EmulatorJobRunners {
  private readonly IEmulatorProviderRegistry _registry;
  private readonly IEmulatorJobStore _jobs;
  private readonly IRecommendedSettingsStore _recommended;
  private readonly EmulatorUsage _usage;
  private readonly EmulatorSettingsApplier _applier;
  private readonly IInstallEmulatorLocator _locator;
  private readonly IAccountBackupService _backups;
  private readonly IAccountDataDeclarationStore _declarations;
  private readonly IGameRepository _games;
  private readonly TimeProvider _time;
  private readonly TimeSpan _poll;

  public EmulatorJobRunners(
    IEmulatorProviderRegistry registry,
    IEmulatorJobStore jobs,
    IRecommendedSettingsStore recommended,
    EmulatorUsage usage,
    EmulatorSettingsApplier applier,
    IInstallEmulatorLocator locator,
    IAccountBackupService backups,
    IAccountDataDeclarationStore declarations,
    IGameRepository games,
    TimeProvider? time = null,
    TimeSpan? poll = null) {
    _registry = registry;
    _jobs = jobs;
    _recommended = recommended;
    _usage = usage;
    _applier = applier;
    _locator = locator;
    _backups = backups;
    _declarations = declarations;
    _games = games;
    _time = time ?? TimeProvider.System;
    _poll = poll ?? TimeSpan.FromSeconds(1);
  }

  /// <summary>Runs a job to its end. The method does not throw, except for a cancel.</summary>
  /// <param name="job">A stored job in the state waiting.</param>
  /// <param name="ct">Cancels the work. A cancel leaves the job in the state running.</param>
  /// <returns>The job in an end state.</returns>
  public async Task<EmulatorJob> RunAsync(EmulatorJob job, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(job);
    var context = new Context(this, job with { State = EmulatorJobStates.Running, StartedAtUtc = _time.GetUtcNow() });
    _jobs.Save(context.Job);
    EmulatorApiError? error;
    try {
      var provider = _registry.Find(job.TypeId);
      if (provider is null || !provider.IsAvailable) {
        error = EmulatorApiError.FromCode(provider is null ? EmulatorErrorCodes.TypeNotFound : EmulatorErrorCodes.NotAvailable);
      }
      else {
        error = job.Kind switch {
          EmulatorJobKinds.Create => await CreateAsync(context, provider, copy: false, ct).ConfigureAwait(false),
          EmulatorJobKinds.Copy => await CreateAsync(context, provider, copy: true, ct).ConfigureAwait(false),
          EmulatorJobKinds.Delete => await DeleteAsync(context, provider, ct).ConfigureAwait(false),
          EmulatorJobKinds.ApplyRecommended => await ApplyAsync(context, provider, ct).ConfigureAwait(false),
          _ => EmulatorApiError.Plain(500, EmulatorErrorCodes.CommandFailed, "The job kind is not known.")
        };
      }
    }
    catch (OperationCanceledException) {
      throw;
    }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) {
      error = EmulatorApiError.FromCode(EmulatorErrorCodes.CommandFailed);
    }

    var state = error is null ? EmulatorJobStates.Done
      : job.Kind == EmulatorJobKinds.ApplyRecommended && error.Code == EmulatorErrorCodes.Busy ? EmulatorJobStates.Skipped
      : EmulatorJobStates.Failed;
    var final = context.Job with {
      State = state,
      Step = null,
      ErrorCode = error?.Code,
      ErrorText = error?.Detail,
      EndedAtUtc = _time.GetUtcNow()
    };
    _jobs.Save(final);
    return final;
  }

  // ---------------------------------------------------------------- create and copy

  private async Task<EmulatorApiError?> CreateAsync(Context context, IEmulatorProvider provider, bool copy, CancellationToken ct) {
    var job = context.Job;
    var name = job.InstanceName;
    var caps = provider.Capabilities;
    var sourceSerial = copy && job.SourceIndex is int s ? provider.SerialOf(s) : null;
    var claimed = false;
    try {
      if (job.InstanceIndex is null) {
        if (copy) {
          var source = job.SourceIndex ?? -1;
          var state = await provider.GetRunStateAsync(EmulatorInstanceRef.ByIndex(provider.TypeId, source), ct).ConfigureAwait(false);
          if (state == EmulatorRunState.NotFound) return EmulatorApiError.FromCode(EmulatorErrorCodes.InstanceNotFound);
          if (state == EmulatorRunState.Running) return EmulatorApiError.FromCode(EmulatorErrorCodes.SourceRunning, SourceName(job));
          var busy = _usage.BusyBy(sourceSerial!, job.Id);
          if (busy is not null) return EmulatorSettingsApplier.BusyError(busy, SourceName(job));
          claimed = _usage.TryClaim(sourceSerial!, job.Id);
          if (!claimed) return EmulatorSettingsApplier.BusyError(_usage.BusyBy(sourceSerial!) ?? EmulatorUsage.ClaimName, SourceName(job));
        }

        context.Update(j => j with { Step = copy ? "copy" : "create" });
        var made = copy
          ? await provider.CopyAsync(name, job.SourceIndex!.Value, ct).ConfigureAwait(false)
          : await provider.CreateAsync(name, ct).ConfigureAwait(false);
        if (made.Index is not int index) return EmulatorApiError.FromCode(made.ErrorCode ?? EmulatorErrorCodes.CommandFailed, name);
        context.Update(j => j with { InstanceIndex = index });
      }

      var newIndex = context.Job.InstanceIndex!.Value;
      if (copy && caps.HasFlag(EmulatorCapabilities.NewIdentity)) {
        context.Update(j => j with { Step = "identity" });
        var identity = await provider.NewIdentityAsync(newIndex, ct).ConfigureAwait(false);
        if (!identity.Success) return EmulatorApiError.FromCode(identity.ErrorCode ?? EmulatorErrorCodes.CommandFailed, name);
      }

      if (job.ApplyRecommended && caps.HasFlag(EmulatorCapabilities.WriteSettings)) {
        context.Update(j => j with { Step = "settings" });
        var change = ForCapabilities(_recommended.Read(provider.TypeId), caps);
        var write = await provider.WriteSettingsAsync(newIndex, change, ct).ConfigureAwait(false);
        if (!write.Success) {
          return write.ErrorCode == EmulatorErrorCodes.SettingsNotApplied
            ? EmulatorApiError.FromCode(EmulatorErrorCodes.SettingsNotApplied, write.Detail ?? string.Empty)
            : EmulatorApiError.FromCode(write.ErrorCode ?? EmulatorErrorCodes.CommandFailed, name);
        }
      }
      return null;
    }
    finally {
      if (claimed) _usage.Release(sourceSerial!, job.Id);
    }
  }

  private static string SourceName(EmulatorJob job) => "the source emulator" + (job.SourceIndex is int i ? " " + i.ToString(CultureInfo.InvariantCulture) : string.Empty);

  // ---------------------------------------------------------------- delete

  private async Task<EmulatorApiError?> DeleteAsync(Context context, IEmulatorProvider provider, CancellationToken ct) {
    var job = context.Job;
    if (job.InstanceIndex is not int index) return EmulatorApiError.FromCode(EmulatorErrorCodes.InstanceNotFound);
    var instance = EmulatorInstanceRef.ByIndex(provider.TypeId, index);
    var info = (await provider.ListInstancesAsync(ct).ConfigureAwait(false)).FirstOrDefault(i => i.Ref.Index == index);
    if (info is null) return EmulatorApiError.FromCode(EmulatorErrorCodes.InstanceNotFound);
    var name = info.Ref.Name ?? job.InstanceName;
    var serial = provider.SerialOf(index);

    var queues = await _usage.QueuesUsingAsync(provider, index, name).ConfigureAwait(false);
    if (queues.Count > 0) return EmulatorManagementService.UsedByQueuesError(name, queues);

    if (job.SkipBackup) {
      context.Update(j => j with { BackupResult = EmulatorBackupResults.Skipped });
    }
    else {
      context.Update(j => j with { Step = "backup" });
      var backupError = await BackupAsync(context, provider, index, name, info.State == EmulatorRunState.Running, serial, ct).ConfigureAwait(false);
      if (backupError is not null) {
        context.Update(j => j with { BackupResult = EmulatorBackupResults.Failed });
        return backupError;
      }
    }

    // The claim is taken after the backup, so the backup job does not find the instance busy (research.md R-010).
    var busy = _usage.BusyBy(serial, job.Id);
    if (busy is not null) return EmulatorSettingsApplier.BusyError(busy, name);
    if (!_usage.TryClaim(serial, job.Id)) return EmulatorSettingsApplier.BusyError(_usage.BusyBy(serial) ?? EmulatorUsage.ClaimName, name);
    try {
      context.Update(j => j with { Step = "stop" });
      if (!await provider.StopAsync(instance, ct).ConfigureAwait(false)) return EmulatorApiError.FromCode(EmulatorErrorCodes.StopFailed, name);
      context.Update(j => j with { Step = "remove" });
      var removed = await provider.DeleteAsync(index, ct).ConfigureAwait(false);
      return removed.Success ? null : EmulatorApiError.FromCode(removed.ErrorCode ?? EmulatorErrorCodes.CommandFailed, name);
    }
    finally {
      _usage.Release(serial, job.Id);
    }
  }

  private async Task<EmulatorApiError?> BackupAsync(Context context, IEmulatorProvider provider, int index, string name, bool running, string serial, CancellationToken ct) {
    var candidates = new List<GameArtifact>();
    foreach (var game in await _games.ListAsync(ct).ConfigureAwait(false)) {
      if (!string.IsNullOrWhiteSpace(game.PackageName) && _declarations.GetEffective(game.PackageName) is not null) candidates.Add(game);
    }
    if (candidates.Count == 0) {
      context.Update(j => j with { BackupResult = EmulatorBackupResults.NoGame });
      return null;
    }

    if (!running) {
      var started = await _locator.EnsureStartedAsync(index, serial, ct).ConfigureAwait(false);
      if (started is not null) return BackupFailed(EmulatorApiError.FromCode(EmulatorErrorCodes.StartFailed, name).Detail);
    }

    var stamp = _time.GetLocalNow().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    var backupName = $"Before delete {name} {stamp}";
    var ids = new List<string>();
    foreach (var game in candidates) {
      var precheck = await _backups.PrecheckAsync(new PrecheckRequest { Kind = AccountJobKinds.Backup, GameId = game.Id, InstanceIndex = index }, ct).ConfigureAwait(false);
      if (precheck.Error is not null) return BackupFailed(precheck.Error.Detail);
      var check = precheck.Value!;
      if (check.BlockingError == AccountErrorCodes.GameNotInstalled || check.GameInstalled == false) continue;
      if (check.BlockingError is not null) return BackupFailed(AccountErrorCodes.Describe(check.BlockingError).UserMessage);

      var started = await _backups.StartBackupAsync(new StartBackupRequest {
        GameId = game.Id,
        InstanceIndex = index,
        Name = backupName,
        Confirmations = [AccountConfirmations.RootRestart]
      }, context.Job.RequestedBy, ct).ConfigureAwait(false);
      if (started.Error is not null) return BackupFailed(started.Error.Detail);

      var finished = await WaitAsync(started.Value!.Id, ct).ConfigureAwait(false);
      if (finished is not { State: AccountJobStates.Done }) return BackupFailed(finished?.UserMessage ?? "The account job did not end well.");
      if (finished.BackupId is not null) ids.Add(finished.BackupId);
    }

    context.Update(j => j with {
      BackupIds = ids,
      BackupResult = ids.Count > 0 ? EmulatorBackupResults.Made : EmulatorBackupResults.NoGame
    });
    return null;
  }

  private static EmulatorApiError BackupFailed(string reason) => EmulatorApiError.FromCode(EmulatorErrorCodes.BackupFailed, reason);

  private async Task<AccountJob?> WaitAsync(string jobId, CancellationToken ct) {
    while (true) {
      var job = _backups.FindJob(jobId);
      if (job is null || AccountJobStates.IsEnd(job.State)) return job;
      await Task.Delay(_poll, _time, ct).ConfigureAwait(false);
    }
  }

  // ---------------------------------------------------------------- apply recommended

  private async Task<EmulatorApiError?> ApplyAsync(Context context, IEmulatorProvider provider, CancellationToken ct) {
    var job = context.Job;
    if (job.InstanceIndex is not int index) return EmulatorApiError.FromCode(EmulatorErrorCodes.InstanceNotFound);
    var info = (await provider.ListInstancesAsync(ct).ConfigureAwait(false)).FirstOrDefault(i => i.Ref.Index == index);
    if (info is null) return EmulatorApiError.FromCode(EmulatorErrorCodes.InstanceNotFound);
    context.Update(j => j with { Step = "settings" });
    var change = ForCapabilities(_recommended.Read(provider.TypeId), provider.Capabilities);
    var error = await _applier.ApplyAsync(provider, index, info.Ref.Name ?? job.InstanceName, change, job.ConfirmRestart, job.Id, job.Id, "Apply recommended settings", false, ct).ConfigureAwait(false);
    return error is { Code: EmulatorErrorCodes.RestartRequired }
      ? EmulatorApiError.FromCode(EmulatorErrorCodes.ConfirmationRequired)
      : error;
  }

  /// <summary>Removes the values that the type does not support from a settings set.</summary>
  internal static EmulatorSettings ForCapabilities(EmulatorSettings settings, EmulatorCapabilities caps) => settings with {
    FrameRate = caps.HasFlag(EmulatorCapabilities.FrameRate) ? settings.FrameRate : null,
    Root = caps.HasFlag(EmulatorCapabilities.Root) ? settings.Root : null,
    GlobalFrameRate = null
  };

  private sealed class Context(EmulatorJobRunners owner, EmulatorJob job) {
    public EmulatorJob Job { get; private set; } = job;

    public void Update(Func<EmulatorJob, EmulatorJob> change) {
      Job = change(Job);
      owner._jobs.Save(Job);
    }
  }
}
