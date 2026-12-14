using GameBot.Service.Services.GameInstall;

namespace GameBot.Service.Services.AccountBackups;

/// <summary>
/// The ADB calls of the account backups on one device (feature 231, research.md R-001, R-002, R-007, R-010). Tests use a
/// fake. Each path is a relative path that <see cref="GameBot.Domain.AccountBackups.AccountDataPathRules"/> accepted.
/// </summary>
internal interface IAccountDeviceShell {
  /// <summary>The device serial.</summary>
  string DeviceSerial { get; }

  /// <summary>Gives the state of the device in <c>adb devices</c>: <c>device</c>, <c>offline</c>, or <c>missing</c>.</summary>
  Task<string> GetDeviceStateAsync(CancellationToken ct);

  /// <summary>Gives the installed version of the package, or null when it is not installed.</summary>
  Task<InstalledPackageInfo?> GetInstalledPackageAsync(string packageName, CancellationToken ct);

  /// <summary>True when the device has <c>su</c> (root access is available).</summary>
  Task<bool> HasSuAsync(CancellationToken ct);

  /// <summary>Gives the uid of the package on this device (<c>stat -c %u</c> with <c>su</c>), or null.</summary>
  Task<int?> GetPackageUidAsync(string packageName, CancellationToken ct);

  /// <summary>True when a process of the package runs (<c>pidof</c>).</summary>
  Task<bool> IsGameRunningAsync(string packageName, CancellationToken ct);

  /// <summary>Stops the game with <c>am force-stop</c>.</summary>
  Task ForceStopAsync(string packageName, CancellationToken ct);

  /// <summary>Starts the game.</summary>
  Task<bool> LaunchGameAsync(string packageName, CancellationToken ct);

  /// <summary>
  /// Gives the files in a folder of the game, as paths relative to the base folder of the location. An empty
  /// <paramref name="relativeFolder"/> is the base folder. A missing folder gives an empty list.
  /// </summary>
  /// <param name="location">The location.</param>
  /// <param name="packageName">The package name.</param>
  /// <param name="relativeFolder">The folder, with no trailing slash, or empty.</param>
  /// <param name="recursive">True to give the files of the sub-folders too.</param>
  /// <param name="ct">Cancels the call.</param>
  /// <returns>The files, or null when the device did not answer.</returns>
  Task<IReadOnlyList<string>?> ListFilesAsync(string location, string packageName, string relativeFolder, bool recursive, CancellationToken ct);

  /// <summary>Copies a file of the game to this computer. A private file goes through the staging folder.</summary>
  Task<bool> PullAsync(string location, string packageName, string relativePath, string localPath, string jobId, CancellationToken ct);

  /// <summary>
  /// Writes a file of the game from this computer. A private file goes through the staging folder and gets the owner
  /// <paramref name="uid"/>, the rights 660, and its SELinux label (R-010).
  /// </summary>
  Task<bool> PushAsync(string location, string packageName, string relativePath, string localPath, string jobId, int? uid, CancellationToken ct);

  /// <summary>Deletes a file of the game.</summary>
  Task<bool> DeleteAsync(string location, string packageName, string relativePath, CancellationToken ct);

  /// <summary>Gives the SHA-256 value of a file of the game (lowercase hex), or null.</summary>
  Task<string?> GetSha256Async(string location, string packageName, string relativePath, CancellationToken ct);

  /// <summary>Removes the staging folder of the job.</summary>
  Task CleanStagingAsync(string jobId, CancellationToken ct);
}

/// <summary>Makes <see cref="IAccountDeviceShell"/> objects.</summary>
internal interface IAccountDeviceShellFactory {
  /// <summary>Makes the shell of one device.</summary>
  IAccountDeviceShell Create(string deviceSerial);
}
