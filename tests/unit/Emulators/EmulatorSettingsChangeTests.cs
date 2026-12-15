#pragma warning disable CA2007
using FluentAssertions;
using GameBot.Domain.AccountBackups;
using GameBot.Domain.Emulators;
using GameBot.Service.Services.Emulators;
using Xunit;

namespace GameBot.UnitTests.Emulators;

/// <summary>Feature 234 (FR-008 to FR-011, FR-013, FR-022c): the settings change of one instance.</summary>
public sealed class EmulatorSettingsChangeTests : IDisposable {
  private readonly EmulatorTestKit _kit = new();
  private static readonly EmulatorSettings Old = RecommendedSettings.Defaults with { MemoryMb = 3072, FrameRate = 60 };

  public void Dispose() => _kit.Dispose();

  [Fact]
  public async Task ValidationGivesFieldSentences() {
    _kit.Provider.Add(1, "Monday", settings: Old);
    var result = await _kit.Service().ChangeSettingsAsync("ldplayer:1", new EmulatorSettings { MemoryMb = 3000, CpuCores = 9 }, false, CancellationToken.None);
    result.Error!.Code.Should().Be(EmulatorErrorCodes.SettingsInvalid);
    result.Error.Fields!.Keys.Should().BeEquivalentTo("memoryMb", "cpuCores");
  }

  [Fact]
  public async Task AStoppedInstanceIsWrittenWithTheNewValues() {
    _kit.Provider.Add(1, "Monday", settings: Old);
    var result = await _kit.Service().ChangeSettingsAsync("ldplayer:1", new EmulatorSettings { MemoryMb = 4096, FrameRate = 30 }, false, CancellationToken.None);
    result.Error.Should().BeNull();
    result.Value!.Differences.Should().BeEmpty();
    _kit.Provider.Calls.Should().Equal("write 1");
    _kit.Log.Entries.Values.Should().ContainSingle().Which.Message.Should().Contain("memory 3072 -> 4096").And.Contain("fps 60 -> 30");
    _kit.Claims.TryGetHolder("emulator-5556", out _).Should().BeFalse();
  }

  [Fact]
  public async Task ARunningInstanceNeedsTheConfirmationAndThenStopsWritesAndStarts() {
    _kit.Provider.Add(1, "Monday", running: true, settings: Old);
    var service = _kit.Service();
    (await service.ChangeSettingsAsync("ldplayer:1", new EmulatorSettings { MemoryMb = 4096 }, false, CancellationToken.None)).Error!.Code.Should().Be(EmulatorErrorCodes.RestartRequired);
    _kit.Provider.Calls.Should().BeEmpty();
    string? holder = null;
    _kit.Provider.BeforeWrite = _ => { _kit.Claims.TryGetHolder("emulator-5556", out var claim); holder = claim?.QueueName; return true; };
    (await service.ChangeSettingsAsync("ldplayer:1", new EmulatorSettings { MemoryMb = 4096 }, true, CancellationToken.None)).Error.Should().BeNull();
    _kit.Provider.Calls.Should().Equal("stop 1", "write 1");
    _kit.Locator.Started.Should().Equal(1);
    holder.Should().Be("Emulator management");
    _kit.Claims.TryGetHolder("emulator-5556", out _).Should().BeFalse();
  }

  [Fact]
  public async Task AQueueClaimGivesBusyWithTheQueueName() {
    _kit.Provider.Add(1, "Monday", settings: Old);
    _kit.Claims.TryClaim("emulator-5556", "q1", "Night queue");
    var error = (await _kit.Service().ChangeSettingsAsync("ldplayer:1", new EmulatorSettings { MemoryMb = 4096 }, true, CancellationToken.None)).Error!;
    error.Code.Should().Be(EmulatorErrorCodes.Busy);
    error.Detail.Should().Contain("Night queue");
    _kit.Provider.Calls.Should().BeEmpty();
  }

  [Fact]
  public async Task ARootChangeWithARootChangeRecordGivesRootLocked() {
    _kit.Provider.Add(1, "Monday", settings: Old);
    _kit.RootChanges.Add(new RootChangeRecord { InstanceIndex = 1, InstanceName = "Monday", PreviousRootMode = false, JobId = "j", ChangedAtUtc = DateTimeOffset.UtcNow });
    var service = _kit.Service();
    (await service.ChangeSettingsAsync("ldplayer:1", new EmulatorSettings { Root = true }, true, CancellationToken.None)).Error!.Code.Should().Be(EmulatorErrorCodes.RootLocked);
    (await service.ChangeSettingsAsync("ldplayer:1", new EmulatorSettings { MemoryMb = 4096 }, true, CancellationToken.None)).Error.Should().BeNull();
  }

  [Fact]
  public async Task AWriteFailureReleasesTheClaimWritesALogEntryAndSendsOneAlert() {
    _kit.Provider.Add(1, "Monday", running: true, settings: Old);
    _kit.Provider.WriteFails = true;
    var result = await _kit.Service().ChangeSettingsAsync("ldplayer:1", new EmulatorSettings { MemoryMb = 4096 }, true, CancellationToken.None);
    result.Error!.Code.Should().Be(EmulatorErrorCodes.SettingsNotApplied);
    _kit.Claims.TryGetHolder("emulator-5556", out _).Should().BeFalse();
    _kit.Notifier.System.Should().ContainSingle().Which.Text.Should().StartWith("Emulator Monday:");
    _kit.Log.Entries.Values.Should().ContainSingle().Which.Result.Should().Be("failure");
    _kit.Locator.Started.Should().Equal(1);
  }

  [Fact]
  public async Task AStopFailureGivesAnError() {
    _kit.Provider.Add(1, "Monday", running: true, settings: Old);
    _kit.Provider.StopFails = true;
    var result = await _kit.Service().ChangeSettingsAsync("ldplayer:1", new EmulatorSettings { MemoryMb = 4096 }, true, CancellationToken.None);
    result.Error!.Code.Should().Be(EmulatorErrorCodes.StopFailed);
  }

  [Fact]
  public async Task UnknownSettingsGiveAConflictAndNoChangeNeedsNoWork() {
    _kit.Provider.Add(1, "Unknown", settings: new EmulatorSettings());
    _kit.Provider.Add(2, "Same", settings: RecommendedSettings.Defaults);
    var service = _kit.Service();
    (await service.ChangeSettingsAsync("ldplayer:1", new EmulatorSettings { MemoryMb = 4096 }, false, CancellationToken.None)).Error!.Code.Should().Be(EmulatorErrorCodes.SettingsUnknown);
    (await service.ChangeSettingsAsync("ldplayer:2", new EmulatorSettings { MemoryMb = 4096 }, false, CancellationToken.None)).Error.Should().BeNull();
    _kit.Provider.Calls.Should().BeEmpty();
    (await service.ChangeSettingsAsync("ldplayer:2", new EmulatorSettings(), false, CancellationToken.None)).Error!.StatusCode.Should().Be(400);
    (await service.ChangeSettingsAsync("ldplayer:9", new EmulatorSettings { Dpi = 240 }, false, CancellationToken.None)).Error!.Code.Should().Be(EmulatorErrorCodes.InstanceNotFound);
  }

  [Fact]
  public async Task TheRecommendedSettingsCanBeReadAndSaved() {
    var service = _kit.Service();
    service.GetRecommended(null).Value!.IsDefault.Should().BeTrue();
    var saved = await service.SaveRecommendedAsync("ldplayer", RecommendedSettings.Defaults with { MemoryMb = 2048 }, CancellationToken.None);
    saved.Value!.Settings.MemoryMb.Should().Be(2048);
    saved.Value.IsDefault.Should().BeFalse();
    var bad = await service.SaveRecommendedAsync("ldplayer", new EmulatorSettings { Width = 540 }, CancellationToken.None);
    bad.Error!.Fields!.Keys.Should().Contain("height").And.Contain("memoryMb");
    (await service.SaveRecommendedAsync("x", RecommendedSettings.Defaults, CancellationToken.None)).Error!.Code.Should().Be(EmulatorErrorCodes.TypeNotFound);
  }
}
