using System.Globalization;

namespace GameBot.Domain.AccountBackups;

/// <summary>The buttons that the UI shows for an account backup error.</summary>
public static class AccountActions {
  /// <summary>Try the work again.</summary>
  public const string TryAgain = "tryAgain";

  /// <summary>Open the game install wizard (FR-045).</summary>
  public const string OpenInstallWizard = "openInstallWizard";
}

/// <summary>The user text of one error code: one simple sentence, the fix steps, and the buttons.</summary>
/// <param name="Code">The error code.</param>
/// <param name="UserMessage">One simple sentence with no technical words (FR-063).</param>
/// <param name="FixSteps">The steps that fix the problem.</param>
/// <param name="Actions">The buttons (<see cref="AccountActions"/>).</param>
public sealed record AccountErrorInfo(string Code, string UserMessage, IReadOnlyList<string> FixSteps, IReadOnlyList<string> Actions);

/// <summary>The error codes of the account backups (feature 231, contracts/account-backups-api.md).</summary>
public static class AccountErrorCodes {
  public const string ValidationError = "validation_error";
  public const string GameNotFound = "game_not_found";
  public const string AccountBackupNotFound = "account_backup_not_found";
  public const string AccountBackupInUse = "account_backup_in_use";
  public const string AccountJobNotFound = "account_job_not_found";
  public const string AccountJobEnded = "account_job_ended";
  public const string EmulatorInstanceNotFound = "emulator_instance_not_found";
  public const string GamePackageMissing = "game_package_missing";
  public const string GameNotSupported = "game_not_supported";
  public const string AccountJobInProgress = "account_job_in_progress";
  public const string NotSupported = "not_supported";
  public const string LdPlayerNotFound = "ldplayer_not_found";
  public const string InvalidBackupFile = "invalid_backup_file";
  public const string InvalidBackupPath = "invalid_backup_path";
  public const string BackupCheckFailed = "backup_check_failed";
  public const string ConfirmationRequired = "confirmation_required";
  public const string EmulatorBusy = "emulator_busy";
  public const string EmulatorStartFailed = "emulator_start_failed";
  public const string EmulatorNotAvailable = "emulator_not_available";
  public const string GameNotInstalled = "game_not_installed";
  public const string PackageMismatch = "package_mismatch";
  public const string RootNotAvailable = "root_not_available";
  public const string RootChangeFailed = "root_change_failed";
  public const string RootResetFailed = "root_reset_failed";
  public const string GameStopFailed = "game_stop_failed";
  public const string AccountDataMissing = "account_data_missing";
  public const string StorageFull = "storage_full";
  public const string CopyFailed = "copy_failed";
  public const string RestoreFailedUndone = "restore_failed_undone";
  public const string RestoreUndoFailed = "restore_undo_failed";
  public const string Interrupted = "interrupted";
  public const string InterruptedNeedsAttention = "interrupted_needs_attention";
  public const string Cancelled = "cancelled";

  private static readonly string[] NoActions = [];
  private static readonly string[] TryAgainOnly = [AccountActions.TryAgain];

  private static readonly Dictionary<string, (string Message, string[] Fix, string[] Actions)> Table = new(StringComparer.Ordinal) {
    [ValidationError] = ("The values are not valid.", ["Correct the values.", "Try again."], NoActions),
    [GameNotFound] = ("The game does not exist.", ["Select a different game."], NoActions),
    [AccountBackupNotFound] = ("The backup does not exist.", ["Refresh the list."], NoActions),
    [AccountBackupInUse] = ("A restore uses this backup now.", ["Wait until the restore ends.", "Try again."], TryAgainOnly),
    [AccountJobNotFound] = ("The work does not exist.", ["Refresh the page."], NoActions),
    [AccountJobEnded] = ("The work has ended.", ["Refresh the page."], NoActions),
    [EmulatorInstanceNotFound] = ("The emulator does not exist.", ["Select a different emulator."], NoActions),
    [GamePackageMissing] = ("Set the package name of the game first.",
      ["Open Authoring > Games, edit the game, and set its package name."], NoActions),
    [GameNotSupported] = ("GameBot does not know how to back up this game.",
      ["Install a gamepack for this game that tells which files to back up."], NoActions),
    [AccountJobInProgress] = ("A backup or a restore runs on this emulator now.", ["Wait until it ends."], NoActions),
    [NotSupported] = ("Account backups work only on Windows with the emulator connection on.",
      ["Run the GameBot service on Windows."], NoActions),
    [LdPlayerNotFound] = ("GameBot cannot find LDPlayer.", ["Install and start LDPlayer.", "Try again."], TryAgainOnly),
    [InvalidBackupFile] = ("This file is not a GameBot account backup.", ["Select a file that GameBot downloaded."], NoActions),
    [InvalidBackupPath] = ("The backup file has a file in a place that is not permitted.", ["Select a file that GameBot downloaded."], NoActions),
    [BackupCheckFailed] = ("The backup file is damaged.", ["Download the backup again.", "Try again."], NoActions),
    [ConfirmationRequired] = ("Confirm the step first.", ["Read the question and confirm it.", "Try again."], TryAgainOnly),
    [EmulatorBusy] = ("The emulator is busy with {0}. Try again when it is done.", ["Wait until it stops, or stop it.", "Try again."], TryAgainOnly),
    [EmulatorStartFailed] = ("GameBot cannot start the emulator.", ["Start the emulator in LDPlayer by hand.", "Try again."], TryAgainOnly),
    [EmulatorNotAvailable] = ("The emulator is not connected.", ["Make sure that the emulator runs.", "Try again."], TryAgainOnly),
    [GameNotInstalled] = ("The game is not installed on this emulator.", ["Install the game on this emulator first."], [AccountActions.OpenInstallWizard]),
    [PackageMismatch] = ("This backup is for a different game.", ["Select a backup of this game."], NoActions),
    [RootNotAvailable] = ("GameBot cannot read the game data on this emulator without root access.",
      ["Turn on root access in the LDPlayer settings of this emulator, or select the emulator by its number.", "Try again."], TryAgainOnly),
    [RootChangeFailed] = ("GameBot cannot change the root setting of this emulator.",
      ["Close the LDPlayer settings window, if it is open.", "Try again."], TryAgainOnly),
    [RootResetFailed] = ("Root access is still on for this emulator. Turn it off in the LDPlayer settings.",
      ["Open the LDPlayer settings of this emulator.", "Turn off root access.", "Restart the emulator."], NoActions),
    [GameStopFailed] = ("GameBot cannot stop the game.", ["Close the game on the emulator by hand.", "Try again."], TryAgainOnly),
    [AccountDataMissing] = ("The game on this emulator has no account data. Log in to the game first.",
      ["Start the game on the emulator and log in.", "Try again."], TryAgainOnly),
    [StorageFull] = ("The computer has not sufficient free space for the backup.", ["Make free space on the disk of the GameBot data.", "Try again."], TryAgainOnly),
    [CopyFailed] = ("GameBot cannot copy the account files.", ["Make sure that the emulator runs.", "Try again."], TryAgainOnly),
    [RestoreFailedUndone] = ("The restore failed. The emulator has its old account again.", ["Try again."], TryAgainOnly),
    [RestoreUndoFailed] = ("The restore failed, and GameBot cannot put the old account back on {0}.",
      ["Log in to the game on this emulator again.", "Or restore a backup of the old account."], NoActions),
    [Interrupted] = ("The service stopped during the work. The emulator has its old account again.", ["Start the work again."], NoActions),
    [InterruptedNeedsAttention] = ("The service stopped during the work. The account on {0} is not complete.",
      ["Start the emulator.", "Restart the GameBot service, or restore a backup to this emulator."], NoActions),
    [Cancelled] = ("You cancelled the work.", [], NoActions)
  };

  /// <summary>All codes that have a user text.</summary>
  public static IReadOnlyCollection<string> All => Table.Keys;

  /// <summary>Gives the user text of a code. The values replace <c>{0}</c> in the sentence.</summary>
  /// <param name="code">The error code.</param>
  /// <param name="values">The values of the sentence, for example the instance name.</param>
  /// <returns>The text. An unknown code gives a general sentence.</returns>
  public static AccountErrorInfo Describe(string code, params string[] values) {
    ArgumentNullException.ThrowIfNull(code);
    ArgumentNullException.ThrowIfNull(values);
    if (!Table.TryGetValue(code, out var entry)) {
      return new AccountErrorInfo(code, "The work failed.", ["Try again."], TryAgainOnly);
    }
    var message = entry.Message.Contains("{0}", StringComparison.Ordinal)
      ? string.Format(CultureInfo.InvariantCulture, entry.Message, values.Length > 0 ? values : ["the emulator"])
      : entry.Message;
    return new AccountErrorInfo(code, message, entry.Fix, entry.Actions);
  }
}
