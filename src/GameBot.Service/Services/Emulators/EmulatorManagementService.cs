using System.Globalization;
using GameBot.Domain.AccountBackups;
using GameBot.Domain.Emulators;
using GameBot.Domain.Queues;
using GameBot.Emulator.Management;

namespace GameBot.Service.Services.Emulators;

/// <summary>The default <see cref="IEmulatorManagementService"/> (feature 234).</summary>
internal sealed class EmulatorManagementService : IEmulatorManagementService {
  private readonly IEmulatorProviderRegistry _registry;
  private readonly EmulatorUsage _usage;
  private readonly IRecommendedSettingsStore _recommended;
  private readonly IEmulatorJobStore _jobs;
  private readonly IRootChangeStore _rootChanges;
  private readonly EmulatorSettingsApplier _applier;
  private readonly IEmulatorJobQueue _queue;
  private readonly IQueueRepository _queues;
  private readonly EmulatorChangeLog _log;
  private readonly GameInstall.IInstallEmulatorLocator _locator;
  private readonly TimeProvider _time;

  public EmulatorManagementService(
    IEmulatorProviderRegistry registry,
    EmulatorUsage usage,
    IRecommendedSettingsStore recommended,
    IEmulatorJobStore jobs,
    IRootChangeStore rootChanges,
    EmulatorSettingsApplier applier,
    IEmulatorJobQueue queue,
    IQueueRepository queues,
    EmulatorChangeLog log,
    GameInstall.IInstallEmulatorLocator locator,
    TimeProvider? time = null) {
    _registry = registry;
    _usage = usage;
    _recommended = recommended;
    _jobs = jobs;
    _rootChanges = rootChanges;
    _applier = applier;
    _queue = queue;
    _queues = queues;
    _log = log;
    _locator = locator;
    _time = time ?? TimeProvider.System;
  }

  // ---------------------------------------------------------------- read

  public async Task<EmulatorListResult> ListAsync(CancellationToken ct) {
    var queues = await _queues.ListAsync().ConfigureAwait(false);
    var jobs = _jobs.List(FileEmulatorJobStore.MaxJobs).Where(j => !j.Dismissed).ToList();
    var rows = new List<EmulatorRow>();
    foreach (var provider in _registry.All.Where(p => p.IsAvailable)) {
      var infos = await provider.ListInstancesAsync(ct).ConfigureAwait(false);
      rows.AddRange(infos.Where(i => i.Ref.Index is not null).Select(i => BuildRow(provider, i, queues, jobs)));
    }

    // A job that has no instance (yet) gets its own row.
    foreach (var job in jobs.Where(j => j.InstanceIndex is null && (EmulatorJobStates.IsActive(j.State) || j.State == EmulatorJobStates.Failed))) {
      var provider = _registry.Find(job.TypeId);
      rows.Add(new EmulatorRow {
        TypeId = job.TypeId,
        TypeName = provider?.DisplayName ?? job.TypeId,
        Name = job.InstanceName,
        State = RowState(job) ?? EmulatorRowStates.Failed,
        LastJob = job
      });
    }

    var real = rows.Where(r => r.Index is not null && r.State is EmulatorRowStates.Running or EmulatorRowStates.Stopped).ToList();
    return new EmulatorListResult(
      _registry.All.Any(p => p.IsAvailable),
      rows,
      real.Count(r => r.Differences.Count == 0),
      real.Count(r => r.Differences.Count > 0));
  }

  public async Task<EmulatorResult<EmulatorRow>> GetAsync(string key, CancellationToken ct) {
    var resolved = await ResolveAsync(key, ct).ConfigureAwait(false);
    if (resolved.Error is not null) return EmulatorResult<EmulatorRow>.Fail(resolved.Error);
    return EmulatorResult<EmulatorRow>.Ok(await RowAsync(resolved.Value!, ct).ConfigureAwait(false));
  }

  public async Task<EmulatorTypesResult> ListTypesAsync(CancellationToken ct) {
    var items = new List<EmulatorTypeInfo>();
    foreach (var provider in _registry.All) {
      var version = provider.IsAvailable ? await provider.GetVersionAsync(ct).ConfigureAwait(false) : null;
      var caps = Enum.GetValues<EmulatorCapabilities>()
        .Where(c => c != EmulatorCapabilities.None && provider.Capabilities.HasFlag(c))
        .Select(c => char.ToLowerInvariant(c.ToString()[0]) + c.ToString()[1..])
        .ToList();
      items.Add(new EmulatorTypeInfo(provider.TypeId, provider.DisplayName, provider.IsAvailable, version, caps, provider.Limits));
    }
    return new EmulatorTypesResult(items, Environment.ProcessorCount, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024 * 1024));
  }

  // ---------------------------------------------------------------- settings

  public async Task<EmulatorResult<EmulatorRow>> ChangeSettingsAsync(string key, EmulatorSettings? change, bool confirmRestart, CancellationToken ct) {
    var resolved = await ResolveAsync(key, ct).ConfigureAwait(false);
    if (resolved.Error is not null) return EmulatorResult<EmulatorRow>.Fail(resolved.Error);
    var target = resolved.Value!;
    if (change is null || change.IsUnknown) return EmulatorResult<EmulatorRow>.Fail(EmulatorApiError.Plain(400, EmulatorErrorCodes.ValidationError, "The request has no settings."));
    var error = await _applier.ApplyAsync(target.Provider, target.Index, target.Name, change, confirmRestart, "request-" + Guid.NewGuid().ToString("N"), null, "Settings change", true, ct).ConfigureAwait(false);
    if (error is not null) return EmulatorResult<EmulatorRow>.Fail(error);
    return EmulatorResult<EmulatorRow>.Ok(await RowAsync(target, ct).ConfigureAwait(false));
  }

  public EmulatorResult<RecommendedSettingsResult> GetRecommended(string? typeId) {
    var provider = _registry.Find(string.IsNullOrWhiteSpace(typeId) ? LdPlayerTypeId : typeId);
    if (provider is null) return EmulatorResult<RecommendedSettingsResult>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.TypeNotFound));
    return EmulatorResult<RecommendedSettingsResult>.Ok(new RecommendedSettingsResult(provider.TypeId, _recommended.Read(provider.TypeId), RecommendedSettings.Defaults, _recommended.IsDefault(provider.TypeId)));
  }

  public Task<EmulatorResult<RecommendedSettingsResult>> SaveRecommendedAsync(string? typeId, EmulatorSettings? settings, CancellationToken ct) {
    var provider = _registry.Find(string.IsNullOrWhiteSpace(typeId) ? LdPlayerTypeId : typeId);
    if (provider is null) return Task.FromResult(EmulatorResult<RecommendedSettingsResult>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.TypeNotFound)));
    if (settings is null) return Task.FromResult(EmulatorResult<RecommendedSettingsResult>.Fail(EmulatorApiError.Plain(400, EmulatorErrorCodes.ValidationError, "The request has no settings.")));

    var fields = new Dictionary<string, string>(RecommendedSettings.Validate(settings, provider.Limits), StringComparer.Ordinal);
    var caps = provider.Capabilities;
    void Need(string field, bool present, bool supported = true) {
      if (supported && !present && !fields.ContainsKey(field)) fields[field] = "Give a value.";
    }
    Need("width", settings.Width is not null);
    Need("height", settings.Height is not null);
    Need("dpi", settings.Dpi is not null);
    Need("cpuCores", settings.CpuCores is not null);
    Need("memoryMb", settings.MemoryMb is not null);
    Need("frameRate", settings.FrameRate is not null, caps.HasFlag(EmulatorCapabilities.FrameRate));
    Need("lockWindow", settings.LockWindow is not null);
    Need("autoRotate", settings.AutoRotate is not null);
    Need("root", settings.Root is not null, caps.HasFlag(EmulatorCapabilities.Root));
    if (fields.Count > 0) {
      return Task.FromResult(EmulatorResult<RecommendedSettingsResult>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.SettingsInvalid) with { Fields = fields }));
    }

    var old = _recommended.Read(provider.TypeId);
    _recommended.Save(provider.TypeId, settings with { GlobalFrameRate = null });
    _log.WriteRecommendedChanged(provider.TypeId, EmulatorSettingsApplier.DescribeChanges(old, settings));
    return Task.FromResult(GetRecommended(provider.TypeId));
  }

  // ---------------------------------------------------------------- start and stop

  public async Task<EmulatorResult<EmulatorRow>> StartAsync(string key, CancellationToken ct) {
    var resolved = await ResolveAsync(key, ct).ConfigureAwait(false);
    if (resolved.Error is not null) return EmulatorResult<EmulatorRow>.Fail(resolved.Error);
    var target = resolved.Value!;
    if (!target.Provider.Capabilities.HasFlag(EmulatorCapabilities.Start)) return EmulatorResult<EmulatorRow>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.CapabilityNotSupported));
    var serial = target.Provider.SerialOf(target.Index);
    var busy = _usage.BusyBy(serial) ?? _usage.JobBusyBy(target.Provider.TypeId, target.Index);
    if (busy is not null) return EmulatorResult<EmulatorRow>.Fail(EmulatorSettingsApplier.BusyError(busy, target.Name));
    if (target.State != EmulatorRunState.Running && !await target.Provider.StartAsync(EmulatorInstanceRef.ByIndex(target.Provider.TypeId, target.Index), ct).ConfigureAwait(false)) {
      await _log.WriteFailedAsync("Start", target.Name, target.Index, EmulatorErrorCodes.StartFailed, EmulatorApiError.FromCode(EmulatorErrorCodes.StartFailed, target.Name).Detail, string.Empty).ConfigureAwait(false);
      return EmulatorResult<EmulatorRow>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.StartFailed, target.Name));
    }
    await _log.WriteDoneAsync("Start", target.Name, target.Index, string.Empty).ConfigureAwait(false);
    return await GetAsync(key, ct).ConfigureAwait(false);
  }

  public async Task<EmulatorResult<EmulatorRow>> StopAsync(string key, bool confirm, CancellationToken ct) {
    var resolved = await ResolveAsync(key, ct).ConfigureAwait(false);
    if (resolved.Error is not null) return EmulatorResult<EmulatorRow>.Fail(resolved.Error);
    var target = resolved.Value!;
    if (!target.Provider.Capabilities.HasFlag(EmulatorCapabilities.Stop)) return EmulatorResult<EmulatorRow>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.CapabilityNotSupported));
    var serial = target.Provider.SerialOf(target.Index);
    var busy = _usage.BusyBy(serial) ?? _usage.JobBusyBy(target.Provider.TypeId, target.Index);
    if (busy is not null) {
      if (_usage.RunningQueueName(serial) is { } queueName) {
        if (!confirm) {
          return EmulatorResult<EmulatorRow>.Fail(EmulatorApiError.Plain(400, EmulatorErrorCodes.ConfirmationRequired,
            $"Queue \"{queueName}\" runs on {target.Name}. Confirm to stop the emulator."));
        }
      }
      else {
        return EmulatorResult<EmulatorRow>.Fail(EmulatorSettingsApplier.BusyError(busy, target.Name));
      }
    }
    if (target.State == EmulatorRunState.Running && !await target.Provider.StopAsync(EmulatorInstanceRef.ByIndex(target.Provider.TypeId, target.Index), ct).ConfigureAwait(false)) {
      await _log.WriteFailedAsync("Stop", target.Name, target.Index, EmulatorErrorCodes.StopFailed, EmulatorApiError.FromCode(EmulatorErrorCodes.StopFailed, target.Name).Detail, string.Empty).ConfigureAwait(false);
      return EmulatorResult<EmulatorRow>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.StopFailed, target.Name));
    }
    await _log.WriteDoneAsync("Stop", target.Name, target.Index, string.Empty).ConfigureAwait(false);
    return await GetAsync(key, ct).ConfigureAwait(false);
  }

  // ---------------------------------------------------------------- jobs

  public async Task<EmulatorResult<EmulatorJob>> StartCreateAsync(CreateEmulatorRequest? request, string? requestedBy, CancellationToken ct) {
    if (request is null) return EmulatorResult<EmulatorJob>.Fail(EmulatorApiError.Plain(400, EmulatorErrorCodes.ValidationError, "The request has no body."));
    var provider = string.IsNullOrWhiteSpace(request.TypeId) ? _registry.DefaultProvider : _registry.Find(request.TypeId);
    if (provider is null) return EmulatorResult<EmulatorJob>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.TypeNotFound));
    if (!provider.IsAvailable) return EmulatorResult<EmulatorJob>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.NotAvailable));
    var copy = !string.IsNullOrWhiteSpace(request.CopyFromKey);
    if (!provider.Capabilities.HasFlag(copy ? EmulatorCapabilities.Copy : EmulatorCapabilities.Create)) {
      return EmulatorResult<EmulatorJob>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.CapabilityNotSupported));
    }

    var existing = (await provider.ListInstancesAsync(ct).ConfigureAwait(false)).Select(i => i.Ref.Name ?? string.Empty).ToList();
    existing.AddRange(_jobs.FindUnfinished().Where(j => j.Kind is EmulatorJobKinds.Create or EmulatorJobKinds.Copy && string.Equals(j.TypeId, provider.TypeId, StringComparison.Ordinal)).Select(j => j.InstanceName));
    var problem = EmulatorNameRules.Validate(request.Name, existing, provider.Limits);
    if (problem is not null) {
      return EmulatorResult<EmulatorJob>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.NameInvalid) with { Detail = problem, Fields = new Dictionary<string, string> { ["name"] = problem } });
    }

    int? sourceIndex = null;
    if (copy) {
      var source = await ResolveAsync(request.CopyFromKey!, ct).ConfigureAwait(false);
      if (source.Error is not null) return EmulatorResult<EmulatorJob>.Fail(source.Error);
      var src = source.Value!;
      if (!string.Equals(src.Provider.TypeId, provider.TypeId, StringComparison.Ordinal)) return EmulatorResult<EmulatorJob>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.CapabilityNotSupported));
      if (src.State == EmulatorRunState.Running) return EmulatorResult<EmulatorJob>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.SourceRunning, src.Name));
      var busy = _usage.BusyBy(provider.SerialOf(src.Index)) ?? _usage.JobBusyBy(provider.TypeId, src.Index);
      if (busy is not null) return EmulatorResult<EmulatorJob>.Fail(EmulatorSettingsApplier.BusyError(busy, src.Name));
      sourceIndex = src.Index;
    }

    var job = NewJob(copy ? EmulatorJobKinds.Copy : EmulatorJobKinds.Create, provider.TypeId, request.Name!.Trim(), requestedBy) with {
      SourceIndex = sourceIndex,
      ApplyRecommended = request.ApplyRecommended
    };
    return Enqueue(job);
  }

  public async Task<EmulatorResult<EmulatorJob>> StartDeleteAsync(string key, bool confirm, bool skipBackup, string? requestedBy, CancellationToken ct) {
    if (!confirm) return EmulatorResult<EmulatorJob>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.ConfirmationRequired));
    var resolved = await ResolveAsync(key, ct).ConfigureAwait(false);
    if (resolved.Error is not null) return EmulatorResult<EmulatorJob>.Fail(resolved.Error);
    var target = resolved.Value!;
    if (!target.Provider.Capabilities.HasFlag(EmulatorCapabilities.Delete)) return EmulatorResult<EmulatorJob>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.CapabilityNotSupported));

    var queues = await _usage.QueuesUsingAsync(target.Provider, target.Index, target.Name).ConfigureAwait(false);
    if (queues.Count > 0) return EmulatorResult<EmulatorJob>.Fail(UsedByQueuesError(target.Name, queues));
    var busy = _usage.BusyBy(target.Provider.SerialOf(target.Index)) ?? _usage.JobBusyBy(target.Provider.TypeId, target.Index);
    if (busy is not null) return EmulatorResult<EmulatorJob>.Fail(EmulatorSettingsApplier.BusyError(busy, target.Name));

    if (skipBackup) {
      var last = LastJobOf(target.Provider.TypeId, target.Index);
      if (last is not { Kind: EmulatorJobKinds.Delete, State: EmulatorJobStates.Failed, ErrorCode: EmulatorErrorCodes.BackupFailed }) {
        return EmulatorResult<EmulatorJob>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.SkipBackupNotAllowed));
      }
    }

    var job = NewJob(EmulatorJobKinds.Delete, target.Provider.TypeId, target.Name, requestedBy) with { InstanceIndex = target.Index, SkipBackup = skipBackup };
    return Enqueue(job);
  }

  public async Task<EmulatorResult<ApplyRecommendedResult>> StartApplyRecommendedAsync(IReadOnlyList<string>? keys, bool confirmRestart, string? requestedBy, CancellationToken ct) {
    if (keys is null || keys.Count == 0) {
      return EmulatorResult<ApplyRecommendedResult>.Fail(EmulatorApiError.Plain(400, EmulatorErrorCodes.ValidationError, "Give at least one emulator key."));
    }
    var targets = new List<Target>();
    foreach (var key in keys.Distinct(StringComparer.Ordinal)) {
      var resolved = await ResolveAsync(key, ct).ConfigureAwait(false);
      if (resolved.Error is not null) {
        var error = resolved.Error.StatusCode == 404 ? resolved.Error with { Detail = resolved.Error.Detail + " (" + key + ")" } : resolved.Error;
        return EmulatorResult<ApplyRecommendedResult>.Fail(error);
      }
      targets.Add(resolved.Value!);
    }
    if (!confirmRestart && targets.Any(t => t.State == EmulatorRunState.Running)) {
      return EmulatorResult<ApplyRecommendedResult>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.ConfirmationRequired));
    }

    var batchId = Guid.NewGuid().ToString("N");
    var jobs = new List<EmulatorJob>();
    foreach (var target in targets) {
      var job = NewJob(EmulatorJobKinds.ApplyRecommended, target.Provider.TypeId, target.Name, requestedBy) with {
        InstanceIndex = target.Index,
        ConfirmRestart = confirmRestart,
        BatchId = batchId
      };
      var busy = _usage.BusyBy(target.Provider.SerialOf(target.Index)) ?? _usage.JobBusyBy(target.Provider.TypeId, target.Index);
      if (busy is not null || !target.Provider.Capabilities.HasFlag(EmulatorCapabilities.WriteSettings)) {
        var error = busy is not null ? EmulatorSettingsApplier.BusyError(busy, target.Name) : EmulatorApiError.FromCode(EmulatorErrorCodes.CapabilityNotSupported);
        job = job with {
          State = EmulatorJobStates.Skipped,
          ErrorCode = error.Code,
          ErrorText = error.Detail,
          StartedAtUtc = _time.GetUtcNow(),
          EndedAtUtc = _time.GetUtcNow()
        };
        _jobs.Save(job);
      }
      else {
        _jobs.Save(job);
        _queue.Enqueue(job.Id);
      }
      jobs.Add(job);
    }
    return EmulatorResult<ApplyRecommendedResult>.Ok(new ApplyRecommendedResult(batchId, jobs));
  }

  public IReadOnlyList<EmulatorJob> ListJobs(string? batchId, int limit) {
    var all = _jobs.List(FileEmulatorJobStore.MaxJobs);
    var filtered = string.IsNullOrWhiteSpace(batchId) ? all : all.Where(j => string.Equals(j.BatchId, batchId, StringComparison.Ordinal)).ToList();
    return filtered.Take(Math.Clamp(limit, 1, FileEmulatorJobStore.MaxJobs)).ToList();
  }

  public EmulatorJob? FindJob(string id) => _jobs.Find(id);

  public EmulatorResult<EmulatorJob> RetryJob(string id, string? requestedBy) {
    var old = _jobs.Find(id);
    if (old is null) return EmulatorResult<EmulatorJob>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.JobNotFound));
    if (old.State != EmulatorJobStates.Failed) return EmulatorResult<EmulatorJob>.Fail(EmulatorApiError.Plain(409, EmulatorErrorCodes.ValidationError, "Only a failed job can run again."));
    var job = NewJob(old.Kind, old.TypeId, old.InstanceName, requestedBy) with {
      InstanceIndex = old.InstanceIndex,
      SourceIndex = old.SourceIndex,
      ApplyRecommended = old.ApplyRecommended,
      SkipBackup = old.SkipBackup,
      ConfirmRestart = old.ConfirmRestart,
      BatchId = old.BatchId
    };
    _jobs.Save(old with { Dismissed = true });
    return Enqueue(job);
  }

  public EmulatorApiError? DismissJob(string id) {
    var job = _jobs.Find(id);
    if (job is null) return EmulatorApiError.FromCode(EmulatorErrorCodes.JobNotFound);
    _jobs.Save(job with { Dismissed = true });
    return null;
  }

  // ---------------------------------------------------------------- helpers

  private const string LdPlayerTypeId = GameBot.Emulator.LdPlayer.LdPlayerEmulatorProvider.LdPlayerTypeId;

  private sealed record Target(IEmulatorProvider Provider, int Index, string Name, EmulatorRunState State);

  private async Task<EmulatorResult<Target>> ResolveAsync(string key, CancellationToken ct) {
    if (!EmulatorKey.TryParse(key, out var typeId, out var index)) return EmulatorResult<Target>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.InstanceNotFound));
    var provider = _registry.Find(typeId);
    if (provider is null) return EmulatorResult<Target>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.TypeNotFound));
    if (!provider.IsAvailable) return EmulatorResult<Target>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.NotAvailable));
    var info = (await provider.ListInstancesAsync(ct).ConfigureAwait(false)).FirstOrDefault(i => i.Ref.Index == index);
    if (info is null) return EmulatorResult<Target>.Fail(EmulatorApiError.FromCode(EmulatorErrorCodes.InstanceNotFound));
    return EmulatorResult<Target>.Ok(new Target(provider, index, info.Ref.Name ?? string.Empty, info.State));
  }

  private async Task<EmulatorRow> RowAsync(Target target, CancellationToken ct) {
    var queues = await _queues.ListAsync().ConfigureAwait(false);
    var jobs = _jobs.List(FileEmulatorJobStore.MaxJobs).Where(j => !j.Dismissed).ToList();
    var info = (await target.Provider.ListInstancesAsync(ct).ConfigureAwait(false)).FirstOrDefault(i => i.Ref.Index == target.Index)
      ?? new EmulatorInstanceInfo(new EmulatorInstanceRef(target.Provider.TypeId, target.Index, target.Name), target.State, target.Provider.SerialOf(target.Index));
    return BuildRow(target.Provider, info, queues, jobs);
  }

  private EmulatorRow BuildRow(IEmulatorProvider provider, EmulatorInstanceInfo info, IReadOnlyList<ExecutionQueue> queues, IReadOnlyList<EmulatorJob> jobs) {
    var index = info.Ref.Index!.Value;
    var name = info.Ref.Name ?? string.Empty;
    var settings = provider.Capabilities.HasFlag(EmulatorCapabilities.ReadSettings) ? provider.ReadSettings(index) : new EmulatorSettings();
    var serial = info.DeviceSerial ?? provider.SerialOf(index);
    var last = jobs.Where(j => j.InstanceIndex == index && string.Equals(j.TypeId, provider.TypeId, StringComparison.Ordinal)).OrderByDescending(j => j.RequestedAtUtc).FirstOrDefault();
    var busy = _usage.BusyBy(serial);
    if (busy is null && last is { Kind: EmulatorJobKinds.ApplyRecommended, State: EmulatorJobStates.Running }) busy = EmulatorUsage.ClaimName;
    return new EmulatorRow {
      Key = $"{provider.TypeId}:{index.ToString(CultureInfo.InvariantCulture)}",
      TypeId = provider.TypeId,
      TypeName = provider.DisplayName,
      Index = index,
      Name = name,
      State = (last is null ? null : RowState(last)) ?? (info.State == EmulatorRunState.Running ? EmulatorRowStates.Running : EmulatorRowStates.Stopped),
      DeviceSerial = serial,
      Settings = settings,
      EffectiveFrameRate = settings.EffectiveFrameRate,
      Differences = RecommendedSettings.Compare(settings, _recommended.Read(provider.TypeId), provider.Capabilities),
      Queues = _usage.Select(queues, provider, index, name),
      BusyBy = busy,
      RootLocked = _rootChanges.List().Any(r => r.InstanceIndex == index),
      LastJob = last
    };
  }

  /// <summary>Gives the row state that a job sets, or null when the job does not set a state.</summary>
  private static string? RowState(EmulatorJob job) => job.State switch {
    EmulatorJobStates.Waiting => EmulatorRowStates.Waiting,
    EmulatorJobStates.Running when job.Kind is EmulatorJobKinds.Create or EmulatorJobKinds.Copy => EmulatorRowStates.Creating,
    EmulatorJobStates.Running when job.Kind == EmulatorJobKinds.Delete => EmulatorRowStates.Deleting,
    EmulatorJobStates.Failed => EmulatorRowStates.Failed,
    _ => null
  };

  private EmulatorJob? LastJobOf(string typeId, int index) =>
    _jobs.List(FileEmulatorJobStore.MaxJobs).Where(j => !j.Dismissed && j.InstanceIndex == index && string.Equals(j.TypeId, typeId, StringComparison.Ordinal)).OrderByDescending(j => j.RequestedAtUtc).FirstOrDefault();

  private EmulatorJob NewJob(string kind, string typeId, string name, string? requestedBy) => new() {
    Id = Guid.NewGuid().ToString("N"),
    Kind = kind,
    TypeId = typeId,
    InstanceName = name,
    State = EmulatorJobStates.Waiting,
    RequestedAtUtc = _time.GetUtcNow(),
    RequestedBy = requestedBy
  };

  private EmulatorResult<EmulatorJob> Enqueue(EmulatorJob job) {
    _jobs.Save(job);
    _queue.Enqueue(job.Id);
    return EmulatorResult<EmulatorJob>.Ok(job);
  }

  internal static EmulatorApiError UsedByQueuesError(string instanceName, IReadOnlyList<QueueRef> queues) {
    var names = string.Join(", ", queues.Select(q => "\"" + q.Name + "\""));
    return EmulatorApiError.FromCode(EmulatorErrorCodes.UsedByQueues, instanceName, names) with { Queues = queues };
  }
}
