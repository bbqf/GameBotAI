using System.Text.RegularExpressions;

namespace GameBot.Domain.Installs;

/// <summary>The rules for Android package names and certificate fingerprints (feature 230).</summary>
public static partial class AndroidPackageRules {
  [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)*$", RegexOptions.CultureInvariant)]
  private static partial Regex SafePackageRegex();

  [GeneratedRegex(@"^[0-9A-Fa-f]{64}$", RegexOptions.CultureInvariant)]
  private static partial Regex HexSha256Regex();

  /// <summary>
  /// True when <paramref name="packageName"/> is a plain Android package name. The name can go into an adb shell
  /// command, so any other text is not safe.
  /// </summary>
  public static bool IsSafePackageName(string? packageName) =>
    !string.IsNullOrEmpty(packageName) && packageName.Length <= 255 && SafePackageRegex().IsMatch(packageName);

  /// <summary>
  /// Gives the normal form of a SHA-256 fingerprint (32 uppercase hex pairs with ':'), or null when the value is not
  /// 32 hex pairs. Lowercase, ':' separators, '-' separators, spaces, and no separators are accepted.
  /// </summary>
  public static string? NormalizeSha256(string? value) {
    if (string.IsNullOrWhiteSpace(value)) return null;
    var hex = value.Replace(":", string.Empty, StringComparison.Ordinal)
      .Replace("-", string.Empty, StringComparison.Ordinal)
      .Replace(" ", string.Empty, StringComparison.Ordinal)
      .Trim();
    if (!HexSha256Regex().IsMatch(hex)) return null;
    return string.Join(':', hex.ToUpperInvariant().Chunk(2).Select(c => new string(c)));
  }
}
