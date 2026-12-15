using GameBot.Domain.Emulators;

namespace GameBot.Emulator.Management;

/// <summary>
/// The contract of an emulator type (feature 234, research.md R-001). One implementation exists for each type. The
/// capability flags tell the operator and the service which functions the type supports.
/// </summary>
public interface IEmulatorProvider {
  /// <summary>The ID of the type, for example <c>ldplayer</c>.</summary>
  string TypeId { get; }

  /// <summary>The name for the operator, for example <c>LDPlayer</c>.</summary>
  string DisplayName { get; }

  /// <summary>The functions of the type.</summary>
  EmulatorCapabilities Capabilities { get; }

  /// <summary>The allowed values of the settings.</summary>
  EmulatorLimits Limits { get; }

  /// <summary>True when the emulator software is found on this host.</summary>
  bool IsAvailable { get; }

  /// <summary>Gives the version of the emulator software, or null.</summary>
  /// <param name="ct">Cancels the call.</param>
  Task<string?> GetVersionAsync(CancellationToken ct = default);

  /// <summary>Lists all instances. An error gives an empty list.</summary>
  /// <param name="ct">Cancels the call.</param>
  Task<IReadOnlyList<EmulatorInstanceInfo>> ListInstancesAsync(CancellationToken ct = default);

  /// <summary>Gives the run state of an instance.</summary>
  /// <param name="instance">The instance.</param>
  /// <param name="ct">Cancels the call.</param>
  Task<EmulatorRunState> GetRunStateAsync(EmulatorInstanceRef instance, CancellationToken ct = default);

  /// <summary>Starts an instance. Does not wait for the boot.</summary>
  /// <param name="instance">The instance.</param>
  /// <param name="ct">Cancels the call.</param>
  /// <returns>True when the tool ends with no error.</returns>
  Task<bool> StartAsync(EmulatorInstanceRef instance, CancellationToken ct = default);

  /// <summary>Stops an instance and waits until it is stopped.</summary>
  /// <param name="instance">The instance.</param>
  /// <param name="ct">Cancels the call.</param>
  /// <returns>True when the instance is stopped.</returns>
  Task<bool> StopAsync(EmulatorInstanceRef instance, CancellationToken ct = default);

  /// <summary>Restarts an instance in place.</summary>
  /// <param name="instance">The instance.</param>
  /// <param name="ct">Cancels the call.</param>
  /// <returns>True when the tool ends with no error. False when the tool is missing or fails.</returns>
  Task<bool> RebootAsync(EmulatorInstanceRef instance, CancellationToken ct = default);

  /// <summary>Reads the settings of an instance. A value that GameBot cannot read is null.</summary>
  /// <param name="index">The index.</param>
  EmulatorSettings ReadSettings(int index);

  /// <summary>Writes the settings of a stopped instance. A null value is no change. Reads the settings again to check them.</summary>
  /// <param name="index">The index.</param>
  /// <param name="change">The changed values.</param>
  /// <param name="ct">Cancels the call.</param>
  Task<EmulatorOperationResult> WriteSettingsAsync(int index, EmulatorSettings change, CancellationToken ct = default);

  /// <summary>Makes an empty instance.</summary>
  /// <param name="name">The name of the new instance.</param>
  /// <param name="ct">Cancels the call.</param>
  Task<EmulatorCreateResult> CreateAsync(string name, CancellationToken ct = default);

  /// <summary>Copies a stopped instance.</summary>
  /// <param name="name">The name of the new instance.</param>
  /// <param name="fromIndex">The index of the source.</param>
  /// <param name="ct">Cancels the call.</param>
  Task<EmulatorCreateResult> CopyAsync(string name, int fromIndex, CancellationToken ct = default);

  /// <summary>Gives an instance a new device identity.</summary>
  /// <param name="index">The index.</param>
  /// <param name="ct">Cancels the call.</param>
  Task<EmulatorOperationResult> NewIdentityAsync(int index, CancellationToken ct = default);

  /// <summary>Deletes a stopped instance and checks that it is gone.</summary>
  /// <param name="index">The index.</param>
  /// <param name="ct">Cancels the call.</param>
  Task<EmulatorOperationResult> DeleteAsync(int index, CancellationToken ct = default);

  /// <summary>Reads the root setting of an instance, or null when it is not known.</summary>
  /// <param name="index">The index.</param>
  bool? ReadRootMode(int index);

  /// <summary>Changes the root setting of a stopped instance.</summary>
  /// <param name="index">The index.</param>
  /// <param name="enabled">True for root on.</param>
  /// <param name="ct">Cancels the call.</param>
  /// <returns>True when the new value is in the configuration.</returns>
  Task<bool> SetRootModeAsync(int index, bool enabled, CancellationToken ct = default);

  /// <summary>Finds the instance of an ADB serial. Works also when the software is not found.</summary>
  /// <param name="serial">The serial.</param>
  /// <param name="index">The index of the instance.</param>
  /// <param name="reason">The reason code when the serial does not map to an instance.</param>
  /// <returns>True when the serial belongs to this type.</returns>
  bool TryResolveSerial(string? serial, out int index, out string? reason);

  /// <summary>Gives the ADB serial of an instance.</summary>
  /// <param name="index">The index.</param>
  string SerialOf(int index);
}
