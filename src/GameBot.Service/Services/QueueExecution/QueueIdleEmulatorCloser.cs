using GameBot.Domain.Emulators;
using GameBot.Domain.Queues;
using GameBot.Domain.Sessions;
using GameBot.Emulator.Management;
using GameBot.Emulator.Session;
using GameBot.Service.Services.Emulators;
using GameBot.Service.Services.EnsureEmulatorRunning;

namespace GameBot.Service.Services.QueueExecution;

/// <summary>
/// Decides if a queue can close its emulator during a long gap, and closes it (feature 240, research R-003 and R-009).
/// </summary>
internal sealed class QueueIdleEmulatorCloser {
  private const EmulatorCapabilities StartAndStop = EmulatorCapabilities.Start | EmulatorCapabilities.Stop;

  private readonly IIdleCloseSettingsStore _settings;
  private readonly IEmulatorProviderRegistry _providers;
  private readonly ISessionManager _sessions;
  private readonly EmulatorUsage _usage;
  private readonly IEnsureEmulatorRunningActionHandler? _startHandler;

  /// <summary>Creates the closer.</summary>
  /// <param name="settings">The store of the close limit.</param>
  /// <param name="providers">The emulator providers.</param>
  /// <param name="sessions">The emulator sessions.</param>
  /// <param name="usage">The users of each emulator instance.</param>
  /// <param name="startHandler">The emulator start handler. When it is null, no close is permitted.</param>
  public QueueIdleEmulatorCloser(
    IIdleCloseSettingsStore settings,
    IEmulatorProviderRegistry providers,
    ISessionManager sessions,
    EmulatorUsage usage,
    IEnsureEmulatorRunningActionHandler? startHandler = null) {
    _settings = settings;
    _providers = providers;
    _sessions = sessions;
    _usage = usage;
    _startHandler = startHandler;
  }

  /// <summary>
  /// Gives the instance that the queue can close for this gap, or null. It reads the close limit one time. A target
  /// with a name has no index, so that the stop and the start use the same instance (research R-009).
  /// </summary>
  /// <param name="queue">The queue.</param>
  /// <param name="handle">The run of the queue.</param>
  /// <param name="gap">The time to the next task.</param>
  public EmulatorInstanceRef? CanClose(ExecutionQueue queue, QueueRunHandle handle, TimeSpan gap) {
    ArgumentNullException.ThrowIfNull(queue);
    ArgumentNullException.ThrowIfNull(handle);
    var minutes = _settings.ReadMinutes();
    if (minutes == 0 || gap <= TimeSpan.FromMinutes(minutes)) return null;

    var name = string.IsNullOrWhiteSpace(queue.EmulatorInstanceName) ? null : queue.EmulatorInstanceName;
    if (_startHandler is null || (name is null && queue.EmulatorInstanceIndex is null)) return null;

    var provider = _providers.DefaultProvider;
    if (provider is null || (provider.Capabilities & StartAndStop) != StartAndStop) return null;
    if (IsUsedByOthers(queue, provider) || handle.Liveness.Snapshot().RecoveryRunning) return null;

    return new EmulatorInstanceRef(provider.TypeId, name is null ? queue.EmulatorInstanceIndex : null, name);
  }

  /// <summary>Stops the instance. Gives true when it is stopped. An error of the provider gives false.</summary>
  /// <param name="target">The instance from <see cref="CanClose"/>.</param>
  /// <param name="ct">Cancels the call. A cancel is not caught.</param>
  public async Task<bool> CloseAsync(EmulatorInstanceRef target, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(target);
    var provider = _providers.Find(target.TypeId);
    if (provider is null) return false;
    try {
      return await provider.StopAsync(target, ct).ConfigureAwait(false);
    }
    catch (Exception ex) when (ex is not OperationCanceledException) {
      return false;
    }
  }

  // A running queue holds the device claim. Thus only a session of the operator and an emulator job can remain.
  private bool IsUsedByOthers(ExecutionQueue queue, IEmulatorProvider provider) {
    var foreignSession = _sessions.ListSessions().Any(s => s.Status == SessionStatus.Running
      && string.Equals(s.DeviceSerial, queue.EmulatorSerial, StringComparison.OrdinalIgnoreCase)
      && !string.Equals(s.OwnerQueueId, queue.Id, StringComparison.Ordinal));
    if (foreignSession) return true;

    if (queue.EmulatorInstanceIndex is { } index && _usage.JobBusyBy(provider.TypeId, index) is not null) return true;
    return provider.TryResolveSerial(queue.EmulatorSerial, out var serialIndex, out _)
      && _usage.JobBusyBy(provider.TypeId, serialIndex) is not null;
  }
}
