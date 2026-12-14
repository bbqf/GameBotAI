#pragma warning disable CA2007, CA2000, CA1849 // test code: no ConfigureAwait; the test kit disposes the data folder
using FluentAssertions;
using GameBot.Domain.Installs;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GameBot.UnitTests.GameInstall;

public sealed class FileInstalledGameStoreTests : IDisposable {
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-installed-" + Guid.NewGuid().ToString("N"));

  public void Dispose() {
    if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
  }

  private static InstallJob Done(string state, string source, long version, string serial = "emulator-5554", string id = "job") =>
    FileInstallJobStoreTests.NewJob(id, state, serial: serial) with {
      SourceType = source,
      InstalledVersionCode = version,
      InstalledVersionName = "v" + version,
      EndedAtUtc = DateTimeOffset.UtcNow
    };

  [Fact]
  public void InstalledReplacesTheRecordOfTheSameSerialAndPackage() {
    var store = new FileInstalledGameStore(_root);
    store.RecordSuccess(Done(InstallStates.Installed, InstallSourceTypes.GooglePlay, 1, id: "j1")).Should().BeTrue();
    store.RecordSuccess(Done(InstallStates.Installed, InstallSourceTypes.ApkPure, 2, id: "j2")).Should().BeTrue();

    var record = new FileInstalledGameStore(_root).Find("EMULATOR-5554", "com.example.game")!;
    record.SourceType.Should().Be(InstallSourceTypes.ApkPure);
    record.VersionCode.Should().Be(2);
    record.JobId.Should().Be("j2");
    store.List().Should().ContainSingle();
  }

  [Fact]
  public void AlreadyCurrentWritesARecordOnlyWhenNoneExists() {
    var store = new FileInstalledGameStore(_root);
    store.RecordSuccess(Done(InstallStates.AlreadyCurrent, InstallSourceTypes.GooglePlay, 5, id: "j1")).Should().BeTrue();
    store.RecordSuccess(Done(InstallStates.Installed, InstallSourceTypes.ApkPure, 6, id: "j2"));
    store.RecordSuccess(Done(InstallStates.AlreadyCurrent, InstallSourceTypes.GooglePlay, 6, id: "j3")).Should().BeFalse();

    store.Find("emulator-5554", "com.example.game")!.SourceType.Should().Be(InstallSourceTypes.ApkPure);
  }

  [Fact]
  public void AFailedJobWritesNoRecord() {
    var store = new FileInstalledGameStore(_root);
    store.RecordSuccess(Done(InstallStates.Failed, InstallSourceTypes.ApkPure, 1)).Should().BeFalse();
    store.List().Should().BeEmpty();
  }

  [Fact]
  public void RecordsOfOtherSerialsStay() {
    var store = new FileInstalledGameStore(_root);
    store.RecordSuccess(Done(InstallStates.Installed, InstallSourceTypes.ApkPure, 1, "emulator-5554", "j1"));
    store.RecordSuccess(Done(InstallStates.Installed, InstallSourceTypes.GooglePlay, 1, "emulator-5556", "j2"));

    store.List().Should().HaveCount(2);
    store.Find("emulator-5556", "com.example.game")!.SourceType.Should().Be(InstallSourceTypes.GooglePlay);
  }

  [Fact]
  public void TheJobStoreCleanUpDoesNotRemoveRecords() {
    var store = new FileInstalledGameStore(_root);
    var jobs = new FileInstallJobStore(_root);
    var first = Done(InstallStates.Installed, InstallSourceTypes.ApkPure, 1, id: "first") with { CreatedAtUtc = DateTimeOffset.UtcNow.AddDays(-1) };
    jobs.SaveJob(first);
    store.RecordSuccess(first);
    for (var i = 0; i < 101; i++) jobs.SaveJob(FileInstallJobStoreTests.NewJob($"j{i}", InstallStates.Failed));

    jobs.GetJob("first").Should().BeNull();
    new FileInstalledGameStore(_root).Find("emulator-5554", "com.example.game")!.JobId.Should().Be("first");
  }

  [Fact]
  public void ADamagedFileGivesAnEmptyListAndAWarning() {
    Directory.CreateDirectory(Path.Combine(_root, "installs"));
    File.WriteAllText(Path.Combine(_root, "installs", "installed-games.json"), "[ broken");
    var logger = new ListLogger();

    var store = new FileInstalledGameStore(_root, logger);

    store.List().Should().BeEmpty();
    logger.Warnings.Should().Be(1);
  }

  private sealed class ListLogger : ILogger<FileInstalledGameStore> {
    public int Warnings { get; private set; }
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
      if (logLevel == LogLevel.Warning) Warnings++;
    }
  }
}
