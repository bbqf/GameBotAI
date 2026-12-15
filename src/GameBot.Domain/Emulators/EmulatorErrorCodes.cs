using System.Globalization;

namespace GameBot.Domain.Emulators;

/// <summary>The text of one error code.</summary>
/// <param name="Code">The error code.</param>
/// <param name="HttpStatus">The HTTP status code of the code. 0 means that the code has no fixed status.</param>
/// <param name="UserMessage">The sentence for the operator.</param>
/// <param name="FixSteps">The steps that fix the problem.</param>
public sealed record EmulatorErrorInfo(string Code, int HttpStatus, string UserMessage, IReadOnlyList<string> FixSteps);

/// <summary>The error codes of the emulator management (feature 234, data-model.md).</summary>
public static class EmulatorErrorCodes {
  /// <summary>No emulator type with this ID exists.</summary>
  public const string TypeNotFound = "emulator_type_not_found";
  /// <summary>GameBot cannot find the emulator software.</summary>
  public const string NotAvailable = "emulator_not_available";
  /// <summary>The instance does not exist.</summary>
  public const string InstanceNotFound = "emulator_instance_not_found";
  /// <summary>The name is not valid.</summary>
  public const string NameInvalid = "emulator_name_invalid";
  /// <summary>A setting value is not valid.</summary>
  public const string SettingsInvalid = "emulator_settings_invalid";
  /// <summary>GameBot cannot read the settings.</summary>
  public const string SettingsUnknown = "emulator_settings_unknown";
  /// <summary>Another user holds the instance.</summary>
  public const string Busy = "emulator_busy";
  /// <summary>Queues use the instance.</summary>
  public const string UsedByQueues = "emulator_used_by_queues";
  /// <summary>The instance runs and the restart is not confirmed.</summary>
  public const string RestartRequired = "emulator_restart_required";
  /// <summary>An account backup changed root of the instance.</summary>
  public const string RootLocked = "emulator_root_locked";
  /// <summary>The copy source runs.</summary>
  public const string SourceRunning = "emulator_source_running";
  /// <summary>The stop failed.</summary>
  public const string StopFailed = "emulator_stop_failed";
  /// <summary>The start failed.</summary>
  public const string StartFailed = "emulator_start_failed";
  /// <summary>The emulator did not take the values.</summary>
  public const string SettingsNotApplied = "emulator_settings_not_applied";
  /// <summary>The emulator tool gave an error.</summary>
  public const string CommandFailed = "emulator_command_failed";
  /// <summary>The account backup before a delete failed.</summary>
  public const string BackupFailed = "backup_failed";
  /// <summary>Delete without backup is not allowed.</summary>
  public const string SkipBackupNotAllowed = "skip_backup_not_allowed";
  /// <summary>The job does not exist.</summary>
  public const string JobNotFound = "emulator_job_not_found";
  /// <summary>The service stopped during the job.</summary>
  public const string ServiceStopped = "service_stopped";
  /// <summary>The operator must confirm.</summary>
  public const string ConfirmationRequired = "confirmation_required";
  /// <summary>The type cannot do this.</summary>
  public const string CapabilityNotSupported = "capability_not_supported";
  /// <summary>The request is not valid.</summary>
  public const string ValidationError = "validation_error";

  private static readonly string[] TryAgain = ["Try again."];

  private static readonly Dictionary<string, (int Status, string Message, string[] Fix)> Table = new(StringComparer.Ordinal) {
    [TypeNotFound] = (404, "No emulator type with this ID exists.", ["Use a type from the list of emulator types."]),
    [NotAvailable] = (503, "GameBot cannot find the emulator software. Install it, or set GAMEBOT_LDCONSOLE_PATH.", ["Install LDPlayer.", "Set GAMEBOT_LDCONSOLE_PATH and restart GameBot."]),
    [InstanceNotFound] = (404, "This emulator does not exist anymore.", ["Refresh the list."]),
    [NameInvalid] = (400, "The name is not valid.", ["Type another name."]),
    [SettingsInvalid] = (400, "A setting has a value that is not allowed.", ["Correct the values that the form shows."]),
    [SettingsUnknown] = (409, "GameBot cannot read the settings of this emulator.", ["Start the emulator one time, then refresh the list."]),
    [Busy] = (409, "{0} uses {1}. Try again when it is done.", ["Wait until it is done, or stop it.", "Try again."]),
    [UsedByQueues] = (409, "These queues use {0}: {1}. Change these queues to use another emulator first.", ["Change the emulator of each queue.", "Try again."]),
    [RestartRequired] = (409, "{0} is running. Confirm the restart to apply the changes.", ["Confirm the restart."]),
    [RootLocked] = (409, "An account backup changed root of this emulator. Wait until the account backup sets it back.", ["Wait until the account backup is done."]),
    [SourceRunning] = (409, "Stop {0} before you copy it.", ["Stop the emulator.", "Try again."]),
    [StopFailed] = (500, "GameBot cannot stop {0}.", ["Close the emulator by hand.", "Try again."]),
    [StartFailed] = (500, "GameBot cannot start {0}.", ["Start the emulator in LDPlayer.", "Try again."]),
    [SettingsNotApplied] = (500, "The emulator did not take these values: {0}.", ["Try again.", "Change the values in LDPlayer."]),
    [CommandFailed] = (500, "The emulator tool gave an error.", TryAgain),
    [BackupFailed] = (409, "GameBot cannot back up the game account. {0}", ["Try again.", "Use Delete without backup when you do not need the account."]),
    [SkipBackupNotAllowed] = (409, "Delete without backup is possible only after a failed backup.", ["Delete the emulator with the backup."]),
    [JobNotFound] = (404, "This emulator job does not exist.", ["Refresh the list."]),
    [ServiceStopped] = (0, "The service stopped during the work.", TryAgain),
    [ConfirmationRequired] = (400, "Confirm this action.", ["Confirm the action."]),
    [CapabilityNotSupported] = (409, "This emulator type cannot do this.", ["Use another emulator type."]),
    [ValidationError] = (400, "The request is not valid.", ["Correct the request."])
  };

  /// <summary>Gives the text of a code.</summary>
  /// <param name="code">One of the codes.</param>
  /// <param name="values">The values for the sentence, for example the instance name.</param>
  /// <returns>The text. An unknown code gives a general sentence.</returns>
  public static EmulatorErrorInfo Describe(string code, params string[] values) {
    ArgumentNullException.ThrowIfNull(code);
    ArgumentNullException.ThrowIfNull(values);
    if (!Table.TryGetValue(code, out var entry)) return new EmulatorErrorInfo(code, 500, "The work failed.", TryAgain);
    var message = entry.Message.Contains('{', StringComparison.Ordinal)
      ? string.Format(CultureInfo.InvariantCulture, entry.Message, values.Length > 0 ? [.. values] : (object[])["the emulator", "the emulator"])
      : entry.Message;
    return new EmulatorErrorInfo(code, entry.Status, message, entry.Fix);
  }
}
