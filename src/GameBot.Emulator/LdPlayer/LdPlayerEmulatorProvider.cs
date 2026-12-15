using System.ComponentModel;
using GameBot.Domain.Emulators;
using GameBot.Emulator.Adb;
using GameBot.Emulator.Management;
using Microsoft.Extensions.Logging;

namespace GameBot.Emulator.LdPlayer;

/// <summary>
/// The provider of LDPlayer (feature 234, research.md R-003 to R-006). It uses <c>ldconsole.exe</c> and the instance
/// configuration files. All other parts of GameBot use LDPlayer only through <see cref="IEmulatorProvider"/>.
/// </summary>
public sealed class LdPlayerEmulatorProvider : IEmulatorProvider {
  /// <summary>The type ID of LDPlayer.</summary>
  public const string LdPlayerTypeId = "ldplayer";

  /// <summary>How many times a delete runs <c>remove</c> while the instance stays in the list.</summary>
  private const int RemoveAttempts = 3;

  private readonly string? _path;
  private readonly string? _folder;
  private readonly LdConsoleClient? _client;
  private readonly TimeProvider _time;
  private readonly TimeSpan _stopTimeout;
  private readonly TimeSpan _poll;

  /// <summary>Creates the provider. It finds <c>ldconsole.exe</c> once.</summary>
  /// <param name="logger">The logger, or null.</param>
  public LdPlayerEmulatorProvider(ILogger<LdPlayerEmulatorProvider>? logger = null)
    : this(OperatingSystem.IsWindows() ? LdConsoleResolver.ResolveLdConsolePath() : null, null, logger) {
  }

  /// <summary>Creates the provider with a given path and runner. Tests use a fake runner.</summary>
  /// <param name="ldconsolePath">The path of <c>ldconsole.exe</c>, or null when it is not found.</param>
  /// <param name="runner">The runner. Null gives a process runner.</param>
  /// <param name="logger">The logger, or null.</param>
  /// <param name="time">The clock. Null gives the system clock.</param>
  /// <param name="stopTimeout">The time limit of a stop. Null gives 60 seconds.</param>
  /// <param name="poll">The pause between two checks of a stop. Null gives 1 second.</param>
  public LdPlayerEmulatorProvider(string? ldconsolePath, ILdConsoleRunner? runner, ILogger? logger = null, TimeProvider? time = null, TimeSpan? stopTimeout = null, TimeSpan? poll = null) {
    _path = ldconsolePath;
    _folder = ldconsolePath is null ? null : Path.GetDirectoryName(ldconsolePath);
    _client = ldconsolePath is null ? null : new LdConsoleClient(runner ?? new ProcessLdConsoleRunner(ldconsolePath, logger));
    _time = time ?? TimeProvider.System;
    _stopTimeout = stopTimeout ?? TimeSpan.FromSeconds(60);
    _poll = poll ?? TimeSpan.FromSeconds(1);
  }

  /// <inheritdoc />
  public string TypeId => LdPlayerTypeId;

  /// <inheritdoc />
  public string DisplayName => "LDPlayer";

  /// <inheritdoc />
  public EmulatorCapabilities Capabilities =>
    EmulatorCapabilities.Start | EmulatorCapabilities.Stop | EmulatorCapabilities.Reboot | EmulatorCapabilities.ReadSettings
    | EmulatorCapabilities.WriteSettings | EmulatorCapabilities.Create | EmulatorCapabilities.Copy | EmulatorCapabilities.Delete
    | EmulatorCapabilities.Root | EmulatorCapabilities.NewIdentity | EmulatorCapabilities.FrameRate;

  /// <inheritdoc />
  public EmulatorLimits Limits => EmulatorLimits.LdPlayer;

  /// <inheritdoc />
  public bool IsAvailable => _client is not null;

  /// <inheritdoc />
  public async Task<string?> GetVersionAsync(CancellationToken ct = default) {
    if (_client is null) return null;
    try {
      return await _client.GetVersionAsync(ct).ConfigureAwait(false);
    }
    catch (Exception ex) when (IsProcessFault(ex)) {
      return null;
    }
  }

  /// <inheritdoc />
  public async Task<IReadOnlyList<EmulatorInstanceInfo>> ListInstancesAsync(CancellationToken ct = default) {
    if (_client is null) return [];
    try {
      var list = await _client.ListInstancesAsync(ct).ConfigureAwait(false);
      return list
        .Where(i => i.Index is >= 0 and <= 255)
        .OrderBy(i => i.Index)
        .Select(i => new EmulatorInstanceInfo(new EmulatorInstanceRef(TypeId, i.Index, i.Name), i.IsRunning ? EmulatorRunState.Running : EmulatorRunState.Stopped, SerialOf(i.Index)))
        .ToList();
    }
    catch (Exception ex) when (IsProcessFault(ex)) {
      return [];
    }
  }

  /// <inheritdoc />
  public async Task<EmulatorRunState> GetRunStateAsync(EmulatorInstanceRef instance, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(instance);
    if (_client is null) return EmulatorRunState.NotFound;
    var state = await _client.IsRunningAsync(instance.Name, instance.Index, ct).ConfigureAwait(false);
    return state switch {
      LdConsoleRunState.Running => EmulatorRunState.Running,
      LdConsoleRunState.Stopped => EmulatorRunState.Stopped,
      _ => EmulatorRunState.NotFound
    };
  }

  /// <inheritdoc />
  public async Task<bool> StartAsync(EmulatorInstanceRef instance, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(instance);
    if (_client is null) return false;
    try {
      await EnableAdbBeforeStartAsync(instance, ct).ConfigureAwait(false);
      var (code, _, _) = await _client.LaunchAsync(instance.Name, instance.Index, ct).ConfigureAwait(false);
      return code == 0;
    }
    catch (Exception ex) when (IsProcessFault(ex)) {
      return false;
    }
  }

  /// <inheritdoc />
  public async Task<bool> StopAsync(EmulatorInstanceRef instance, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(instance);
    if (_client is null) return false;
    try {
      var index = instance.Index ?? await IndexOfNameAsync(instance.Name, ct).ConfigureAwait(false);
      if (index is null) return false;
      if (await IsFullyStoppedAsync(index.Value, ct).ConfigureAwait(false)) return true;
      // Also quit when only the VM process runs: an instance that boots is not "running" yet.
      await _client.QuitAsync(index.Value, ct).ConfigureAwait(false);
      return await WaitFullyStoppedAsync(index.Value, ct).ConfigureAwait(false);
    }
    catch (Exception ex) when (IsProcessFault(ex)) {
      return false;
    }
  }

  /// <summary>
  /// True when <c>isrunning</c> does not give "running" and <c>list2</c> shows no process for the instance. After
  /// <c>quit</c>, <c>isrunning</c> gives "stop" some seconds before the VM process ends and frees the disk files.
  /// </summary>
  private async Task<bool> IsFullyStoppedAsync(int index, CancellationToken ct) {
    if (await GetRunStateAsync(EmulatorInstanceRef.ByIndex(TypeId, index), ct).ConfigureAwait(false) == EmulatorRunState.Running) return false;
    var entry = (await _client!.ListInstancesAsync(ct).ConfigureAwait(false)).FirstOrDefault(i => i.Index == index);
    return entry is null || (!entry.IsRunning && !entry.HasProcess);
  }

  private async Task<bool> WaitFullyStoppedAsync(int index, CancellationToken ct) {
    var deadline = _time.GetUtcNow() + _stopTimeout;
    while (_time.GetUtcNow() < deadline) {
      if (await IsFullyStoppedAsync(index, ct).ConfigureAwait(false)) return true;
      await Task.Delay(_poll, _time, ct).ConfigureAwait(false);
    }
    return await IsFullyStoppedAsync(index, ct).ConfigureAwait(false);
  }

  /// <inheritdoc />
  public async Task<bool> RebootAsync(EmulatorInstanceRef instance, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(instance);
    if (_client is null) return false;
    try {
      var (code, _, _) = await _client.RebootAsync(instance.Name, instance.Index, ct).ConfigureAwait(false);
      return code == 0;
    }
    catch (Exception ex) when (IsProcessFault(ex)) {
      return false;
    }
  }

  /// <inheritdoc />
  public EmulatorSettings ReadSettings(int index) => LdInstanceConfigReader.ReadSettings(_folder, index);

  /// <inheritdoc />
  public async Task<EmulatorOperationResult> WriteSettingsAsync(int index, EmulatorSettings change, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(change);
    if (_client is null || _folder is null) return EmulatorOperationResult.Fail(EmulatorErrorCodes.NotAvailable);
    try {
      var current = ReadSettings(index);
      var options = LdModifyArguments.Build(current, change);
      if (options.Length > 0) {
        var (code, _, _) = await _client.ModifyAsync(index, options, ct).ConfigureAwait(false);
        if (code != 0) return EmulatorOperationResult.Fail(EmulatorErrorCodes.CommandFailed, "modify ended with an error");
        // "modify --resolution" writes -1 into the window size keys. Set them back to 0, as in the instances that work.
        if (options.Contains("--resolution", StringComparison.Ordinal) && !LdInstanceConfigWriter.ResetWindowSize(_folder, index)) {
          return EmulatorOperationResult.Fail(EmulatorErrorCodes.CommandFailed, "the window size was not reset");
        }
      }
      if (change.FrameRate is int fps && !LdInstanceConfigWriter.WriteFrameRate(_folder, index, fps)) {
        return EmulatorOperationResult.Fail(EmulatorErrorCodes.CommandFailed, "the frame rate was not written");
      }
      var differences = LdModifyArguments.Differences(change, ReadSettings(index));
      return differences.Count == 0
        ? EmulatorOperationResult.Ok
        : EmulatorOperationResult.Fail(EmulatorErrorCodes.SettingsNotApplied, string.Join(", ", differences));
    }
    catch (Exception ex) when (IsProcessFault(ex)) {
      return EmulatorOperationResult.Fail(EmulatorErrorCodes.CommandFailed, ex.GetType().Name);
    }
  }

  /// <inheritdoc />
  public Task<EmulatorCreateResult> CreateAsync(string name, CancellationToken ct = default) {
    ArgumentException.ThrowIfNullOrWhiteSpace(name);
    return AddInstanceAsync(name, c => _client!.AddAsync(name, c), ct);
  }

  /// <inheritdoc />
  public Task<EmulatorCreateResult> CopyAsync(string name, int fromIndex, CancellationToken ct = default) {
    ArgumentException.ThrowIfNullOrWhiteSpace(name);
    return AddInstanceAsync(name, c => _client!.CopyAsync(name, fromIndex, c), ct);
  }

  /// <inheritdoc />
  public async Task<EmulatorOperationResult> NewIdentityAsync(int index, CancellationToken ct = default) {
    if (_client is null) return EmulatorOperationResult.Fail(EmulatorErrorCodes.NotAvailable);
    try {
      var before = LdInstanceConfigReader.ReadIdentityFingerprint(_folder, index);
      var (code, _, _) = await _client.ModifyAsync(index, LdModifyArguments.NewIdentity(), ct).ConfigureAwait(false);
      if (code != 0) return EmulatorOperationResult.Fail(EmulatorErrorCodes.CommandFailed, "modify ended with an error");
      var after = LdInstanceConfigReader.ReadIdentityFingerprint(_folder, index);
      // When GameBot cannot read the values, the exit code is the only check.
      return before is not null && after is not null && before == after
        ? EmulatorOperationResult.Fail(EmulatorErrorCodes.SettingsNotApplied, "identity")
        : EmulatorOperationResult.Ok;
    }
    catch (Exception ex) when (IsProcessFault(ex)) {
      return EmulatorOperationResult.Fail(EmulatorErrorCodes.CommandFailed, ex.GetType().Name);
    }
  }

  /// <inheritdoc />
  public async Task<EmulatorOperationResult> DeleteAsync(int index, CancellationToken ct = default) {
    if (_client is null) return EmulatorOperationResult.Fail(EmulatorErrorCodes.NotAvailable);
    try {
      // A remove while the VM process still holds the disk files removes only a part of the instance.
      if (!await WaitFullyStoppedAsync(index, ct).ConfigureAwait(false)) return EmulatorOperationResult.Fail(EmulatorErrorCodes.StopFailed, "the instance did not stop");
      var code = 0;
      for (var attempt = 1; attempt <= RemoveAttempts; attempt++) {
        (code, _, _) = await _client.RemoveAsync(index, ct).ConfigureAwait(false);
        var list = await _client.ListInstancesAsync(ct).ConfigureAwait(false);
        if (!list.Any(i => i.Index == index)) return EmulatorOperationResult.Ok;
        if (attempt < RemoveAttempts) await Task.Delay(_poll * 2, _time, ct).ConfigureAwait(false);
      }
      return EmulatorOperationResult.Fail(EmulatorErrorCodes.CommandFailed, "the instance is still in the list after "
        + RemoveAttempts.ToString(System.Globalization.CultureInfo.InvariantCulture) + " attempts (exit code "
        + code.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")");
    }
    catch (Exception ex) when (IsProcessFault(ex)) {
      return EmulatorOperationResult.Fail(EmulatorErrorCodes.CommandFailed, ex.GetType().Name);
    }
  }

  /// <inheritdoc />
  public bool? ReadRootMode(int index) => LdInstanceConfigReader.ReadRootMode(_folder, index);

  /// <inheritdoc />
  public async Task<bool> SetRootModeAsync(int index, bool enabled, CancellationToken ct = default) {
    if (_client is null) return false;
    try {
      var (code, _, _) = await _client.ModifyRootAsync(index, enabled, ct).ConfigureAwait(false);
      // Check the file: the exit code of ldconsole is not always reliable.
      var value = ReadRootMode(index);
      return code == 0 && (value is null || value == enabled);
    }
    catch (Exception ex) when (IsProcessFault(ex)) {
      return false;
    }
  }

  /// <inheritdoc />
  public bool TryResolveSerial(string? serial, out int index, out string? reason) => LdInstanceMapper.TryGetIndex(serial, out index, out reason);

  /// <inheritdoc />
  public string SerialOf(int index) => LdInstanceMapper.SerialForIndex(index);

  private async Task<int?> IndexOfNameAsync(string? name, CancellationToken ct) {
    if (string.IsNullOrWhiteSpace(name) || _client is null) return null;
    var list = await _client.ListInstancesAsync(ct).ConfigureAwait(false);
    return list.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase))?.Index;
  }

  /// <summary>
  /// Turns ADB debugging on in the configuration file of a stopped instance. LDPlayer reads the file at the start.
  /// Without ADB, GameBot cannot control the instance, and a wait for the device runs to its time limit.
  /// </summary>
  private async Task EnableAdbBeforeStartAsync(EmulatorInstanceRef instance, CancellationToken ct) {
    if (_folder is null) return;
    var index = instance.Index ?? await IndexOfNameAsync(instance.Name, ct).ConfigureAwait(false);
    if (index is not int i || LdInstanceConfigWriter.IsAdbDebugOn(_folder, i) != false) return;
    // Do not write the file of a running instance: LDPlayer writes it too.
    if (await GetRunStateAsync(EmulatorInstanceRef.ByIndex(TypeId, i), ct).ConfigureAwait(false) != EmulatorRunState.Stopped) return;
    LdInstanceConfigWriter.EnableAdbDebug(_folder, i);
  }

  private async Task<EmulatorCreateResult> AddInstanceAsync(string name, Func<CancellationToken, Task<(int ExitCode, string StdOut, string StdErr)>> run, CancellationToken ct) {
    if (_client is null) return new EmulatorCreateResult(null, EmulatorErrorCodes.NotAvailable);
    try {
      var before = (await _client.ListInstancesAsync(ct).ConfigureAwait(false)).Select(i => i.Index).ToHashSet();
      // LDPlayer 9 gives the index of the new instance as the exit code of add and copy, not 0. Thus the list, and not
      // the exit code, tells if the instance was made.
      var (code, _, _) = await run(ct).ConfigureAwait(false);
      var after = await _client.ListInstancesAsync(ct).ConfigureAwait(false);
      var created = after.FirstOrDefault(i => !before.Contains(i.Index) && string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
      if (created is null) {
        return new EmulatorCreateResult(null, EmulatorErrorCodes.CommandFailed, "the new instance is not in the list (exit code " + code.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")");
      }
      // A new instance has no ADB key. A failure here is not fatal: the next start tries again.
      if (_folder is not null) LdInstanceConfigWriter.EnableAdbDebug(_folder, created.Index);
      return new EmulatorCreateResult(created.Index);
    }
    catch (Exception ex) when (IsProcessFault(ex)) {
      return new EmulatorCreateResult(null, EmulatorErrorCodes.CommandFailed, ex.GetType().Name);
    }
  }

  private static bool IsProcessFault(Exception ex) => ex is Win32Exception or InvalidOperationException or IOException;
}
