using FluentAssertions;
using GameBot.Service.Services.AccountBackups;
using Xunit;

namespace GameBot.UnitTests.AccountBackups;

public sealed class AdbAccountDeviceShellCommandTests {
  private const string Pkg = "com.global.ztmslg";
  private const string Job = "0123456789abcdef0123456789abcdef";

  [Fact]
  public void TheBaseFoldersAndTheStagingFolderAreCorrect() {
    AccountShellCommands.BaseFolder("private", Pkg).Should().Be("/data/data/com.global.ztmslg/");
    AccountShellCommands.BaseFolder("shared", Pkg).Should().Be("/sdcard/Android/data/com.global.ztmslg/");
    AccountShellCommands.StagingFolder(Job).Should().Be("/data/local/tmp/gamebot-account/" + Job);
  }

  [Fact]
  public void TheSuFormIsOneQuotedCommand() =>
    AccountShellCommands.Su("cp 'a' 'b'").Should().Equal("su", "-c", "\"cp 'a' 'b'\"");

  [Fact]
  public void TheStagingCopyQuotesThePaths() =>
    AccountShellCommands.CopyToStaging("/data/data/x/a.xml", "/data/local/tmp/gamebot-account/f1")
      .Should().Be("cp '/data/data/x/a.xml' '/data/local/tmp/gamebot-account/f1' && chmod 644 '/data/local/tmp/gamebot-account/f1'");

  [Fact]
  public void TheWriteSetsOwnerRightsAndLabelAndMakesTheParentFolders() {
    var command = AccountShellCommands.CopyFromStaging("/data/local/tmp/gamebot-account/f1", "private", Pkg, "shared_prefs/a.xml", 10060);
    command.Should().Contain("mkdir '/data/data/com.global.ztmslg/shared_prefs' && chown 10060:10060 '/data/data/com.global.ztmslg/shared_prefs' && chmod 771");
    command.Should().EndWith("cp '/data/local/tmp/gamebot-account/f1' '/data/data/com.global.ztmslg/shared_prefs/a.xml' && chown 10060:10060 '/data/data/com.global.ztmslg/shared_prefs/a.xml' && chmod 660 '/data/data/com.global.ztmslg/shared_prefs/a.xml' && restorecon '/data/data/com.global.ztmslg/shared_prefs/a.xml'");
  }

  [Fact]
  public void APathWithAQuoteOrABadPackageIsRefused() {
    var quote = () => AccountShellCommands.Quote("a'b");
    quote.Should().Throw<ArgumentException>();
    var path = () => AccountShellCommands.FullPath("private", Pkg, "a'b");
    path.Should().Throw<ArgumentException>();
    var package = () => AccountShellCommands.BaseFolder("private", "com.x;rm");
    package.Should().Throw<ArgumentException>();
    var job = () => AccountShellCommands.StagingFolder("../x");
    job.Should().Throw<ArgumentException>();
  }

  [Fact]
  public void TheParsersReadTheOutputs() {
    AccountShellCommands.ParseUid("10060\n").Should().Be(10060);
    AccountShellCommands.ParseUid("stat: x").Should().BeNull();
    AccountShellCommands.ParsePidof(0, "1234 1235").Should().BeTrue();
    AccountShellCommands.ParsePidof(1, string.Empty).Should().BeFalse();
    AccountShellCommands.ParseSha256(new string('A', 64) + "  /x").Should().Be(new string('a', 64));
    AccountShellCommands.ParseFileList(
      "/data/data/p/shared_prefs/a.xml\n/data/data/p/shared_prefs/b c.xml\n/other/x\n",
      "/data/data/p/").Should().Equal("shared_prefs/a.xml");
  }
}
