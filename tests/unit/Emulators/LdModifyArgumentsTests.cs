using FluentAssertions;
using GameBot.Domain.Emulators;
using GameBot.Emulator.LdPlayer;
using Xunit;

namespace GameBot.UnitTests.Emulators;

/// <summary>Feature 234 (research.md R-005, R-006): the options of <c>ldconsole modify</c>.</summary>
public sealed class LdModifyArgumentsTests {
  private static readonly EmulatorSettings Current = new() { Width = 720, Height = 1280, Dpi = 320 };

  [Fact]
  public void OnlyChangedValuesGiveOptions() {
    var args = LdModifyArguments.Build(Current, RecommendedSettings.Defaults);
    args.Should().Be("--resolution 540,960,240 --cpu 4 --memory 4096 --lockwindow 1 --autorotate 1 --root 0");
  }

  [Fact]
  public void WidthWithoutHeightUsesTheCurrentHeight() =>
    LdModifyArguments.Build(Current, new EmulatorSettings { Width = 600 }).Should().Be("--resolution 600,1280,320");

  [Fact]
  public void NoChangeGivesNoArguments() {
    LdModifyArguments.Build(Current, new EmulatorSettings()).Should().BeEmpty();
    LdModifyArguments.Build(Current, new EmulatorSettings { FrameRate = 30 }).Should().BeEmpty();
  }

  [Fact]
  public void NewIdentityGivesNoManufacturerAndNoModel() {
    var args = LdModifyArguments.NewIdentity();
    args.Should().Be("--imei auto --imsi auto --simserial auto --androidid auto --mac auto");
    args.Should().NotContain("--manufacturer").And.NotContain("--model");
  }

  [Fact]
  public void DifferencesNameTheValuesThatAreNotAsRequested() {
    var names = LdModifyArguments.Differences(new EmulatorSettings { CpuCores = 4, MemoryMb = 4096, FrameRate = 30 }, new EmulatorSettings { CpuCores = 4, MemoryMb = 2048, FrameRate = 60 });
    names.Should().Equal("memory", "frame rate");
  }
}
