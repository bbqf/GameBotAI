namespace GameBot.Emulator.ApkPure;

/// <summary>
/// The constants of the APKPure API that "Install without Google" uses (feature 230, research.md R-011). The values
/// come from apkeep 1.0.0 and the live check of 2026-12-16. The API is not documented, thus a GameBot update can change
/// them here.
/// </summary>
public static class ApkPureApi {
  /// <summary>The address of the version request, with the package name added.</summary>
  public const string VersionUrl = "https://api.pureapk.com/m/v3/cms/app_version?hl=en-US&package_name=";

  /// <summary>The client version header.</summary>
  public const string ClientVersionHeader = "x-cv";
  public const string ClientVersion = "3172501";

  /// <summary>The Android SDK header.</summary>
  public const string SdkHeader = "x-sv";
  public const string Sdk = "29";

  /// <summary>The processor type header. The value is the ABI list of the emulator.</summary>
  public const string AbisHeader = "x-abis";

  /// <summary>The Google Play services header.</summary>
  public const string GooglePlayHeader = "x-gp";
  public const string GooglePlay = "1";

  /// <summary>The ABI list when the emulator gives none.</summary>
  public const string DefaultAbis = "arm64-v8a,armeabi-v7a,armeabi,x86,x86_64";

  /// <summary>The hosts that can give the download. A host must be one of these or end with "." and one of these.</summary>
  public static IReadOnlyList<string> DownloadHosts { get; } = ["apkpure.com", "pureapk.com", "apkpure.net", "winudf.com"];

  /// <summary>The largest download: 4 GB.</summary>
  public const long MaxDownloadBytes = 4L * 1024 * 1024 * 1024;

  /// <summary>Gives the address of the version request of a package.</summary>
  public static Uri VersionRequest(string packageName) => new(VersionUrl + Uri.EscapeDataString(packageName));

  /// <summary>True when the address is <c>https</c> on a host of <see cref="DownloadHosts"/>.</summary>
  public static bool IsAllowedDownload(Uri? address) {
    if (address is null || !address.IsAbsoluteUri || address.Scheme != Uri.UriSchemeHttps) return false;
    var host = address.Host;
    return DownloadHosts.Any(h => string.Equals(host, h, StringComparison.OrdinalIgnoreCase)
      || host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));
  }
}
