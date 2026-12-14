using System.Globalization;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using GameBot.Emulator.Adb;
using GameBot.Emulator.Packages;

namespace GameBot.Service.Services.GameInstall;

/// <summary>The <see cref="IDeviceInstallShell"/> that uses <see cref="AdbClient"/> (feature 230).</summary>
[SupportedOSPlatform("windows")]
internal sealed partial class AdbDeviceInstallShell : IDeviceInstallShell {
  private const string PlayStorePackage = "com.android.vending";
  private readonly AdbClient _adb;
  private readonly AdbClient _global;

  public AdbDeviceInstallShell(string deviceSerial, ILogger<AdbClient> logger) {
    ArgumentException.ThrowIfNullOrWhiteSpace(deviceSerial);
    DeviceSerial = deviceSerial.Trim();
    _global = new AdbClient(logger);
    _adb = _global.WithSerial(DeviceSerial);
  }

  public string DeviceSerial { get; }

  public async Task<string> GetDeviceStateAsync(CancellationToken ct) {
    var (code, stdout, _) = await _global.ExecArgumentsAsync(["devices"], ct).ConfigureAwait(false);
    return code == 0 ? ParseDeviceState(stdout, DeviceSerial) : "missing";
  }

  /// <summary>Reads the state of the serial from <c>adb devices</c>. A missing line gives <c>missing</c>.</summary>
  internal static string ParseDeviceState(string? output, string serial) {
    foreach (var raw in (output ?? string.Empty).Split('\n')) {
      var parts = raw.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
      if (parts.Length >= 2 && string.Equals(parts[0], serial, StringComparison.OrdinalIgnoreCase)) return parts[1];
    }
    return "missing";
  }

  public async Task<InstalledPackageInfo?> GetInstalledPackageAsync(string packageName, CancellationToken ct) {
    var (code, stdout, _) = await _adb.ShellAsync(["dumpsys", "package", packageName], ct).ConfigureAwait(false);
    return code == 0 ? ParseDumpsysPackage(stdout, packageName) : null;
  }

  /// <summary>Reads <c>versionCode</c>, <c>versionName</c>, and <c>installerPackageName</c> of the package.</summary>
  internal static InstalledPackageInfo? ParseDumpsysPackage(string? output, string packageName) {
    if (string.IsNullOrWhiteSpace(output)) return null;
    var start = output.IndexOf("Package [" + packageName + "]", StringComparison.Ordinal);
    if (start < 0) return null;
    var section = output[start..];
    var code = VersionCodeRegex().Match(section);
    if (!code.Success || !long.TryParse(code.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var versionCode)) return null;
    var name = VersionNameRegex().Match(section);
    var installer = InstallerRegex().Match(section);
    var installerValue = installer.Success ? installer.Groups[1].Value : null;
    return new InstalledPackageInfo(name.Success ? name.Groups[1].Value : null, versionCode,
      string.Equals(installerValue, "null", StringComparison.Ordinal) ? null : installerValue);
  }

  public async Task<int?> GetSdkLevelAsync(CancellationToken ct) {
    var value = await GetPropAsync("ro.build.version.sdk", ct).ConfigureAwait(false);
    return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var sdk) ? sdk : null;
  }

  public async Task<IReadOnlyList<string>> GetAbiListAsync(CancellationToken ct) {
    var value = await GetPropAsync("ro.product.cpu.abilist", ct).ConfigureAwait(false);
    return value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
  }

  public async Task<long?> GetFreeDataBytesAsync(CancellationToken ct) {
    var (code, stdout, _) = await _adb.ShellAsync(["df", "-k", "/data"], ct).ConfigureAwait(false);
    return code == 0 ? ParseDfFreeBytes(stdout) : null;
  }

  /// <summary>Reads the free KB column of <c>df -k /data</c> and gives bytes.</summary>
  internal static long? ParseDfFreeBytes(string? output) {
    var lines = (output ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    if (lines.Length < 2) return null;
    var parts = lines[^1].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    // Filesystem 1K-blocks Used Available Use% Mounted on
    return parts.Length >= 4 && long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var kb) ? kb * 1024 : null;
  }

  public async Task<string> GetLocaleAsync(CancellationToken ct) {
    var locale = await GetPropAsync("persist.sys.locale", ct).ConfigureAwait(false);
    if (locale.Length == 0) locale = await GetPropAsync("ro.product.locale", ct).ConfigureAwait(false);
    return locale;
  }

  public async Task<bool> HasPlayStoreAsync(CancellationToken ct) {
    var (code, stdout, _) = await _adb.ShellAsync(["pm", "path", PlayStorePackage], ct).ConfigureAwait(false);
    return code == 0 && stdout.Contains("package:", StringComparison.Ordinal);
  }

  public async Task<bool> HasGoogleAccountAsync(CancellationToken ct) {
    var (code, stdout, _) = await _adb.ShellAsync(["dumpsys", "account"], ct).ConfigureAwait(false);
    return code == 0 && HasGoogleAccount(stdout);
  }

  /// <summary>True when the output of <c>dumpsys account</c> has an account of the type <c>com.google</c>.</summary>
  internal static bool HasGoogleAccount(string? output) => GameBot.Emulator.PlayStore.AccountListParser.HasGoogleAccount(output);

  public async Task<AdbInstallResult> InstallAsync(IReadOnlyList<string> files, string? installerPackage, CancellationToken ct) {
    var (code, stdout, stderr) = await _adb.InstallPackagesAsync(files, installerPackage, ct).ConfigureAwait(false);
    var result = AdbInstallOutputParser.Parse(code, stdout, stderr);
    if (result.RetryWithoutInstaller && !string.IsNullOrWhiteSpace(installerPackage)) {
      (code, stdout, stderr) = await _adb.InstallPackagesAsync(files, null, ct).ConfigureAwait(false);
      result = AdbInstallOutputParser.Parse(code, stdout, stderr);
    }
    return result;
  }

  public async Task<bool> PushAsync(string localPath, string devicePath, CancellationToken ct) {
    var (code, _, _) = await _adb.PushFileAsync(localPath, devicePath, ct).ConfigureAwait(false);
    return code == 0;
  }

  public Task<(int ExitCode, string StdOut, string StdErr)> ShellAsync(IReadOnlyList<string> arguments, CancellationToken ct) =>
    _adb.ShellAsync(arguments, ct);

  public Task TapAsync(int x, int y, CancellationToken ct) => _adb.TapAsync(x, y, ct);

  public async Task<byte[]?> GetScreenshotPngAsync(CancellationToken ct) {
    try {
      var png = await _adb.GetScreenshotPngAsync(ct).ConfigureAwait(false);
      return png.Length == 0 ? null : png;
    }
    catch (InvalidOperationException) {
      return null;
    }
  }

  private async Task<string> GetPropAsync(string name, CancellationToken ct) {
    var (code, stdout, _) = await _adb.ShellAsync(["getprop", name], ct).ConfigureAwait(false);
    return code == 0 ? stdout.Trim() : string.Empty;
  }

  [GeneratedRegex(@"versionCode=(\d+)", RegexOptions.CultureInvariant, 1000)]
  private static partial Regex VersionCodeRegex();

  [GeneratedRegex(@"versionName=([^\s]+)", RegexOptions.CultureInvariant, 1000)]
  private static partial Regex VersionNameRegex();

  [GeneratedRegex(@"installerPackageName=([^\s]+)", RegexOptions.CultureInvariant, 1000)]
  private static partial Regex InstallerRegex();
}

/// <summary>Makes <see cref="AdbDeviceInstallShell"/> objects. Works only on Windows.</summary>
internal sealed class AdbDeviceInstallShellFactory(ILogger<AdbClient> logger) : IDeviceInstallShellFactory {
  public IDeviceInstallShell Create(string deviceSerial) {
    if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("The game install needs Windows.");
    return new AdbDeviceInstallShell(deviceSerial, logger);
  }
}
