using FluentAssertions;
using GameBot.Domain.Emulators;
using GameBot.Emulator.Adb;
using GameBot.Emulator.LdPlayer;
using GameBot.Emulator.Management;
using Xunit;

namespace GameBot.UnitTests.Emulators;

/// <summary>Feature 234 (research.md R-003 to R-006): the LDPlayer provider with a fake <c>ldconsole</c>.</summary>
public sealed class LdPlayerEmulatorProviderTests : IDisposable {
  private readonly string _folder = Path.Combine(Path.GetTempPath(), "gb-ldprov-" + Guid.NewGuid().ToString("N"));
  private readonly FakeLdConsoleRunner _runner = new();

  public LdPlayerEmulatorProviderTests() {
    Directory.CreateDirectory(Path.Combine(_folder, "vms", "config"));
    File.WriteAllText(Path.Combine(_folder, "vms", "config", "leidians.config"), """{ "framesPerSecond": 30 }""");
  }

  public void Dispose() {
    if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
  }

  private LdPlayerEmulatorProvider Build() => new(Path.Combine(_folder, "ldconsole.exe"), _runner, null, TimeProvider.System, TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(5));

  private void WriteConfig(int index, string text) => File.WriteAllText(LdInstanceConfigReader.ConfigPath(_folder, index), text);

  private static EmulatorInstanceRef Ref(int index) => EmulatorInstanceRef.ByIndex("ldplayer", index);

  [Fact]
  public async Task ListGivesTheInstancesWithSerialsAndTheRunState() {
    _runner.Instances.Add((1, "Exo", false));
    _runner.Instances.Add((0, "Monday", true));
    var list = await Build().ListInstancesAsync();
    list.Select(i => (i.Ref.Index, i.Ref.Name, i.State, i.DeviceSerial)).Should().Equal(
      (0, "Monday", EmulatorRunState.Running, "emulator-5554"),
      (1, "Exo", EmulatorRunState.Stopped, "emulator-5556"));
  }

  [Fact]
  public async Task ARunStateAndAVersionAreRead() {
    _runner.Instances.Add((0, "Monday", true));
    var provider = Build();
    (await provider.GetRunStateAsync(Ref(0))).Should().Be(EmulatorRunState.Running);
    (await provider.GetRunStateAsync(Ref(5))).Should().Be(EmulatorRunState.NotFound);
    (await provider.GetVersionAsync()).Should().Be("9.9.9.9");
  }

  [Fact]
  public async Task StartAndStopWorkAndStopWaitsForTheStop() {
    _runner.Instances.Add((2, "Farm-1", false));
    var provider = Build();
    (await provider.StartAsync(Ref(2))).Should().BeTrue();
    (await provider.GetRunStateAsync(Ref(2))).Should().Be(EmulatorRunState.Running);
    (await provider.StopAsync(Ref(2))).Should().BeTrue();
    (await provider.GetRunStateAsync(Ref(2))).Should().Be(EmulatorRunState.Stopped);
    (await provider.StopAsync(EmulatorInstanceRef.ByIndex("ldplayer", 2))).Should().BeTrue();
    (await provider.StopAsync(new EmulatorInstanceRef("ldplayer", null, "nothing"))).Should().BeFalse();
  }

  [Fact]
  public async Task AStopThatDoesNotEndGivesFalse() {
    var stuck = new StuckRunner();
    var provider = new LdPlayerEmulatorProvider(Path.Combine(_folder, "ldconsole.exe"), stuck, null, TimeProvider.System, TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(5));
    (await provider.StopAsync(Ref(0))).Should().BeFalse();
  }

  private sealed class StuckRunner : ILdConsoleRunner {
    public Task<(int ExitCode, string StdOut, string StdErr)> RunAsync(string arguments, CancellationToken ct = default) =>
      Task.FromResult((0, arguments.StartsWith("isrunning", StringComparison.Ordinal) ? "running" : string.Empty, string.Empty));
  }

  [Fact]
  public async Task WriteSettingsCallsModifyWritesFpsAndReadsAgain() {
    _runner.Instances.Add((4, "LDPlayer-4", false));
    WriteConfig(4, LdInstanceSettingsReaderTests.Config);
    _runner.OnModify = (index, args) => {
      // The fake tool takes the memory value like the real tool.
      if (args.Contains("--memory 4096", StringComparison.Ordinal)) return;
      File.WriteAllText(LdInstanceConfigReader.ConfigPath(_folder, index), File.ReadAllText(LdInstanceConfigReader.ConfigPath(_folder, index)).Replace("\"advancedSettings.memorySize\": 4096", "\"advancedSettings.memorySize\": 2048", StringComparison.Ordinal));
    };
    var result = await Build().WriteSettingsAsync(4, new EmulatorSettings { MemoryMb = 4096, FrameRate = 30 });
    result.Success.Should().BeTrue();
    _runner.Calls.Should().Contain("modify --index 4 --memory 4096");
    Build().ReadSettings(4).FrameRate.Should().Be(30);
  }

  [Fact]
  public async Task AResolutionChangeSetsTheWindowSizeBackToZero() {
    _runner.Instances.Add((4, "New", false));
    WriteConfig(4, """{ "statusSettings.playerName": "New" }""");
    // The fake tool writes the keys like the real tool: the resolution, and -1 for the window size.
    _runner.OnModify = (index, _) => WriteConfig(index, """
      {
          "statusSettings.playerName": "New",
          "advancedSettings.resolution": { "width": 540, "height": 960 },
          "advancedSettings.resolutionDpi": 240,
          "basicSettings.realHeigh": -1,
          "basicSettings.realWidth": -1,
          "basicSettings.height": -1,
          "basicSettings.width": -1
      }
      """);
    var result = await Build().WriteSettingsAsync(4, new EmulatorSettings { Width = 540, Height = 960, Dpi = 240 });
    result.Success.Should().BeTrue();
    var text = await File.ReadAllTextAsync(LdInstanceConfigReader.ConfigPath(_folder, 4));
    text.Should().NotContain("-1");
    text.Should().Contain("\"basicSettings.width\": 0").And.Contain("\"basicSettings.realHeigh\": 0");
  }

  [Fact]
  public async Task ADifferenceAfterTheWriteGivesSettingsNotApplied() {
    _runner.Instances.Add((4, "LDPlayer-4", false));
    WriteConfig(4, LdInstanceSettingsReaderTests.Config);
    var result = await Build().WriteSettingsAsync(4, new EmulatorSettings { MemoryMb = 2048 });
    result.Success.Should().BeFalse();
    result.ErrorCode.Should().Be(EmulatorErrorCodes.SettingsNotApplied);
    result.Detail.Should().Be("memory");
  }

  [Fact]
  public async Task AToolErrorGivesCommandFailed() {
    _runner.Instances.Add((4, "LDPlayer-4", false));
    WriteConfig(4, LdInstanceSettingsReaderTests.Config);
    _runner.ExitCode = 1;
    (await Build().WriteSettingsAsync(4, new EmulatorSettings { CpuCores = 2 })).ErrorCode.Should().Be(EmulatorErrorCodes.CommandFailed);
  }

  [Fact]
  public async Task CreateFindsTheNewIndexByName() {
    _runner.Instances.Add((0, "Monday", false));
    var result = await Build().CreateAsync("Farm-3");
    result.Index.Should().Be(1);
    _runner.Calls.Should().Contain("add --name \"Farm-3\"");
  }

  [Fact]
  public async Task CreateWorksWhenTheToolGivesTheNewIndexAsTheExitCodeAndTurnsAdbOn() {
    // LDPlayer 9 gives the new index (here 5) as the exit code of add. This is not an error.
    for (var i = 0; i < 5; i++) _runner.Instances.Add((i, "I" + i, true));
    _runner.OnAdd = index => WriteConfig(index, """{ "statusSettings.playerName": "Ready 1" }""");
    var result = await Build().CreateAsync("Ready 1");
    result.Index.Should().Be(5);
    result.ErrorCode.Should().BeNull();
    LdInstanceConfigWriter.IsAdbDebugOn(_folder, 5).Should().BeTrue();
  }

  [Fact]
  public async Task StartTurnsAdbOnForAStoppedInstanceOnly() {
    _runner.Instances.Add((5, "Ready 1", false));
    _runner.Instances.Add((6, "Other", true));
    WriteConfig(5, """{ "statusSettings.playerName": "Ready 1" }""");
    WriteConfig(6, """{ "basicSettings.adbDebug": 0 }""");
    var provider = Build();
    (await provider.StartAsync(new EmulatorInstanceRef("ldplayer", null, "Ready 1"))).Should().BeTrue();
    LdInstanceConfigWriter.IsAdbDebugOn(_folder, 5).Should().BeTrue();
    // GameBot does not write the file of a running instance.
    (await provider.StartAsync(Ref(6))).Should().BeTrue();
    LdInstanceConfigWriter.IsAdbDebugOn(_folder, 6).Should().BeFalse();
  }

  [Fact]
  public async Task CopyUsesTheSourceIndexAndFindsTheNewInstance() {
    _runner.Instances.Add((0, "Monday", false));
    var result = await Build().CopyAsync("Farm-4", 0);
    result.Index.Should().Be(1);
    _runner.Calls.Should().Contain("copy --name \"Farm-4\" --from 0");
    _runner.IgnoreAdd = true;
    (await Build().CreateAsync("Lost")).ErrorCode.Should().Be(EmulatorErrorCodes.CommandFailed);
  }

  [Fact]
  public async Task NewIdentityChecksThatTheIdentityChanged() {
    _runner.Instances.Add((3, "Copy", false));
    WriteConfig(3, LdInstanceSettingsReaderTests.Config);
    (await Build().NewIdentityAsync(3)).Success.Should().BeFalse();
    _runner.OnModify = (index, _) => File.WriteAllText(LdInstanceConfigReader.ConfigPath(_folder, index), LdInstanceSettingsReaderTests.Config.Replace("010067022063744", "999999999999999", StringComparison.Ordinal));
    (await Build().NewIdentityAsync(3)).Success.Should().BeTrue();
    _runner.Calls.Should().Contain("modify --index 3 --imei auto --imsi auto --simserial auto --androidid auto --mac auto");
  }

  [Fact]
  public async Task DeleteChecksThatTheListNoLongerHasTheIndex() {
    _runner.Instances.Add((2, "Farm-1", false));
    _runner.IgnoreRemove = true;
    (await Build().DeleteAsync(2)).Success.Should().BeFalse();
    _runner.IgnoreRemove = false;
    (await Build().DeleteAsync(2)).Success.Should().BeTrue();
    _runner.Instances.Should().BeEmpty();
  }

  [Fact]
  public async Task StopWaitsUntilTheVmProcessHasEnded() {
    _runner.Instances.Add((4, "LDPlayer-4", true));
    _runner.VmProcessPollsAfterQuit = 3;
    (await Build().StopAsync(Ref(4))).Should().BeTrue();
    _runner.VmProcessPolls[4].Should().Be(0, "the stop ends only when list2 shows no VM process");
  }

  [Fact]
  public async Task StopQuitsAnInstanceThatStillBoots() {
    // Android has not started, so isrunning gives "stop", but the VM process runs.
    _runner.Instances.Add((4, "LDPlayer-4", false));
    _runner.VmProcessPolls[4] = 50;
    (await Build().StopAsync(Ref(4))).Should().BeTrue();
    _runner.Calls.Should().Contain("quit --index 4");
  }

  [Fact]
  public async Task DeleteWaitsForTheVmProcessBeforeTheRemove() {
    _runner.Instances.Add((4, "LDPlayer-4", false));
    _runner.VmProcessPolls[4] = 3;
    (await Build().DeleteAsync(4)).Success.Should().BeTrue();
    _runner.Instances.Should().BeEmpty();
    _runner.Calls.Count(c => c.StartsWith("remove", StringComparison.Ordinal)).Should().Be(1);
  }

  [Fact]
  public async Task DeleteTriesTheRemoveThreeTimes() {
    _runner.Instances.Add((4, "LDPlayer-4", false));
    _runner.IgnoreRemove = true;
    var result = await Build().DeleteAsync(4);
    result.Success.Should().BeFalse();
    result.Detail.Should().Contain("3 attempts");
    _runner.Calls.Count(c => c.StartsWith("remove", StringComparison.Ordinal)).Should().Be(3);
  }

  [Fact]
  public async Task DeleteOfAnInstanceThatDoesNotStopGivesStopFailed() {
    var provider = new LdPlayerEmulatorProvider(Path.Combine(_folder, "ldconsole.exe"), new StuckRunner(), null, TimeProvider.System, TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(5));
    (await provider.DeleteAsync(0)).ErrorCode.Should().Be(EmulatorErrorCodes.StopFailed);
  }

  [Fact]
  public async Task RootIsReadAndSetWithAFileCheck() {
    WriteConfig(1, LdInstanceSettingsReaderTests.Config);
    var provider = Build();
    provider.ReadRootMode(1).Should().BeFalse();
    (await provider.SetRootModeAsync(1, true)).Should().BeFalse("the fake tool did not change the file");
  }

  [Fact]
  public void SerialsMapBothWays() {
    var provider = Build();
    provider.SerialOf(4).Should().Be("emulator-5562");
    provider.TryResolveSerial("emulator-5562", out var index, out _).Should().BeTrue();
    index.Should().Be(4);
    provider.TryResolveSerial("x", out _, out var reason).Should().BeFalse();
    reason.Should().Be("unsupported_serial");
  }

  [Fact]
  public async Task WithoutLdconsoleTheProviderIsNotAvailable() {
    var provider = new LdPlayerEmulatorProvider(null, null);
    provider.IsAvailable.Should().BeFalse();
    (await provider.ListInstancesAsync()).Should().BeEmpty();
    (await provider.StartAsync(Ref(0))).Should().BeFalse();
    (await provider.GetVersionAsync()).Should().BeNull();
    (await provider.WriteSettingsAsync(0, new EmulatorSettings { CpuCores = 1 })).ErrorCode.Should().Be(EmulatorErrorCodes.NotAvailable);
    provider.Capabilities.Should().HaveFlag(EmulatorCapabilities.FrameRate);
    provider.Limits.AllowedFrameRates.Should().Equal(20, 30, 40, 60);
  }
}
