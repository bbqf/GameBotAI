using System.Text;

namespace GameBot.UnitTests.ApkPure;

/// <summary>
/// Hand-made APKPure answers in the form of the live answer (research.md R-011): a protocol buffer with the kind
/// (<c>XAPK</c> or <c>APK</c>), the field <c>J</c>, a varint length, and the address. No store text of the game.
/// </summary>
internal static class ApkPureTestAnswers {
  public const string DefaultHost = "https://download.pureapk.com";

  /// <summary>The Base64 version part of the address, as the live service writes it.</summary>
  public static string VersionPart(string versionName, long versionCode, long size) =>
    Convert.ToBase64String(Encoding.UTF8.GetBytes($"dev=37GAMES&t=xapk&s={size}&vn={versionName}&vc={versionCode}")).TrimEnd('=');

  /// <summary>A download address with the query values of the live service.</summary>
  public static string Address(string host = DefaultHost, string versionName = "7.0.315", long versionCode = 385, long size = 1234) =>
    $"{host}/b/XAPK/Y29tLmdsb2JhbC56dG1zbGc?_fn=ZmlsZS54YXBr&k=abc&c=2%7CGAME_STRATEGY%7C{VersionPart(versionName, versionCode, size)}%7C0";

  /// <summary>An answer with one or more items.</summary>
  public static byte[] Answer(params (string Kind, string Address)[] items) {
    var bytes = new List<byte>();
    bytes.AddRange("\x0a\x05title\x1a\x04hash"u8.ToArray());
    foreach (var (kind, address) in items) {
      var url = Encoding.UTF8.GetBytes(address);
      bytes.Add((byte)'B');
      bytes.Add((byte)kind.Length);
      bytes.AddRange(Encoding.ASCII.GetBytes(kind));
      bytes.Add((byte)'J');
      var len = url.Length;
      while (len >= 0x80) {
        bytes.Add((byte)((len & 0x7F) | 0x80));
        len >>= 7;
      }
      bytes.Add((byte)len);
      bytes.AddRange(url);
      bytes.AddRange("\x52\x02ok"u8.ToArray());
    }
    return bytes.ToArray();
  }
}
