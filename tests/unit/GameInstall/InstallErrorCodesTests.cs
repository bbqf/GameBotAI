using FluentAssertions;
using GameBot.Domain.Installs;
using Xunit;

namespace GameBot.UnitTests.GameInstall;

public class InstallErrorCodesTests {
  // The codes and buttons of data-model.md, table "InstallErrorCodes".
  public static TheoryData<string, string[]> CodesAndButtons => new() {
    { "game_package_missing", [] },
    { "emulator_not_available", ["tryAgain"] },
    { "ldplayer_not_found", ["tryAgain"] },
    { "no_emulator_instance", ["tryAgain"] },
    { "emulator_start_failed", ["tryAgain"] },
    { "emulator_busy", ["tryAgain"] },
    { "install_in_progress", [] },
    { "play_store_missing", ["installWithoutGoogle"] },
    { "sign_in_timed_out", ["tryAgain", "installWithoutGoogle"] },
    { "play_not_compatible", ["installWithoutGoogle"] },
    { "play_not_available_region", ["installWithoutGoogle"] },
    { "play_no_network", ["tryAgain"] },
    { "play_install_button_missing", ["tryAgain", "installWithoutGoogle"] },
    { "play_screen_unknown", ["tryAgain", "installWithoutGoogle"] },
    { "play_store_language_not_supported", ["installWithoutGoogle", "tryAgain"] },
    { "timed_out", ["tryAgain"] },
    { "download_service_unavailable", ["tryAgain", "installFromGooglePlay"] },
    { "download_failed", ["tryAgain"] },
    { "download_refused", ["openAdvanced"] },
    { "download_too_large", [] },
    { "packages_folder_missing", [] },
    { "file_outside_folder", [] },
    { "file_not_found", [] },
    { "saved_source_missing", [] },
    { "invalid_package", [] },
    { "archive_unreadable", [] },
    { "package_mismatch", [] },
    { "split_set_invalid", [] },
    { "split_missing", [] },
    { "version_downgrade", [] },
    { "installed_certificate_conflict", [] },
    { "insufficient_storage", ["tryAgain"] },
    { "android_too_old", [] },
    { "cpu_not_supported", [] },
    { "risk_decision_timed_out", ["tryAgain"] },
    { "gamepack_decision_timed_out", ["tryAgain"] },
    { "gamepack_install_failed", ["tryAgain"] },
    { "install_failed", ["tryAgain"] },
    { "interrupted", ["tryAgain"] },
    { "not_supported", [] },
  };

  private static readonly string[] ForbiddenWords = ["adb", "package", "fingerprint", "certificate", "INSTALL_"];

  [Theory]
  [MemberData(nameof(CodesAndButtons))]
  public void EachCodeHasItsButtonsAndASimpleSentence(string code, string[] buttons) {
    InstallErrorCodes.All.Should().Contain(code);

    var info = InstallErrorCodes.Describe(code, "Queue A");

    info.Code.Should().Be(code);
    info.Actions.Should().Equal(buttons);
    info.UserMessage.Should().NotBeNullOrWhiteSpace();
    info.FixSteps.Should().NotBeEmpty();
    foreach (var word in ForbiddenWords) {
      info.UserMessage.Should().NotContainEquivalentOf(word, "the user sentence of {0} must have no technical word", code);
    }
  }

  [Fact]
  public void TheTableHasNoCodeThatIsNotInTheDataModel() {
    var expected = CodesAndButtons.Select(row => (string)row[0]).ToList();
    InstallErrorCodes.All.Should().BeEquivalentTo(expected);
  }

  [Fact]
  public void DescribePutsTheValueInTheSentence() {
    InstallErrorCodes.Describe(InstallErrorCodes.EmulatorBusy, "Queue \"Farm\"").UserMessage
      .Should().Be("Queue \"Farm\" uses this emulator now.");
  }

  [Fact]
  public void DescribeGivesInstallFailedForAnUnknownCode() {
    InstallErrorCodes.Describe("no_such_code").Code.Should().Be(InstallErrorCodes.InstallFailed);
  }

  [Fact]
  public void InterruptedHasTheMessageOfTheDataModel() {
    InstallErrorCodes.Describe(InstallErrorCodes.Interrupted).UserMessage
      .Should().Be("GameBot stopped during the install. Start the install again.");
  }
}
