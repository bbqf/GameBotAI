using System.Globalization;
using System.Text;

namespace GameBot.Emulator.ApkPure;

/// <summary>The download that the APKPure answer gives.</summary>
/// <param name="Address">The download address.</param>
/// <param name="IsXapk">True for an <c>.xapk</c> archive, false for an <c>.apk</c> file.</param>
/// <param name="VersionName">The version name, or null.</param>
/// <param name="VersionCode">The version code, or null.</param>
/// <param name="SizeBytes">The size in bytes, or null.</param>
public sealed record ApkPureDownload(Uri Address, bool IsXapk, string? VersionName, long? VersionCode, long? SizeBytes) {
  /// <summary>The file name of the download.</summary>
  public string FileName => IsXapk ? "download.xapk" : "download.apk";
}

/// <summary>
/// Reads the binary answer of the APKPure version request (feature 230, research.md R-011). The answer is a protocol
/// buffer. The parser finds the first <c>XAPK</c> or <c>APK</c> kind, then the field <c>J</c> with the download
/// address. It reads the length as a varint, not as two fixed bytes. It uses only the first match.
/// </summary>
public static class ApkPureAnswerParser {
  private static readonly byte[] ApkMarker = "APKJ"u8.ToArray();

  /// <summary>Gives the first download, or null with the reason.</summary>
  public static ApkPureDownload? Parse(ReadOnlySpan<byte> answer, out string reason) {
    var at = answer.IndexOf(ApkMarker);
    if (at < 0) {
      reason = "The answer has no download address.";
      return null;
    }

    var isXapk = at > 0 && answer[at - 1] == (byte)'X';
    var p = at + ApkMarker.Length;
    if (!TryReadVarint(answer, ref p, out var length) || length <= 0 || length > 8192 || p + length > answer.Length) {
      reason = "The download address in the answer is damaged.";
      return null;
    }

    var text = Encoding.UTF8.GetString(answer.Slice(p, (int)length));
    if (!Uri.TryCreate(text, UriKind.Absolute, out var address)) {
      reason = "The download address in the answer is not valid.";
      return null;
    }

    if (!ApkPureApi.IsAllowedDownload(address)) {
      reason = $"The download address {address.Scheme}://{address.Host} is not an allowed https host.";
      return null;
    }

    var (versionName, versionCode, size) = ReadVersion(address);
    reason = string.Empty;
    return new ApkPureDownload(address, isXapk, versionName, versionCode, size);
  }

  // The query value "c" has parts split at '|'. Its third part is Base64 of "dev=..&t=xapk&s=<size>&vn=<name>&vc=<code>".
  internal static (string? VersionName, long? VersionCode, long? Size) ReadVersion(Uri address) {
    var c = QueryValue(address, "c");
    var parts = c?.Split('|');
    if (parts is not { Length: >= 3 }) return (null, null, null);
    var decoded = DecodeBase64(parts[2]);
    if (decoded is null) return (null, null, null);

    string? vn = null;
    long? vc = null, s = null;
    foreach (var pair in decoded.Split('&')) {
      var eq = pair.IndexOf('=', StringComparison.Ordinal);
      if (eq <= 0) continue;
      var key = pair[..eq];
      var value = Uri.UnescapeDataString(pair[(eq + 1)..]);
      switch (key) {
        case "vn": vn = value; break;
        case "vc" when long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var code): vc = code; break;
        case "s" when long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var size): s = size; break;
      }
    }
    return (vn, vc, s);
  }

  private static string? QueryValue(Uri address, string name) {
    foreach (var pair in address.Query.TrimStart('?').Split('&')) {
      var eq = pair.IndexOf('=', StringComparison.Ordinal);
      if (eq > 0 && pair[..eq] == name) return Uri.UnescapeDataString(pair[(eq + 1)..]);
    }
    return null;
  }

  private static string? DecodeBase64(string value) {
    var text = value.Replace('-', '+').Replace('_', '/');
    text = text.PadRight(text.Length + ((4 - (text.Length % 4)) % 4), '=');
    try {
      return Encoding.UTF8.GetString(Convert.FromBase64String(text));
    }
    catch (FormatException) {
      return null;
    }
  }

  private static bool TryReadVarint(ReadOnlySpan<byte> data, ref int p, out long value) {
    value = 0;
    for (var shift = 0; shift < 35 && p < data.Length; shift += 7) {
      var b = data[p++];
      value |= (long)(b & 0x7F) << shift;
      if ((b & 0x80) == 0) return true;
    }
    return false;
  }
}
