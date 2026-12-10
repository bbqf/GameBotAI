using System.Text.Json;

namespace GameBot.IntegrationTests.ExecutionLogs;

/// <summary>
/// Feature 229: the execution log store reads each entry from disk, so the attribute values of a detail item are
/// <see cref="JsonElement"/> values, not the objects that the run added. This helper gives the text of a string value
/// in both forms.
/// </summary>
internal static class LogAttributeText {
  /// <summary>The text of a string attribute value, or null when the value is not a string.</summary>
  public static string? Of(object? value) => value switch {
    string s => s,
    JsonElement { ValueKind: JsonValueKind.String } e => e.GetString(),
    _ => null
  };

  /// <summary>
  /// The plain value of an attribute: a JSON string gives a string, a JSON true or false gives a bool, and other
  /// values stay as they are.
  /// </summary>
  public static object? Plain(object? value) => value switch {
    JsonElement { ValueKind: JsonValueKind.String } e => e.GetString(),
    JsonElement { ValueKind: JsonValueKind.True } => true,
    JsonElement { ValueKind: JsonValueKind.False } => false,
    JsonElement { ValueKind: JsonValueKind.Null } => null,
    _ => value
  };
}
