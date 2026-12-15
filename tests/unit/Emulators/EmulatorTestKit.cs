#pragma warning disable CA2007, CA2000, CA1849 // test code: no ConfigureAwait; the kit deletes its data folder
using GameBot.Domain.AccountBackups;
using GameBot.Domain.Emulators;
using GameBot.Domain.Games;
using GameBot.Domain.Queues;
using GameBot.Emulator.Management;
using GameBot.Service.Services.AccountBackups;
using GameBot.Service.Services.Emulators;
using GameBot.Service.Services.Notifications;
using GameBot.Service.Services.QueueExecution;
using GameBot.UnitTests.GameInstall;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameBot.UnitTests.Emulators;

internal sealed class FakeQueues : IQueueRepository {
  public List<ExecutionQueue> Items { get; } = [];
  public Task<ExecutionQueue?> GetAsync(string id) => Task.FromResult(Items.FirstOrDefault(q => q.Id == id));
  public Task<IReadOnlyList<ExecutionQueue>> ListAsync() => Task.FromResult<IReadOnlyList<ExecutionQueue>>(Items.ToList());
  public Task<ExecutionQueue> CreateAsync(ExecutionQueue queue) { Items.Add(queue); return Task.FromResult(queue); }
  public Task<ExecutionQueue> UpdateAsync(ExecutionQueue queue) => Task.FromResult(queue);
  public Task<bool> DeleteAsync(string id) => Task.FromResult(Items.RemoveAll(q => q.Id == id) > 0);
}

internal sealed class FakeNotifier : INotificationDispatcher {
  public List<SystemAlert> System { get; } = [];
  public void Enqueue(QueueNotificationJob job) { }
  public void ResetStreaks(string queueId) { }
  public void SendAlert(QueueAlert alert) { }
  public Task<TextSendOutcome> SendText(string text, string scopeKey, string sequenceId, CancellationToken ct) => Task.FromResult(TextSendOutcome.NoTarget());
  public void SendSystemAlert(SystemAlert alert) => System.Add(alert);
}

internal sealed class FakeJobQueue : IEmulatorJobQueue {
  public List<string> Ids { get; } = [];
  public void Enqueue(string jobId) => Ids.Add(jobId);
}

internal sealed class FakeDeclarations : IAccountDataDeclarationStore {
  public HashSet<string> Packages { get; } = [];
  public AccountDataDeclaration? GetEffective(string? packageName) =>
    packageName is not null && Packages.Contains(packageName) ? new AccountDataDeclaration { PackageName = packageName, Paths = [], Source = "test" } : null;
  public IReadOnlyList<AccountDataDeclaration> ListEffective() => [];
  public void ReplaceForGamepack(string gamepackName, IReadOnlyList<AccountDataDeclaration> declarations) { }
  public void RestoreVersion(string gamepackName, string version) { }
}

/// <summary>A fake account backup service: the test sets what a backup does.</summary>
internal sealed class FakeBackupService : IAccountBackupService {
  public bool IsSupported => true;
  public Dictionary<string, bool> Installed { get; } = [];
  public string? FailMessage { get; set; }
  public List<StartBackupRequest> Started { get; } = [];
  private readonly Dictionary<string, AccountJob> _jobs = [];

  public Task<AccountResult<PrecheckResult>> PrecheckAsync(PrecheckRequest request, CancellationToken ct) {
    var installed = Installed.TryGetValue(request.GameId ?? string.Empty, out var v) && v;
    return Task.FromResult(AccountResult<PrecheckResult>.Ok(new PrecheckResult { InstanceName = "x", GameInstalled = installed, BlockingError = installed ? null : AccountErrorCodes.GameNotInstalled }));
  }

  public Task<AccountResult<AccountJob>> StartBackupAsync(StartBackupRequest request, string? startedBy, CancellationToken ct) {
    Started.Add(request);
    var id = Guid.NewGuid().ToString("N");
    var job = new AccountJob {
      Id = id, Kind = AccountJobKinds.Backup, PackageName = "p", GameName = "g", InstanceName = "i", DeviceSerial = "s",
      State = FailMessage is null ? AccountJobStates.Done : AccountJobStates.Failed, BackupId = FailMessage is null ? "backup-" + Started.Count : null, UserMessage = FailMessage
    };
    _jobs[id] = job;
    return Task.FromResult(AccountResult<AccountJob>.Ok(job));
  }

  public Task<AccountResult<AccountJob>> StartRestoreAsync(StartRestoreRequest request, string? startedBy, CancellationToken ct) => throw new NotSupportedException();
  public AccountJob? FindJob(string id) => _jobs.GetValueOrDefault(id);
  public IReadOnlyList<AccountJob> ListJobs(int limit) => _jobs.Values.ToList();
  public bool IsBackupInUse(string backupId) => false;
  public Task<AccountResult<AccountJob>> CancelAsync(string id, CancellationToken ct) => throw new NotSupportedException();
  public Task<(bool LdPlayerFound, IReadOnlyList<AccountEmulator> Items)> ListEmulatorsAsync(CancellationToken ct) => throw new NotSupportedException();
}

/// <summary>A builder for the tests of the emulator management service (feature 234).</summary>
internal sealed class EmulatorTestKit : IDisposable {
  public string Root { get; } = Path.Combine(Path.GetTempPath(), "gb-emu-" + Guid.NewGuid().ToString("N"));
  public FakeEmulatorProvider Provider { get; } = new();
  public EmulatorProviderRegistry Registry { get; }
  public FakeQueues Queues { get; } = new();
  public DeviceClaimRegistry Claims { get; } = new();
  public QueueRunRegistry Runs { get; } = new();
  public FileEmulatorJobStore Jobs { get; }
  public FileRecommendedSettingsStore Recommended { get; }
  public FileRootChangeStore RootChanges { get; }
  public FakeNotifier Notifier { get; } = new();
  public FakeStandardLog Log { get; } = new();
  public FakeLocator Locator { get; } = new();
  public FakeBackupService Backups { get; } = new();
  public FakeDeclarations Declarations { get; } = new();
  public FakeGames Games { get; } = new();
  public FakeJobQueue Queue { get; } = new();
  public EmulatorUsage Usage { get; }
  public EmulatorChangeLog ChangeLog { get; }
  public EmulatorSettingsApplier Applier { get; }

  public EmulatorTestKit() {
    Registry = new EmulatorProviderRegistry([Provider]);
    Jobs = new FileEmulatorJobStore(Root);
    Recommended = new FileRecommendedSettingsStore(Root);
    RootChanges = new FileRootChangeStore(Root);
    Usage = new EmulatorUsage(Queues, Claims, Runs, Jobs);
    ChangeLog = new EmulatorChangeLog(Log, Notifier, NullLogger<EmulatorChangeLog>.Instance);
    Applier = new EmulatorSettingsApplier(Usage, RootChanges, Locator, ChangeLog);
  }

  public EmulatorManagementService Service() => new(Registry, Usage, Recommended, Jobs, RootChanges, Applier, Queue, Queues, ChangeLog, Locator);

  public EmulatorJobRunners Runners() => new(Registry, Jobs, Recommended, Usage, Applier, Locator, Backups, Declarations, Games, TimeProvider.System, TimeSpan.FromMilliseconds(1));

  public EmulatorJobWorker Worker() => new(Jobs, Runners(), ChangeLog);

  public void Dispose() {
    try { if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true); }
    catch (IOException) { }
  }
}
