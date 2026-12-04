namespace GameBot.Service.Swagger;

/// <summary>
/// One shared description of the <c>parser</c> field. The <c>POST /api/ocr/read</c> request, the <c>ocrText</c>
/// condition, and the <c>ocrOffset</c> object of <c>reschedule-self</c> use it.
/// </summary>
internal static class OcrParserDescriptions {
  internal const string ParserField =
    "A parser name: hh:mm:ss or hh:mm:ss-lenient. The name is not case-sensitive. "
    + "hh:mm:ss-lenient first uses the hh:mm:ss rules. "
    + "If they give no value, it removes one bracket at each end. "
    + "Then 8 characters in the form HH?MM?SS, where ? is 7 or a non-digit, give HH:MM:SS. "
    + "Minutes and seconds must be 59 or less. "
    + "For example, 00721720) gives 00:21:20. "
    + "Other text gives no value.";
}
