namespace GameBot.Service.Swagger;

/// <summary>
/// One shared description of the <c>parser</c> field. The <c>POST /api/ocr/read</c> request, the <c>ocrText</c>
/// condition, and the <c>ocrOffset</c> object of <c>reschedule-self</c> use it.
/// </summary>
internal static class OcrParserDescriptions {
  internal const string ParserField =
    "A parser name: hh:mm:ss or hh:mm:ss-lenient. The name is not case-sensitive. "
    + "hh:mm:ss-lenient first removes all white space. "
    + "It reads O and o as 0, and I, l and | as 1 (OIE22E26 gives 01:22:26). "
    + "Then it removes one character that is not a letter or a digit at each end. "
    + "Then 8 characters in the form HH?MM?SS, where ? is any character, give HH:MM:SS. "
    + "A digit before HH:MM:SS is ignored. "
    + "Then 3 or 4 digits, one separator, and 2 digits give H?HMM:SS. "
    + "Letters and marks before the first digit are ignored for this form. "
    + "Minutes and seconds must be 59 or less. "
    + "Other text uses the hh:mm:ss rules, but a minute field above 59 gives no value. "
    + "When no rule gives a value, an N at a digit position of HH?MM?SS is read as 0 (ON207:41 gives 00:07:41). "
    + "Then 9 characters give the value of the one window of 8 characters with two equal separators and a digit as the extra character (007227317 gives 00:22:31). "
    + "For example, 01206722) gives 01:06:22, 901:47:53 gives 01:47:53, 701: 24:27 gives 01:24:27, and 0156:11 gives 01:56:11.";
}
