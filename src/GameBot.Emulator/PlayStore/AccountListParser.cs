using System.Text.RegularExpressions;

namespace GameBot.Emulator.PlayStore;

/// <summary>Reads the output of <c>dumpsys account</c> (feature 230). It never reads or keeps the account name.</summary>
public static partial class AccountListParser {
  /// <summary>True when the output has an account of the type <c>com.google</c>.</summary>
  public static bool HasGoogleAccount(string? dumpsysAccountOutput) => GoogleAccountRegex().IsMatch(dumpsysAccountOutput ?? string.Empty);

  [GeneratedRegex(@"type=com\.google[},\s]", RegexOptions.CultureInvariant, 1000)]
  private static partial Regex GoogleAccountRegex();
}
