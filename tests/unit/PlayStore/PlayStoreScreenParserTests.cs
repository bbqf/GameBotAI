using FluentAssertions;
using GameBot.Emulator.PlayStore;
using Xunit;

namespace GameBot.UnitTests.PlayStore;

public class PlayStoreScreenParserTests {
  private static string Dump(string name) {
    var dir = AppContext.BaseDirectory;
    while (!string.IsNullOrEmpty(dir) && !Directory.Exists(Path.Combine(dir, "TestAssets"))) {
      dir = Path.GetDirectoryName(dir);
    }
    dir.Should().NotBeNullOrEmpty("the TestAssets folder must exist");
    return File.ReadAllText(Path.Combine(dir!, "TestAssets", "playstore", name));
  }

  [Theory]
  [InlineData("install-page.xml", PlayStoreScreenState.InstallButton)]
  [InlineData("update-page.xml", PlayStoreScreenState.InstallButton)]
  [InlineData("downloading.xml", PlayStoreScreenState.Downloading)]
  [InlineData("open-page.xml", PlayStoreScreenState.AlreadyCurrent)]
  [InlineData("sign-in.xml", PlayStoreScreenState.SignInRequired)]
  [InlineData("not-compatible.xml", PlayStoreScreenState.NotCompatible)]
  [InlineData("not-available-region.xml", PlayStoreScreenState.NotAvailableRegion)]
  [InlineData("no-network.xml", PlayStoreScreenState.NoNetwork)]
  [InlineData("not-enough-storage.xml", PlayStoreScreenState.InsufficientStorage)]
  [InlineData("unknown.xml", PlayStoreScreenState.Unknown)]
  public void EachDumpGivesItsState(string file, PlayStoreScreenState expected) {
    PlayStoreScreenParser.Parse(Dump(file)).State.Should().Be(expected);
  }

  [Fact]
  public void TheTapPointIsTheCenterOfTheInstallButton() {
    var screen = PlayStoreScreenParser.Parse(Dump("install-page.xml"));

    screen.TapX.Should().Be(540);
    screen.TapY.Should().Be(660);
  }

  [Fact]
  public void TheUpdateButtonIsTappedAndNotUninstall() {
    var screen = PlayStoreScreenParser.Parse(Dump("update-page.xml"));

    screen.TapX.Should().Be(790);
    screen.TapY.Should().Be(660);
  }

  [Fact]
  public void TheDownloadGivesTheProgressText() {
    PlayStoreScreenParser.Parse(Dump("downloading.xml")).ProgressText.Should().Be("45%");
  }

  [Fact]
  public void AResourceIdMatchWinsOverATextMatch() {
    var screen = PlayStoreScreenParser.Parse(Dump("install-page-id-and-text.xml"));

    screen.State.Should().Be(PlayStoreScreenState.InstallButton);
    (screen.TapX, screen.TapY).Should().Be((200, 650));
  }

  [Fact]
  public void AGermanPageWithTheResourceIdsGivesTheInstallButton() {
    var screen = PlayStoreScreenParser.Parse(Dump("install-page-de-ids.xml"));

    screen.State.Should().Be(PlayStoreScreenState.InstallButton);
    (screen.TapX, screen.TapY).Should().Be((540, 650));
  }

  [Fact]
  public void AGermanPageWithNoResourceIdsGivesUnknown() {
    PlayStoreScreenParser.Parse(Dump("install-page-de-text.xml")).State.Should().Be(PlayStoreScreenState.Unknown);
  }

  [Theory]
  [InlineData("")]
  [InlineData(null)]
  [InlineData("<hierarchy><node text=\"Install\"")]
  [InlineData("<!DOCTYPE x [<!ENTITY a \"b\">]><hierarchy/>")]
  public void ADamagedDumpGivesUnknown(string? xml) {
    PlayStoreScreenParser.Parse(xml).Should().Be(PlayStoreScreen.Unknown);
  }
}
