using System;

namespace GameBot.Domain.Commands.SelfReschedule;

/// <summary>
/// Pure helper that reads a countdown from damaged OCR text. It removes white space, applies the
/// letter-to-digit corrections, and removes one character that is not a letter or a digit at each end.
/// Then 8 characters in the form HH?MM?SS, where ? is any character, give HH:MM:SS. Minutes and
/// seconds must be 59 or less. A digit before a form HH:MM:SS with real colons is ignored.
/// Other text uses the <c>hh:mm:ss</c> rules of <see cref="CooldownDurationParser"/>.
/// For example, <c>01206722)</c> gives 01:06:22, <c>01=06:22</c> gives 01:06:22,
/// and <c>901:47:53</c> gives 01:47:53.
/// </summary>
public static class ColonTolerantDurationParser {
  private const int ExpectedLength = 8;

  /// <summary>Attempts to read a duration from the OCR text. Returns false when there is no value.</summary>
  public static bool TryParse(string? ocrText, out TimeSpan value) {
    value = default;
    if (string.IsNullOrWhiteSpace(ocrText)) {
      return false;
    }

    var text = CooldownDurationParser.NormalizeDigits(ocrText.Trim());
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
      if (CooldownDurationParser.TryParse(ocrText, out var threePart, out var isThreePart) && isThreePart) {
        value = threePart;
        return true;
      }
      return false;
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

    return CooldownDurationParser.TryParse(ocrText, out value);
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
