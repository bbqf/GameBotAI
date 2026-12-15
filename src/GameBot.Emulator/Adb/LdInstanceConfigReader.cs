using System.Globalization;
using System.Text.Json;
using GameBot.Domain.Emulators;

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

  /// <summary>Reads the settings of an instance (feature 234, research.md R-003).</summary>
  /// <param name="ldPlayerFolder">The folder of <c>ldconsole.exe</c>, or null.</param>
  /// <param name="index">The LDPlayer index.</param>
  /// <returns>The settings. A value that is missing, or a missing file, gives null for the value.</returns>
  public static EmulatorSettings ReadSettings(string? ldPlayerFolder, int index) {
    if (string.IsNullOrWhiteSpace(ldPlayerFolder) || index < 0) return new EmulatorSettings();
    var path = ConfigPath(ldPlayerFolder, index);
    try {
      var settings = File.Exists(path) ? ParseSettings(File.ReadAllText(path)) : new EmulatorSettings();
      return settings with { GlobalFrameRate = ReadGlobalFrameRate(ldPlayerFolder) };
    }
    catch (IOException) {
      return new EmulatorSettings();
    }
    catch (UnauthorizedAccessException) {
      return new EmulatorSettings();
    }
  }

  /// <summary>Reads the nine settings from the text of a configuration file.</summary>
  /// <param name="json">The file text.</param>
  /// <returns>The settings. Damaged JSON gives only null values.</returns>
  public static EmulatorSettings ParseSettings(string? json) {
    if (string.IsNullOrWhiteSpace(json)) return new EmulatorSettings();
    try {
      using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
      var root = doc.RootElement;
      if (root.ValueKind != JsonValueKind.Object) return new EmulatorSettings();
      int? width = null;
      int? height = null;
      if (root.TryGetProperty("advancedSettings.resolution", out var resolution) && resolution.ValueKind == JsonValueKind.Object) {
        width = Int(resolution, "width");
        height = Int(resolution, "height");
      }
      return new EmulatorSettings {
        Width = width,
        Height = height,
        Dpi = Int(root, "advancedSettings.resolutionDpi"),
        CpuCores = Int(root, "advancedSettings.cpuCount"),
        MemoryMb = Int(root, "advancedSettings.memorySize"),
        FrameRate = Int(root, "basicSettings.fps"),
        LockWindow = Bool(root, "basicSettings.lockWindow"),
        AutoRotate = Bool(root, "basicSettings.autoRotate"),
        Root = Bool(root, "basicSettings.rootMode")
      };
    }
    catch (JsonException) {
      return new EmulatorSettings();
    }
  }

  /// <summary>Reads the global frame rate from <c>vms\config\leidians.config</c>.</summary>
  /// <param name="ldPlayerFolder">The folder of <c>ldconsole.exe</c>, or null.</param>
  /// <returns>The value, or null when it is not known.</returns>
  public static int? ReadGlobalFrameRate(string? ldPlayerFolder) {
    if (string.IsNullOrWhiteSpace(ldPlayerFolder)) return null;
    try {
      var path = Path.Combine(ldPlayerFolder, "vms", "config", "leidians.config");
      return File.Exists(path) ? ParseGlobalFrameRate(File.ReadAllText(path)) : null;
    }
    catch (IOException) {
      return null;
    }
    catch (UnauthorizedAccessException) {
      return null;
    }
  }

  /// <summary>Reads <c>framesPerSecond</c> from the text of <c>leidians.config</c>.</summary>
  /// <param name="json">The file text.</param>
  /// <returns>The value, or null.</returns>
  public static int? ParseGlobalFrameRate(string? json) {
    if (string.IsNullOrWhiteSpace(json)) return null;
    try {
      using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
      return doc.RootElement.ValueKind == JsonValueKind.Object ? Int(doc.RootElement, "framesPerSecond") : null;
    }
    catch (JsonException) {
      return null;
    }
  }

  /// <summary>
  /// Gives a short fingerprint of the device identity (IMEI and Android ID) of an instance. GameBot uses it only to check
  /// that a new identity differs from the old one. The identity values never leave this method.
  /// </summary>
  /// <param name="ldPlayerFolder">The folder of <c>ldconsole.exe</c>, or null.</param>
  /// <param name="index">The LDPlayer index.</param>
  /// <returns>The fingerprint, or null when the values are not known.</returns>
  public static string? ReadIdentityFingerprint(string? ldPlayerFolder, int index) {
    if (string.IsNullOrWhiteSpace(ldPlayerFolder) || index < 0) return null;
    try {
      var path = ConfigPath(ldPlayerFolder, index);
      if (!File.Exists(path)) return null;
      using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
      var root = doc.RootElement;
      if (root.ValueKind != JsonValueKind.Object) return null;
      var imei = root.TryGetProperty("propertySettings.phoneIMEI", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null;
      var androidId = root.TryGetProperty("propertySettings.phoneAndroidId", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
      if (imei is null && androidId is null) return null;
      var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(imei + "|" + androidId));
      return Convert.ToHexString(bytes, 0, 8);
    }
    catch (JsonException) {
      return null;
    }
    catch (IOException) {
      return null;
    }
    catch (UnauthorizedAccessException) {
      return null;
    }
  }

  private static int? Int(JsonElement element, string name) =>
    element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;

  private static bool? Bool(JsonElement element, string name) =>
    element.TryGetProperty(name, out var value) ? value.ValueKind switch {
      JsonValueKind.True => true,
      JsonValueKind.False => false,
      _ => null
    } : null;
}
