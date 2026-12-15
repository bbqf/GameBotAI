#pragma warning disable CA2007
using FluentAssertions;
using GameBot.Domain.Emulators;
using GameBot.Service.Services.Emulators;
using Xunit;

namespace GameBot.UnitTests.Emulators;

/// <summary>Feature 234 (SC-007, User Story 3 scenario 2): a new emulator type needs no change in the service.</summary>
public sealed class FakeEmulatorProviderContractTests : IDisposable {
  private readonly EmulatorTestKit _kit = new();

  public void Dispose() => _kit.Dispose();

  [Fact]
  public async Task ATypeWithNoRootCapabilityShowsNoRootValueAndRefusesARootChange() {
    _kit.Provider.Capabilities = EmulatorCapabilities.ReadSettings | EmulatorCapabilities.WriteSettings | EmulatorCapabilities.Start;
    _kit.Provider.Add(1, "Fake", settings: RecommendedSettings.Defaults with { Root = true });
    var service = _kit.Service();
    var row = (await service.ListAsync(CancellationToken.None)).Items.Single();
    row.Differences.Should().NotContain(d => d.Name == "root").And.NotContain(d => d.Name == "frame rate");
    var result = await service.ChangeSettingsAsync("ldplayer:1", new EmulatorSettings { Root = false }, false, CancellationToken.None);
    result.Error!.Code.Should().Be(EmulatorErrorCodes.CapabilityNotSupported);
    (await service.StopAsync("ldplayer:1", false, CancellationToken.None)).Error!.Code.Should().Be(EmulatorErrorCodes.CapabilityNotSupported);
    (await service.StartCreateAsync(new CreateEmulatorRequest { Name = "x" }, null, CancellationToken.None)).Error!.Code.Should().Be(EmulatorErrorCodes.CapabilityNotSupported);
  }
}
