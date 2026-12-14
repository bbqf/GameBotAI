using System.Text.RegularExpressions;

namespace GameBot.Emulator.Packages;

/// <summary>The result of one <c>adb install</c> or <c>adb install-multiple</c> call (feature 230).</summary>
/// <param name="Success">True when Android installed the files.</param>
/// <param name="ErrorCode">The install error code (research.md R-002), or null on success.</param>
/// <param name="AndroidText">The Android failure text, for example <c>INSTALL_FAILED_VERSION_DOWNGRADE</c>, or the output.</param>
/// <param name="RetryWithoutInstaller">True when adb refused the option <c>-i</c>. The caller tries again with no installer.</param>
public sealed record AdbInstallResult(bool Success, string? ErrorCode, string? AndroidText, bool RetryWithoutInstaller);

/// <summary>
/// Reads the answer of <c>adb install</c> and gives an install error code (feature 230, research.md R-002).
/// The codes are the same text values as <c>GameBot.Domain.Installs.InstallErrorCodes</c>.
/// </summary>
public static partial class AdbInstallOutputParser {
  /// <summary>The code for each Android error that is not in the special list.</summary>
  public const string InstallFailed = "install_failed";

  private static readonly (string Prefix, string Code)[] Map = [
    ("INSTALL_FAILED_UPDATE_INCOMPATIBLE", "installed_certificate_conflict"),
    ("INSTALL_FAILED_SHARED_USER_INCOMPATIBLE", "installed_certificate_conflict"),
    ("INSTALL_FAILED_VERSION_DOWNGRADE", "version_downgrade"),
    ("INSTALL_FAILED_INSUFFICIENT_STORAGE", "insufficient_storage"),
    ("INSTALL_FAILED_OLDER_SDK", "android_too_old"),
    ("INSTALL_FAILED_NO_MATCHING_ABIS", "cpu_not_supported"),
    ("INSTALL_FAILED_MISSING_SPLIT", "split_missing"),
    ("INSTALL_FAILED_INVALID_APK", "invalid_package"),
    ("INSTALL_PARSE_FAILED_", "invalid_package"),
  ];

  /// <summary>Reads the exit code and the outputs of the install.</summary>
  /// <param name="exitCode">The exit code of adb.</param>
  /// <param name="stdout">The standard output.</param>
  /// <param name="stderr">The standard error.</param>
  /// <returns>The result. A missing "Success" line and no Android code give <see cref="InstallFailed"/>.</returns>
  public static AdbInstallResult Parse(int exitCode, string? stdout, string? stderr) {
    var text = string.Concat(stdout ?? string.Empty, "\n", stderr ?? string.Empty).Trim();

    if (IsInstallerOptionRefused(text)) return new AdbInstallResult(false, InstallFailed, Trunc(text), true);

    var match = AndroidCodeRegex().Match(text);
    if (match.Success) {
      var androidCode = match.Value;
      foreach (var (prefix, code) in Map) {
        if (androidCode.StartsWith(prefix, StringComparison.Ordinal)) return new AdbInstallResult(false, code, FailureText(text, androidCode), false);
      }
      return new AdbInstallResult(false, InstallFailed, FailureText(text, androidCode), false);
    }

    if (exitCode == 0 && SuccessRegex().IsMatch(text)) return new AdbInstallResult(true, null, null, false);

    return new AdbInstallResult(false, InstallFailed, text.Length == 0 ? "adb gave no output." : Trunc(text), false);
  }

  // Old adb versions and some emulator images refuse "-i <installer>". Then the service tries again with no -i (R-014).
  private static bool IsInstallerOptionRefused(string text) =>
    text.Contains("unknown option -i", StringComparison.OrdinalIgnoreCase)
    || text.Contains("Unknown option: -i", StringComparison.OrdinalIgnoreCase)
    || text.Contains("INSTALL_FAILED_INVALID_INSTALLER", StringComparison.Ordinal);

  private static string FailureText(string text, string androidCode) {
    var line = text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Contains(androidCode, StringComparison.Ordinal));
    return Trunc(line ?? androidCode);
  }

  private static string Trunc(string s) => s.Length <= 2000 ? s : string.Concat(s.AsSpan(0, 2000), "...");

  [GeneratedRegex(@"INSTALL_(?:FAILED|PARSE_FAILED)_[A-Z0-9_]+", RegexOptions.CultureInvariant, 1000)]
  private static partial Regex AndroidCodeRegex();

  [GeneratedRegex(@"^\s*Success\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant, 1000)]
  private static partial Regex SuccessRegex();
}
