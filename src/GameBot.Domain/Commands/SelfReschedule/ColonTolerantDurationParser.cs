using System;

namespace GameBot.Domain.Commands.SelfReschedule;

/// <summary>
/// Pure helper that reads a countdown from OCR text where OCR reads the colons as <c>7</c> or as
/// another character. First it applies the <c>hh:mm:ss</c> rules of <see cref="CooldownDurationParser"/>.
/// If they give no value, it removes white space, applies the letter-to-digit corrections, and removes
/// one bracket at each end. Then it accepts exactly 8 characters in the form HH?MM?SS, where ? is
/// <c>7</c> or a character that is not a digit. Minutes and seconds must be 59 or less.
/// For example, <c>00721720)</c> gives 00:21:20.
/// </summary>
public static class ColonTolerantDurationParser {
  private const int ExpectedLength = 8;

  /// <summary>Attempts to read a duration from the OCR text. Returns false when there is no value.</summary>
  public static bool TryParse(string? ocrText, out TimeSpan value) {
    value = default;
    if (string.IsNullOrWhiteSpace(ocrText)) {
      return false;
    }

    if (CooldownDurationParser.TryParse(ocrText, out value)) {
      return true;
    }
    value = default;

    var text = CooldownDurationParser.NormalizeDigits(ocrText.Trim());
    if (text.Length > 0 && text[0] is '(' or '[' or '{') {
      text = text[1..];
    }
    if (text.Length > 0 && text[^1] is ')' or ']' or '}') {
      text = text[..^1];
    }

    if (text.Length != ExpectedLength) {
      return false;
    }

    if (!IsDigit(text[0]) || !IsDigit(text[1]) || !IsDigit(text[3]) || !IsDigit(text[4])
        || !IsDigit(text[6]) || !IsDigit(text[7])) {
      return false;
    }

    if (!IsColonSubstitute(text[2]) || !IsColonSubstitute(text[5])) {
      return false;
    }

    var hours = Pair(text[0], text[1]);
    var minutes = Pair(text[3], text[4]);
    var seconds = Pair(text[6], text[7]);
    if (minutes > 59 || seconds > 59) {
      return false;
    }

    value = new TimeSpan(hours, minutes, seconds);
    return true;
  }

  private static bool IsDigit(char c) => c is >= '0' and <= '9';

  private static bool IsColonSubstitute(char c) => c == '7' || !IsDigit(c);

  private static int Pair(char tens, char ones) => ((tens - '0') * 10) + (ones - '0');
}
