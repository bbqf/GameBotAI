namespace GameBot.Emulator.Management;

/// <summary>The default <see cref="IEmulatorProviderRegistry"/>.</summary>
public sealed class EmulatorProviderRegistry : IEmulatorProviderRegistry {
  private readonly IReadOnlyList<IEmulatorProvider> _providers;

  /// <summary>Creates the registry.</summary>
  /// <param name="providers">The providers, in the order of use.</param>
  public EmulatorProviderRegistry(IEnumerable<IEmulatorProvider> providers) {
    ArgumentNullException.ThrowIfNull(providers);
    _providers = providers.ToList();
  }

  /// <inheritdoc />
  public IReadOnlyList<IEmulatorProvider> All => _providers;

  /// <inheritdoc />
  public IEmulatorProvider? DefaultProvider => _providers.FirstOrDefault(p => p.IsAvailable);

  /// <inheritdoc />
  public IEmulatorProvider? Find(string? typeId) =>
    string.IsNullOrWhiteSpace(typeId) ? null : _providers.FirstOrDefault(p => string.Equals(p.TypeId, typeId, StringComparison.OrdinalIgnoreCase));

  /// <inheritdoc />
  public IEmulatorProvider? ForSerial(string? serial) => TryResolveSerial(serial, out var provider, out _, out _) ? provider : null;

  /// <inheritdoc />
  public bool TryResolveSerial(string? serial, out IEmulatorProvider? provider, out int index, out string? reason) {
    provider = null;
    index = -1;
    reason = null;
    foreach (var candidate in _providers) {
      if (candidate.TryResolveSerial(serial, out var found, out var candidateReason)) {
        provider = candidate;
        index = found;
        return true;
      }
      reason ??= candidateReason;
    }
    reason ??= "unsupported_serial";
    return false;
  }
}
