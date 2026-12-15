#pragma warning disable CA2007
using System.Diagnostics;
using FluentAssertions;
using GameBot.Domain.AccountBackups;
using GameBot.Domain.Emulators;
using GameBot.Domain.Queues;
using GameBot.Emulator.Adb;
using GameBot.Emulator.LdPlayer;
using GameBot.Emulator.Management;
using GameBot.Service.Services.Emulators;
using Xunit;

namespace GameBot.UnitTests.Emulators;

/// <summary>Feature 234 (FR-005, FR-006, SC-006): the list of the management service.</summary>
public sealed class EmulatorManagementServiceListTests : IDisposable {
  private readonly EmulatorTestKit _kit = new();

  public void Dispose() => _kit.Dispose();

  [Fact]
  public async Task RowsAreInIndexOrderWithDifferences() {
    _kit.Provider.Add(3, "Exo", settings: RecommendedSettings.Defaults with { MemoryMb = 3072 });
    _kit.Provider.Add(1, "Monday", running: true);
    _kit.Queues.Items.Add(new ExecutionQueue { Id = "q1", Name = "Night", EmulatorSerial = "emulator-5556" });
    var list = await _kit.Service().ListAsync(CancellationToken.None);
    list.AnyTypeAvailable.Should().BeTrue();
    list.Items.Select(r => r.Key).Should().Equal("ldplayer:1", "ldplayer:3");
    list.Items[0].State.Should().Be("running");
    list.Items[0].Differences.Should().BeEmpty();
    list.Items[0].Queues.Should().ContainSingle().Which.Name.Should().Be("Night");
    list.Items[1].Differences.Should().ContainSingle().Which.Name.Should().Be("memory");
    (list.RecommendedCount, list.NotRecommendedCount).Should().Be((1, 1));
  }

  [Fact]
  public async Task RootLockedComesFromTheRootChangeRecord() {
    _kit.Provider.Add(1, "Monday");
    _kit.RootChanges.Add(new RootChangeRecord { InstanceIndex = 1, InstanceName = "Monday", PreviousRootMode = false, JobId = "j", ChangedAtUtc = DateTimeOffset.UtcNow });
    (await _kit.Service().ListAsync(CancellationToken.None)).Items.Single().RootLocked.Should().BeTrue();
  }

  [Fact]
  public async Task NoAvailableTypeGivesAnEmptyList() {
    _kit.Provider.IsAvailable = false;
    var list = await _kit.Service().ListAsync(CancellationToken.None);
    list.AnyTypeAvailable.Should().BeFalse();
    list.Items.Should().BeEmpty();
  }

  [Fact]
  public async Task AJobStateWinsAndAFailedCreateWithNoInstanceHasItsOwnRow() {
    var service = _kit.Service();
    _kit.Provider.Add(1, "Monday");
    _kit.Jobs.Save(new EmulatorJob { Id = "a", Kind = EmulatorJobKinds.Delete, InstanceIndex = 1, InstanceName = "Monday", State = EmulatorJobStates.Running, RequestedAtUtc = DateTimeOffset.UtcNow });
    _kit.Jobs.Save(new EmulatorJob { Id = "b", Kind = EmulatorJobKinds.Create, InstanceName = "Farm-9", State = EmulatorJobStates.Failed, ErrorCode = "emulator_command_failed", RequestedAtUtc = DateTimeOffset.UtcNow });
    _kit.Jobs.Save(new EmulatorJob { Id = "c", Kind = EmulatorJobKinds.Create, InstanceName = "Farm-8", State = EmulatorJobStates.Waiting, RequestedAtUtc = DateTimeOffset.UtcNow });
    var rows = (await service.ListAsync(CancellationToken.None)).Items;
    rows.Single(r => r.Index == 1).State.Should().Be("deleting");
    rows.Single(r => r.Name == "Farm-9").Should().Match<EmulatorRow>(r => r.Index == null && r.State == "failed" && r.Key == null);
    rows.Single(r => r.Name == "Farm-8").State.Should().Be("waiting");
    _kit.Jobs.Save(new EmulatorJob { Id = "b", Kind = EmulatorJobKinds.Create, InstanceName = "Farm-9", State = EmulatorJobStates.Failed, Dismissed = true, RequestedAtUtc = DateTimeOffset.UtcNow });
    (await service.ListAsync(CancellationToken.None)).Items.Should().NotContain(r => r.Name == "Farm-9");
  }

  [Fact]
  public async Task TheListOf10RealConfigFilesIsFastAndMakesNoAdbCall() {
    var folder = Path.Combine(_kit.Root, "ld");
    Directory.CreateDirectory(Path.Combine(folder, "vms", "config"));
    var runner = new FakeLdConsoleRunner();
    for (var i = 0; i < 10; i++) {
      runner.Instances.Add((i, "Farm-" + i, false));
      await File.WriteAllTextAsync(LdInstanceConfigReader.ConfigPath(folder, i), LdInstanceSettingsReaderTests.Config);
    }
    var provider = new LdPlayerEmulatorProvider(Path.Combine(folder, "ldconsole.exe"), runner);
    var service = new EmulatorManagementService(new EmulatorProviderRegistry([provider]), _kit.Usage, _kit.Recommended, _kit.Jobs, _kit.RootChanges, _kit.Applier, _kit.Queue, _kit.Queues, _kit.ChangeLog, _kit.Locator);
    var watch = Stopwatch.StartNew();
    var list = await service.ListAsync(CancellationToken.None);
    watch.Stop();
    list.Items.Should().HaveCount(10);
    watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3));
    runner.Calls.Should().OnlyContain(c => c == "list2");
  }

  [Fact]
  public async Task GetAndTypesWork() {
    _kit.Provider.Add(1, "Monday");
    var service = _kit.Service();
    (await service.GetAsync("ldplayer:1", CancellationToken.None)).Value!.Name.Should().Be("Monday");
    (await service.GetAsync("ldplayer:9", CancellationToken.None)).Error!.Code.Should().Be(EmulatorErrorCodes.InstanceNotFound);
    (await service.GetAsync("nothing:1", CancellationToken.None)).Error!.Code.Should().Be(EmulatorErrorCodes.TypeNotFound);
    (await service.GetAsync("bad", CancellationToken.None)).Error!.StatusCode.Should().Be(404);
    var types = await service.ListTypesAsync(CancellationToken.None);
    types.HostCpuCores.Should().BeGreaterThan(0);
    types.HostMemoryMb.Should().BeGreaterThan(0);
    types.Items.Single().Capabilities.Should().Contain("frameRate").And.Contain("start");
  }
}
