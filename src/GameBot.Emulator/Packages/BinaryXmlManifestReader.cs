using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace GameBot.Emulator.Packages;

/// <summary>The fields of a binary <c>AndroidManifest.xml</c> that the install needs.</summary>
public sealed record ManifestFields(string PackageName, long VersionCode, string? VersionName, string? SplitName, int? MinSdk);

/// <summary>
/// Reads the <c>manifest</c> and <c>uses-sdk</c> elements of a binary Android XML file (feature 230, research.md R-001).
/// It reads only the string pool, the resource map, and the start elements. A damaged file gives
/// <see cref="PackageReadException"/> with <c>invalid_package</c>.
/// </summary>
public static class BinaryXmlManifestReader {
  internal const ushort XmlType = 0x0003;
  internal const ushort StringPoolType = 0x0001;
  internal const ushort ResourceMapType = 0x0180;
  internal const ushort StartElementType = 0x0102;
  internal const uint Utf8Flag = 0x100;

  internal const uint VersionCodeId = 0x0101021b;
  internal const uint VersionNameId = 0x0101021c;
  internal const uint MinSdkVersionId = 0x0101020c;
  // android.R.attr.versionCodeMajor. 0x01010572 is compileSdkVersion: do not use it here.
  internal const uint VersionCodeMajorId = 0x01010576;

  private const byte TypeString = 0x03;
  private const byte TypeIntDec = 0x10;
  private const byte TypeIntHex = 0x11;
  private const int MaxSize = 16 * 1024 * 1024;

  /// <summary>Reads the fields from a stream with the binary XML file.</summary>
  public static ManifestFields Read(Stream stream) {
    ArgumentNullException.ThrowIfNull(stream);
    using var buffer = new MemoryStream();
    var chunk = new byte[81920];
    int n;
    while ((n = stream.Read(chunk, 0, chunk.Length)) > 0) {
      if (buffer.Length + n > MaxSize) throw Bad("The manifest is too large.");
      buffer.Write(chunk, 0, n);
    }
    return Read(buffer.ToArray());
  }

  /// <summary>Reads the fields from the bytes of the binary XML file.</summary>
  public static ManifestFields Read(byte[] data) {
    ArgumentNullException.ThrowIfNull(data);
    try {
      return Parse(data);
    }
    catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or DecoderFallbackException or OverflowException) {
      throw Bad("The manifest is damaged.", ex);
    }
  }

  private static ManifestFields Parse(ReadOnlySpan<byte> data) {
    if (data.Length < 8 || U16(data, 0) != XmlType) throw Bad("The file is not a binary XML file.");
    var total = (int)Math.Min(U32(data, 4), (uint)data.Length);
    int pos = U16(data, 2);

    string[] strings = [];
    uint[] resourceIds = [];
    string? package = null, versionName = null, split = null;
    long? versionCode = null, versionMajor = null;
    int? minSdk = null;
    var sawManifest = false;

    while (pos + 8 <= total) {
      var type = U16(data, pos);
      var headerSize = U16(data, pos + 2);
      var size = (int)U32(data, pos + 4);
      if (size < 8 || headerSize < 8 || pos + size > total) throw Bad("A chunk of the manifest is damaged.");
      var body = data.Slice(pos, size);

      switch (type) {
        case StringPoolType:
          strings = ReadStringPool(body);
          break;
        case ResourceMapType:
          resourceIds = new uint[(size - headerSize) / 4];
          for (var i = 0; i < resourceIds.Length; i++) resourceIds[i] = U32(body, headerSize + (i * 4));
          break;
        case StartElementType: {
          var name = Str(strings, U32(body, 20));
          if (name == "manifest") {
            sawManifest = true;
            foreach (var (attrName, resId, raw, valueType, value) in Attributes(body, strings, resourceIds)) {
              if (resId == VersionCodeId || (resId == 0 && attrName == "versionCode")) versionCode = Int(raw, valueType, value);
              else if (resId == VersionCodeMajorId || (resId == 0 && attrName == "versionCodeMajor")) versionMajor = Int(raw, valueType, value);
              else if (resId == VersionNameId || (resId == 0 && attrName == "versionName")) versionName = raw ?? value.ToString(CultureInfo.InvariantCulture);
              else if (attrName == "package") package = raw;
              else if (attrName == "split") split = raw;
            }
          }
          else if (name == "uses-sdk") {
            foreach (var (attrName, resId, raw, valueType, value) in Attributes(body, strings, resourceIds)) {
              if (resId == MinSdkVersionId || (resId == 0 && attrName == "minSdkVersion")) {
                var v = Int(raw, valueType, value);
                minSdk = v is null ? null : (int)v.Value;
              }
            }
          }
          break;
        }
      }

      pos += size;
    }

    if (!sawManifest || string.IsNullOrWhiteSpace(package)) throw Bad("The manifest has no package name.");
    var code = (versionCode ?? 0) & 0xFFFFFFFFL;
    if (versionMajor is { } major) code |= (major & 0xFFFFFFFFL) << 32;
    return new ManifestFields(package, code, versionName, string.IsNullOrEmpty(split) ? null : split, minSdk);
  }

  private static List<(string Name, uint ResId, string? Raw, byte Type, uint Value)> Attributes(ReadOnlySpan<byte> body, string[] strings, uint[] resourceIds) {
    // Start element: header (16) + ns (4) + name (4) + attributeStart (2) + attributeSize (2) + attributeCount (2) + ...
    var attrStart = U16(body, 24);
    var attrSize = U16(body, 26);
    var count = U16(body, 28);
    if (attrSize < 20) throw Bad("An attribute of the manifest is damaged.");
    var list = new List<(string, uint, string?, byte, uint)>(count);
    for (var i = 0; i < count; i++) {
      var a = 16 + attrStart + (i * attrSize);
      var nameIndex = U32(body, a + 4);
      var rawIndex = U32(body, a + 8);
      var valueType = body[a + 15];
      var value = U32(body, a + 16);
      var resId = nameIndex < resourceIds.Length ? resourceIds[nameIndex] : 0u;
      var raw = rawIndex != uint.MaxValue ? Str(strings, rawIndex) : valueType == TypeString ? Str(strings, value) : null;
      list.Add((Str(strings, nameIndex) ?? string.Empty, resId, raw, valueType, value));
    }
    return list;
  }

  private static long? Int(string? raw, byte type, uint value) {
    if (type is TypeIntDec or TypeIntHex) return value;
    return long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
  }

  private static string[] ReadStringPool(ReadOnlySpan<byte> chunk) {
    var count = (int)U32(chunk, 8);
    var flags = U32(chunk, 16);
    var stringsStart = (int)U32(chunk, 20);
    if (count < 0 || count > 1_000_000 || 28 + (count * 4L) > chunk.Length) throw Bad("The string pool is damaged.");
    var utf8 = (flags & Utf8Flag) != 0;
    var result = new string[count];
    for (var i = 0; i < count; i++) {
      var p = stringsStart + (int)U32(chunk, 28 + (i * 4));
      result[i] = utf8 ? Utf8At(chunk, p) : Utf16At(chunk, p);
    }
    return result;
  }

  private static string Utf8At(ReadOnlySpan<byte> s, int p) {
    // UTF-16 length (1 or 2 bytes), then UTF-8 length (1 or 2 bytes), then the bytes.
    p += (s[p] & 0x80) != 0 ? 2 : 1;
    int len = s[p];
    if ((len & 0x80) != 0) {
      len = ((len & 0x7F) << 8) | s[p + 1];
      p += 2;
    }
    else {
      p += 1;
    }
    return Encoding.UTF8.GetString(s.Slice(p, len));
  }

  private static string Utf16At(ReadOnlySpan<byte> s, int p) {
    int len = U16(s, p);
    if ((len & 0x8000) != 0) {
      len = ((len & 0x7FFF) << 16) | U16(s, p + 2);
      p += 4;
    }
    else {
      p += 2;
    }
    return Encoding.Unicode.GetString(s.Slice(p, len * 2));
  }

  private static string? Str(string[] strings, uint index) => index < strings.Length ? strings[index] : null;

  private static ushort U16(ReadOnlySpan<byte> s, int p) => BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(p, 2));

  private static uint U32(ReadOnlySpan<byte> s, int p) => BinaryPrimitives.ReadUInt32LittleEndian(s.Slice(p, 4));

  private static PackageReadException Bad(string message, Exception? inner = null) => new("invalid_package", message, inner);
}
