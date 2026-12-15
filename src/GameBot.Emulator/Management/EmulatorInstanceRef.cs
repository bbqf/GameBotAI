namespace GameBot.Emulator.Management;

/// <summary>
/// Points to one instance of an emulator type (feature 234, research.md R-001). At least one of <see cref="Index"/> and
/// <see cref="Name"/> is set. When both are set, the name wins (the rule of feature 070).
/// </summary>
/// <param name="TypeId">The ID of the emulator type, for example <c>ldplayer</c>.</param>
/// <param name="Index">The index of the instance in its type, or null.</param>
/// <param name="Name">The name of the instance, or null.</param>
public sealed record EmulatorInstanceRef(string TypeId, int? Index, string? Name) {
  /// <summary>Makes a reference by index.</summary>
  /// <param name="typeId">The type ID.</param>
  /// <param name="index">The index.</param>
  public static EmulatorInstanceRef ByIndex(string typeId, int index) => new(typeId, index, null);

  /// <summary>Gives the key of the instance in the API, for example <c>ldplayer:4</c>. Null when the index is not known.</summary>
  public string? Key => Index is int i ? TypeId + ":" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
}
