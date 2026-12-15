namespace GameBot.Domain.Emulators;

/// <summary>The rules for the name of an emulator instance (feature 234, research.md R-007).</summary>
public static class EmulatorNameRules {
  /// <summary>Checks a name.</summary>
  /// <param name="name">The name that the operator types.</param>
  /// <param name="existingNames">The names of the instances of the type that exist now.</param>
  /// <param name="limits">The limits of the type.</param>
  /// <returns>Null when the name is good, or a short problem sentence.</returns>
  public static string? Validate(string? name, IEnumerable<string> existingNames, EmulatorLimits limits) {
    ArgumentNullException.ThrowIfNull(existingNames);
    ArgumentNullException.ThrowIfNull(limits);
    var text = name?.Trim() ?? string.Empty;
    if (text.Length == 0) return "Type a name.";
    if (text.Length > limits.NameMaxLength) return $"Use {limits.NameMaxLength} characters or fewer.";
    if (text.Any(char.IsControl) || text.IndexOfAny(limits.NameForbiddenCharacters.ToCharArray()) >= 0) {
      return "Do not use these characters: , \" \\ / : * ? < > |";
    }
    if (existingNames.Any(n => string.Equals(n?.Trim(), text, StringComparison.OrdinalIgnoreCase))) {
      return "An emulator with this name exists.";
    }
    return null;
  }
}
