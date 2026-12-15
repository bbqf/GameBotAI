using System.Globalization;
using GameBot.Domain.Actions;
using GameBot.Domain.Installs;
using GameBot.Emulator.Adb;
using GameBot.Emulator.Management;
using GameBot.Service.Services.EnsureEmulatorRunning;
using GameBot.Service.Services.QueueExecution;

namespace GameBot.Service.Services.GameInstall;

/// <summary>The default <see cref="IInstallEmulatorLocator"/> (feature 230, research.md R-007a).</summary>
internal sealed class InstallEmulatorLocator : IInstallEmulatorLocator {
  private readonly IEmulatorInventory _inventory;
  private readonly IDeviceClaimRegistry _claims;
  private readonly IEnsureEmulatorRunningActionHandler _starter;
  private readonly IEmulatorProviderRegistry _providers;

  public InstallEmulatorLocator(IEmulatorInventory inventory, IDeviceClaimRegistry claims, IEnsureEmulatorRunningActionHandler starter, IEmulatorProviderRegistry providers) {
    _providers = providers;
    _inventory = inventory;
    _claims = claims;
    _starter = starter;
  }

  public async Task<EmulatorList> ListAsync(CancellationToken ct) {
    var instances = await _inventory.ListLdInstancesAsync(ct).ConfigureAwait(false);
    if (instances is not null) {
      var items = instances
        .Where(i => i.Index is >= 0 and <= 255)
        .OrderBy(i => i.Index)
        .Select(i => {
          var serial = (_providers.DefaultProvider ?? _providers.All[0]).SerialOf(i.Index);
          return new EmulatorInstance(i.Index, i.Name, i.IsRunning ? EmulatorInstanceStates.Running : EmulatorInstanceStates.Stopped, serial, BusyBy(serial));
        })
        .ToList();
      return new EmulatorList(true, items);
    }

    var serials = await _inventory.ListOnlineSerialsAsync(ct).ConfigureAwait(false);
    var adbItems = serials
      .Select((serial, n) => new EmulatorInstance(null, "Emulator " + (n + 1).ToString(CultureInfo.InvariantCulture), EmulatorInstanceStates.Running, serial, BusyBy(serial)))
      .ToList();
    return new EmulatorList(false, adbItems);
  }

  public async Task<(string Code, string Details)?> EnsureStartedAsync(int index, string deviceSerial, CancellationToken ct) {
    var result = await _starter.ExecuteAsync(new EnsureEmulatorRunningArgs { InstanceIndex = index, AdbSerial = deviceSerial }, ct).ConfigureAwait(false);
    return result.IsSuccess ? null : (InstallErrorCodes.EmulatorStartFailed, result.ReasonCode + ": " + result.Message);
  }

  private string? BusyBy(string serial) => _claims.TryGetHolder(serial, out var claim) ? claim.QueueName : null;
}

/// <summary>The <see cref="IEmulatorInventory"/> that uses the default emulator provider and <c>adb devices</c>. Windows only.</summary>
internal sealed class ProviderEmulatorInventory : IEmulatorInventory {
  private readonly IEmulatorProviderRegistry _providers;
  private readonly ILogger<AdbClient> _adbLogger;

  public ProviderEmulatorInventory(IEmulatorProviderRegistry providers, ILogger<AdbClient> adbLogger) {
    _providers = providers;
    _adbLogger = adbLogger;
  }

  public async Task<IReadOnlyList<LdInstanceInfo>?> ListLdInstancesAsync(CancellationToken ct) {
    if (!OperatingSystem.IsWindows()) return null;
    if (_providers.DefaultProvider is not { } provider) return null;
    var list = await provider.ListInstancesAsync(ct).ConfigureAwait(false);
    return list.Where(i => i.Ref.Index is not null).Select(i => new LdInstanceInfo(i.Ref.Index!.Value, i.Ref.Name ?? string.Empty, i.State == EmulatorRunState.Running)).ToList();
  }
  public async Task<IReadOnlyList<string>> ListOnlineSerialsAsync(CancellationToken ct) {
    if (!OperatingSystem.IsWindows()) return [];
    var (code, stdout, _) = await new AdbClient(_adbLogger).ExecArgumentsAsync(["devices"], ct).ConfigureAwait(false);
    if (code != 0) return [];
    return stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
      .Select(l => l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
      .Where(p => p.Length >= 2 && p[1] == "device")
      .Select(p => p[0])
      .ToList();
  }
}
