using System.Globalization;

namespace GameBot.Domain.Installs;

/// <summary>The buttons that the wizard shows for an error (data-model.md, field <c>actions</c>).</summary>
public static class InstallActions {
  public const string TryAgain = "tryAgain";
  public const string InstallWithoutGoogle = "installWithoutGoogle";
  public const string InstallFromGooglePlay = "installFromGooglePlay";
  public const string OpenAdvanced = "openAdvanced";
}

/// <summary>The user text of one error code: one simple sentence, the fix steps, and the buttons.</summary>
/// <param name="Code">The error code.</param>
/// <param name="UserMessage">One simple sentence with no technical words (FR-063).</param>
/// <param name="FixSteps">The steps that fix the problem.</param>
/// <param name="Actions">The buttons of the wizard (<see cref="InstallActions"/>).</param>
public sealed record InstallErrorInfo(string Code, string UserMessage, IReadOnlyList<string> FixSteps, IReadOnlyList<string> Actions);

/// <summary>The error codes of the game install (feature 230, data-model.md).</summary>
public static class InstallErrorCodes {
  public const string GamePackageMissing = "game_package_missing";
  public const string EmulatorNotAvailable = "emulator_not_available";
  public const string LdPlayerNotFound = "ldplayer_not_found";
  public const string NoEmulatorInstance = "no_emulator_instance";
  public const string EmulatorStartFailed = "emulator_start_failed";
  public const string EmulatorBusy = "emulator_busy";
  public const string InstallInProgress = "install_in_progress";
  public const string PlayStoreMissing = "play_store_missing";
  public const string SignInTimedOut = "sign_in_timed_out";
  public const string PlayNotCompatible = "play_not_compatible";
  public const string PlayNotAvailableRegion = "play_not_available_region";
  public const string PlayNoNetwork = "play_no_network";
  public const string PlayInstallButtonMissing = "play_install_button_missing";
  public const string PlayScreenUnknown = "play_screen_unknown";
  public const string PlayStoreLanguageNotSupported = "play_store_language_not_supported";
  public const string TimedOut = "timed_out";
  public const string DownloadServiceUnavailable = "download_service_unavailable";
  public const string DownloadFailed = "download_failed";
  public const string DownloadRefused = "download_refused";
  public const string DownloadTooLarge = "download_too_large";
  public const string PackagesFolderMissing = "packages_folder_missing";
  public const string FileOutsideFolder = "file_outside_folder";
  public const string FileNotFound = "file_not_found";
  public const string SavedSourceMissing = "saved_source_missing";
  public const string InvalidPackage = "invalid_package";
  public const string ArchiveUnreadable = "archive_unreadable";
  public const string PackageMismatch = "package_mismatch";
  public const string SplitSetInvalid = "split_set_invalid";
  public const string SplitMissing = "split_missing";
  public const string VersionDowngrade = "version_downgrade";
  public const string InstalledCertificateConflict = "installed_certificate_conflict";
  public const string InsufficientStorage = "insufficient_storage";
  public const string AndroidTooOld = "android_too_old";
  public const string CpuNotSupported = "cpu_not_supported";
  public const string RiskDecisionTimedOut = "risk_decision_timed_out";
  public const string GamepackDecisionTimedOut = "gamepack_decision_timed_out";
  public const string GamepackInstallFailed = "gamepack_install_failed";
  public const string InstallFailed = "install_failed";
  public const string Interrupted = "interrupted";
  public const string NotSupported = "not_supported";

  private static readonly string[] NoActions = [];
  private static readonly string[] TryAgainOnly = [InstallActions.TryAgain];
  private static readonly string[] WithoutGoogle = [InstallActions.InstallWithoutGoogle];
  private static readonly string[] TryAgainOrWithoutGoogle = [InstallActions.TryAgain, InstallActions.InstallWithoutGoogle];

  private static readonly Dictionary<string, (string Message, string[] Fix, string[] Actions)> Table = new(StringComparer.Ordinal) {
    [GamePackageMissing] = ("GameBot does not know the Android name of this game.",
      ["Open Authoring > Games, edit the game, and set its package name."], NoActions),
    [EmulatorNotAvailable] = ("GameBot cannot connect to the emulator.",
      ["Make sure that the emulator runs.", "Try again."], TryAgainOnly),
    [LdPlayerNotFound] = ("GameBot cannot find LDPlayer or a running emulator.",
      ["Install and start LDPlayer.", "Try again."], TryAgainOnly),
    [NoEmulatorInstance] = ("Make an emulator in LDPlayer first, then try again.",
      ["Open the LDPlayer Multi-Instance Manager and make a new emulator."], TryAgainOnly),
    [EmulatorStartFailed] = ("GameBot cannot start the emulator.",
      ["Start the emulator in LDPlayer by hand.", "Try again."], TryAgainOnly),
    [EmulatorBusy] = ("{0} uses this emulator now.",
      ["Wait until it stops, or stop it.", "Try again."], TryAgainOnly),
    [InstallInProgress] = ("An install runs on this emulator now.",
      ["Wait until the install ends."], NoActions),
    [PlayStoreMissing] = ("This emulator has no Google Play Store.",
      ["Use Install without Google."], WithoutGoogle),
    [SignInTimedOut] = ("Nobody signed in to Google on the emulator in 15 minutes.",
      ["Sign in with your Google account in the emulator window.", "Try again."], TryAgainOrWithoutGoogle),
    [PlayNotCompatible] = ("Google Play says that this emulator is not compatible with the game.",
      ["Use Install without Google."], WithoutGoogle),
    [PlayNotAvailableRegion] = ("The game is not available in your country on Google Play.",
      ["Use Install without Google."], WithoutGoogle),
    [PlayNoNetwork] = ("Google Play on the emulator has no internet connection.",
      ["Make sure that the emulator has internet.", "Try again."], TryAgainOnly),
    [PlayInstallButtonMissing] = ("GameBot cannot find the Install button in Google Play.",
      ["Look at the emulator window. Close each message on the screen.", "Try again."], TryAgainOrWithoutGoogle),
    [PlayScreenUnknown] = ("GameBot cannot read the Google Play screen.",
      ["Look at the emulator window. Close each message on the screen.", "Try again."], TryAgainOrWithoutGoogle),
    [PlayStoreLanguageNotSupported] = ("The Play Store uses a language that GameBot cannot read.",
      ["Set the emulator language to English, or use Install without Google."],
      [InstallActions.InstallWithoutGoogle, InstallActions.TryAgain]),
    [TimedOut] = ("The install did not end in the time limit.",
      ["Look at the emulator window.", "Try again with a longer time limit."], TryAgainOnly),
    [DownloadServiceUnavailable] = ("The download service is not available now.",
      ["Try again later, or install from Google Play."], [InstallActions.TryAgain, InstallActions.InstallFromGooglePlay]),
    [DownloadFailed] = ("The download stopped before the end.",
      ["Make sure that this computer has internet.", "Try again."], TryAgainOnly),
    [DownloadRefused] = ("The site refused the download.",
      ["Download the file by hand and put it in the package folder."], [InstallActions.OpenAdvanced]),
    [DownloadTooLarge] = ("The download is larger than 4 GB.",
      ["Use another source."], NoActions),
    [PackagesFolderMissing] = ("The game file folder is not set, is missing, or is empty.",
      ["Set the folder in the settings (GAMEBOT_PACKAGES_DIR), or put the game files in it."], NoActions),
    [FileOutsideFolder] = ("A selected file is not in the game file folder.",
      ["Select only files from the list."], NoActions),
    [FileNotFound] = ("A selected file is not in the game file folder now.",
      ["Refresh the list and select the file again."], NoActions),
    [SavedSourceMissing] = ("The saved source does not exist.",
      ["Select another saved source."], NoActions),
    [InvalidPackage] = ("A selected file is not a valid game file.",
      ["Use another file."], NoActions),
    [ArchiveUnreadable] = ("GameBot cannot open the game archive.",
      ["The archive is damaged or locked. Download it again or use another file."], NoActions),
    [PackageMismatch] = ("This file is not the selected game.",
      ["Use the file of the selected game."], NoActions),
    [SplitSetInvalid] = ("The selected files do not belong together.",
      ["Select the files of one version of the game."], NoActions),
    [SplitMissing] = ("A part of the game is missing in the selected files.",
      ["Select all parts of the game."], NoActions),
    [VersionDowngrade] = ("The installed version is newer.",
      ["Use a newer file, or keep the installed game."], NoActions),
    [InstalledCertificateConflict] = ("The installed game comes from a different publisher, so Android does not replace it.",
      ["Remove the game on the emulator by hand, then try again.", "A removal deletes the game data on the emulator."], NoActions),
    [InsufficientStorage] = ("Not enough storage on the emulator.",
      ["Remove other apps or files on the emulator.", "Try again."], TryAgainOnly),
    [AndroidTooOld] = ("The game needs a newer Android version than the emulator has.",
      ["Use an emulator with a newer Android version."], NoActions),
    [CpuNotSupported] = ("The game does not work on the processor type of the emulator.",
      ["Use an emulator with a 64-bit processor type."], NoActions),
    [RiskDecisionTimedOut] = ("No decision in 30 minutes. GameBot deleted the file.",
      ["Try again."], TryAgainOnly),
    [GamepackDecisionTimedOut] = ("You did not answer about the game data in 30 minutes.",
      ["Try again."], TryAgainOnly),
    [GamepackInstallFailed] = ("GameBot cannot get the game data from the catalog.",
      ["Try again.", "Look at the details for the cause."], TryAgainOnly),
    [InstallFailed] = ("Android did not install the game.",
      ["Look at the details for the cause.", "Try again."], TryAgainOnly),
    [Interrupted] = ("GameBot stopped during the install. Start the install again.",
      ["Start the install again."], TryAgainOnly),
    [NotSupported] = ("This computer cannot install games on an emulator.",
      ["Use GameBot on Windows with the emulator connection on."], NoActions),
  };

  /// <summary>All codes of the table.</summary>
  public static IReadOnlyCollection<string> All => Table.Keys;

  /// <summary>Gives the user text of a code. An unknown code gives the text of <see cref="InstallFailed"/>.</summary>
  /// <param name="code">The error code.</param>
  /// <param name="values">The values for the place holders <c>{0}</c> of the sentence, for example a queue name.</param>
  /// <returns>The sentence, the fix steps, and the buttons.</returns>
  public static InstallErrorInfo Describe(string? code, params string[] values) {
    if (code is null || !Table.TryGetValue(code, out var row)) {
      row = Table[InstallFailed];
      code = InstallFailed;
    }
    var message = values is { Length: > 0 }
      ? string.Format(CultureInfo.InvariantCulture, row.Message, values)
      : row.Message.Replace("{0}", "Another task", StringComparison.Ordinal);
    return new InstallErrorInfo(code, message, row.Fix, row.Actions);
  }
}
