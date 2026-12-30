namespace GameBot.Domain.Emulators;

/// <summary>Keeps the close limit of the idle close (feature 240). One value applies to the service.</summary>
public interface IIdleCloseSettingsStore {
  /// <summary>Gives the close limit in minutes. A missing or damaged file gives the default.</summary>
  int ReadMinutes();

  /// <summary>Saves the close limit.</summary>
  /// <param name="minutes">The close limit in minutes. 0 turns the function off.</param>
  /// <exception cref="ArgumentOutOfRangeException">The value is out of the permitted range.</exception>
  void SaveMinutes(int minutes);
}
