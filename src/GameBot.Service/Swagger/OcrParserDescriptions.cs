namespace GameBot.Service.Swagger;

/// <summary>
/// One shared description of the <c>parser</c> field. The <c>POST /api/ocr/read</c> request, the <c>ocrText</c>
/// condition, and the <c>ocrOffset</c> object of <c>reschedule-self</c> use it.
/// </summary>
internal static class OcrParserDescriptions {
  internal const string ParserField =
    "A parser name: hh:mm:ss or hh:mm:ss-lenient. The name is not case-sensitive. "
    + "hh:mm:ss-lenient removes one character that is not a letter or a digit at each end. "
    + "Then 8 characters in the form HH?MM?SS, where ? is any character, give HH:MM:SS. "
    + "A digit before HH:MM:SS is ignored. "
    + "Minutes and seconds must be 59 or less. "
    + "Other text uses the hh:mm:ss rules. "
    + "For example, 01206722) gives 01:06:22 and 901:47:53 gives 01:47:53.";
}
