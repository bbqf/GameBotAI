using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using GameBot.Emulator.Adb;

namespace GameBot.Emulator.LdPlayer;

/// <summary>
/// Writes values in the configuration file of a stopped LDPlayer instance (feature 234, research.md R-004).
/// <c>ldconsole modify</c> has no option for the frame rate (<c>basicSettings.fps</c>) or for ADB debugging
/// (<c>basicSettings.adbDebug</c>), so the writer changes these keys in the file. All other keys stay as they are.
/// </summary>
public static class LdInstanceConfigWriter {
  /// <summary>The key of the frame rate.</summary>
  public const string FrameRateKey = "basicSettings.fps";

  /// <summary>
  /// The key of ADB debugging. The value 1 is "open local connection". An instance from <c>ldconsole add</c> does not
  /// have this key, and then LDPlayer does not open ADB. GameBot cannot control an instance without ADB.
  /// </summary>
  public const string AdbDebugKey = "basicSettings.adbDebug";

  /// <summary>
  /// The keys of the player window size. <c>ldconsole modify --resolution</c> writes -1 into them (LDPlayer 9). Instances
  /// that work have 0 (size from the resolution). With -1, a new instance opened a borderless window with a wrong size,
  /// and Android did not finish its start.
  /// </summary>
  public static readonly IReadOnlyList<string> WindowSizeKeys = ["basicSettings.width", "basicSettings.height", "basicSettings.realWidth", "basicSettings.realHeigh"];

  private static readonly JsonDocumentOptions ParseOptions = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

  /// <summary>Changes <c>basicSettings.fps</c> in the configuration file of an instance.</summary>
  /// <param name="ldPlayerFolder">The folder of <c>ldconsole.exe</c>.</param>
  /// <param name="index">The LDPlayer index.</param>
  /// <param name="fps">The new value.</param>
  /// <returns>True when the file has the new value. False when the file is missing, damaged, or locked. A damaged file stays as it is.</returns>
  public static bool WriteFrameRate(string ldPlayerFolder, int index, int fps) => WriteInt(ldPlayerFolder, index, FrameRateKey, fps);

  /// <summary>Sets <c>basicSettings.adbDebug</c> to 1 when it has a different value or is missing.</summary>
  /// <param name="ldPlayerFolder">The folder of <c>ldconsole.exe</c>.</param>
  /// <param name="index">The LDPlayer index.</param>
  /// <returns>True when the file has the value 1. False when the file is missing, damaged, or locked.</returns>
  public static bool EnableAdbDebug(string ldPlayerFolder, int index) => WriteInt(ldPlayerFolder, index, AdbDebugKey, 1);

  /// <summary>Sets each window size key that has a value below 0 to 0. Keys that are missing or 0 or more stay.</summary>
  /// <param name="ldPlayerFolder">The folder of <c>ldconsole.exe</c>.</param>
  /// <param name="index">The LDPlayer index.</param>
  /// <returns>True when no key has a value below 0 after the call. False when the file is missing, damaged, or locked.</returns>
  public static bool ResetWindowSize(string ldPlayerFolder, int index) {
    var path = LdInstanceConfigReader.ConfigPath(ldPlayerFolder, index);
    try {
      if (!File.Exists(path)) return false;
      var text = File.ReadAllText(path);
      var updated = ResetWindowSize(text);
      if (updated is null) return false;
      if (updated != text) {
        var temp = path + ".gamebot.tmp";
        File.WriteAllText(temp, updated);
        File.Move(temp, path, overwrite: true);
      }
      return true;
    }
    catch (IOException) {
      return false;
    }
    catch (UnauthorizedAccessException) {
      return false;
    }
  }

  /// <summary>Sets each window size key with a value below 0 to 0 in the text of a configuration file.</summary>
  /// <param name="json">The file text.</param>
  /// <returns>The new text, or null when the text is not a JSON object.</returns>
  public static string? ResetWindowSize(string json) {
    try {
      if (JsonNode.Parse(json, documentOptions: ParseOptions) is not JsonObject obj) return null;
      var text = json;
      foreach (var key in WindowSizeKeys) {
        if (obj[key] is JsonValue value && value.TryGetValue<int>(out var number) && number < 0) {
          text = ChangeInt(text, key, 0);
          if (text is null) return null;
        }
      }
      return text;
    }
    catch (JsonException) {
      return null;
    }
  }

  /// <summary>Tells if ADB debugging is on in the configuration file of an instance.</summary>
  /// <param name="ldPlayerFolder">The folder of <c>ldconsole.exe</c>.</param>
  /// <param name="index">The LDPlayer index.</param>
  /// <returns>True when the value is not 0. False when the key is 0 or missing. Null when the file is missing or damaged.</returns>
  public static bool? IsAdbDebugOn(string ldPlayerFolder, int index) {
    var path = LdInstanceConfigReader.ConfigPath(ldPlayerFolder, index);
    try {
      if (!File.Exists(path)) return null;
      using var doc = JsonDocument.Parse(File.ReadAllText(path), ParseOptions);
      if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
      return doc.RootElement.TryGetProperty(AdbDebugKey, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number != 0;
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

  /// <summary>Changes the frame rate in the text of a configuration file.</summary>
  /// <param name="json">The file text.</param>
  /// <param name="fps">The new value.</param>
  /// <returns>The new text, or null when the text is not a JSON object.</returns>
  public static string? ChangeFrameRate(string json, int fps) => ChangeInt(json, FrameRateKey, fps);

  /// <summary>Changes a whole-number key in the text of a configuration file. A missing key is added.</summary>
  /// <param name="json">The file text.</param>
  /// <param name="key">The key, for example <c>basicSettings.fps</c>.</param>
  /// <param name="value">The new value.</param>
  /// <returns>The new text, or null when the text is not a JSON object.</returns>
  public static string? ChangeInt(string json, string key, int value) {
    ArgumentException.ThrowIfNullOrEmpty(key);
    try {
      var node = JsonNode.Parse(json, documentOptions: ParseOptions);
      if (node is not JsonObject obj) return null;
      var text = value.ToString(CultureInfo.InvariantCulture);
      // Change only the number when the key is there, so the rest of the file stays as it is.
      var pattern = new Regex("(\"" + Regex.Escape(key) + "\"\\s*:\\s*)(-?\\d+)", RegexOptions.None, TimeSpan.FromSeconds(1));
      if (obj.ContainsKey(key) && pattern.IsMatch(json)) {
        return pattern.Replace(json, m => m.Groups[1].Value + text, 1);
      }
      obj[key] = value;
      var encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
      using var stream = new MemoryStream();
      using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, IndentSize = 4, Encoder = encoder })) {
        obj.WriteTo(writer);
      }
      return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
    catch (JsonException) {
      return null;
    }
  }

  private static bool WriteInt(string ldPlayerFolder, int index, string key, int value) {
    var path = LdInstanceConfigReader.ConfigPath(ldPlayerFolder, index);
    try {
      if (!File.Exists(path)) return false;
      var text = File.ReadAllText(path);
      var updated = ChangeInt(text, key, value);
      if (updated is null) return false;
      if (updated != text) {
        var temp = path + ".gamebot.tmp";
        File.WriteAllText(temp, updated);
        File.Move(temp, path, overwrite: true);
      }
      return true;
    }
    catch (IOException) {
      return false;
    }
    catch (UnauthorizedAccessException) {
      return false;
    }
  }
}
