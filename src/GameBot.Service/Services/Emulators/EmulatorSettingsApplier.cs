using System.Globalization;
using GameBot.Domain.AccountBackups;
using GameBot.Domain.Emulators;
using GameBot.Emulator.Management;
using GameBot.Service.Services.GameInstall;

namespace GameBot.Service.Services.Emulators;

/// <summary>
/// Changes the settings of one instance with all checks (feature 234, FR-008 to FR-011, research.md R-005, R-009). The
/// settings change of the edit form and the apply-recommended job use this class, so they follow the same rules.
/// </summary>
internal sealed class EmulatorSettingsApplier {
  private readonly EmulatorUsage _usage;
  private readonly IRootChangeStore _rootChanges;
  private readonly IInstallEmulatorLocator _locator;
  private readonly EmulatorChangeLog _log;

  public EmulatorSettingsApplier(EmulatorUsage usage, IRootChangeStore rootChanges, IInstallEmulatorLocator locator, EmulatorChangeLog log) {
    _usage = usage;
    _rootChanges = rootChanges;
    _locator = locator;
    _log = log;
  }

  /// <summary>Checks the request and changes the settings.</summary>
  /// <param name="provider">The provider of the instance.</param>
  /// <param name="index">The index.</param>
  /// <param name="name">The name of the instance.</param>
  /// <param name="change">The changed values. A null value is no change.</param>
  /// <param name="confirmRestart">True when the operator confirmed the restart of a running instance.</param>
  /// <param name="ownerId">The ID for the device claim: a job ID or a request ID.</param>
  /// <param name="ignoreJobId">The emulator job that does the call. Its own entry does not make the instance busy.</param>
  /// <param name="action">The action name for the log.</param>
  /// <param name="writeLog">True to write the log entry and the alert. A job writes them at its end.</param>
  /// <param name="ct">Cancels the work.</param>
  /// <returns>Null when the settings changed or needed no change, or the error.</returns>
  public async Task<EmulatorApiError?> ApplyAsync(
    IEmulatorProvider provider, int index, string name, EmulatorSettings change, bool confirmRestart,
    string ownerId, string? ignoreJobId, string action, bool writeLog, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(provider);
    ArgumentNullException.ThrowIfNull(change);

    var caps = provider.Capabilities;
    if (!caps.HasFlag(EmulatorCapabilities.WriteSettings)
        || (change.Root is not null && !caps.HasFlag(EmulatorCapabilities.Root))
        || (change.FrameRate is not null && !caps.HasFlag(EmulatorCapabilities.FrameRate))) {
      return EmulatorApiError.FromCode(EmulatorErrorCodes.CapabilityNotSupported);
    }

    var fields = RecommendedSettings.Validate(change, provider.Limits);
    if (fields.Count > 0) {
      var error = EmulatorApiError.FromCode(EmulatorErrorCodes.SettingsInvalid);
      return error with { Fields = fields };
    }

    var current = provider.ReadSettings(index);
    if (current.IsUnknown) return EmulatorApiError.FromCode(EmulatorErrorCodes.SettingsUnknown);

    if (change.Root is not null && _rootChanges.List().Any(r => r.InstanceIndex == index)) {
      return EmulatorApiError.FromCode(EmulatorErrorCodes.RootLocked);
    }

    var effective = ChangedOnly(current, change);
    if (effective.IsUnknown) return null;

    var serial = provider.SerialOf(index);
    var busy = _usage.BusyBy(serial, ownerId) ?? _usage.JobBusyBy(provider.TypeId, index, ignoreJobId);
    if (busy is not null) return BusyError(busy, name);

    var instance = EmulatorInstanceRef.ByIndex(provider.TypeId, index);
    var state = await provider.GetRunStateAsync(instance, ct).ConfigureAwait(false);
    if (state == EmulatorRunState.NotFound) return EmulatorApiError.FromCode(EmulatorErrorCodes.InstanceNotFound);
    var wasRunning = state == EmulatorRunState.Running;
    if (wasRunning && !confirmRestart) return EmulatorApiError.FromCode(EmulatorErrorCodes.RestartRequired, name);

    if (!_usage.TryClaim(serial, ownerId)) return BusyError(_usage.BusyBy(serial) ?? EmulatorUsage.ClaimName, name);
    var changes = DescribeChanges(current, effective);
    EmulatorApiError? failure = null;
    try {
      if (wasRunning && !await provider.StopAsync(instance, ct).ConfigureAwait(false)) {
        failure = EmulatorApiError.FromCode(EmulatorErrorCodes.StopFailed, name);
      }
      else {
        var write = await provider.WriteSettingsAsync(index, effective, ct).ConfigureAwait(false);
        if (!write.Success) {
          failure = write.ErrorCode == EmulatorErrorCodes.SettingsNotApplied
            ? EmulatorApiError.FromCode(EmulatorErrorCodes.SettingsNotApplied, write.Detail ?? string.Empty)
            : EmulatorApiError.FromCode(write.ErrorCode ?? EmulatorErrorCodes.CommandFailed, name);
        }
        if (wasRunning) {
          var started = await _locator.EnsureStartedAsync(index, serial, ct).ConfigureAwait(false);
          if (started is not null && failure is null) failure = EmulatorApiError.FromCode(EmulatorErrorCodes.StartFailed, name);
        }
      }
    }
    finally {
      _usage.Release(serial, ownerId);
    }

    if (failure is not null) {
      if (writeLog) await _log.WriteFailedAsync(action, name, index, failure.Code, failure.Detail, changes).ConfigureAwait(false);
      return failure;
    }
    if (writeLog) await _log.WriteDoneAsync(action, name, index, changes).ConfigureAwait(false);
    return null;
  }

  /// <summary>Makes the busy error for the name of the user that holds the instance.</summary>
  /// <param name="holder">The name of the holder, for example "Account backup" or a queue name.</param>
  /// <param name="instanceName">The instance name.</param>
  public static EmulatorApiError BusyError(string holder, string instanceName) {
    var shown = holder is EmulatorUsage.ClaimName or "Account backup" or "Game install" ? holder : "Queue \"" + holder + "\"";
    return EmulatorApiError.FromCode(EmulatorErrorCodes.Busy, shown, instanceName);
  }

  /// <summary>Keeps only the values that differ from the current settings.</summary>
  internal static EmulatorSettings ChangedOnly(EmulatorSettings current, EmulatorSettings change) => new() {
    Width = change.Width == current.Width ? null : change.Width,
    Height = change.Height == current.Height ? null : change.Height,
    Dpi = change.Dpi == current.Dpi ? null : change.Dpi,
    CpuCores = change.CpuCores == current.CpuCores ? null : change.CpuCores,
    MemoryMb = change.MemoryMb == current.MemoryMb ? null : change.MemoryMb,
    FrameRate = change.FrameRate == current.EffectiveFrameRate ? null : change.FrameRate,
    LockWindow = change.LockWindow == current.LockWindow ? null : change.LockWindow,
    AutoRotate = change.AutoRotate == current.AutoRotate ? null : change.AutoRotate,
    Root = change.Root == current.Root ? null : change.Root
  };

  /// <summary>Makes the short old-to-new text for the log, for example <c>memory 3072 -&gt; 4096</c>.</summary>
  internal static string DescribeChanges(EmulatorSettings current, EmulatorSettings change) {
    var parts = new List<string>();
    void Add<T>(string label, T? old, T? wanted) where T : struct {
      if (wanted is not null) parts.Add(string.Create(CultureInfo.InvariantCulture, $"{label} {(old is null ? "?" : old.Value.ToString())} -> {wanted.Value}"));
    }
    Add("width", current.Width, change.Width);
    Add("height", current.Height, change.Height);
    Add("dpi", current.Dpi, change.Dpi);
    Add("cpu", current.CpuCores, change.CpuCores);
    Add("memory", current.MemoryMb, change.MemoryMb);
    Add("fps", current.EffectiveFrameRate, change.FrameRate);
    Add("lock window", current.LockWindow, change.LockWindow);
    Add("auto rotate", current.AutoRotate, change.AutoRotate);
    Add("root", current.Root, change.Root);
    return string.Join("; ", parts);
  }
}
