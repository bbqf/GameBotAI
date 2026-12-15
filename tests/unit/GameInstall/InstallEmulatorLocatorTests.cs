#pragma warning disable CA2007, CA2000, CA1849 // test code: no ConfigureAwait; the test kit disposes the data folder
using FluentAssertions;
using GameBot.Domain.Actions;
using GameBot.Domain.Installs;
using GameBot.Emulator.Adb;
using GameBot.Service.Services.EnsureEmulatorRunning;
using GameBot.Service.Services.GameInstall;
using GameBot.Service.Services.QueueExecution;
using Xunit;

namespace GameBot.UnitTests.GameInstall;

public class InstallEmulatorLocatorTests {
  private readonly FakeInventory _inventory = new();
  private readonly DeviceClaimRegistry _claims = new();
  private readonly FakeStarter _starter = new();

  private InstallEmulatorLocator Build() => new(_inventory, _claims, _starter, new GameBot.Emulator.Management.EmulatorProviderRegistry([new GameBot.Emulator.LdPlayer.LdPlayerEmulatorProvider(null, null)]));

  [Fact]
  public async Task ListGivesTheLdPlayerInstancesWithSerialStateAndBusyBy() {
    _inventory.Instances = [new LdInstanceInfo(1, "Exo", false), new LdInstanceInfo(0, "Monday", true)];
    _claims.TryClaim("emulator-5554", "q1", "Farm queue");

    var list = await Build().ListAsync(CancellationToken.None);

    list.LdPlayerFound.Should().BeTrue();
    list.Items.Should().Equal(
      new EmulatorInstance(0, "Monday", EmulatorInstanceStates.Running, "emulator-5554", "Farm queue"),
      new EmulatorInstance(1, "Exo", EmulatorInstanceStates.Stopped, "emulator-5556", null));
  }

  [Fact]
  public async Task NoInstanceGivesAnEmptyList() {
    _inventory.Instances = [];

    var list = await Build().ListAsync(CancellationToken.None);

    list.LdPlayerFound.Should().BeTrue();
    list.Items.Should().BeEmpty("the wizard then shows no_emulator_instance");
  }

  [Fact]
  public async Task NoLdPlayerGivesTheAdbDevices() {
    _inventory.Instances = null;
    _inventory.Serials = ["emulator-5554", "127.0.0.1:5555"];

    var list = await Build().ListAsync(CancellationToken.None);

    list.LdPlayerFound.Should().BeFalse();
    list.Items.Select(i => (i.Index, i.Name, i.DeviceSerial)).Should().Equal((null, "Emulator 1", "emulator-5554"), (null, "Emulator 2", "127.0.0.1:5555"));
  }

  [Fact]
  public async Task NoLdPlayerAndNoDeviceGivesAnEmptyList() {
    _inventory.Instances = null;

    var list = await Build().ListAsync(CancellationToken.None);

    list.LdPlayerFound.Should().BeFalse();
    list.Items.Should().BeEmpty("the wizard then shows ldplayer_not_found");
  }

  [Fact]
  public async Task EnsureStartedUsesTheStartFunctionWithTheIndexAndSerial() {
    _starter.Outcome = EnsureEmulatorRunningOutcome.Started;

    var error = await Build().EnsureStartedAsync(2, "emulator-5558", CancellationToken.None);

    error.Should().BeNull();
    _starter.Args!.InstanceIndex.Should().Be(2);
    _starter.Args.AdbSerial.Should().Be("emulator-5558");
  }

  [Theory]
  [InlineData("RecoveryTimedOut")]
  [InlineData("InstanceNotFound")]
  [InlineData("ControlUnavailable")]
  public async Task AFailedOrTimedOutStartGivesEmulatorStartFailed(string outcome) {
    _starter.Outcome = Enum.Parse<EnsureEmulatorRunningOutcome>(outcome);

    var error = await Build().EnsureStartedAsync(1, "emulator-5556", CancellationToken.None);

    error!.Value.Code.Should().Be(InstallErrorCodes.EmulatorStartFailed);
    error.Value.Details.Should().NotBeNullOrEmpty();
  }

  private sealed class FakeInventory : IEmulatorInventory {
    public IReadOnlyList<LdInstanceInfo>? Instances { get; set; }
    public IReadOnlyList<string> Serials { get; set; } = [];
    public Task<IReadOnlyList<LdInstanceInfo>?> ListLdInstancesAsync(CancellationToken ct) => Task.FromResult(Instances);
    public Task<IReadOnlyList<string>> ListOnlineSerialsAsync(CancellationToken ct) => Task.FromResult(Serials);
  }

  private sealed class FakeStarter : IEnsureEmulatorRunningActionHandler {
    public EnsureEmulatorRunningOutcome Outcome { get; set; } = EnsureEmulatorRunningOutcome.AlreadyHealthy;
    public EnsureEmulatorRunningArgs? Args { get; private set; }
    public Task<EnsureEmulatorRunningActionResult> ExecuteAsync(EnsureEmulatorRunningArgs args, CancellationToken ct = default) {
      Args = args;
      return Task.FromResult(new EnsureEmulatorRunningActionResult(Outcome));
    }
  }
}
