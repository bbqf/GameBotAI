using GameBot.Emulator.Adb;
using FluentAssertions;
using Xunit;

namespace GameBot.UnitTests.Emulator;

public class LdConsoleInstanceListTests {
  [Fact]
  public void ParseList2ReadsTheLdPlayer9FormatWithTenValues() {
    var output = "0,Monday,198576,264128,1,28648,32668,540,960,240\r\n1,Exo,0,0,0,-1,-1,540,960,240\r\n";

    var list = LdConsoleClient.ParseList2(output);

    list.Should().HaveCount(2);
    list[0].Should().Be(new LdInstanceInfo(0, "Monday", true) { HasProcess = true });
    list[1].Should().Be(new LdInstanceInfo(1, "Exo", false));
  }

  [Fact]
  public void ParseList2SeesAVmProcessThatStillRunsAfterTheStop() {
    // After "quit", androidStarted and pid are already 0 and -1, but the VM process (vboxPid) still runs.
    var list = LdConsoleClient.ParseList2("4,LDPlayer-4,0,0,0,-1,31344,540,960,240\n5,Gone,0,0,0,-1,-1,540,960,240");

    list[0].Should().Be(new LdInstanceInfo(4, "LDPlayer-4", false) { HasProcess = true });
    list[1].HasProcess.Should().BeFalse();
  }

  [Fact]
  public void ParseList2ReadsTheOldFormatWithSevenValues() {
    var list = LdConsoleClient.ParseList2("2,Farm-1,67468,67524,1,21412,21884");

    list.Should().ContainSingle().Which.Should().Be(new LdInstanceInfo(2, "Farm-1", true) { HasProcess = true });
  }

  [Fact]
  public void ParseList2KeepsANameWithSpacesAndCommas() {
    var list = LdConsoleClient.ParseList2("3,My Farm, two,0,0,0,-1,-1,540,960,240");

    list.Should().ContainSingle().Which.Name.Should().Be("My Farm, two");
  }

  [Fact]
  public void ParseList2SkipsADamagedLine() {
    var list = LdConsoleClient.ParseList2("x,Bad,0,0,0\nonly,three\n4,Good,0,0,1,1,1");

    list.Should().ContainSingle().Which.Index.Should().Be(4);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("   \n")]
  public void ParseList2GivesAnEmptyListForEmptyOutput(string? output) {
    LdConsoleClient.ParseList2(output).Should().BeEmpty();
  }

  [Theory]
  [InlineData(0, "emulator-5554")]
  [InlineData(2, "emulator-5558")]
  [InlineData(255, "emulator-6064")]
  public void SerialForIndexGivesTheAdbSerial(int index, string serial) {
    LdInstanceMapper.SerialForIndex(index).Should().Be(serial);
    LdInstanceMapper.TryGetIndex(serial, out var back, out _).Should().BeTrue();
    back.Should().Be(index);
  }

  [Theory]
  [InlineData(-1)]
  [InlineData(256)]
  public void SerialForIndexRefusesAnIndexOutOfRange(int index) {
    var act = () => LdInstanceMapper.SerialForIndex(index);
    act.Should().Throw<ArgumentOutOfRangeException>();
  }
}
