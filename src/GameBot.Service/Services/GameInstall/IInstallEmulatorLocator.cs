namespace GameBot.Service.Services.GameInstall;

/// <summary>One row of the emulator list of the wizard (data-model.md, EmulatorInstance).</summary>
internal sealed record EmulatorInstance(int? Index, string Name, string State, string DeviceSerial, string? BusyBy);

/// <summary>The emulator list of the wizard.</summary>
/// <param name="LdPlayerFound">False when <c>ldconsole</c> is not found. Then the items are the running ADB devices.</param>
/// <param name="Items">The instances.</param>
internal sealed record EmulatorList(bool LdPlayerFound, IReadOnlyList<EmulatorInstance> Items);

/// <summary>The states of an <see cref="EmulatorInstance"/>.</summary>
internal static class EmulatorInstanceStates {
  public const string Running = "running";
  public const string Stopped = "stopped";
}

/// <summary>Finds the emulators and starts a stopped LDPlayer instance (feature 230, research.md R-007a).</summary>
internal interface IInstallEmulatorLocator {
  /// <summary>Gives the emulator list.</summary>
  Task<EmulatorList> ListAsync(CancellationToken ct);

  /// <summary>
  /// Starts the instance when it is stopped, and waits until it is ready, with the boot wait limit.
  /// </summary>
  /// <returns>Null on success, or the error code <c>emulator_start_failed</c> and a technical text.</returns>
  Task<(string Code, string Details)?> EnsureStartedAsync(int index, string deviceSerial, CancellationToken ct);
}

/// <summary>Reads the LDPlayer instances and the ADB devices. Tests use a fake.</summary>
internal interface IEmulatorInventory {
  /// <summary>Gives the LDPlayer instances, or null when <c>ldconsole</c> is not found.</summary>
  Task<IReadOnlyList<GameBot.Emulator.Adb.LdInstanceInfo>?> ListLdInstancesAsync(CancellationToken ct);

  /// <summary>Gives the serials of the ADB devices in the state <c>device</c>.</summary>
  Task<IReadOnlyList<string>> ListOnlineSerialsAsync(CancellationToken ct);
}
