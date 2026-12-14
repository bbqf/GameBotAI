#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Domain.AccountBackups;
using GameBot.Service.Services.AccountBackups;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameBot.UnitTests.AccountBackups;

/// <summary>The restore runner (T050) and the recovery at the start (T051, T055).</summary>
public sealed class AccountRestoreTests : IDisposable {
  private readonly AccountBackupTestKit _kit = new();

  public AccountRestoreTests() => _kit.Root2.Shells = _kit.Shells;

  public void Dispose() => _kit.Dispose();

  private static readonly string[] Replace = [AccountConfirmations.ReplaceAccount];
  private static readonly System.Text.Json.JsonSerializerOptions WebJson = new(System.Text.Json.JsonSerializerDefaults.Web);

  private async Task<AccountBackup> BackupOfAsync(int index, string serial, string account) {
    _kit.Device(serial, account);
    using var service = _kit.Build();
    var started = await service.StartBackupAsync(AccountBackupTestKit.Backup(index), null, CancellationToken.None);
    await service.WaitForAllJobsAsync();
    var job = service.FindJob(started.Value!.Id)!;
    job.State.Should().Be(AccountJobStates.Done, job.Details);
    return _kit.Backups.Find(job.BackupId!)!;
  }

  private async Task<AccountJob> RestoreAsync(string backupId, int index, params string[] confirmations) {
    using var service = _kit.Build();
    var started = await service.StartRestoreAsync(new StartRestoreRequest { BackupId = backupId, InstanceIndex = index, Confirmations = confirmations }, "anna", CancellationToken.None);
    started.Error.Should().BeNull(started.Error?.Detail);
    await service.WaitForAllJobsAsync();
    return service.FindJob(started.Value!.Id)!;
  }

  [Fact]
  public async Task ARestoreCopiesTheAccountToAnotherInstance() {
    var backup = await BackupOfAsync(0, "emulator-5554", "A");
    var target = _kit.Device("emulator-5556", "B");
    target.Files[(AccountDataLocations.Shared, "files/river_sdk/river_login_cache_FACEBOOK_TYPE")] = [9];
    target.Running = true;

    var job = await RestoreAsync(backup.Id, 1, Replace);

    job.State.Should().Be(AccountJobStates.Done, job.Details);
    target.Text(AccountDataLocations.Private, AccountBackupTestKit.PrivateFile).Should().Be("<map>A</map>");
    target.Text(AccountDataLocations.Shared, AccountBackupTestKit.SharedFile).Should().Be("cache-A");
    target.Files.Keys.Should().NotContain((AccountDataLocations.Shared, "files/river_sdk/river_login_cache_FACEBOOK_TYPE"), "FR-042");
    target.Owners[(AccountDataLocations.Private, AccountBackupTestKit.PrivateFile)].Should().Be(target.Uid);
    target.Owners[(AccountDataLocations.Shared, AccountBackupTestKit.SharedFile)].Should().BeNull();
    target.Launches.Should().Be(1, "the game ran before");
    _kit.Records.List().Should().ContainSingle().Which.BackupName.Should().Be(backup.Name);
    _kit.Backups.List().Should().ContainSingle("a restore makes no safety backup");
    Directory.Exists(Path.Combine(_kit.Root, "account-backups", "tmp", job.Id)).Should().BeFalse();
  }

  [Fact]
  public async Task WithNoReplaceConfirmationTheTargetDoesNotChange() {
    var backup = await BackupOfAsync(0, "emulator-5554", "A");
    var target = _kit.Device("emulator-5556", "B");

    var job = await RestoreAsync(backup.Id, 1);

    job.ErrorCode.Should().Be(AccountErrorCodes.ConfirmationRequired);
    target.Text(AccountDataLocations.Private, AccountBackupTestKit.PrivateFile).Should().Be("<map>B</map>");
  }

  [Fact]
  public async Task AnOlderGameOnTheTargetNeedsTheNewerVersionConfirmation() {
    var backup = await BackupOfAsync(0, "emulator-5554", "A");
    var target = _kit.Device("emulator-5556", "B");
    target.Package = new GameBot.Service.Services.GameInstall.InstalledPackageInfo("7.0.239", 70239, null);

    (await RestoreAsync(backup.Id, 1, Replace)).ErrorCode.Should().Be(AccountErrorCodes.ConfirmationRequired);
    (await RestoreAsync(backup.Id, 1, AccountConfirmations.ReplaceAccount, AccountConfirmations.NewerVersion)).State.Should().Be(AccountJobStates.Done);
  }

  [Fact]
  public async Task AFailedWriteIsUndone() {
    var backup = await BackupOfAsync(0, "emulator-5554", "A");
    var target = _kit.Device("emulator-5556", "B");
    target.FailPushOnce.Add(AccountBackupTestKit.SharedFile);

    var job = await RestoreAsync(backup.Id, 1, Replace);

    job.ErrorCode.Should().Be(AccountErrorCodes.RestoreFailedUndone);
    target.Text(AccountDataLocations.Private, AccountBackupTestKit.PrivateFile).Should().Be("<map>B</map>");
    target.Text(AccountDataLocations.Shared, AccountBackupTestKit.SharedFile).Should().Be("cache-B");
    _kit.Records.List().Should().BeEmpty();
  }

  [Fact]
  public async Task AFailedCheckIsUndone() {
    var backup = await BackupOfAsync(0, "emulator-5554", "A");
    var target = _kit.Device("emulator-5556", "B");
    target.WrongSha = true;

    var job = await RestoreAsync(backup.Id, 1, Replace);

    job.ErrorCode.Should().Be(AccountErrorCodes.RestoreUndoFailed, "the check of the undo also fails with a wrong SHA-256");
    Directory.Exists(Path.Combine(_kit.Root, "account-backups", "tmp", job.Id)).Should().BeTrue("the old files stay for the user");
  }

  [Fact]
  public async Task AnUndoThatCannotWriteGivesRestoreUndoFailed() {
    var backup = await BackupOfAsync(0, "emulator-5554", "A");
    var target = _kit.Device("emulator-5556", "B");
    target.FailAllPush = true;

    var job = await RestoreAsync(backup.Id, 1, Replace);

    job.ErrorCode.Should().Be(AccountErrorCodes.RestoreUndoFailed);
    job.UserMessage.Should().Contain("Exo");
  }

  [Fact]
  public async Task ARestoreToAnInstanceWithNoAccountNeedsNoReplaceConfirmation() {
    var backup = await BackupOfAsync(0, "emulator-5554", "A");
    var target = _kit.Device("emulator-5556", "B");
    target.Files.Clear();

    var job = await RestoreAsync(backup.Id, 1);

    job.State.Should().Be(AccountJobStates.Done, job.Details);
    target.Text(AccountDataLocations.Private, AccountBackupTestKit.PrivateFile).Should().Be("<map>A</map>");
  }

  [Fact]
  public async Task ABackupOfAnotherGameGivesNotFoundOrPackageMismatch() {
    using var service = _kit.Build();
    (await service.StartRestoreAsync(new StartRestoreRequest { BackupId = "nope", InstanceIndex = 1 }, null, CancellationToken.None))
      .Error!.Code.Should().Be(AccountErrorCodes.AccountBackupNotFound);
  }

  [Fact]
  public async Task TheRecoveryUndoesARestoreThatStoppedDuringTheWrite() {
    var target = _kit.Device("emulator-5556", "B");
    var jobId = Guid.NewGuid().ToString("N");
    var temp = Path.Combine(_kit.Options.TempRoot, jobId);
    Directory.CreateDirectory(temp);

    // The state of a service that stopped after it saved the old files and wrote one new file.
    var declaration = _kit.Declarations.GetEffective(AccountBackupTestKit.Package)!;
    var collected = await AccountFileCollector.CollectAsync(target, declaration, CancellationToken.None);
    var saved = new List<AccountBackupFile>();
    foreach (var file in collected.Files) {
      var local = Path.Combine(temp, "old", file.Location, file.Path.Replace('/', Path.DirectorySeparatorChar));
      (await target.PullAsync(file.Location, AccountBackupTestKit.Package, file.Path, local, jobId, CancellationToken.None)).Should().BeTrue();
      saved.Add(AccountBackupJobRunner.Describe(file, local));
    }
    File.WriteAllText(Path.Combine(temp, "old.json"), System.Text.Json.JsonSerializer.Serialize(saved, WebJson));
    target.Files[(AccountDataLocations.Private, AccountBackupTestKit.PrivateFile)] = System.Text.Encoding.UTF8.GetBytes("<map>half</map>");
    _kit.Jobs.Save(new AccountJob {
      Id = jobId,
      Kind = AccountJobKinds.Restore,
      State = AccountJobStates.Writing,
      PackageName = AccountBackupTestKit.Package,
      GameName = "PNS",
      InstanceName = "Exo",
      InstanceIndex = 1,
      DeviceSerial = "emulator-5556",
      CreatedAtUtc = DateTimeOffset.UtcNow
    });

    var recovery = new AccountRecoveryHostedService(new FileAccountJobStore(_kit.Root), _kit.Shells, _kit.Declarations, _kit.Root2,
      _kit.Options, NullLogger<AccountRecoveryHostedService>.Instance, TimeProvider.System);
    await recovery.StartAsync(CancellationToken.None);
    await recovery.WaitAsync();

    target.Text(AccountDataLocations.Private, AccountBackupTestKit.PrivateFile).Should().Be("<map>B</map>");
    var job = new FileAccountJobStore(_kit.Root).Find(jobId)!;
    job.State.Should().Be(AccountJobStates.Interrupted);
    Directory.Exists(temp).Should().BeFalse();
    _kit.Root2.Calls.Should().Contain("recover");
  }
}
