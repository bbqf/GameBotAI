using FluentAssertions;
using GameBot.Emulator.LdPlayer;
using GameBot.Emulator.Management;
using Xunit;

namespace GameBot.UnitTests.Emulators;

public sealed class EmulatorProviderRegistryTests {

  [Fact]
  public void DefaultGivesTheFirstAvailableProvider() {
    var missing = new LdPlayerEmulatorProvider(null, null);
    var found = new LdPlayerEmulatorProvider(@"C:\x\ldconsole.exe", new FakeLdConsoleRunner());
    new EmulatorProviderRegistry([missing, found]).DefaultProvider.Should().BeSameAs(found);
    new EmulatorProviderRegistry([missing]).DefaultProvider.Should().BeNull();
  }

  [Fact]
  public void FindUsesTheTypeId() {
    var provider = new LdPlayerEmulatorProvider(null, null);
    var registry = new EmulatorProviderRegistry([provider]);
    registry.Find("ldplayer").Should().BeSameAs(provider);
    registry.Find("LDPLAYER").Should().BeSameAs(provider);
    registry.Find("x").Should().BeNull();
    registry.Find(null).Should().BeNull();
  }

  [Fact]
  public void ForSerialGivesTheProviderThatResolvesTheSerial() {
    var provider = new LdPlayerEmulatorProvider(null, null);
    var registry = new EmulatorProviderRegistry([provider]);
    registry.ForSerial("emulator-5558").Should().BeSameAs(provider);
    registry.ForSerial("192.168.1.2:5555").Should().BeNull();
    registry.TryResolveSerial("emulator-5558", out _, out var index, out _).Should().BeTrue();
    index.Should().Be(2);
    registry.TryResolveSerial("", out _, out _, out var reason).Should().BeFalse();
    reason.Should().Be("no_device_serial");
    registry.TryResolveSerial("host:1", out _, out _, out reason).Should().BeFalse();
    reason.Should().Be("unsupported_serial");
  }
}
