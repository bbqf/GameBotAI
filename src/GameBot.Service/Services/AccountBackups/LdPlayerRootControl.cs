using System.Runtime.Versioning;
using GameBot.Domain.AccountBackups;
using GameBot.Emulator.Adb;
using GameBot.Service.Services.GameInstall;

namespace GameBot.Service.Services.AccountBackups;

/// <summary>
/// The root control of LDPlayer (research.md R-003): <c>quit</c>, wait until stopped, <c>modify --root</c>, and start with
/// the boot wait of <see cref="IInstallEmulatorLocator.EnsureStartedAsync"/>. A root change record is written before the
/// change and removed only after the old value is back.
/// </summary>
internal sealed class LdPlayerRootControl : IRootControl {
  private static readonly Action<ILogger, int, Exception?> RecoveryFailed =
    LoggerMessage.Define<int>(LogLevel.Warning, new EventId(23120, nameof(RecoveryFailed)),
      "GameBot cannot set back the root access of LDPlayer instance {Index}. Root access is still on.");

  private readonly ILdRootConsole _console;
  private readonly IRootChangeStore _records;
  private readonly IInstallEmulatorLocator _locator;
  private readonly IAccountDeviceShellFactory _shells;
  private readonly TimeProvider _time;
  private readonly ILogger _logger;
  private readonly TimeSpan _stopTimeout;
  private readonly TimeSpan _poll;

  public LdPlayerRootControl(
    ILdRootConsole console,
    IRootChangeStore records,
    IInstallEmulatorLocator locator,
    IAccountDeviceShellFactory shells,
    ILogger<LdPlayerRootControl> logger,
    TimeProvider? time = null,
    TimeSpan? stopTimeout = null,
    TimeSpan? poll = null) {
    _console = console;
    _records = records;
    _locator = locator;
    _shells = shells;
    _logger = logger;
    _time = time ?? TimeProvider.System;
    _stopTimeout = stopTimeout ?? TimeSpan.FromSeconds(60);
    _poll = poll ?? TimeSpan.FromSeconds(1);
  }

  public bool? ReadRootMode(int instanceIndex) => _console.IsAvailable ? _console.ReadRootMode(instanceIndex) : null;

  public async Task<RootState> GetStateAsync(int? instanceIndex, IAccountDeviceShell shell, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(shell);
    var su = await shell.HasSuAsync(ct).ConfigureAwait(false);
    bool? mode = instanceIndex is int index ? ReadRootMode(index) : null;
    // GameBot changes root only when it knows the old value is off (R-003).
    var canChange = !su && instanceIndex is not null && _console.IsAvailable && mode == false;
    return new RootState(su, mode, canChange);
  }

  public async Task<string?> EnableAsync(int instanceIndex, string instanceName, string deviceSerial, string jobId, CancellationToken ct) {
    _records.Add(new RootChangeRecord {
      InstanceIndex = instanceIndex,
      InstanceName = instanceName,
      PreviousRootMode = false,
      JobId = jobId,
      ChangedAtUtc = _time.GetUtcNow()
    });

    if (!await StopAsync(instanceIndex, ct).ConfigureAwait(false) || !await _console.ModifyRootAsync(instanceIndex, true, ct).ConfigureAwait(false)) {
      // Nothing changed. Start the instance again and remove the record.
      await _locator.EnsureStartedAsync(instanceIndex, deviceSerial, ct).ConfigureAwait(false);
      _records.Remove(instanceIndex);
      return AccountErrorCodes.RootChangeFailed;
    }

    if (await _locator.EnsureStartedAsync(instanceIndex, deviceSerial, ct).ConfigureAwait(false) is not null) return AccountErrorCodes.EmulatorStartFailed;
    return await WaitForSuAsync(deviceSerial, ct).ConfigureAwait(false) ? null : AccountErrorCodes.RootChangeFailed;
  }

  public async Task<string?> RestoreAsync(int instanceIndex, string deviceSerial, CancellationToken ct) {
    if (!await StopAsync(instanceIndex, ct).ConfigureAwait(false) || !await _console.ModifyRootAsync(instanceIndex, false, ct).ConfigureAwait(false)) {
      await _locator.EnsureStartedAsync(instanceIndex, deviceSerial, ct).ConfigureAwait(false);
      return AccountErrorCodes.RootResetFailed;
    }
    if (await _locator.EnsureStartedAsync(instanceIndex, deviceSerial, ct).ConfigureAwait(false) is not null) {
      // Root is off in the setting. The instance did not start, but the next start uses the old value.
      _records.Remove(instanceIndex);
      return null;
    }
    _records.Remove(instanceIndex);
    return null;
  }

  public async Task<int> RecoverAsync(CancellationToken ct) {
    var count = 0;
    foreach (var record in _records.List()) {
      var serial = LdInstanceMapper.SerialForIndex(record.InstanceIndex);
      var running = await _console.IsRunningAsync(record.InstanceIndex, ct).ConfigureAwait(false);
      bool ok;
      if (running) {
        ok = await RestoreAsync(record.InstanceIndex, serial, ct).ConfigureAwait(false) is null;
      }
      else {
        // A stopped instance reads the setting at its next start. Change it and keep it stopped.
        ok = await _console.ModifyRootAsync(record.InstanceIndex, record.PreviousRootMode, ct).ConfigureAwait(false);
        if (ok) _records.Remove(record.InstanceIndex);
      }
      if (ok) count++;
      else RecoveryFailed(_logger, record.InstanceIndex, null);
    }
    return count;
  }

  private async Task<bool> StopAsync(int index, CancellationToken ct) {
    if (!await _console.IsRunningAsync(index, ct).ConfigureAwait(false)) return true;
    await _console.QuitAsync(index, ct).ConfigureAwait(false);
    var deadline = _time.GetUtcNow() + _stopTimeout;
    while (_time.GetUtcNow() < deadline) {
      if (!await _console.IsRunningAsync(index, ct).ConfigureAwait(false)) return true;
      await Task.Delay(_poll, _time, ct).ConfigureAwait(false);
    }
    return !await _console.IsRunningAsync(index, ct).ConfigureAwait(false);
  }

  // After a start with root on, su can come a short time after the boot.
  private async Task<bool> WaitForSuAsync(string serial, CancellationToken ct) {
    var shell = _shells.Create(serial);
    for (var i = 0; i < 10; i++) {
      if (await shell.HasSuAsync(ct).ConfigureAwait(false)) return true;
      await Task.Delay(_poll, _time, ct).ConfigureAwait(false);
    }
    return false;
  }
}

/// <summary>The <see cref="ILdRootConsole"/> that uses <c>ldconsole.exe</c> and the instance configuration files.</summary>
internal sealed class LdRootConsole(ILogger<LdConsoleClient> logger) : ILdRootConsole {
  private readonly string? _path = OperatingSystem.IsWindows() ? LdConsoleResolver.ResolveLdConsolePath() : null;

  public bool IsAvailable => _path is not null;

  public bool? ReadRootMode(int index) => _path is null ? null : LdInstanceConfigReader.ReadRootMode(Path.GetDirectoryName(_path), index);

  public async Task<bool> QuitAsync(int index, CancellationToken ct) {
    if (Client() is not { } client) return false;
    var (code, _, _) = await client.QuitAsync(index, ct).ConfigureAwait(false);
    return code == 0;
  }

  public async Task<bool> IsRunningAsync(int index, CancellationToken ct) {
    if (Client() is not { } client) return false;
    return await client.IsRunningAsync(null, index, ct).ConfigureAwait(false) == LdConsoleRunState.Running;
  }

  public async Task<bool> ModifyRootAsync(int index, bool on, CancellationToken ct) {
    if (Client() is not { } client) return false;
    var (code, _, _) = await client.ModifyRootAsync(index, on, ct).ConfigureAwait(false);
    // Check the file: the exit code of ldconsole is not always reliable.
    var value = ReadRootMode(index);
    return code == 0 && (value is null || value == on);
  }

  [SupportedOSPlatform("windows")]
  private LdConsoleClient WindowsClient() => new(_path!, logger);

  private LdConsoleClient? Client() => _path is not null && OperatingSystem.IsWindows() ? WindowsClient() : null;
}
