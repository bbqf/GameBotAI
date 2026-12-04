using System;
using System.Collections.Generic;

namespace GameBot.Domain.Commands.SelfReschedule;

/// <summary>
/// Registry of the OCR duration parser names. The names are compared without case.
/// The <c>ocrOffset.parser</c> field, the <c>ocrText</c> condition, and <c>POST /api/ocr/read</c> use it.
/// </summary>
public static class OcrDurationParsers {
  /// <summary>Name of the parser that uses <see cref="CooldownDurationParser"/>.</summary>
  public const string HhMmSs = "hh:mm:ss";

  /// <summary>Name of the parser that uses <see cref="ColonTolerantDurationParser"/>.</summary>
  public const string HhMmSsLenient = "hh:mm:ss-lenient";

  /// <summary>The supported parser names.</summary>
  public static IReadOnlyList<string> Names { get; } = new[] { HhMmSs, HhMmSsLenient };

  /// <summary>Returns true when the name is in the registry. The canonical name is given in <paramref name="canonical"/>.</summary>
  public static bool TryGetName(string? name, out string canonical) {
    var trimmed = name?.Trim();
    foreach (var known in Names) {
      if (string.Equals(known, trimmed, StringComparison.OrdinalIgnoreCase)) {
        canonical = known;
        return true;
      }
    }
    canonical = string.Empty;
    return false;
  }

  /// <summary>Parses the text with the named parser. The name must be a canonical name from the registry.</summary>
  public static bool TryParse(string canonicalName, string? text, out TimeSpan value) {
    switch (canonicalName) {
      case HhMmSs:
        return CooldownDurationParser.TryParse(text, out value);
      case HhMmSsLenient:
        return ColonTolerantDurationParser.TryParse(text, out value);
      default:
        value = default;
        return false;
    }
  }
}
