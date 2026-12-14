using FluentAssertions;
using GameBot.Emulator.Packages;
using Xunit;

namespace GameBot.UnitTests.Packages;

public class AdbInstallOutputParserTests {
  [Theory]
  [InlineData("INSTALL_FAILED_UPDATE_INCOMPATIBLE", "installed_certificate_conflict")]
  [InlineData("INSTALL_FAILED_SHARED_USER_INCOMPATIBLE", "installed_certificate_conflict")]
  [InlineData("INSTALL_FAILED_VERSION_DOWNGRADE", "version_downgrade")]
  [InlineData("INSTALL_FAILED_INSUFFICIENT_STORAGE", "insufficient_storage")]
  [InlineData("INSTALL_FAILED_OLDER_SDK", "android_too_old")]
  [InlineData("INSTALL_FAILED_NO_MATCHING_ABIS", "cpu_not_supported")]
  [InlineData("INSTALL_FAILED_MISSING_SPLIT", "split_missing")]
  [InlineData("INSTALL_FAILED_INVALID_APK", "invalid_package")]
  [InlineData("INSTALL_PARSE_FAILED_NO_CERTIFICATES", "invalid_package")]
  [InlineData("INSTALL_PARSE_FAILED_NOT_APK", "invalid_package")]
  public void ParseMapsTheAndroidCode(string androidCode, string expected) {
    var stdout = $"Performing Streamed Install\nadb: failed to install game.apk: Failure [{androidCode}: details]";

    var result = AdbInstallOutputParser.Parse(1, stdout, string.Empty);

    result.Success.Should().BeFalse();
    result.ErrorCode.Should().Be(expected);
    result.AndroidText.Should().Contain(androidCode);
    result.RetryWithoutInstaller.Should().BeFalse();
  }

  [Fact]
  public void ParseGivesSuccess() {
    var result = AdbInstallOutputParser.Parse(0, "Performing Streamed Install\nSuccess\n", string.Empty);

    result.Should().Be(new AdbInstallResult(true, null, null, false));
  }

  [Fact]
  public void ParseGivesInstallFailedWithTheAndroidTextForAnUnknownCode() {
    var result = AdbInstallOutputParser.Parse(1, string.Empty, "Failure [INSTALL_FAILED_ABORTED: User rejected permissions]");

    result.ErrorCode.Should().Be(AdbInstallOutputParser.InstallFailed);
    result.AndroidText.Should().Contain("INSTALL_FAILED_ABORTED");
  }

  [Fact]
  public void ParseGivesInstallFailedForAnEmptyOutput() {
    var result = AdbInstallOutputParser.Parse(1, null, null);

    result.Success.Should().BeFalse();
    result.ErrorCode.Should().Be(AdbInstallOutputParser.InstallFailed);
    result.AndroidText.Should().NotBeNullOrEmpty();
  }

  [Fact]
  public void ParseGivesNoSuccessWhenTheExitCodeIsNotZero() {
    AdbInstallOutputParser.Parse(1, "Success", string.Empty).Success.Should().BeFalse();
  }

  [Theory]
  [InlineData("adb: unknown option -i")]
  [InlineData("Failure [INSTALL_FAILED_INVALID_INSTALLER: installer not found]")]
  public void ParseAsksForASecondTryWithNoInstaller(string output) {
    var result = AdbInstallOutputParser.Parse(1, output, string.Empty);

    result.Success.Should().BeFalse();
    result.RetryWithoutInstaller.Should().BeTrue();
  }
}
