namespace GameBot.Service.Services.AccountBackups;

/// <summary>The root access state of an instance (research.md R-003).</summary>
/// <param name="SuAvailable">True when the device has <c>su</c>.</param>
/// <param name="RootMode">The root setting of the instance, or null when it is not known.</param>
/// <param name="CanChange">True when GameBot can turn root on and set it back: the index is known, the setting is <c>false</c>, and LDPlayer is found.</param>
internal sealed record RootState(bool SuAvailable, bool? RootMode, bool CanChange);

/// <summary>Turns root access of an LDPlayer instance on and sets it back (FR-012, research.md R-003).</summary>
internal interface IRootControl {
  /// <summary>Reads the root setting of an instance from its configuration file.</summary>
  /// <param name="instanceIndex">The LDPlayer index.</param>
  /// <returns>The value, or null when it is not known.</returns>
  bool? ReadRootMode(int instanceIndex);

  /// <summary>Gives the root state of an instance.</summary>
  /// <param name="instanceIndex">The LDPlayer index, or null when only the serial is known.</param>
  /// <param name="shell">The device shell of a running instance.</param>
  /// <param name="ct">Cancels the check.</param>
  Task<RootState> GetStateAsync(int? instanceIndex, IAccountDeviceShell shell, CancellationToken ct);

  /// <summary>
  /// Turns root on: writes the root change record, stops the instance, sets root on, and starts the instance again.
  /// </summary>
  /// <returns>Null on success, or the error code <c>root_change_failed</c>, <c>root_reset_failed</c>, or <c>emulator_start_failed</c>.</returns>
  Task<string?> EnableAsync(int instanceIndex, string instanceName, string deviceSerial, string jobId, CancellationToken ct);

  /// <summary>Sets root back to off and removes the record only after the instance runs again.</summary>
  /// <returns>Null on success, or <c>root_reset_failed</c>. The record stays on a failure.</returns>
  Task<string?> RestoreAsync(int instanceIndex, string deviceSerial, CancellationToken ct);

  /// <summary>Sets back each root change record that stays from an earlier service run.</summary>
  /// <returns>The number of instances that are set back.</returns>
  Task<int> RecoverAsync(CancellationToken ct);
}

/// <summary>The emulator calls of the root control. Tests use a fake.</summary>
internal interface IRootConsole {
  /// <summary>True when an emulator provider is found.</summary>
  bool IsAvailable { get; }

  /// <summary>Reads the root setting of the instance.</summary>
  bool? ReadRootMode(int index);

  /// <summary>Stops the instance.</summary>
  Task<bool> QuitAsync(int index, CancellationToken ct);

  /// <summary>True when the instance runs.</summary>
  Task<bool> IsRunningAsync(int index, CancellationToken ct);

  /// <summary>Changes the root setting of a stopped instance.</summary>
  Task<bool> ModifyRootAsync(int index, bool on, CancellationToken ct);

  /// <summary>Gives the ADB serial of an instance.</summary>
  string SerialOf(int index);
}
