using GameBot.Emulator.Management;

namespace GameBot.Service.Services.EnsureEmulatorRunning;

/// <summary>
/// The <see cref="IEmulatorControl"/> that uses the default provider of <see cref="IEmulatorProviderRegistry"/> (feature 234,
/// research.md R-013). <see cref="IsAvailable"/> is false when no provider is available, which the handler maps to a neutral
/// "control unavailable" outcome.
/// </summary>
internal sealed class ProviderEmulatorControl : IEmulatorControl {
  private readonly IEmulatorProviderRegistry _registry;

  public ProviderEmulatorControl(IEmulatorProviderRegistry registry) {
    _registry = registry;
  }

  public bool IsAvailable => _registry.DefaultProvider is not null;

  public async Task<EmulatorRunState> GetRunStateAsync(string? instanceName, int? instanceIndex, CancellationToken ct = default) {
    if (_registry.DefaultProvider is not { } provider) return EmulatorRunState.NotFound;
    return await provider.GetRunStateAsync(new EmulatorInstanceRef(provider.TypeId, instanceIndex, instanceName), ct).ConfigureAwait(false);
  }

  public async Task LaunchAsync(string? instanceName, int? instanceIndex, CancellationToken ct = default) {
    if (_registry.DefaultProvider is not { } provider) return;
    await provider.StartAsync(new EmulatorInstanceRef(provider.TypeId, instanceIndex, instanceName), ct).ConfigureAwait(false);
  }

  /// <summary>
  /// Restarts the instance. Returns true when the tool ends with exit code 0. Returns false when the
  /// tool is missing, the exit code is not 0, or the process cannot start. A cancel is not caught.
  /// </summary>
  public async Task<bool> RebootAsync(string? instanceName, int? instanceIndex, CancellationToken ct = default) {
    if (_registry.DefaultProvider is not { } provider) return false;
    return await provider.RebootAsync(new EmulatorInstanceRef(provider.TypeId, instanceIndex, instanceName), ct).ConfigureAwait(false);
  }
}
