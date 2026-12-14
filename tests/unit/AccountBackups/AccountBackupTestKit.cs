#pragma warning disable CA2007, CA2000, CA1849 // test code: no ConfigureAwait; the test kit disposes the data folder
using System.Collections.Concurrent;
using System.Security.Cryptography;
using GameBot.Domain.AccountBackups;
using GameBot.Domain.Games;
using GameBot.Service.Services.AccountBackups;
using GameBot.Service.Services.GameInstall;
using GameBot.Service.Services.QueueExecution;
using GameBot.UnitTests.GameInstall;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameBot.UnitTests.AccountBackups;

/// <summary>Fakes and a builder for the tests of the account backups (feature 231).</summary>
internal sealed class AccountBackupTestKit : IDisposable {
  public const string Package = BuiltInAccountDataDeclarations.PuzzlesAndSurvivalPackage;
  public const string PrivateFile = "shared_prefs/RIVERSDK_LOGIN_SP_STORAGE.xml";
  public const string SharedFile = "files/river_sdk/river_login_cache_GOOGLE_TYPE";

  public string Root { get; } = Path.Combine(Path.GetTempPath(), "gb-account-" + Guid.NewGuid().ToString("N"));
  public FakeGames Games { get; } = new();
  public FakeLocator Locator { get; } = new();
  public FakeAccountShellFactory Shells { get; } = new();
  public DeviceClaimRegistry Claims { get; } = new();
  public FakeActivity Activity { get; } = new();
  public FakeStandardLog Log { get; } = new();
  public FakeRootControl Root2 { get; } = new();
  public FileAccountJobStore Jobs { get; }
  public FileAccountBackupStore Backups { get; }
  public FileAccountDataDeclarationStore Declarations { get; }
  public FileRestoreRecordStore Records { get; }
  public bool Supported { get; set; } = true;

  public AccountBackupTestKit() {
    Jobs = new FileAccountJobStore(Root);
    Backups = new FileAccountBackupStore(Root);
    Declarations = new FileAccountDataDeclarationStore(Root);
    Records = new FileRestoreRecordStore(Root);
    Games.Add(new GameArtifact { Id = "pns", Name = "PNS", PackageName = Package });
    Games.Add(new GameArtifact { Id = "nopkg", Name = "No package" });
    Games.Add(new GameArtifact { Id = "other", Name = "Other", PackageName = "com.example.other" });
  }

  public AccountBackupOptions Options => new() { StorageRoot = Root, IsSupported = Supported };

  public AccountBackupService Build() => new(
    Jobs, Backups, Declarations, Games, Locator, Shells, Root2, Claims,
    [new AccountBackupJobRunner(Backups, TimeSpan.Zero, _ => long.MaxValue), new AccountRestoreJobRunner(Backups, Records, TimeSpan.Zero)],
    Log, Options, NullLogger<AccountBackupService>.Instance, TimeProvider.System, Activity);

  /// <summary>Gives the shell of a serial with PNS installed and one logged-in account.</summary>
  public FakeAccountShell Device(string serial, string account = "A", bool su = true) {
    var shell = Shells.Get(serial);
    shell.Su = su;
    shell.Package = new InstalledPackageInfo("7.0.241", 70241, null);
    shell.Files[(AccountDataLocations.Private, PrivateFile)] = System.Text.Encoding.UTF8.GetBytes("<map>" + account + "</map>");
    shell.Files[(AccountDataLocations.Shared, SharedFile)] = System.Text.Encoding.UTF8.GetBytes("cache-" + account);
    return shell;
  }

  public static StartBackupRequest Backup(int index, params string[] confirmations) =>
    new() { GameId = "pns", InstanceIndex = index, Confirmations = confirmations };

  public void Dispose() {
    try { if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true); }
    catch (IOException) { }
  }
}

internal sealed class FakeAccountShellFactory : IAccountDeviceShellFactory {
  public ConcurrentDictionary<string, FakeAccountShell> Shells { get; } = new(StringComparer.OrdinalIgnoreCase);
  public FakeAccountShell Get(string serial) => Shells.GetOrAdd(serial, s => new FakeAccountShell(s));
  public IAccountDeviceShell Create(string deviceSerial) => Get(deviceSerial);
}

/// <summary>A device with an in-memory file system for the account files.</summary>
internal sealed class FakeAccountShell(string serial) : IAccountDeviceShell {
  public string DeviceSerial { get; } = serial;
  public string State { get; set; } = "device";
  public InstalledPackageInfo? Package { get; set; }
  public bool Su { get; set; } = true;
  public int Uid { get; set; } = 10060;
  public bool Running { get; set; }
  public bool NeverStops { get; set; }
  public int Launches { get; set; }
  public ConcurrentDictionary<(string Location, string Path), byte[]> Files { get; } = new();
  public Dictionary<(string Location, string Path), int?> Owners { get; } = [];
  public HashSet<string> FailPush { get; } = new(StringComparer.Ordinal);
  public HashSet<string> FailPushOnce { get; } = new(StringComparer.Ordinal);
  public HashSet<string> FailPull { get; } = new(StringComparer.Ordinal);
  public bool FailAllPush { get; set; }
  public bool WrongSha { get; set; }
  public bool NoList { get; set; }
  public List<string> Cleaned { get; } = [];
  public List<string> Calls { get; } = [];
  public Action<string>? OnState { get; set; }

  public Task<string> GetDeviceStateAsync(CancellationToken ct) => Task.FromResult(State);
  public Task<InstalledPackageInfo?> GetInstalledPackageAsync(string packageName, CancellationToken ct) => Task.FromResult(Package);
  public Task<bool> HasSuAsync(CancellationToken ct) => Task.FromResult(Su);
  public Task<int?> GetPackageUidAsync(string packageName, CancellationToken ct) => Task.FromResult<int?>(Su ? Uid : null);
  public Task<bool> IsGameRunningAsync(string packageName, CancellationToken ct) => Task.FromResult(Running);

  public Task ForceStopAsync(string packageName, CancellationToken ct) {
    Calls.Add("force-stop");
    if (!NeverStops) Running = false;
    return Task.CompletedTask;
  }

  public Task<bool> LaunchGameAsync(string packageName, CancellationToken ct) {
    Launches++;
    Running = true;
    return Task.FromResult(true);
  }

  public Task<IReadOnlyList<string>?> ListFilesAsync(string location, string packageName, string relativeFolder, bool recursive, CancellationToken ct) {
    if (NoList || (location == AccountDataLocations.Private && !Su)) return Task.FromResult<IReadOnlyList<string>?>(null);
    var prefix = relativeFolder.Length == 0 ? string.Empty : relativeFolder + "/";
    var list = Files.Keys.Where(k => k.Location == location && k.Path.StartsWith(prefix, StringComparison.Ordinal))
      .Select(k => k.Path)
      .Where(p => recursive || !p[prefix.Length..].Contains('/', StringComparison.Ordinal))
      .OrderBy(p => p, StringComparer.Ordinal).ToList();
    return Task.FromResult<IReadOnlyList<string>?>(list);
  }

  public Task<bool> PullAsync(string location, string packageName, string relativePath, string localPath, string jobId, CancellationToken ct) {
    Calls.Add("pull " + location + ":" + relativePath);
    if (FailPull.Contains(relativePath) || !Files.TryGetValue((location, relativePath), out var bytes)) return Task.FromResult(false);
    Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
    File.WriteAllBytes(localPath, bytes);
    return Task.FromResult(true);
  }

  public Task<bool> PushAsync(string location, string packageName, string relativePath, string localPath, string jobId, int? uid, CancellationToken ct) {
    Calls.Add("push " + location + ":" + relativePath);
    if (FailAllPush || FailPush.Contains(relativePath) || FailPushOnce.Remove(relativePath)) return Task.FromResult(false);
    Files[(location, relativePath)] = File.ReadAllBytes(localPath);
    Owners[(location, relativePath)] = uid;
    return Task.FromResult(true);
  }

  public Task<bool> DeleteAsync(string location, string packageName, string relativePath, CancellationToken ct) {
    Calls.Add("delete " + location + ":" + relativePath);
    Files.TryRemove((location, relativePath), out _);
    return Task.FromResult(true);
  }

  public Task<string?> GetSha256Async(string location, string packageName, string relativePath, CancellationToken ct) {
    if (WrongSha) return Task.FromResult<string?>(new string('0', 64));
    return Task.FromResult(Files.TryGetValue((location, relativePath), out var bytes) ? Convert.ToHexStringLower(SHA256.HashData(bytes)) : null);
  }

  public Task CleanStagingAsync(string jobId, CancellationToken ct) {
    Cleaned.Add(jobId);
    return Task.CompletedTask;
  }

  public string Text(string location, string path) => System.Text.Encoding.UTF8.GetString(Files[(location, path)]);
}

/// <summary>A root control that records the calls.</summary>
internal sealed class FakeRootControl : IRootControl {
  public Dictionary<int, bool?> Modes { get; } = [];
  public List<string> Calls { get; } = [];
  public FakeAccountShellFactory? Shells { get; set; }
  public string? EnableError { get; set; }
  public string? RestoreError { get; set; }
  public bool LdPlayer { get; set; } = true;

  public bool? ReadRootMode(int instanceIndex) => Modes.TryGetValue(instanceIndex, out var v) ? v : null;

  public async Task<RootState> GetStateAsync(int? instanceIndex, IAccountDeviceShell shell, CancellationToken ct) {
    var su = await shell.HasSuAsync(ct);
    bool? mode = instanceIndex is int i ? ReadRootMode(i) : null;
    return new RootState(su, mode, !su && instanceIndex is not null && LdPlayer && mode == false);
  }

  public Task<string?> EnableAsync(int instanceIndex, string instanceName, string deviceSerial, string jobId, CancellationToken ct) {
    Calls.Add("enable " + instanceIndex);
    if (EnableError is null) {
      Modes[instanceIndex] = true;
      if (Shells is not null) Shells.Get(deviceSerial).Su = true;
    }
    return Task.FromResult(EnableError);
  }

  public Task<string?> RestoreAsync(int instanceIndex, string deviceSerial, CancellationToken ct) {
    Calls.Add("restore " + instanceIndex);
    if (RestoreError is null) {
      Modes[instanceIndex] = false;
      if (Shells is not null) Shells.Get(deviceSerial).Su = false;
    }
    return Task.FromResult(RestoreError);
  }

  public Task<int> RecoverAsync(CancellationToken ct) {
    Calls.Add("recover");
    return Task.FromResult(0);
  }
}
