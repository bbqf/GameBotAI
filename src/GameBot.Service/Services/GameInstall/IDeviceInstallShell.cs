using GameBot.Emulator.Packages;

namespace GameBot.Service.Services.GameInstall;

/// <summary>The installed state of one package on the device (from <c>dumpsys package</c>).</summary>
/// <param name="VersionName">The version name, or null.</param>
/// <param name="VersionCode">The version code.</param>
/// <param name="InstallerPackageName">The installer package, or null. Feature 230 does not use it for the install source.</param>
internal sealed record InstalledPackageInfo(string? VersionName, long VersionCode, string? InstallerPackageName);

/// <summary>
/// The ADB calls of the game install on one device (feature 230). Tests use a fake. The real class is
/// <see cref="AdbDeviceInstallShell"/>.
/// </summary>
internal interface IDeviceInstallShell {
  /// <summary>The serial of the device.</summary>
  string DeviceSerial { get; }

  /// <summary>Gives the adb state of the device: <c>device</c>, <c>offline</c>, <c>unauthorized</c>, or <c>missing</c>.</summary>
  Task<string> GetDeviceStateAsync(CancellationToken ct);

  /// <summary>Gives the installed version of the package, or null when it is not installed.</summary>
  Task<InstalledPackageInfo?> GetInstalledPackageAsync(string packageName, CancellationToken ct);

  /// <summary>Gives the Android SDK level, or null.</summary>
  Task<int?> GetSdkLevelAsync(CancellationToken ct);

  /// <summary>Gives the processor types of the device (<c>ro.product.cpu.abilist</c>).</summary>
  Task<IReadOnlyList<string>> GetAbiListAsync(CancellationToken ct);

  /// <summary>Gives the free bytes of <c>/data</c>, or null.</summary>
  Task<long?> GetFreeDataBytesAsync(CancellationToken ct);

  /// <summary>Gives the language of the device, for example <c>en-US</c>, or an empty text.</summary>
  Task<string> GetLocaleAsync(CancellationToken ct);

  /// <summary>True when the Play Store (<c>com.android.vending</c>) is on the device.</summary>
  Task<bool> HasPlayStoreAsync(CancellationToken ct);

  /// <summary>True when a Google account is on the device. The method never reads the account name.</summary>
  Task<bool> HasGoogleAccountAsync(CancellationToken ct);

  /// <summary>
  /// Installs the files. With an installer, a refusal of <c>-i</c> gives a second try with no installer (research.md R-014).
  /// </summary>
  Task<AdbInstallResult> InstallAsync(IReadOnlyList<string> files, string? installerPackage, CancellationToken ct);

  /// <summary>Copies a local file to the device.</summary>
  Task<bool> PushAsync(string localPath, string devicePath, CancellationToken ct);

  /// <summary>Runs a shell command and gives its exit code and output.</summary>
  Task<(int ExitCode, string StdOut, string StdErr)> ShellAsync(IReadOnlyList<string> arguments, CancellationToken ct);

  /// <summary>Taps the screen.</summary>
  Task TapAsync(int x, int y, CancellationToken ct);

  /// <summary>Gives a PNG of the screen, or null.</summary>
  Task<byte[]?> GetScreenshotPngAsync(CancellationToken ct);
}

/// <summary>Makes the <see cref="IDeviceInstallShell"/> of a serial.</summary>
internal interface IDeviceInstallShellFactory {
  /// <summary>Makes the shell of the serial.</summary>
  IDeviceInstallShell Create(string deviceSerial);
}
