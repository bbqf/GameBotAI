using System.Runtime.Versioning;
using GameBot.Domain.AccountBackups;
using GameBot.Emulator.Adb;
using GameBot.Service.Services.GameInstall;

namespace GameBot.Service.Services.AccountBackups;

/// <summary>The <see cref="IAccountDeviceShell"/> that uses <see cref="AdbClient"/> (feature 231).</summary>
[SupportedOSPlatform("windows")]
internal sealed class AdbAccountDeviceShell : IAccountDeviceShell {
  private readonly AdbClient _adb;
  private readonly AdbDeviceInstallShell _install;
  private int _stagingCount;

  public AdbAccountDeviceShell(string deviceSerial, ILogger<AdbClient> logger) {
    ArgumentException.ThrowIfNullOrWhiteSpace(deviceSerial);
    DeviceSerial = deviceSerial.Trim();
    _adb = new AdbClient(logger).WithSerial(DeviceSerial);
    _install = new AdbDeviceInstallShell(DeviceSerial, logger);
  }

  public string DeviceSerial { get; }

  public Task<string> GetDeviceStateAsync(CancellationToken ct) => _install.GetDeviceStateAsync(ct);

  public Task<InstalledPackageInfo?> GetInstalledPackageAsync(string packageName, CancellationToken ct) => _install.GetInstalledPackageAsync(packageName, ct);

  public async Task<bool> HasSuAsync(CancellationToken ct) {
    var (code, stdout, _) = await _adb.ShellAsync(["which", "su"], ct).ConfigureAwait(false);
    return code == 0 && stdout.Trim().Length > 0;
  }

  public async Task<int?> GetPackageUidAsync(string packageName, CancellationToken ct) {
    var (code, stdout, _) = await _adb.ShellAsync(AccountShellCommands.Su(AccountShellCommands.PackageUid(packageName)), ct).ConfigureAwait(false);
    return code == 0 ? AccountShellCommands.ParseUid(stdout) : null;
  }

  public async Task<bool> IsGameRunningAsync(string packageName, CancellationToken ct) {
    AccountShellCommands.BaseFolder(AccountDataLocations.Shared, packageName);
    var (code, stdout, _) = await _adb.ShellAsync(["pidof", packageName], ct).ConfigureAwait(false);
    return AccountShellCommands.ParsePidof(code, stdout);
  }

  public Task ForceStopAsync(string packageName, CancellationToken ct) => _adb.ForceStopAppAsync(packageName, ct);

  public async Task<bool> LaunchGameAsync(string packageName, CancellationToken ct) {
    var (code, _, _) = await _adb.LaunchAppAsync(packageName, ct).ConfigureAwait(false);
    return code == 0;
  }

  public async Task<IReadOnlyList<string>?> ListFilesAsync(string location, string packageName, string relativeFolder, bool recursive, CancellationToken ct) {
    var baseFolder = AccountShellCommands.BaseFolder(location, packageName);
    var folder = relativeFolder.Length == 0 ? baseFolder.TrimEnd('/') : AccountShellCommands.FullPath(location, packageName, relativeFolder);
    var command = AccountShellCommands.ListFiles(folder, recursive);
    var (code, stdout, stderr) = location == AccountDataLocations.Private
      ? await _adb.ShellAsync(AccountShellCommands.Su(command), ct).ConfigureAwait(false)
      : await _adb.ShellAsync([command], ct).ConfigureAwait(false);
    if (code != 0) {
      // A missing folder is not an error: it has no files.
      return (stdout + stderr).Contains("No such file", StringComparison.OrdinalIgnoreCase) ? [] : null;
    }
    return AccountShellCommands.ParseFileList(stdout, baseFolder);
  }

  public async Task<bool> PullAsync(string location, string packageName, string relativePath, string localPath, string jobId, CancellationToken ct) {
    var devicePath = AccountShellCommands.FullPath(location, packageName, relativePath);
    Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
    if (location == AccountDataLocations.Shared) {
      var (code, _, _) = await _adb.PullFileAsync(devicePath, localPath, ct).ConfigureAwait(false);
      return code == 0 && File.Exists(localPath);
    }

    var staging = await PrepareStagingAsync(jobId, ct).ConfigureAwait(false);
    if (staging is null) return false;
    var (copyCode, _, _) = await _adb.ShellAsync(AccountShellCommands.Su(AccountShellCommands.CopyToStaging(devicePath, staging)), ct).ConfigureAwait(false);
    if (copyCode != 0) return false;
    var (pullCode, _, _) = await _adb.PullFileAsync(staging, localPath, ct).ConfigureAwait(false);
    return pullCode == 0 && File.Exists(localPath);
  }

  public async Task<bool> PushAsync(string location, string packageName, string relativePath, string localPath, string jobId, int? uid, CancellationToken ct) {
    var devicePath = AccountShellCommands.FullPath(location, packageName, relativePath);
    if (location == AccountDataLocations.Shared) {
      var (code, _, _) = await _adb.PushFileAsync(localPath, devicePath, ct).ConfigureAwait(false);
      return code == 0;
    }

    if (uid is not int owner) return false;
    var staging = await PrepareStagingAsync(jobId, ct).ConfigureAwait(false);
    if (staging is null) return false;
    var (pushCode, _, _) = await _adb.PushFileAsync(localPath, staging, ct).ConfigureAwait(false);
    if (pushCode != 0) return false;
    var command = AccountShellCommands.CopyFromStaging(staging, location, packageName, relativePath, owner);
    var (copyCode, _, _) = await _adb.ShellAsync(AccountShellCommands.Su(command), ct).ConfigureAwait(false);
    return copyCode == 0;
  }

  public async Task<bool> DeleteAsync(string location, string packageName, string relativePath, CancellationToken ct) {
    var command = AccountShellCommands.Delete(AccountShellCommands.FullPath(location, packageName, relativePath));
    var (code, _, _) = location == AccountDataLocations.Private
      ? await _adb.ShellAsync(AccountShellCommands.Su(command), ct).ConfigureAwait(false)
      : await _adb.ShellAsync([command], ct).ConfigureAwait(false);
    return code == 0;
  }

  public async Task<string?> GetSha256Async(string location, string packageName, string relativePath, CancellationToken ct) {
    var command = AccountShellCommands.Sha256(AccountShellCommands.FullPath(location, packageName, relativePath));
    var (code, stdout, _) = location == AccountDataLocations.Private
      ? await _adb.ShellAsync(AccountShellCommands.Su(command), ct).ConfigureAwait(false)
      : await _adb.ShellAsync([command], ct).ConfigureAwait(false);
    return code == 0 ? AccountShellCommands.ParseSha256(stdout) : null;
  }

  public async Task CleanStagingAsync(string jobId, CancellationToken ct) {
    var folder = AccountShellCommands.StagingFolder(jobId);
    await _adb.ShellAsync(["rm -rf " + AccountShellCommands.Quote(folder)], ct).ConfigureAwait(false);
  }

  // The shell user owns /data/local/tmp, thus the staging folder is made with no root. Each file gets a new number.
  private async Task<string?> PrepareStagingAsync(string jobId, CancellationToken ct) {
    var folder = AccountShellCommands.StagingFolder(jobId);
    var (code, _, _) = await _adb.ShellAsync(["mkdir -p " + AccountShellCommands.Quote(folder) + " && chmod 777 " + AccountShellCommands.Quote(folder)], ct).ConfigureAwait(false);
    return code == 0 ? AccountShellCommands.StagingFile(jobId, Interlocked.Increment(ref _stagingCount)) : null;
  }
}

/// <summary>Makes <see cref="AdbAccountDeviceShell"/> objects. Works only on Windows.</summary>
internal sealed class AdbAccountDeviceShellFactory(ILogger<AdbClient> logger) : IAccountDeviceShellFactory {
  public IAccountDeviceShell Create(string deviceSerial) {
    if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("The account backups need Windows.");
    return new AdbAccountDeviceShell(deviceSerial, logger);
  }
}
