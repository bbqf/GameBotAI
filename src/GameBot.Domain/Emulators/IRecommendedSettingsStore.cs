namespace GameBot.Domain.Emulators;

/// <summary>Keeps the recommended settings of each emulator type (feature 234, research.md R-011).</summary>
public interface IRecommendedSettingsStore {
  /// <summary>Gives the recommended settings of a type. A missing type gives the defaults.</summary>
  /// <param name="typeId">The emulator type ID.</param>
  EmulatorSettings Read(string typeId);

  /// <summary>True when the type has no stored settings.</summary>
  /// <param name="typeId">The emulator type ID.</param>
  bool IsDefault(string typeId);

  /// <summary>Saves the recommended settings of a type.</summary>
  /// <param name="typeId">The emulator type ID.</param>
  /// <param name="settings">The new settings.</param>
  void Save(string typeId, EmulatorSettings settings);
}
