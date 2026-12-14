using System.Globalization;
using System.Text.Json;

namespace GameBot.Emulator.Adb;

/// <summary>
/// Reads the root setting of an LDPlayer instance from <c>&lt;LDPlayer folder&gt;\vms\config\leidian&lt;index&gt;.config</c>
/// (feature 231, research.md R-003). The file is JSON with the key <c>basicSettings.rootMode</c>.
/// </summary>
public static class LdInstanceConfigReader {
  /// <summary>Gives the path of the configuration file of an instance.</summary>
  /// <param name="ldPlayerFolder">The folder of <c>ldconsole.exe</c>.</param>
  /// <param name="index">The LDPlayer index.</param>
  public static string ConfigPath(string ldPlayerFolder, int index) =>
    Path.Combine(ldPlayerFolder, "vms", "config", "leidian" + index.ToString(CultureInfo.InvariantCulture) + ".config");

  /// <summary>Reads the root setting of an instance.</summary>
  /// <param name="ldPlayerFolder">The folder of <c>ldconsole.exe</c>, or null.</param>
  /// <param name="index">The LDPlayer index.</param>
  /// <returns>The value, or null when the file or the key is missing, or the file is damaged.</returns>
  public static bool? ReadRootMode(string? ldPlayerFolder, int index) {
    if (string.IsNullOrWhiteSpace(ldPlayerFolder) || index < 0) return null;
    var path = ConfigPath(ldPlayerFolder, index);
    try {
      return File.Exists(path) ? ParseRootMode(File.ReadAllText(path)) : null;
    }
    catch (IOException) {
      return null;
    }
    catch (UnauthorizedAccessException) {
      return null;
    }
  }

  /// <summary>Reads <c>basicSettings.rootMode</c> from the text of a configuration file.</summary>
  /// <param name="json">The file text.</param>
  /// <returns>The value, or null when the key is missing or the text is not valid JSON.</returns>
  public static bool? ParseRootMode(string? json) {
    if (string.IsNullOrWhiteSpace(json)) return null;
    try {
      using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
      if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
      if (!doc.RootElement.TryGetProperty("basicSettings.rootMode", out var value)) return null;
      return value.ValueKind switch {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null
      };
    }
    catch (JsonException) {
      return null;
    }
  }
}
