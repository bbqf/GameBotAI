#pragma warning disable CA2007, CA2000, CA1849, CA1819
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace GameBot.UnitTests.Packages;

/// <summary>The signature kinds that <see cref="TestPackageBuilder"/> can add.</summary>
internal enum TestSignature { None, V1, V2, V3 }

/// <summary>The fields of one test package.</summary>
internal sealed record TestPackage {
  public string PackageName { get; init; } = "com.global.ztmslg";
  public long? VersionCode { get; init; } = 70159;
  public long? VersionCodeMajor { get; init; }
  public int? CompileSdk { get; init; }
  public string? VersionName { get; init; } = "7.0.159";
  public string? Split { get; init; }
  public int? MinSdk { get; init; } = 21;
  public bool Utf16 { get; init; }
  public IReadOnlyList<string> Abis { get; init; } = [];
  public TestSignature Signature { get; init; } = TestSignature.V2;
  public byte[]? CertificateDer { get; init; }
}

/// <summary>
/// Makes Android package files for tests (feature 230): a binary AndroidManifest.xml, lib folders, an APK Signing Block
/// v2 or v3, a v1 signature file, and .apkm and .xapk archives. No Android tools are needed.
/// </summary>
internal static class TestPackageBuilder {
  private static readonly Lazy<byte[]> DefaultCert = new(() => MakeCertificate("CN=GameBot Test Developer"));
  private static readonly Lazy<byte[]> OtherCert = new(() => MakeCertificate("CN=Someone Else"));

  /// <summary>The DER bytes of the default test certificate.</summary>
  public static byte[] DefaultCertificate => DefaultCert.Value;

  /// <summary>The DER bytes of a second test certificate.</summary>
  public static byte[] OtherCertificate => OtherCert.Value;

  /// <summary>The SHA-256 fingerprint of a certificate, as 32 uppercase hex pairs with ':'.</summary>
  public static string Sha256Of(byte[] der) => Format(SHA256.HashData(der));

#pragma warning disable CA5350 // The test compares the SHA-1 format only.
  public static string Sha1Of(byte[] der) => Format(SHA1.HashData(der));
#pragma warning restore CA5350

  /// <summary>The fingerprint of the default certificate.</summary>
  public static string DefaultSha256 => Sha256Of(DefaultCertificate);

  /// <summary>Makes a self-signed certificate and gives its DER bytes.</summary>
  public static byte[] MakeCertificate(string subject) {
    using var rsa = RSA.Create(2048);
    var request = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    using var cert = request.CreateSelfSigned(new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2050, 1, 1, 0, 0, 0, TimeSpan.Zero));
    return cert.RawData;
  }

  /// <summary>Makes the bytes of an .apk file.</summary>
  public static byte[] Apk(TestPackage p) {
    var der = p.CertificateDer ?? DefaultCertificate;
    using var buffer = new MemoryStream();
    using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true)) {
      Add(zip, "AndroidManifest.xml", Manifest(p));
      Add(zip, "classes.dex", Encoding.ASCII.GetBytes("dex\n035\0test"));
      foreach (var abi in p.Abis) Add(zip, $"lib/{abi}/libgame.so", [1, 2, 3, 4]);
      if (p.Signature == TestSignature.V1) Add(zip, "META-INF/CERT.RSA", Pkcs7(der));
    }
    var bytes = buffer.ToArray();
    return p.Signature switch {
      TestSignature.V2 => InsertSigningBlock(bytes, 0x7109871a, der),
      TestSignature.V3 => InsertSigningBlock(bytes, 0xf05368c0, der),
      _ => bytes
    };
  }

  /// <summary>Writes an .apk file and gives its path.</summary>
  public static string WriteApk(string folder, string name, TestPackage p) {
    Directory.CreateDirectory(folder);
    var path = Path.Combine(folder, name);
    File.WriteAllBytes(path, Apk(p));
    return path;
  }

  /// <summary>Makes an .apkm archive: base.apk, split files, and info.json.</summary>
  public static byte[] Apkm(TestPackage basePackage, params string[] splits) {
    using var buffer = new MemoryStream();
    using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true)) {
      Add(zip, "base.apk", Apk(basePackage));
      foreach (var split in splits) Add(zip, $"split_{split}.apk", Apk(basePackage with { Split = split, Abis = [] }));
      Add(zip, "info.json", Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { pname = basePackage.PackageName })));
    }
    return buffer.ToArray();
  }

  /// <summary>Makes an .xapk archive with a manifest.json, the package files, and expansion files.</summary>
  public static byte[] Xapk(TestPackage basePackage, IReadOnlyList<string> splits, IReadOnlyList<(string File, string InstallPath)> expansions) {
    using var buffer = new MemoryStream();
    using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true)) {
      Add(zip, $"{basePackage.PackageName}.apk", Apk(basePackage));
      foreach (var split in splits) Add(zip, $"config.{split}.apk", Apk(basePackage with { Split = $"config.{split}", Abis = [] }));
      foreach (var (file, _) in expansions) Add(zip, file, Encoding.ASCII.GetBytes("obb data"));
      var manifest = new {
        xapk_version = 2,
        package_name = basePackage.PackageName,
        version_code = basePackage.VersionCode?.ToString(System.Globalization.CultureInfo.InvariantCulture),
        expansions = expansions.Select(e => new { file = e.File, install_location = "EXTERNAL_STORAGE", install_path = e.InstallPath }).ToArray()
      };
      Add(zip, "manifest.json", Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest)));
    }
    return buffer.ToArray();
  }

  /// <summary>Makes a ZIP with the given entries (for unsafe names and other bad archives).</summary>
  public static byte[] Zip(params (string Name, byte[] Data)[] entries) {
    using var buffer = new MemoryStream();
    using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true)) {
      foreach (var (name, data) in entries) Add(zip, name, data);
    }
    return buffer.ToArray();
  }

  /// <summary>
  /// Makes the end of an APK (signing block, central directory, end record) for a file of the given virtual length.
  /// The bytes before the end are zeros. Used to check that the reader reads only the end of a large file.
  /// </summary>
  public static byte[] ApkTail(byte[] apk, long virtualLength, out long tailStart) {
    var eocd = FindEocd(apk);
    var cdOffset = BinaryPrimitives.ReadUInt32LittleEndian(apk.AsSpan(eocd + 16));
    var footer = apk.AsSpan((int)cdOffset - 24, 8);
    var blockStart = (int)cdOffset - (int)BinaryPrimitives.ReadInt64LittleEndian(footer) - 8;
    var tail = apk.AsSpan(blockStart).ToArray();
    tailStart = virtualLength - tail.Length;
    var newCd = tailStart + ((int)cdOffset - blockStart);
    BinaryPrimitives.WriteUInt32LittleEndian(tail.AsSpan(eocd - blockStart + 16), (uint)newCd);
    return tail;
  }

  // ---- binary XML ----

  /// <summary>Makes a binary AndroidManifest.xml.</summary>
  public static byte[] Manifest(TestPackage p) {
    // Attribute names with resource IDs come first, in the order of the resource map.
    var strings = new List<string> { "versionCode", "versionName", "minSdkVersion", "versionCodeMajor", "compileSdkVersion", "package", "split", "manifest", "uses-sdk", "http://schemas.android.com/apk/res/android", "android" };
    uint[] resIds = [0x0101021b, 0x0101021c, 0x0101020c, 0x01010576, 0x01010572];
    int Index(string s) {
      var i = strings.IndexOf(s);
      if (i >= 0) return i;
      strings.Add(s);
      return strings.Count - 1;
    }

    var manifestAttrs = new List<byte[]>();
    if (p.VersionCode is { } vc) manifestAttrs.Add(IntAttr(0, (uint)vc));
    if (p.VersionName is { } vn) manifestAttrs.Add(StringAttr(1, Index(vn)));
    if (p.VersionCodeMajor is { } major) manifestAttrs.Add(IntAttr(3, (uint)major));
    if (p.CompileSdk is { } compileSdk) manifestAttrs.Add(IntAttr(4, (uint)compileSdk));
    manifestAttrs.Add(StringAttr(5, Index(p.PackageName), ns: false));
    if (p.Split is { } split) manifestAttrs.Add(StringAttr(6, Index(split), ns: false));

    var chunks = new List<byte[]> {
      StringPool(strings, p.Utf16),
      ResourceMap(resIds),
      StartElement(7, manifestAttrs)
    };
    if (p.MinSdk is { } min) chunks.Add(StartElement(8, [IntAttr(2, (uint)min)]));

    var body = chunks.SelectMany(c => c).ToArray();
    var result = new byte[8 + body.Length];
    BinaryPrimitives.WriteUInt16LittleEndian(result, 0x0003);
    BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(2), 8);
    BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4), (uint)result.Length);
    body.CopyTo(result, 8);
    return result;
  }

  private static byte[] StringPool(List<string> strings, bool utf16) {
    var data = new List<byte>();
    var offsets = new List<int>();
    foreach (var s in strings) {
      offsets.Add(data.Count);
      if (utf16) {
        data.AddRange(BitConverter.GetBytes((ushort)s.Length));
        data.AddRange(Encoding.Unicode.GetBytes(s));
        data.AddRange(new byte[2]);
      }
      else {
        var bytes = Encoding.UTF8.GetBytes(s);
        data.Add((byte)s.Length);
        data.Add((byte)bytes.Length);
        data.AddRange(bytes);
        data.Add(0);
      }
    }
    while (data.Count % 4 != 0) data.Add(0);
    const int header = 28;
    var stringsStart = header + (strings.Count * 4);
    var chunk = new byte[stringsStart + data.Count];
    BinaryPrimitives.WriteUInt16LittleEndian(chunk, 0x0001);
    BinaryPrimitives.WriteUInt16LittleEndian(chunk.AsSpan(2), header);
    BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(4), (uint)chunk.Length);
    BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(8), (uint)strings.Count);
    BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(16), utf16 ? 0u : 0x100u);
    BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(20), (uint)stringsStart);
    for (var i = 0; i < offsets.Count; i++) BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(header + (i * 4)), (uint)offsets[i]);
    data.ToArray().CopyTo(chunk, stringsStart);
    return chunk;
  }

  private static byte[] ResourceMap(uint[] ids) {
    var chunk = new byte[8 + (ids.Length * 4)];
    BinaryPrimitives.WriteUInt16LittleEndian(chunk, 0x0180);
    BinaryPrimitives.WriteUInt16LittleEndian(chunk.AsSpan(2), 8);
    BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(4), (uint)chunk.Length);
    for (var i = 0; i < ids.Length; i++) BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(8 + (i * 4)), ids[i]);
    return chunk;
  }

  private static byte[] StartElement(int nameIndex, List<byte[]> attrs) {
    var chunk = new byte[36 + (attrs.Count * 20)];
    BinaryPrimitives.WriteUInt16LittleEndian(chunk, 0x0102);
    BinaryPrimitives.WriteUInt16LittleEndian(chunk.AsSpan(2), 16);
    BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(4), (uint)chunk.Length);
    BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(8), 1);
    BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(12), uint.MaxValue);
    BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(16), uint.MaxValue);
    BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(20), (uint)nameIndex);
    BinaryPrimitives.WriteUInt16LittleEndian(chunk.AsSpan(24), 20);
    BinaryPrimitives.WriteUInt16LittleEndian(chunk.AsSpan(26), 20);
    BinaryPrimitives.WriteUInt16LittleEndian(chunk.AsSpan(28), (ushort)attrs.Count);
    for (var i = 0; i < attrs.Count; i++) attrs[i].CopyTo(chunk, 36 + (i * 20));
    return chunk;
  }

  private static byte[] IntAttr(int nameIndex, uint value) => Attr(nameIndex, uint.MaxValue, 0x10, value, ns: true);

  private static byte[] StringAttr(int nameIndex, int stringIndex, bool ns = true) => Attr(nameIndex, (uint)stringIndex, 0x03, (uint)stringIndex, ns);

  private static byte[] Attr(int nameIndex, uint raw, byte type, uint data, bool ns) {
    var a = new byte[20];
    BinaryPrimitives.WriteUInt32LittleEndian(a, ns ? 8u : uint.MaxValue);
    BinaryPrimitives.WriteUInt32LittleEndian(a.AsSpan(4), (uint)nameIndex);
    BinaryPrimitives.WriteUInt32LittleEndian(a.AsSpan(8), raw);
    BinaryPrimitives.WriteUInt16LittleEndian(a.AsSpan(12), 8);
    a[15] = type;
    BinaryPrimitives.WriteUInt32LittleEndian(a.AsSpan(16), data);
    return a;
  }

  // ---- signatures ----

  private static byte[] Pkcs7(byte[] der) {
    using var cert = X509CertificateLoader.LoadCertificate(der);
    var collection = new X509Certificate2Collection { cert };
    return collection.Export(X509ContentType.Pkcs7)!;
  }

  private static byte[] InsertSigningBlock(byte[] zip, uint blockId, byte[] der) {
    var eocd = FindEocd(zip);
    var cdOffset = (int)BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(eocd + 16));

    // signers(LP) > signer(LP) > signed data(LP) > digests(LP), certificates(LP) > certificate(LP)
    var digests = Lp([]);
    var certificates = Lp(Lp(der));
    var signedData = Lp([.. digests, .. certificates, .. Lp([])]);
    var signer = Lp([.. signedData, .. Lp([]), .. Lp([1, 2, 3])]);
    var value = Lp(signer);

    var pair = new byte[12 + value.Length];
    BinaryPrimitives.WriteInt64LittleEndian(pair, 4 + value.Length);
    BinaryPrimitives.WriteUInt32LittleEndian(pair.AsSpan(8), blockId);
    value.CopyTo(pair, 12);

    var blockSize = pair.Length + 8 + 16;
    var block = new byte[8 + blockSize];
    BinaryPrimitives.WriteInt64LittleEndian(block, blockSize);
    pair.CopyTo(block, 8);
    BinaryPrimitives.WriteInt64LittleEndian(block.AsSpan(8 + pair.Length), blockSize);
    Encoding.ASCII.GetBytes("APK Sig Block 42").CopyTo(block, 16 + pair.Length);

    var result = new byte[zip.Length + block.Length];
    zip.AsSpan(0, cdOffset).CopyTo(result);
    block.CopyTo(result, cdOffset);
    zip.AsSpan(cdOffset).CopyTo(result.AsSpan(cdOffset + block.Length));
    BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(eocd + block.Length + 16), (uint)(cdOffset + block.Length));
    return result;
  }

  private static byte[] Lp(byte[] data) {
    var r = new byte[4 + data.Length];
    BinaryPrimitives.WriteInt32LittleEndian(r, data.Length);
    data.CopyTo(r, 4);
    return r;
  }

  private static int FindEocd(byte[] zip) {
    for (var i = zip.Length - 22; i >= 0; i--) {
      if (BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(i)) == 0x06054b50) return i;
    }
    throw new InvalidOperationException("No end record.");
  }

  private static void Add(ZipArchive zip, string name, byte[] data) {
    var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
    using var s = entry.Open();
    s.Write(data);
  }

  private static string Format(byte[] hash) => string.Join(':', Convert.ToHexString(hash).Chunk(2).Select(c => new string(c)));
}

/// <summary>A stream of a given length with zeros, then the given tail. It counts the bytes that the reader reads.</summary>
internal sealed class SparseTailStream(long length, byte[] tail) : Stream {
  private readonly long _tailStart = length - tail.Length;
  private long _position;

  public long BytesRead { get; private set; }

  public override bool CanRead => true;
  public override bool CanSeek => true;
  public override bool CanWrite => false;
  public override long Length => length;
  public override long Position { get => _position; set => _position = value; }

  public override int Read(byte[] buffer, int offset, int count) {
    var n = (int)Math.Min(count, length - _position);
    if (n <= 0) return 0;
    for (var i = 0; i < n; i++) {
      var p = _position + i;
      buffer[offset + i] = p >= _tailStart ? tail[p - _tailStart] : (byte)0;
    }
    _position += n;
    BytesRead += n;
    return n;
  }

  public override long Seek(long offset, SeekOrigin origin) {
    _position = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => _position + offset, _ => length + offset };
    return _position;
  }

  public override void Flush() { }
  public override void SetLength(long value) => throw new NotSupportedException();
  public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
