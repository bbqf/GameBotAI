using GameBot.Domain.Emulators;
using GameBot.Emulator.Management;

namespace GameBot.UnitTests.Emulators;

/// <summary>A provider that keeps its instances in memory (feature 234, SC-007).</summary>
internal sealed class FakeEmulatorProvider : IEmulatorProvider {
  public sealed class Instance {
    public int Index { get; init; }
    public string Name { get; set; } = string.Empty;
    public bool Running { get; set; }
    public EmulatorSettings Settings { get; set; } = RecommendedSettings.Defaults;
  }

  public string TypeId { get; init; } = "ldplayer";
  public string DisplayName { get; init; } = "LDPlayer";
  public EmulatorCapabilities Capabilities { get; set; } = EmulatorCapabilities.Start | EmulatorCapabilities.Stop | EmulatorCapabilities.Reboot | EmulatorCapabilities.ReadSettings
    | EmulatorCapabilities.WriteSettings | EmulatorCapabilities.Create | EmulatorCapabilities.Copy | EmulatorCapabilities.Delete | EmulatorCapabilities.Root
    | EmulatorCapabilities.NewIdentity | EmulatorCapabilities.FrameRate;
  public EmulatorLimits Limits => EmulatorLimits.LdPlayer;
  public bool IsAvailable { get; set; } = true;
  public List<Instance> Instances { get; } = [];
  public List<string> Calls { get; } = [];
  public bool WriteFails { get; set; }
  public bool StopFails { get; set; }
  public bool CreateFails { get; set; }
  public bool DeleteFails { get; set; }
  public Func<Instance, bool>? BeforeWrite { get; set; }

  public Instance Add(int index, string name, bool running = false, EmulatorSettings? settings = null) {
    var instance = new Instance { Index = index, Name = name, Running = running, Settings = settings ?? RecommendedSettings.Defaults };
    Instances.Add(instance);
    return instance;
  }

  private Instance? Get(int? index) => Instances.FirstOrDefault(i => i.Index == index);

  // The name wins when a reference has one, as for the real provider (feature 070).
  private Instance? Get(EmulatorInstanceRef instance) => string.IsNullOrWhiteSpace(instance.Name)
    ? Get(instance.Index)
    : Instances.FirstOrDefault(i => string.Equals(i.Name, instance.Name, StringComparison.OrdinalIgnoreCase));

  /// <summary>The references of the stop calls, in order.</summary>
  public List<EmulatorInstanceRef> StopTargets { get; } = [];
  /// <summary>When set, a stop throws it.</summary>
  public Exception? StopThrows { get; set; }

  public Task<string?> GetVersionAsync(CancellationToken ct = default) => Task.FromResult<string?>("9.0");

  public Task<IReadOnlyList<EmulatorInstanceInfo>> ListInstancesAsync(CancellationToken ct = default) =>
    Task.FromResult<IReadOnlyList<EmulatorInstanceInfo>>(Instances.OrderBy(i => i.Index)
      .Select(i => new EmulatorInstanceInfo(new EmulatorInstanceRef(TypeId, i.Index, i.Name), i.Running ? EmulatorRunState.Running : EmulatorRunState.Stopped, SerialOf(i.Index))).ToList());

  public Task<EmulatorRunState> GetRunStateAsync(EmulatorInstanceRef instance, CancellationToken ct = default) =>
    Task.FromResult(Get(instance) is { } i ? (i.Running ? EmulatorRunState.Running : EmulatorRunState.Stopped) : EmulatorRunState.NotFound);

  public Task<bool> StartAsync(EmulatorInstanceRef instance, CancellationToken ct = default) {
    Calls.Add("start " + (instance.Index?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? instance.Name));
    if (Get(instance) is { } i) i.Running = true;
    return Task.FromResult(true);
  }

  public Task<bool> StopAsync(EmulatorInstanceRef instance, CancellationToken ct = default) {
    Calls.Add("stop " + (instance.Index?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? instance.Name));
    StopTargets.Add(instance);
    if (StopThrows is not null) throw StopThrows;
    ct.ThrowIfCancellationRequested();
    if (StopFails) return Task.FromResult(false);
    if (Get(instance) is { } i) i.Running = false;
    return Task.FromResult(true);
  }

  public Task<bool> RebootAsync(EmulatorInstanceRef instance, CancellationToken ct = default) => Task.FromResult(true);

  public EmulatorSettings ReadSettings(int index) => Get(index)?.Settings ?? new EmulatorSettings();

  public Task<EmulatorOperationResult> WriteSettingsAsync(int index, EmulatorSettings change, CancellationToken ct = default) {
    Calls.Add("write " + index);
    var instance = Get(index)!;
    if (BeforeWrite is not null && !BeforeWrite(instance)) return Task.FromResult(EmulatorOperationResult.Fail(EmulatorErrorCodes.CommandFailed));
    if (WriteFails) return Task.FromResult(EmulatorOperationResult.Fail(EmulatorErrorCodes.SettingsNotApplied, "memory"));
    var s = instance.Settings;
    instance.Settings = s with {
      Width = change.Width ?? s.Width, Height = change.Height ?? s.Height, Dpi = change.Dpi ?? s.Dpi, CpuCores = change.CpuCores ?? s.CpuCores,
      MemoryMb = change.MemoryMb ?? s.MemoryMb, FrameRate = change.FrameRate ?? s.FrameRate, LockWindow = change.LockWindow ?? s.LockWindow,
      AutoRotate = change.AutoRotate ?? s.AutoRotate, Root = change.Root ?? s.Root
    };
    return Task.FromResult(EmulatorOperationResult.Ok);
  }

  public Task<EmulatorCreateResult> CreateAsync(string name, CancellationToken ct = default) {
    Calls.Add("create " + name);
    if (CreateFails) return Task.FromResult(new EmulatorCreateResult(null, EmulatorErrorCodes.CommandFailed));
    var index = Enumerable.Range(0, 256).First(n => Instances.All(i => i.Index != n));
    Add(index, name, settings: new EmulatorSettings { Width = 720, Height = 1280, Dpi = 320, CpuCores = 2, MemoryMb = 2048, FrameRate = 60, LockWindow = false, AutoRotate = false, Root = false });
    return Task.FromResult(new EmulatorCreateResult(index));
  }

  public Task<EmulatorCreateResult> CopyAsync(string name, int fromIndex, CancellationToken ct = default) {
    Calls.Add("copy " + name + " from " + fromIndex);
    if (CreateFails) return Task.FromResult(new EmulatorCreateResult(null, EmulatorErrorCodes.CommandFailed));
    var index = Enumerable.Range(0, 256).First(n => Instances.All(i => i.Index != n));
    Add(index, name, settings: Get(fromIndex)!.Settings);
    return Task.FromResult(new EmulatorCreateResult(index));
  }

  public Task<EmulatorOperationResult> NewIdentityAsync(int index, CancellationToken ct = default) {
    Calls.Add("identity " + index);
    return Task.FromResult(EmulatorOperationResult.Ok);
  }

  public Task<EmulatorOperationResult> DeleteAsync(int index, CancellationToken ct = default) {
    Calls.Add("delete " + index);
    if (DeleteFails) return Task.FromResult(EmulatorOperationResult.Fail(EmulatorErrorCodes.CommandFailed));
    Instances.RemoveAll(i => i.Index == index);
    return Task.FromResult(EmulatorOperationResult.Ok);
  }

  public bool? ReadRootMode(int index) => Get(index)?.Settings.Root;
  public Task<bool> SetRootModeAsync(int index, bool enabled, CancellationToken ct = default) => Task.FromResult(true);

  public bool TryResolveSerial(string? serial, out int index, out string? reason) =>
    GameBot.Emulator.Adb.LdInstanceMapper.TryGetIndex(serial, out index, out reason);

  public string SerialOf(int index) => GameBot.Emulator.Adb.LdInstanceMapper.SerialForIndex(index);
}
