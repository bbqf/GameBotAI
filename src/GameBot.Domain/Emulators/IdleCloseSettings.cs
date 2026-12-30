namespace GameBot.Domain.Emulators;

/// <summary>The constants of the close limit of the idle close (feature 240).</summary>
public static class IdleCloseSettings {
  /// <summary>The close limit, in minutes, before a client saves a value.</summary>
  public const int DefaultMinutes = 20;

  /// <summary>The smallest permitted value. It turns the function off.</summary>
  public const int MinMinutes = 0;

  /// <summary>The largest permitted value: 24 hours.</summary>
  public const int MaxMinutes = 1440;

  /// <summary>True when the value is in the permitted range.</summary>
  /// <param name="minutes">The close limit in minutes.</param>
  public static bool IsValid(int minutes) => minutes is >= MinMinutes and <= MaxMinutes;
}
