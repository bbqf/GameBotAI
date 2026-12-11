using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace GameBot.UnitTests.Configuration;

/// <summary>Feature 229 (FR-007): the service uses the workstation garbage collector with concurrent collection.</summary>
public sealed class ServiceGcModeTests {
  [Fact]
  public void ServiceRuntimeConfigUsesTheWorkstationCollector() {
    var path = Path.Combine(AppContext.BaseDirectory, "GameBot.Service.runtimeconfig.json");
    File.Exists(path).Should().BeTrue("the build copies the runtime configuration of the service into the test output");

    using var doc = JsonDocument.Parse(File.ReadAllText(path));
    var properties = doc.RootElement.GetProperty("runtimeOptions").GetProperty("configProperties");

    properties.GetProperty("System.GC.Server").GetBoolean().Should().BeFalse();
    if (properties.TryGetProperty("System.GC.Concurrent", out var concurrent)) {
      concurrent.GetBoolean().Should().BeTrue();
    }
  }
}
