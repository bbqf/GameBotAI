#pragma warning disable CA1849, CA2000 // test code
using FluentAssertions;
using GameBot.Domain.AccountBackups;
using GameBot.Emulator.Adb;
using Xunit;

namespace GameBot.UnitTests.AccountBackups;

/// <summary>The job store (T007), the error codes (T008), the configuration reader (T009), and the backup store (T037, T061).</summary>
public sealed class AccountStoresTests : IDisposable {
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-acc-store-" + Guid.NewGuid().ToString("N"));

  public void Dispose() {
    if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
  }

  private static AccountJob Job(string state, DateTimeOffset? created = null) => new() {
    Id = Guid.NewGuid().ToString("N"),
    Kind = AccountJobKinds.Restore,
    State = state,
    PackageName = "com.global.ztmslg",
    GameName = "PNS",
    InstanceName = "Farm-1",
    DeviceSerial = "emulator-5558",
    CreatedAtUtc = created ?? DateTimeOffset.UtcNow
  };

  [Fact]
  public void TheJobStoreSavesReadsAndKeeps100Jobs() {
    var store = new FileAccountJobStore(_root);
    var start = DateTimeOffset.UtcNow.AddHours(-1);
    for (var i = 0; i < 105; i++) store.Save(Job(AccountJobStates.Done, start.AddSeconds(i)));
    var active = Job(AccountJobStates.Copying);
    store.Save(active);

    var again = new FileAccountJobStore(_root);
    again.List(100).Should().HaveCount(100);
    again.Find(active.Id).Should().BeEquivalentTo(active);
    again.ListActive().Should().ContainSingle();
  }

  [Fact]
  public void TheStartMarksOnlyTheJobsBeforeTheFileChangeAsInterrupted() {
    var store = new FileAccountJobStore(_root);
    var copying = Job(AccountJobStates.Copying);
    var writing = Job(AccountJobStates.Writing);
    store.Save(copying);
    store.Save(writing);
    File.WriteAllText(Path.Combine(_root, "account-backups", "jobs", "broken.json"), "{");

    var again = new FileAccountJobStore(_root);
    again.MarkInterruptedAtStartup(DateTimeOffset.UtcNow).Should().Be(1);

    again.Find(copying.Id)!.State.Should().Be(AccountJobStates.Interrupted);
    again.Find(writing.Id)!.State.Should().Be(AccountJobStates.Writing, "the recovery handles it");
  }

  [Fact]
  public void EachErrorCodeHasASimpleSentenceAndFixSteps() {
    var forbidden = new[] { "adb", "su -c", "sha256", "shared_prefs" };
    foreach (var code in AccountErrorCodes.All) {
      var info = AccountErrorCodes.Describe(code, "Farm-1");
      info.UserMessage.Should().NotBeNullOrWhiteSpace();
      forbidden.Should().NotContain(w => info.UserMessage.Contains(w, StringComparison.OrdinalIgnoreCase), code);
      if (code != AccountErrorCodes.Cancelled) info.FixSteps.Should().NotBeEmpty(code);
    }
    AccountErrorCodes.Describe(AccountErrorCodes.GameNotInstalled).Actions.Should().Contain(AccountActions.OpenInstallWizard);
    AccountErrorCodes.Describe(AccountErrorCodes.RestoreUndoFailed, "Farm-2").UserMessage.Should().Contain("Farm-2");
    AccountErrorCodes.Describe(AccountErrorCodes.EmulatorBusy, "Queue \"Farm\"").UserMessage.Should().Contain("Farm");
  }

  [Theory]
  [InlineData("{ \"basicSettings.rootMode\": false, \"x\": 1 }", false)]
  [InlineData("{ \"basicSettings.rootMode\": true }", true)]
  [InlineData("{ \"other\": true }", null)]
  [InlineData("{ broken", null)]
  public void TheConfigReaderReadsTheRootMode(string json, bool? expected) => LdInstanceConfigReader.ParseRootMode(json).Should().Be(expected);

  [Fact]
  public void TheConfigReaderReadsTheFileOfAnInstance() {
    var dir = Path.Combine(_root, "vms", "config");
    Directory.CreateDirectory(dir);
    File.WriteAllText(Path.Combine(dir, "leidian3.config"), "{ \"basicSettings.rootMode\": true }");
    LdInstanceConfigReader.ReadRootMode(_root, 3).Should().BeTrue();
    LdInstanceConfigReader.ReadRootMode(_root, 4).Should().BeNull();
  }

  private AccountBackup NewBackup(FileAccountBackupStore store, string name, string instance, DateTimeOffset created) {
    var folder = Path.Combine(_root, "prep-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path.Combine(folder, "private", "shared_prefs"));
    File.WriteAllText(Path.Combine(folder, "private", "shared_prefs", "a.xml"), "x");
    return store.Create(new AccountBackup {
      Id = Guid.NewGuid().ToString("N"),
      Name = name,
      GameId = "pns",
      GameName = "PNS",
      PackageName = "com.global.ztmslg",
      SourceInstanceName = instance,
      CreatedAtUtc = created,
      Files = [new AccountBackupFile { Location = "private", Path = "shared_prefs/a.xml", Size = 1, Sha256 = new string('a', 64) }]
    }, folder);
  }

  [Fact]
  public void TheBackupStoreListsNewestFirstFiltersAndKeepsTheBackupsAfterARestart() {
    var store = new FileAccountBackupStore(_root);
    var now = DateTimeOffset.UtcNow;
    var a = NewBackup(store, "A", "Farm-1", now.AddMinutes(-2));
    var b = NewBackup(store, "B", "Farm-2", now.AddMinutes(-1));

    var again = new FileAccountBackupStore(_root);
    again.List().Select(x => x.Name).Should().Equal("B", "A");
    again.List(instanceName: "farm-1").Should().ContainSingle().Which.Id.Should().Be(a.Id);
    again.List(packageName: "com.other").Should().BeEmpty();
    File.Exists(again.GetFilePath(b.Id, b.Files[0])).Should().BeTrue();
  }

  [Fact]
  public void TheBackupStoreRenamesChangesTheNoteAndDeletes() {
    var store = new FileAccountBackupStore(_root);
    var a = NewBackup(store, "A", "Farm-1", DateTimeOffset.UtcNow);

    store.Update(a.Id, " Main ", true, "note")!.Name.Should().Be("Main");
    store.Update(a.Id, null, true, null)!.Note.Should().BeNull();
    new FileAccountBackupStore(_root).Find(a.Id)!.Name.Should().Be("Main");

    store.Delete(a.Id).Should().BeTrue();
    Directory.Exists(Path.Combine(_root, "account-backups", a.Id)).Should().BeFalse();
    store.Delete(a.Id).Should().BeFalse();
    AccountBackup.ValidateName(new string('x', 101)).Should().NotBeNull();
    AccountBackup.ValidateNote(new string('x', 1001)).Should().NotBeNull();
  }

  [Fact]
  public void TheRestoreRecordStoreKeepsOneRecordForEachInstanceAndPackage() {
    var store = new FileRestoreRecordStore(_root);
    store.Upsert(new RestoreRecord { InstanceName = "Farm-1", PackageName = "p", BackupName = "A" });
    store.Upsert(new RestoreRecord { InstanceName = "farm-1", PackageName = "p", BackupName = "B" });
    new FileRestoreRecordStore(_root).List().Should().ContainSingle().Which.BackupName.Should().Be("B");
  }
}
