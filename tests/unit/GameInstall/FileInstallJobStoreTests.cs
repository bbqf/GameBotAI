#pragma warning disable CA2007, CA2000, CA1849 // test code: no ConfigureAwait; the test kit disposes the data folder
using FluentAssertions;
using GameBot.Domain.Installs;
using Xunit;

namespace GameBot.UnitTests.GameInstall;

public sealed class FileInstallJobStoreTests : IDisposable {
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-install-store-" + Guid.NewGuid().ToString("N"));

  public void Dispose() {
    if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
  }

  internal static InstallJob NewJob(string? id = null, string state = InstallStates.Queued, DateTimeOffset? created = null, string runId = "run-1", string serial = "emulator-5554") => new() {
    Id = id ?? Guid.NewGuid().ToString("N"),
    RunId = runId,
    GameId = "game-1",
    GameName = "Game",
    PackageName = "com.example.game",
    DeviceSerial = serial,
    SourceType = InstallSourceTypes.GooglePlay,
    State = state,
    CreatedAtUtc = created ?? DateTimeOffset.UtcNow
  };

  [Fact]
  public void SaveAndReadAJobAfterARestart() {
    var store = new FileInstallJobStore(_root);
    var job = NewJob("job-a") with { InstalledVersionCode = 70159, FixSteps = ["One"] };

    store.SaveJob(job);
    var again = new FileInstallJobStore(_root);

    again.GetJob("job-a").Should().BeEquivalentTo(job);
    File.Exists(Path.Combine(_root, "installs", "jobs", "job-a.json")).Should().BeTrue();
  }

  [Fact]
  public void SaveAtEachStateChangeReplacesTheFile() {
    var store = new FileInstallJobStore(_root);
    var job = NewJob("job-a");
    store.SaveJob(job);
    store.SaveJob(job with { State = InstallStates.Checking });
    store.SaveJob(job with { State = InstallStates.Installing, StateText = "Installing" });

    new FileInstallJobStore(_root).GetJob("job-a")!.State.Should().Be(InstallStates.Installing);
  }

  [Fact]
  public void TheStoreKeepsTheHundredNewestJobs() {
    var store = new FileInstallJobStore(_root);
    var start = DateTimeOffset.UtcNow.AddHours(-1);
    for (var i = 0; i < 105; i++) {
      store.SaveJob(NewJob($"job-{i:000}", InstallStates.Installed, start.AddSeconds(i), runId: $"run-{i:000}"));
    }

    store.ListJobs(100).Should().HaveCount(100);
    store.GetJob("job-000").Should().BeNull();
    store.GetJob("job-104").Should().NotBeNull();
    Directory.GetFiles(Path.Combine(_root, "installs", "jobs"), "*.json").Should().HaveCount(100);
  }

  [Fact]
  public void TheStoreRemovesTheRunsOfRemovedJobs() {
    var store = new FileInstallJobStore(_root);
    var start = DateTimeOffset.UtcNow.AddHours(-1);
    store.SaveRun(new InstallRun { Id = "run-old", GameId = "game-1", SourceType = InstallSourceTypes.GooglePlay, JobIds = ["job-old"] });
    store.SaveJob(NewJob("job-old", InstallStates.Installed, start, runId: "run-old"));
    for (var i = 0; i < 100; i++) store.SaveJob(NewJob($"job-{i:000}", InstallStates.Installed, start.AddSeconds(i + 1), runId: "run-new"));

    store.GetRun("run-old").Should().BeNull();
  }

  [Theory]
  [InlineData(InstallStates.Queued)]
  [InlineData(InstallStates.Checking)]
  [InlineData(InstallStates.WaitingForSignIn)]
  [InlineData(InstallStates.AwaitingRiskDecision)]
  [InlineData(InstallStates.AwaitingGamepackDecision)]
  [InlineData(InstallStates.Installing)]
  public void AnActiveJobBecomesInterruptedAtStart(string state) {
    var store = new FileInstallJobStore(_root);
    store.SaveJob(NewJob("job-a", state));
    store.SaveJob(NewJob("job-b", InstallStates.Installed));
    store.SaveRun(new InstallRun { Id = "run-1", GameId = "game-1", SourceType = InstallSourceTypes.GooglePlay, JobIds = ["job-a", "job-b"] });

    var again = new FileInstallJobStore(_root);
    again.MarkInterruptedAtStartup(DateTimeOffset.UtcNow).Should().Be(1);

    var job = again.GetJob("job-a")!;
    job.State.Should().Be(InstallStates.Interrupted);
    job.ErrorCode.Should().Be(InstallErrorCodes.Interrupted);
    job.UserMessage.Should().Be("GameBot stopped during the install. Start the install again.");
    job.EndedAtUtc.Should().NotBeNull();
    again.GetJob("job-b")!.State.Should().Be(InstallStates.Installed);
    var run = again.GetRun("run-1")!;
    run.State.Should().Be(InstallRunStates.Interrupted);
    run.Summary.Total.Should().Be(2);
  }

  [Fact]
  public void ADamagedFileIsIgnored() {
    Directory.CreateDirectory(Path.Combine(_root, "installs", "jobs"));
    File.WriteAllText(Path.Combine(_root, "installs", "jobs", "bad.json"), "{ not json");
    var store = new FileInstallJobStore(_root);
    store.SaveJob(NewJob("job-a"));

    store.ListJobs(100).Should().ContainSingle().Which.Id.Should().Be("job-a");
  }

  [Fact]
  public void ListJobsFiltersAndSortsNewestFirst() {
    var store = new FileInstallJobStore(_root);
    var now = DateTimeOffset.UtcNow;
    store.SaveJob(NewJob("a", created: now.AddMinutes(-2), serial: "emulator-5554"));
    store.SaveJob(NewJob("b", created: now.AddMinutes(-1), serial: "emulator-5556"));
    store.SaveJob(NewJob("c", created: now, serial: "EMULATOR-5554", runId: "run-2"));

    store.ListJobs(10).Select(j => j.Id).Should().Equal("c", "b", "a");
    store.ListJobs(10, deviceSerial: "emulator-5554").Select(j => j.Id).Should().Equal("c", "a");
    store.ListJobs(10, runId: "run-2").Select(j => j.Id).Should().Equal("c");
    store.ListJobs(1).Should().ContainSingle();
  }
}
