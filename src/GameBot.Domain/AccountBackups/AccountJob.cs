namespace GameBot.Domain.AccountBackups;

/// <summary>The values of <see cref="AccountJob.Kind"/>.</summary>
public static class AccountJobKinds {
  /// <summary>A backup job: it makes one backup.</summary>
  public const string Backup = "backup";

  /// <summary>A restore job: it writes one backup to an emulator.</summary>
  public const string Restore = "restore";
}

/// <summary>The confirmations of a backup or a restore (research.md R-012).</summary>
public static class AccountConfirmations {
  /// <summary>GameBot can turn root access on and restart the instance two times (FR-012).</summary>
  public const string RootRestart = "rootRestart";

  /// <summary>The account on the target is replaced (FR-040a, FR-041).</summary>
  public const string ReplaceAccount = "replaceAccount";

  /// <summary>The backup is from a newer game version than the target (FR-046).</summary>
  public const string NewerVersion = "newerVersion";

  /// <summary>True when the value is a known confirmation.</summary>
  /// <param name="value">The value.</param>
  public static bool IsValid(string? value) => value is RootRestart or ReplaceAccount or NewerVersion;
}

/// <summary>The states of an <see cref="AccountJob"/> (data-model.md).</summary>
public static class AccountJobStates {
  public const string Queued = "queued";
  public const string StartingEmulator = "startingEmulator";
  public const string Checking = "checking";
  public const string EnablingRoot = "enablingRoot";
  public const string StoppingGame = "stoppingGame";
  public const string Copying = "copying";
  public const string SavingOldFiles = "savingOldFiles";
  public const string Writing = "writing";
  public const string Verifying = "verifying";
  public const string Undoing = "undoing";
  public const string DisablingRoot = "disablingRoot";
  public const string StartingGame = "startingGame";
  public const string Done = "done";
  public const string Failed = "failed";
  public const string Cancelled = "cancelled";
  public const string Interrupted = "interrupted";
  public const string InterruptedNeedsAttention = "interruptedNeedsAttention";

  private static readonly HashSet<string> Active = new(StringComparer.Ordinal) {
    Queued, StartingEmulator, Checking, EnablingRoot, StoppingGame, Copying, SavingOldFiles, Writing, Verifying, Undoing, DisablingRoot, StartingGame
  };

  private static readonly HashSet<string> End = new(StringComparer.Ordinal) { Done, Failed, Cancelled, Interrupted, InterruptedNeedsAttention };

  /// <summary>True for an active state.</summary>
  /// <param name="state">The state.</param>
  public static bool IsActive(string? state) => state is not null && Active.Contains(state);

  /// <summary>True for an end state.</summary>
  /// <param name="state">The state.</param>
  public static bool IsEnd(string? state) => state is not null && End.Contains(state);

  /// <summary>True for a state in which the files on the target change, so that a cancel must wait (data-model.md).</summary>
  /// <param name="state">The state.</param>
  public static bool IsFileChange(string? state) => state is Writing or Verifying or Undoing;

  /// <summary>Gives the simple UI text of an active state.</summary>
  /// <param name="state">The state.</param>
  public static string? Text(string state) => state switch {
    Queued => "Waiting…",
    StartingEmulator => "Starting the emulator…",
    Checking => "Checking the emulator…",
    EnablingRoot => "Turning on root access and restarting the emulator…",
    StoppingGame => "Stopping the game…",
    Copying => "Copying the account files…",
    SavingOldFiles => "Keeping a temporary copy of the old account…",
    Writing => "Writing the account files…",
    Verifying => "Checking the account files…",
    Undoing => "Putting the old account back…",
    DisablingRoot => "Turning off root access and restarting the emulator…",
    StartingGame => "Starting the game…",
    _ => null
  };
}

/// <summary>One backup or one restore on one emulator (data-model.md, <c>account-backups\jobs\&lt;id&gt;.json</c>).</summary>
public sealed record AccountJob {
  /// <summary>32 hex characters.</summary>
  public required string Id { get; init; }

  /// <summary>See <see cref="AccountJobKinds"/>.</summary>
  public required string Kind { get; init; }

  /// <summary>See <see cref="AccountJobStates"/>.</summary>
  public string State { get; init; } = AccountJobStates.Queued;

  /// <summary>Simple text for the UI.</summary>
  public string? StateText { get; init; }

  /// <summary>The game record, when it is known.</summary>
  public string? GameId { get; init; }

  /// <summary>The package name of the game.</summary>
  public required string PackageName { get; init; }

  /// <summary>The game name.</summary>
  public required string GameName { get; init; }

  /// <summary>The target of a restore, or the source of a backup.</summary>
  public required string InstanceName { get; init; }

  /// <summary>The LDPlayer index, or null when only the serial is known.</summary>
  public int? InstanceIndex { get; init; }

  /// <summary>The device serial.</summary>
  public required string DeviceSerial { get; init; }

  /// <summary>The backup of a restore, or the new backup of a backup job (on success).</summary>
  public string? BackupId { get; init; }

  /// <summary>The backup name.</summary>
  public string? BackupName { get; init; }

  /// <summary>The name that the user gave for a new backup.</summary>
  public string? RequestedName { get; init; }

  /// <summary>The confirmations of the request.</summary>
  public IReadOnlyList<string> Confirmations { get; init; } = [];

  /// <summary>True when the job turned root on.</summary>
  public bool RootChanged { get; init; }

  /// <summary>True when the game ran before a backup.</summary>
  public bool GameWasRunning { get; init; }

  /// <summary>The user name, when authentication is on.</summary>
  public string? StartedBy { get; init; }

  /// <summary>The start time.</summary>
  public DateTimeOffset CreatedAtUtc { get; init; }

  /// <summary>The end time.</summary>
  public DateTimeOffset? EndedAtUtc { get; init; }

  /// <summary>The error code of a failed job. See <see cref="AccountErrorCodes"/>.</summary>
  public string? ErrorCode { get; init; }

  /// <summary>One simple sentence.</summary>
  public string? UserMessage { get; init; }

  /// <summary>The fix steps.</summary>
  public IReadOnlyList<string> FixSteps { get; init; } = [];

  /// <summary>The buttons of the UI.</summary>
  public IReadOnlyList<string> Actions { get; init; } = [];

  /// <summary>Technical text, with no file contents.</summary>
  public string? Details { get; init; }
}
