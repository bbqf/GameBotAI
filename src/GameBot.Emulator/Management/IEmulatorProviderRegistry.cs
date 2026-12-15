namespace GameBot.Emulator.Management;

/// <summary>Holds all emulator providers (feature 234, research.md R-001).</summary>
public interface IEmulatorProviderRegistry {
  /// <summary>All providers, also the providers that are not available.</summary>
  IReadOnlyList<IEmulatorProvider> All { get; }

  /// <summary>The first available provider, or null when no provider is available.</summary>
  IEmulatorProvider? DefaultProvider { get; }

  /// <summary>Finds a provider by its type ID.</summary>
  /// <param name="typeId">The type ID.</param>
  /// <returns>The provider, or null.</returns>
  IEmulatorProvider? Find(string? typeId);

  /// <summary>Finds the provider that knows an ADB serial.</summary>
  /// <param name="serial">The serial.</param>
  /// <returns>The provider, or null.</returns>
  IEmulatorProvider? ForSerial(string? serial);

  /// <summary>Finds the provider and the index of an ADB serial.</summary>
  /// <param name="serial">The serial.</param>
  /// <param name="provider">The provider, or null.</param>
  /// <param name="index">The index of the instance.</param>
  /// <param name="reason">The reason code when no provider knows the serial.</param>
  /// <returns>True when a provider knows the serial.</returns>
  bool TryResolveSerial(string? serial, out IEmulatorProvider? provider, out int index, out string? reason);
}
