#pragma warning disable CA2007, CA2000, CA1849 // test code: no ConfigureAwait; the test kit disposes the data folder
using System.Collections.Concurrent;
using GameBot.Domain.Games;
using GameBot.Domain.Installs;
using GameBot.Domain.Logging;
using GameBot.Emulator.Packages;
using GameBot.Service.Services.GameInstall;
using GameBot.Service.Services.QueueExecution;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameBot.UnitTests.GameInstall;

/// <summary>Fakes and a builder for the tests of the game install service (feature 230).</summary>
internal sealed class GameInstallTestKit : IDisposable {
  public string Root { get; } = Path.Combine(Path.GetTempPath(), "gb-install-svc-" + Guid.NewGuid().ToString("N"));
  public FakeGames Games { get; } = new();
  public FakeLocator Locator { get; } = new();
  public FakeShellFactory Shells { get; } = new();
  public DeviceClaimRegistry Claims { get; } = new();
  public FakeActivity Activity { get; } = new();
  public FakeStandardLog Log { get; } = new();
  public List<IInstallSourceRunner> Runners { get; } = [];
  public FileInstallJobStore Store { get; }
  public FileInstalledGameStore Installed { get; }
  public bool Supported { get; set; } = true;

  public GameInstallTestKit() {
    Store = new FileInstallJobStore(Root);
    Installed = new FileInstalledGameStore(Root);
    Games.Add(new GameArtifact { Id = "game-1", Name = "Puzzles", PackageName = "com.example.game" });
    Games.Add(new GameArtifact { Id = "game-nopkg", Name = "No package" });
  }

  public GameInstallService Build() => new(
    Store, Installed, Games, Locator, Shells, Claims, Runners, Log,
    new GameInstallOptions { StorageRoot = Root, IsSupported = Supported },
    NullLogger<GameInstallService>.Instance, TimeProvider.System, Activity, null);

  public static StartInstallRequest Request(params int[] indexes) => new() {
    GameId = "game-1",
    InstanceIndexes = indexes,
    SourceType = InstallSourceTypes.GooglePlay
  };

  public void Dispose() {
    try { if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true); }
    catch (IOException) { }
  }
}

internal sealed class FakeGames : IGameRepository {
  private readonly ConcurrentDictionary<string, GameArtifact> _games = new();
  public void Add(GameArtifact game) => _games[game.Id] = game;
  public Task<GameArtifact> AddAsync(GameArtifact artifact, CancellationToken ct = default) { Add(artifact); return Task.FromResult(artifact); }
  public Task<GameArtifact?> GetAsync(string id, CancellationToken ct = default) => Task.FromResult(_games.TryGetValue(id, out var g) ? g : null);
  public Task<IReadOnlyList<GameArtifact>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<GameArtifact>>(_games.Values.ToList());
  public Task<GameArtifact?> UpdateAsync(GameArtifact artifact, CancellationToken ct = default) { Add(artifact); return Task.FromResult<GameArtifact?>(artifact); }
  public Task<bool> DeleteAsync(string id, CancellationToken ct = default) => Task.FromResult(_games.TryRemove(id, out _));
}

internal sealed class FakeLocator : IInstallEmulatorLocator {
  public bool LdPlayerFound { get; set; } = true;
  public List<EmulatorInstance> Items { get; } = [
    new(0, "Monday", EmulatorInstanceStates.Running, "emulator-5554", null),
    new(1, "Exo", EmulatorInstanceStates.Running, "emulator-5556", null),
    new(2, "Farm", EmulatorInstanceStates.Running, "emulator-5558", null),
  ];
  public (string Code, string Details)? StartError { get; set; }
  public List<int> Started { get; } = [];

  public Task<EmulatorList> ListAsync(CancellationToken ct) => Task.FromResult(new EmulatorList(LdPlayerFound, Items.ToList()));

  public Task<(string Code, string Details)?> EnsureStartedAsync(int index, string deviceSerial, CancellationToken ct) {
    Started.Add(index);
    if (StartError is null) {
      var i = Items.FindIndex(x => x.Index == index);
      Items[i] = Items[i] with { State = EmulatorInstanceStates.Running };
    }
    return Task.FromResult(StartError);
  }
}

internal sealed class FakeShellFactory : IDeviceInstallShellFactory {
  public ConcurrentDictionary<string, FakeShell> Shells { get; } = new(StringComparer.OrdinalIgnoreCase);
  public FakeShell this[string serial] => Shells.GetOrAdd(serial, s => new FakeShell(s));
  public IDeviceInstallShell Create(string deviceSerial) => this[deviceSerial];
}

internal sealed class FakeShell(string serial) : IDeviceInstallShell {
  public string DeviceSerial { get; } = serial;
  public string State { get; set; } = "device";
  public InstalledPackageInfo? Package { get; set; }
  public bool PlayStore { get; set; } = true;
  public bool Account { get; set; } = true;
  public string Locale { get; set; } = "en-US";
  public int Sdk { get; set; } = 28;
  public List<string> Abis { get; set; } = ["x86_64", "x86", "arm64-v8a", "armeabi-v7a"];
  public long? FreeBytes { get; set; } = 10L * 1024 * 1024 * 1024;
  public Func<IReadOnlyList<string>, string?, AdbInstallResult> OnInstall { get; set; } = (_, _) => new AdbInstallResult(true, null, null, false);
  public List<(IReadOnlyList<string> Files, string? Installer)> Installs { get; } = [];
  public List<(string Local, string Device)> Pushes { get; } = [];
  public Func<IReadOnlyList<string>, (int, string, string)> OnShell { get; set; } = _ => (0, string.Empty, string.Empty);
  public List<IReadOnlyList<string>> ShellCalls { get; } = [];
  public List<(int X, int Y)> Taps { get; } = [];
  public byte[]? Screen { get; set; } = [1, 2, 3];

  public Task<string> GetDeviceStateAsync(CancellationToken ct) => Task.FromResult(State);
  public Task<InstalledPackageInfo?> GetInstalledPackageAsync(string packageName, CancellationToken ct) => Task.FromResult(Package);
  public Task<int?> GetSdkLevelAsync(CancellationToken ct) => Task.FromResult<int?>(Sdk);
  public Task<IReadOnlyList<string>> GetAbiListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>(Abis);
  public Task<long?> GetFreeDataBytesAsync(CancellationToken ct) => Task.FromResult(FreeBytes);
  public Task<string> GetLocaleAsync(CancellationToken ct) => Task.FromResult(Locale);
  public Task<bool> HasPlayStoreAsync(CancellationToken ct) => Task.FromResult(PlayStore);
  public Task<bool> HasGoogleAccountAsync(CancellationToken ct) => Task.FromResult(Account);

  public Task<AdbInstallResult> InstallAsync(IReadOnlyList<string> files, string? installerPackage, CancellationToken ct) {
    Installs.Add((files.ToList(), installerPackage));
    return Task.FromResult(OnInstall(files, installerPackage));
  }

  public Task<bool> PushAsync(string localPath, string devicePath, CancellationToken ct) {
    Pushes.Add((localPath, devicePath));
    return Task.FromResult(true);
  }

  /// <summary>The text that <c>cat</c> of the screen dump gives (feature 230, US1).</summary>
  public string ScreenDump { get; set; } = string.Empty;

  /// <summary>Runs after each tap, for example to install the package.</summary>
  public Action<FakeShell>? AfterTap { get; set; }

  public Task<(int ExitCode, string StdOut, string StdErr)> ShellAsync(IReadOnlyList<string> arguments, CancellationToken ct) {
    lock (ShellCalls) ShellCalls.Add(arguments.ToList());
    if (arguments.Count > 0 && arguments[0] == "cat") return Task.FromResult((0, ScreenDump, string.Empty));
    return Task.FromResult(OnShell(arguments));
  }

  public Task TapAsync(int x, int y, CancellationToken ct) {
    Taps.Add((x, y));
    AfterTap?.Invoke(this);
    return Task.CompletedTask;
  }

  public Task<byte[]?> GetScreenshotPngAsync(CancellationToken ct) => Task.FromResult(Screen);
}

internal sealed class FakeActivity : IDeviceActivityProbe {
  public HashSet<string> Busy { get; } = new(StringComparer.OrdinalIgnoreCase);
  public bool HasActivity(string deviceSerial) => Busy.Contains(deviceSerial);
}

internal sealed class FakeStandardLog : IStandardLogRepository {
  public ConcurrentDictionary<string, StandardLogEntry> Entries { get; } = new();
  public Task UpsertAsync(StandardLogEntry entry, CancellationToken ct = default) { Entries[entry.Id] = entry; return Task.CompletedTask; }
  public Task<StandardLogEntry?> GetAsync(string id, CancellationToken ct = default) => Task.FromResult(Entries.TryGetValue(id, out var e) ? e : null);
  public Task<StandardLogPage> QueryAsync(StandardLogQuery query, CancellationToken ct = default) => throw new NotSupportedException();
  public Task<ExecutionLogCleanupResult> DeleteExpiredAsync(DateTimeOffset nowUtc, TimeSpan retention, CancellationToken ct = default) => throw new NotSupportedException();
  public Task<int> CloseAbandonedRunningAsync(DateTimeOffset processStartUtc, CancellationToken ct = default) => Task.FromResult(0);
}

/// <summary>A runner whose behavior the test sets.</summary>
internal sealed class FakeRunner(string sourceType = InstallSourceTypes.GooglePlay) : IInstallSourceRunner {
  public string SourceType { get; } = sourceType;
  public Func<InstallJobContext, CancellationToken, Task> Behavior { get; set; } = (ctx, _) => {
    ctx.Succeed(InstallStates.Installed, "7.0.159", 70159);
    return Task.CompletedTask;
  };
  public List<string> Ran { get; } = [];
  public Task RunAsync(InstallJobContext context, CancellationToken ct) {
    lock (Ran) Ran.Add(context.Job.DeviceSerial);
    return Behavior(context, ct);
  }
}
