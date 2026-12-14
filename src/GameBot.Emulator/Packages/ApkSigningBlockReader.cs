using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace GameBot.Emulator.Packages;

/// <summary>The fingerprints of a signing certificate.</summary>
/// <param name="Sha256">32 uppercase hex pairs with <c>:</c>.</param>
/// <param name="Sha1">20 uppercase hex pairs with <c>:</c>.</param>
public sealed record CertificateFingerprint(string Sha256, string Sha1) {
  /// <summary>The fingerprints of the DER bytes of a certificate.</summary>
#pragma warning disable CA5350 // SHA-1 is only shown to compare with Exodus Privacy. The trust check uses SHA-256 only.
  public static CertificateFingerprint FromDer(ReadOnlySpan<byte> der) =>
    new(Format(SHA256.HashData(der)), Format(SHA1.HashData(der)));
#pragma warning restore CA5350

  /// <summary>Formats hash bytes as uppercase hex pairs with <c>:</c>.</summary>
  public static string Format(ReadOnlySpan<byte> hash) => string.Join(':', Convert.ToHexString(hash).Chunk(2).Select(c => new string(c)));
}

/// <summary>
/// Reads the first certificate of the first signer from the APK Signing Block (scheme v3, then v2), feature 230,
/// research.md R-001. It reads only the end of the ZIP and the block, thus some KB also for a large file. It does not
/// check the signature: Android does that at install time.
/// </summary>
public static class ApkSigningBlockReader {
  internal const uint V2BlockId = 0x7109871a;
  internal const uint V3BlockId = 0xf05368c0;
  internal static readonly byte[] Magic = Encoding.ASCII.GetBytes("APK Sig Block 42");
  private const int EocdMinSize = 22;
  private const int EocdMaxSearch = EocdMinSize + 0xFFFF;
  private const long MaxBlockSize = 64L * 1024 * 1024;

  /// <summary>Gives the fingerprint of the v3 or v2 signer, or null when the file has no signing block.</summary>
  public static CertificateFingerprint? Read(Stream stream) {
    ArgumentNullException.ThrowIfNull(stream);
    if (!stream.CanSeek || stream.Length < EocdMinSize) return null;

    var cdOffset = FindCentralDirectoryOffset(stream);
    if (cdOffset is null || cdOffset < 32) return null;

    var footer = ReadAt(stream, cdOffset.Value - 24, 24);
    if (footer is null || !footer.AsSpan(8).SequenceEqual(Magic)) return null;
    var blockSize = BinaryPrimitives.ReadInt64LittleEndian(footer);
    if (blockSize < 24 || blockSize > MaxBlockSize || blockSize + 8 > cdOffset) return null;

    var block = ReadAt(stream, cdOffset.Value - blockSize - 8, (int)(blockSize + 8));
    if (block is null) return null;
    byte[]? v2 = null, v3 = null;
    // Pairs from offset 8 up to the footer of 24 bytes: u64 length, u32 id, value.
    var pos = 8;
    var end = block.Length - 24;
    while (pos + 12 <= end) {
      var len = BinaryPrimitives.ReadInt64LittleEndian(block.AsSpan(pos));
      if (len < 4 || pos + 8 + len > end) return null;
      var id = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(pos + 8));
      var value = block.AsSpan(pos + 12, (int)len - 4).ToArray();
      if (id == V3BlockId) v3 = value;
      else if (id == V2BlockId) v2 = value;
      pos += 8 + (int)len;
    }

    var der = FirstCertificate(v3) ?? FirstCertificate(v2);
    return der is null ? null : CertificateFingerprint.FromDer(der);
  }

  /// <summary>Gives the fingerprint of the first certificate in a v1 signature file (PKCS#7), or null.</summary>
  public static CertificateFingerprint? ReadPkcs7(byte[] pkcs7) {
    ArgumentNullException.ThrowIfNull(pkcs7);
    try {
#pragma warning disable SYSLIB0057 // The PKCS#7 import is the documented way to read a v1 signature file.
      var collection = new X509Certificate2Collection();
      collection.Import(pkcs7);
#pragma warning restore SYSLIB0057
      try {
        return collection.Count == 0 ? null : CertificateFingerprint.FromDer(collection[0].RawData);
      }
      finally {
        foreach (var cert in collection) cert.Dispose();
      }
    }
    catch (CryptographicException) {
      return null;
    }
  }

  /// <summary>The certificates of the first signer: signers (LP) - signer (LP) - signed data (LP) - digests (LP), certificates (LP) - certificate (LP).</summary>
  private static byte[]? FirstCertificate(byte[]? value) {
    if (value is null) return null;
    try {
      var span = (ReadOnlySpan<byte>)value;
      var signers = LengthPrefixed(span, 0, out _);
      var signer = LengthPrefixed(signers, 0, out _);
      var signedData = LengthPrefixed(signer, 0, out _);
      LengthPrefixed(signedData, 0, out var afterDigests);
      var certificates = LengthPrefixed(signedData, afterDigests, out _);
      if (certificates.Length == 0) return null;
      return LengthPrefixed(certificates, 0, out _).ToArray();
    }
    catch (ArgumentOutOfRangeException) {
      return null;
    }
  }

  private static ReadOnlySpan<byte> LengthPrefixed(ReadOnlySpan<byte> data, int offset, out int next) {
    var len = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(offset, 4));
    if (len < 0) throw new ArgumentOutOfRangeException(nameof(data));
    next = offset + 4 + len;
    return data.Slice(offset + 4, len);
  }

  private static long? FindCentralDirectoryOffset(Stream stream) {
    var search = (int)Math.Min(stream.Length, EocdMaxSearch);
    var tail = ReadAt(stream, stream.Length - search, search);
    if (tail is null) return null;
    for (var i = tail.Length - EocdMinSize; i >= 0; i--) {
      if (BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(i)) != 0x06054b50) continue;
      var commentLength = BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(i + 20));
      if (i + EocdMinSize + commentLength != tail.Length) continue;
      return BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(i + 16));
    }
    return null;
  }

  private static byte[]? ReadAt(Stream stream, long offset, int count) {
    if (offset < 0 || count < 0 || offset + count > stream.Length) return null;
    stream.Seek(offset, SeekOrigin.Begin);
    var buffer = new byte[count];
    stream.ReadExactly(buffer);
    return buffer;
  }
}
