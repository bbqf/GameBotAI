using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Emulators;
using GameBot.Domain.Queues;
using GameBot.Emulator.Management;
using GameBot.Service.Services.Emulators;
using GameBot.Service.Services.QueueExecution;
using GameBot.UnitTests.Emulators;
using Xunit;

#pragma warning disable CA2007, CA2000, CA1034 // CA1034: nested so that the tests can use the queue harness

namespace GameBot.UnitTests.Queues;

public sealed partial class QueueExecutionServiceTests {
  /// <summary>Feature 240 (research R-003, R-009): when a queue can close its emulator, and how.</summary>
  public sealed class QueueIdleEmulatorCloserTests : IDisposable {
    private static readonly TimeSpan LongGap = TimeSpan.FromMinutes(30);

    private readonly string _root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gb-closer-" + Guid.NewGuid().ToString("N"));
    private readonly FakeEmulatorProvider _provider = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FileEmulatorJobStore _jobs;
    private readonly FileIdleCloseSettingsStore _settings;
    private readonly FakeEnsureEmulatorRunning _start = new();
    private readonly QueueIdleEmulatorCloser _closer;
    private readonly ExecutionQueue _queue = new() { Id = "q1", Name = "Q-q1", EmulatorSerial = "emulator-5558", EmulatorInstanceName = "PNS" };
    private readonly QueueRunHandle _handle = new() { QueueId = "q1", Cts = new CancellationTokenSource() };

    public QueueIdleEmulatorCloserTests() {
      _jobs = new FileEmulatorJobStore(_root);
      _settings = new FileIdleCloseSettingsStore(_root);
      _provider.Add(2, "PNS", running: true);
      _closer = NewCloser(new EmulatorProviderRegistry([_provider]), _start);
    }

    public void Dispose() {
      if (System.IO.Directory.Exists(_root)) System.IO.Directory.Delete(_root, recursive: true);
    }

    private QueueIdleEmulatorCloser NewCloser(IEmulatorProviderRegistry registry, FakeEnsureEmulatorRunning? start) {
      var usage = new EmulatorUsage(new FakeQueueRepository(), new DeviceClaimRegistry(), new QueueRunRegistry(), _jobs);
      return new QueueIdleEmulatorCloser(_settings, registry, _sessions, usage, start);
    }

    private EmulatorInstanceRef? CanClose(TimeSpan? gap = null) => _closer.CanClose(_queue, _handle, gap ?? LongGap);

    [Fact]
    public void ALongGapGivesTheTarget() {
      CanClose().Should().NotBeNull();
    }

    [Fact]
    public void ALimitOfZeroGivesNoTarget() {
      _settings.SaveMinutes(0);

      CanClose(TimeSpan.FromHours(10)).Should().BeNull();
    }

    [Fact]
    public void AGapOfExactlyTheLimitGivesNoTarget() {
      CanClose(TimeSpan.FromMinutes(20)).Should().BeNull();
    }

    [Fact]
    public void AGapOneSecondMoreThanTheLimitGivesATarget() {
      CanClose(TimeSpan.FromMinutes(20) + TimeSpan.FromSeconds(1)).Should().NotBeNull();
    }

    [Fact]
    public void AQueueWithNoNameAndNoIndexGivesNoTarget() {
      _queue.EmulatorInstanceName = null;
      _queue.EmulatorInstanceIndex = null;

      CanClose().Should().BeNull();
    }

    [Fact]
    public void NoStartHandlerGivesNoTarget() {
      var closer = NewCloser(new EmulatorProviderRegistry([_provider]), null);

      closer.CanClose(_queue, _handle, LongGap).Should().BeNull();
    }

    [Theory]
    [InlineData(EmulatorCapabilities.Start)]
    [InlineData(EmulatorCapabilities.Stop)]
    public void AProviderThatCannotStopAndStartGivesNoTarget(EmulatorCapabilities capabilities) {
      _provider.Capabilities = capabilities;

      CanClose().Should().BeNull();
    }

    [Fact]
    public void NoAvailableProviderGivesNoTarget() {
      _provider.IsAvailable = false;

      CanClose().Should().BeNull();
    }

    [Fact]
    public void ARunningSessionOfSomebodyElseOnTheSameDeviceGivesNoTarget() {
      _sessions.CreateSession("some-game", "emulator-5558");

      CanClose().Should().BeNull();
    }

    [Fact]
    public void ARunningSessionOfAnotherDeviceDoesNotBlockTheClose() {
      _sessions.CreateSession("some-game", "emulator-5554");

      CanClose().Should().NotBeNull();
    }

    [Fact]
    public void TheOwnSessionOfTheQueueDoesNotBlockTheClose() {
      _sessions.CreateSession("queue:q1", "emulator-5558").OwnerQueueId = "q1";

      CanClose().Should().NotBeNull();
    }

    [Fact]
    public void AWaitingEmulatorJobGivesNoTarget() {
      _jobs.Save(new EmulatorJob { Id = "j1", Kind = EmulatorJobKinds.ApplyRecommended, InstanceIndex = 2, State = EmulatorJobStates.Waiting });

      CanClose().Should().BeNull();
    }

    [Fact]
    public void ARunningDeviceRecoveryGivesNoTarget() {
      var t0 = DateTimeOffset.UtcNow;
      _handle.Liveness.Observe(QueueExecutionService.NoSessionReport, t0);
      _handle.Liveness.TryBeginRecovery(t0.AddSeconds(2), TimeSpan.FromSeconds(1), 2, TimeSpan.Zero).Should().BeTrue();

      CanClose().Should().BeNull();
    }

    [Fact]
    public void ATargetWithANameAndAnIndexHasOnlyTheName() {
      _queue.EmulatorInstanceIndex = 7;

      var target = CanClose();

      target!.Name.Should().Be("PNS");
      target.Index.Should().BeNull();
      target.TypeId.Should().Be("ldplayer");
    }

    [Fact]
    public void ATargetWithOnlyAnIndexHasTheIndex() {
      _queue.EmulatorInstanceName = " ";
      _queue.EmulatorInstanceIndex = 2;

      var target = CanClose();

      target!.Index.Should().Be(2);
      target.Name.Should().BeNull();
    }

    [Fact]
    public async Task CloseStopsTheInstance() {
      var target = CanClose()!;

      (await _closer.CloseAsync(target, CancellationToken.None)).Should().BeTrue();

      _provider.Instances[0].Running.Should().BeFalse();
    }

    [Fact]
    public async Task AFailedStopOrAProviderErrorGivesFalse() {
      var target = CanClose()!;
      _provider.StopFails = true;
      (await _closer.CloseAsync(target, CancellationToken.None)).Should().BeFalse();

      _provider.StopThrows = new InvalidOperationException("tool failed");
      (await _closer.CloseAsync(target, CancellationToken.None)).Should().BeFalse();
    }

    [Fact]
    public async Task ACancelIsNotCaught() {
      var target = CanClose()!;
      using var cts = new CancellationTokenSource();
      await cts.CancelAsync();

      var close = () => _closer.CloseAsync(target, cts.Token);

      await close.Should().ThrowAsync<OperationCanceledException>();
    }
  }
}
