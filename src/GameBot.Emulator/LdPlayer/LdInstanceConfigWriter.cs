using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using GameBot.Emulator.Adb;

namespace GameBot.Emulator.LdPlayer;

/// <summary>
/// Writes the frame rate of one LDPlayer instance (feature 234, research.md R-004). <c>ldconsole modify</c> has no option
/// for it, so the writer changes the key <c>basicSettings.fps</c> in the configuration file of a stopped instance. All
/// other keys stay as they are.
/// </summary>
public static partial class LdInstanceConfigWriter {
  [GeneratedRegex("(\"basicSettings\\.fps\"\\s*:\\s*)(-?\\d+)", RegexOptions.None, 1000)]
  private static partial Regex FpsPattern();

  /// <summary>Changes <c>basicSettings.fps</c> in the configuration file of an instance.</summary>
  /// <param name="ldPlayerFolder">The folder of <c>ldconsole.exe</c>.</param>
  /// <param name="index">The LDPlayer index.</param>
  /// <param name="fps">The new value.</param>
  /// <returns>True when the file has the new value. False when the file is missing, damaged, or locked. A damaged file stays as it is.</returns>
  public static bool WriteFrameRate(string ldPlayerFolder, int index, int fps) {
    var path = LdInstanceConfigReader.ConfigPath(ldPlayerFolder, index);
    try {
      if (!File.Exists(path)) return false;
      var text = File.ReadAllText(path);
      var updated = ChangeFrameRate(text, fps);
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

  /// <summary>Changes the frame rate in the text of a configuration file.</summary>
  /// <param name="json">The file text.</param>
  /// <param name="fps">The new value.</param>
  /// <returns>The new text, or null when the text is not a JSON object.</returns>
  public static string? ChangeFrameRate(string json, int fps) {
    try {
      var node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
      if (node is not JsonObject obj) return null;
      var value = fps.ToString(CultureInfo.InvariantCulture);
      var pattern = FpsPattern();
      if (obj.ContainsKey("basicSettings.fps") && pattern.IsMatch(json)) {
        return pattern.Replace(json, m => m.Groups[1].Value + value, 1);
      }
      obj["basicSettings.fps"] = fps;
      var options = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
      using var stream = new MemoryStream();
      using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, IndentSize = 4, Encoder = options.Encoder })) {
        obj.WriteTo(writer);
      }
      return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
    catch (JsonException) {
      return null;
    }
  }
}
