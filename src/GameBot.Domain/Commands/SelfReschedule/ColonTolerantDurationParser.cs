using System;

namespace GameBot.Domain.Commands.SelfReschedule;

/// <summary>
/// Pure helper that reads a countdown from damaged OCR text. It removes all white space (also inside
/// the text, so <c>701: 24:27</c> gives 01:24:27), applies the
/// letter-to-digit corrections, and removes one character that is not a letter or a digit at each end.
/// Then 8 characters in the form HH?MM?SS, where ? is any character, give HH:MM:SS. Minutes and
/// seconds must be 59 or less. A digit before a form HH:MM:SS with real colons is ignored.
/// Then 3 or 4 digits, one separator, and 2 digits (after the first digit) give H?HMM:SS.
/// Other text uses the <c>hh:mm:ss</c> rules of <see cref="CooldownDurationParser"/>, but a value
/// with a minute field above 59 gives no value.
/// For example, <c>01206722)</c> gives 01:06:22, <c>01=06:22</c> gives 01:06:22,
/// <c>901:47:53</c> gives 01:47:53, and <c>0156:11</c> gives 01:56:11.
/// </summary>
public static class ColonTolerantDurationParser {
  private const int ExpectedLength = 8;

  /// <summary>Attempts to read a duration from the OCR text. Returns false when there is no value.</summary>
  public static bool TryParse(string? ocrText, out TimeSpan value) {
    value = default;
    if (string.IsNullOrWhiteSpace(ocrText)) {
      return false;
    }

    var compact = RemoveWhiteSpace(ocrText);
    var text = CooldownDurationParser.NormalizeDigits(compact);
    if (text.Length > 0 && !char.IsLetterOrDigit(text[0])) {
      text = text[1..];
    }
    if (text.Length > 0 && !char.IsLetterOrDigit(text[^1])) {
      text = text[..^1];
    }

    // Positional rule: exactly 8 characters, digits at the digit places.
    if (text.Length == ExpectedLength && HasDigitPlaces(text, 0)) {
      if (TryRead(text, 0, out value)) {
        return true;
      }
      value = default;
      return TryParsePlain(compact, needThreePart: true, out value);
    }

    // Stray-digit rule: a digit before a form DD:DD:DD with real colons.
    if (text.Length > ExpectedLength && IsDigit(text[^(ExpectedLength + 1)])) {
      var start = text.Length - ExpectedLength;
      if (HasDigitPlaces(text, start) && text[start + 2] == ':' && text[start + 5] == ':'
          && TryRead(text, start, out value)) {
        return true;
      }
      value = default;
    }

    // Hours and minutes rule: 3 or 4 digits, one separator, 2 digits, after the first digit.
    if (TryReadHoursAndMinutes(text, out value)) {
      return true;
    }
    value = default;

    return TryParsePlain(compact, needThreePart: false, out value);
  }

  // Removes all white space characters. Gives the same instance when the text has none.
  private static string RemoveWhiteSpace(string text) {
    var count = 0;
    foreach (var c in text) {
      if (char.IsWhiteSpace(c)) {
        count++;
      }
    }
    if (count == 0) {
      return text;
    }

    return string.Create(text.Length - count, text, static (span, source) => {
      var index = 0;
      foreach (var c in source) {
        if (!char.IsWhiteSpace(c)) {
          span[index++] = c;
        }
      }
    });
  }

  // Uses the hh:mm:ss rules. Gives no value when the minute field is above 59.
  private static bool TryParsePlain(string ocrText, bool needThreePart, out TimeSpan value) {
    if (CooldownDurationParser.TryParse(ocrText, out var plain, out var isThreePart, out var minuteField)
        && minuteField <= 59 && (!needThreePart || isThreePart)) {
      value = plain;
      return true;
    }
    value = default;
    return false;
  }

  private static bool TryReadHoursAndMinutes(string text, out TimeSpan value) {
    value = default;
    var first = 0;
    while (first < text.Length && !IsDigit(text[first])) {
      first++;
    }
    if (first == text.Length) {
      return false;
    }

    var rest = text.AsSpan(first);
    if (rest.Length is not (6 or 7)) {
      return false;
    }
    var separator = rest[^3];
    if (char.IsLetterOrDigit(separator) || char.IsWhiteSpace(separator)) {
      return false;
    }
    for (var i = 0; i < rest.Length; i++) {
      if (i != rest.Length - 3 && !IsDigit(rest[i])) {
        return false;
      }
    }

    var minutes = Pair(rest[^5], rest[^4]);
    var seconds = Pair(rest[^2], rest[^1]);
    var hours = rest.Length == 6 ? rest[0] - '0' : Pair(rest[0], rest[1]);
    if (minutes > 59 || seconds > 59) {
      return false;
    }

    value = new TimeSpan(hours, minutes, seconds);
    return true;
  }

  private static bool HasDigitPlaces(string text, int start) =>
    IsDigit(text[start]) && IsDigit(text[start + 1]) && IsDigit(text[start + 3])
    && IsDigit(text[start + 4]) && IsDigit(text[start + 6]) && IsDigit(text[start + 7]);

  private static bool TryRead(string text, int start, out TimeSpan value) {
    value = default;
    var hours = Pair(text[start], text[start + 1]);
    var minutes = Pair(text[start + 3], text[start + 4]);
    var seconds = Pair(text[start + 6], text[start + 7]);
    if (minutes > 59 || seconds > 59) {
      return false;
    }

    value = new TimeSpan(hours, minutes, seconds);
    return true;
  }

  private static bool IsDigit(char c) => c is >= '0' and <= '9';

  private static int Pair(char tens, char ones) => ((tens - '0') * 10) + (ones - '0');
}
