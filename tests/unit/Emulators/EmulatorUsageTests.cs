#pragma warning disable CA2007
using FluentAssertions;
using GameBot.Domain.Queues;
using GameBot.Service.Services.Emulators;
using Xunit;

namespace GameBot.UnitTests.Emulators;

/// <summary>Feature 234 (research.md R-009): who uses an instance.</summary>
public sealed class EmulatorUsageTests : IDisposable {
  private readonly EmulatorTestKit _kit = new();

  public void Dispose() => _kit.Dispose();

  [Fact]
  public async Task QueuesCountBySerialByNameAndByIndex() {
    _kit.Provider.Add(2, "Farm-1");
    _kit.Queues.Items.Add(new ExecutionQueue { Id = "q1", Name = "By serial", EmulatorSerial = "emulator-5558" });
    _kit.Queues.Items.Add(new ExecutionQueue { Id = "q2", Name = "By name", EmulatorSerial = "other", EmulatorInstanceName = "farm-1" });
    _kit.Queues.Items.Add(new ExecutionQueue { Id = "q3", Name = "By index", EmulatorSerial = "other", EmulatorInstanceIndex = 2 });
    _kit.Queues.Items.Add(new ExecutionQueue { Id = "q4", Name = "Other", EmulatorSerial = "emulator-5554" });
    var queues = await _kit.Usage.QueuesUsingAsync(_kit.Provider, 2, "Farm-1");
    queues.Select(q => q.Name).Should().BeEquivalentTo("By serial", "By name", "By index");
  }

  [Fact]
  public void BusyByGivesTheNameOfTheHolder() {
    _kit.Claims.TryClaim("emulator-5554", "q1", "Night queue");
    _kit.Claims.TryClaim("emulator-5556", "account-backup:j1", "Account backup");
    _kit.Claims.TryClaim("emulator-5558", "install:j2", "Game install");
    _kit.Claims.TryClaim("emulator-5560", EmulatorUsage.ClaimPrefix + "j3", EmulatorUsage.ClaimName);
    _kit.Usage.BusyBy("emulator-5554").Should().Be("Night queue");
    _kit.Usage.BusyBy("emulator-5556").Should().Be("Account backup");
    _kit.Usage.BusyBy("emulator-5558").Should().Be("Game install");
    _kit.Usage.BusyBy("emulator-5560").Should().Be("Emulator management");
    _kit.Usage.BusyBy("emulator-5560", "j3").Should().BeNull();
    _kit.Usage.BusyBy("emulator-5562").Should().BeNull();
    _kit.Usage.RunningQueueName("emulator-5554").Should().Be("Night queue");
    _kit.Usage.RunningQueueName("emulator-5556").Should().BeNull();
  }
}
