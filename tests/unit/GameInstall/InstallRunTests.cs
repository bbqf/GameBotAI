#pragma warning disable CA2007, CA2000, CA1849 // test code: no ConfigureAwait; the test kit disposes the data folder
using FluentAssertions;
using GameBot.Domain.Installs;
using GameBot.Service.Services.GameInstall;
using Xunit;

namespace GameBot.UnitTests.GameInstall;

public sealed class InstallRunTests : IDisposable {
  private readonly GameInstallTestKit _kit = new();
  private readonly FakeRunner _runner = new();

  public InstallRunTests() => _kit.Runners.Add(_runner);

  public void Dispose() => _kit.Dispose();

  [Fact]
  public async Task ARequestWithThreeIndexesGivesOneRunAndThreeJobsInOrder() {
    var service = _kit.Build();

    var view = (await service.StartAsync(GameInstallTestKit.Request(2, 0, 1), null, CancellationToken.None)).Value!;
    await service.WaitForAllRunsAsync();

    view.Jobs.Select(j => j.Order).Should().Equal(1, 2, 3);
    view.Jobs.Select(j => j.InstanceIndex).Should().Equal(2, 0, 1);
    view.Jobs.Should().OnlyContain(j => j.RunId == view.Run.Id);
    _runner.Ran.Should().Equal("emulator-5558", "emulator-5554", "emulator-5556");
  }

  [Fact]
  public async Task TheJobsStartOneAfterAnotherAndClaimOnlyWhenTheyStart() {
    var service = _kit.Build();
    var claimsSeen = new List<(string Serial, bool Own, bool Next)>();
    var running = 0;
    var maxRunning = 0;
    _runner.Behavior = async (ctx, ct) => {
      var now = Interlocked.Increment(ref running);
      maxRunning = Math.Max(maxRunning, now);
      var own = _kit.Claims.TryGetHolder(ctx.Job.DeviceSerial, out _);
      var next = ctx.Job.DeviceSerial == "emulator-5554" && _kit.Claims.TryGetHolder("emulator-5556", out _);
      lock (claimsSeen) claimsSeen.Add((ctx.Job.DeviceSerial, own, next));
      await Task.Delay(30, ct);
      Interlocked.Decrement(ref running);
      ctx.Succeed(InstallStates.Installed, "1", 1);
    };

    await service.StartAsync(GameInstallTestKit.Request(0, 1), null, CancellationToken.None);
    await service.WaitForAllRunsAsync();

    maxRunning.Should().Be(1);
    claimsSeen.Should().OnlyContain(c => c.Own && !c.Next);
  }

  [Fact]
  public async Task ABusyEmulatorFailsItsJobAndTheNextJobStarts() {
    _kit.Claims.TryClaim("emulator-5556", "queue-9", "Night");
    var service = _kit.Build();

    var view = (await service.StartAsync(GameInstallTestKit.Request(1, 2), null, CancellationToken.None)).Value!;
    await service.WaitForAllRunsAsync();
    var after = service.GetRun(view.Run.Id)!;

    after.Jobs[0].ErrorCode.Should().Be(InstallErrorCodes.EmulatorBusy);
    after.Jobs[1].State.Should().Be(InstallStates.Installed);
    after.Run.Summary.Should().Be(new InstallRunSummary { Installed = 1, Failed = 1, Total = 2 });
    after.Run.State.Should().Be(InstallRunStates.Completed);
    after.Run.EndedAtUtc.Should().NotBeNull();
  }

  [Fact]
  public async Task RunCancelStopsTheJobThatRunsAndCancelsTheOthers() {
    var service = _kit.Build();
    var started = new TaskCompletionSource();
    _runner.Behavior = async (_, ct) => {
      started.TrySetResult();
      await Task.Delay(Timeout.Infinite, ct);
    };
    var view = (await service.StartAsync(GameInstallTestKit.Request(0, 1, 2), null, CancellationToken.None)).Value!;
    await started.Task;

    var cancel = await service.CancelRunAsync(view.Run.Id, CancellationToken.None);
    await service.WaitForAllRunsAsync();
    var after = service.GetRun(view.Run.Id)!;

    cancel.Error.Should().BeNull();
    after.Jobs.Should().OnlyContain(j => j.State == InstallStates.Cancelled);
    after.Run.State.Should().Be(InstallRunStates.Cancelled);
    after.Run.Summary.Cancelled.Should().Be(3);
    _runner.Ran.Should().ContainSingle();
    (await service.CancelRunAsync(view.Run.Id, CancellationToken.None)).Error!.Code.Should().Be("install_run_not_active");
    (await service.CancelRunAsync("none", CancellationToken.None)).Error!.Code.Should().Be("install_run_not_found");
  }

  [Fact]
  public async Task AtServiceStartTheActiveAndQueuedJobsOfARunBecomeInterrupted() {
    var service = _kit.Build();
    var started = new TaskCompletionSource();
    _runner.Behavior = async (_, ct) => {
      started.TrySetResult();
      await Task.Delay(Timeout.Infinite, ct);
    };
    var view = (await service.StartAsync(GameInstallTestKit.Request(0, 1), null, CancellationToken.None)).Value!;
    await started.Task;

    // A new service on the same data folder, as after a restart.
    var store = new FileInstallJobStore(_kit.Root);
    store.MarkInterruptedAtStartup(DateTimeOffset.UtcNow).Should().Be(2);
    store.GetRun(view.Run.Id)!.State.Should().Be(InstallRunStates.Interrupted);
    view.Jobs.Select(j => store.GetJob(j.Id)!.State).Should().OnlyContain(s => s == InstallStates.Interrupted);

    await service.CancelRunAsync(view.Run.Id, CancellationToken.None);
    await service.WaitForAllRunsAsync();
  }

  private static readonly StartInstallRequest[] BadRequests = [
    GameInstallTestKit.Request(0, 0),
    GameInstallTestKit.Request(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10),
    GameInstallTestKit.Request(),
    GameInstallTestKit.Request(0) with { DeviceSerials = ["emulator-5554"] },
    GameInstallTestKit.Request(0) with { InstanceIndexes = null },
    new StartInstallRequest { GameId = "game-1", DeviceSerials = ["a", "A"], SourceType = InstallSourceTypes.GooglePlay },
    GameInstallTestKit.Request(0) with { SourceType = "ftp" },
    GameInstallTestKit.Request(0) with { GameId = " " },
    GameInstallTestKit.Request(0) with { FileNames = ["a.apk"] },
    GameInstallTestKit.Request(0) with { SourceType = InstallSourceTypes.Local },
    GameInstallTestKit.Request(0) with { SourceType = InstallSourceTypes.SavedSource },
    GameInstallTestKit.Request(0) with { TimeoutMinutes = 0 },
    GameInstallTestKit.Request(0) with { TimeoutMinutes = 181 },
    GameInstallTestKit.Request(0) with { SourceType = InstallSourceTypes.ApkPure, TimeoutMinutes = 30 },
  ];

  public static TheoryData<int> BadRequestIndexes {
    get {
      var data = new TheoryData<int>();
      for (var i = 0; i < BadRequests.Length; i++) data.Add(i);
      return data;
    }
  }

  [Theory]
  [MemberData(nameof(BadRequestIndexes))]
  public async Task ABadRequestGivesValidationError(int index) {
    var result = await _kit.Build().StartAsync(BadRequests[index], null, CancellationToken.None);

    result.Error!.StatusCode.Should().Be(400);
    result.Error.Code.Should().Be("validation_error");
  }
}
