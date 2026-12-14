#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Emulator.ApkPure;
using Xunit;

namespace GameBot.UnitTests.ApkPure;

public sealed class ApkPureAnswerParserTests {
  [Fact]
  public void ReadsTheFirstXapkAddressAndItsVersion() {
    var answer = ApkPureTestAnswers.Answer(("XAPK", ApkPureTestAnswers.Address(size: 575_000_000)), ("APK", ApkPureTestAnswers.Address(versionName: "6.0.0")));

    var download = ApkPureAnswerParser.Parse(answer, out var reason);

    reason.Should().BeEmpty();
    download!.IsXapk.Should().BeTrue();
    download.Address.Host.Should().Be("download.pureapk.com");
    download.VersionName.Should().Be("7.0.315");
    download.VersionCode.Should().Be(385);
    download.SizeBytes.Should().Be(575_000_000);
    download.FileName.Should().Be("download.xapk");
  }

  [Fact]
  public void ReadsAnApkAddress() {
    var download = ApkPureAnswerParser.Parse(ApkPureTestAnswers.Answer(("APK", ApkPureTestAnswers.Address())), out _);

    download!.IsXapk.Should().BeFalse();
    download.FileName.Should().Be("download.apk");
  }

  [Fact]
  public void ReadsAShortAddressWithAOneByteLength() {
    var download = ApkPureAnswerParser.Parse(ApkPureTestAnswers.Answer(("XAPK", "https://d.winudf.com/b/x.xapk")), out _);

    download!.Address.AbsoluteUri.Should().Be("https://d.winudf.com/b/x.xapk");
    download.VersionName.Should().BeNull();
  }

  [Theory]
  [InlineData("https://download.evil.example/b/x.xapk")]
  [InlineData("https://pureapk.com.evil.example/b/x.xapk")]
  [InlineData("http://download.pureapk.com/b/x.xapk")]
  public void RefusesAHostOrSchemeThatIsNotAllowed(string address) {
    var download = ApkPureAnswerParser.Parse(ApkPureTestAnswers.Answer(("XAPK", address)), out var reason);

    download.Should().BeNull();
    reason.Should().Contain("not an allowed https host");
  }

  [Fact]
  public void UsesOnlyTheFirstMatch() {
    var answer = ApkPureTestAnswers.Answer(("XAPK", "https://evil.example/x"), ("XAPK", ApkPureTestAnswers.Address()));

    ApkPureAnswerParser.Parse(answer, out _).Should().BeNull();
  }

  [Fact]
  public void GivesNullWithNoMatch() {
    ApkPureAnswerParser.Parse("<html>blocked</html>"u8, out var reason).Should().BeNull();
    reason.Should().Contain("no download address");
  }

  [Fact]
  public void GivesNullForADamagedLength() {
    var answer = "BXAPKJ\xff\xff"u8.ToArray();

    ApkPureAnswerParser.Parse(answer, out var reason).Should().BeNull();
    reason.Should().Contain("damaged");
  }

  [Theory]
  [InlineData("https://download.pureapk.com/x", true)]
  [InlineData("https://apkpure.net/x", true)]
  [InlineData("https://notapkpure.com/x", false)]
  public void KnowsTheAllowedHosts(string address, bool allowed) {
    ApkPureApi.IsAllowedDownload(new Uri(address)).Should().Be(allowed);
  }
}
