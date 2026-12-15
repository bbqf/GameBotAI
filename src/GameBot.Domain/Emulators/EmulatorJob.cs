namespace GameBot.Domain.Emulators;

/// <summary>The kinds of an <see cref="EmulatorJob"/>.</summary>
public static class EmulatorJobKinds {
  /// <summary>Make an empty instance.</summary>
  public const string Create = "create";
  /// <summary>Copy an instance.</summary>
  public const string Copy = "copy";
  /// <summary>Delete an instance.</summary>
  public const string Delete = "delete";
  /// <summary>Apply the recommended settings to one instance.</summary>
  public const string ApplyRecommended = "apply-recommended";
}

/// <summary>The states of an <see cref="EmulatorJob"/>.</summary>
public static class EmulatorJobStates {
  /// <summary>The job waits in the line.</summary>
  public const string Waiting = "waiting";
  /// <summary>The job runs.</summary>
  public const string Running = "running";
  /// <summary>The job ended well.</summary>
  public const string Done = "done";
  /// <summary>The job failed.</summary>
  public const string Failed = "failed";
  /// <summary>The job did not run, because the instance was busy.</summary>
  public const string Skipped = "skipped";

  /// <summary>True for a state that is not an end state.</summary>
  /// <param name="state">The state.</param>
  public static bool IsActive(string? state) => state is Waiting or Running;
}

/// <summary>The values of <see cref="EmulatorJob.BackupResult"/>.</summary>
public static class EmulatorBackupResults {
  /// <summary>GameBot made at least one backup.</summary>
  public const string Made = "made";
  /// <summary>No supported game is installed.</summary>
  public const string NoGame = "no-game";
  /// <summary>A backup failed.</summary>
  public const string Failed = "failed";
  /// <summary>The operator chose to delete without backup.</summary>
  public const string Skipped = "skipped";
}

/// <summary>One create, copy, delete, or apply-recommended job (feature 234, data-model.md).</summary>
public sealed record EmulatorJob {
  /// <summary>32 hex characters.</summary>
  public required string Id { get; init; }
  /// <summary>One of <see cref="EmulatorJobKinds"/>.</summary>
  public required string Kind { get; init; }
  /// <summary>The emulator type ID.</summary>
  public string TypeId { get; init; } = "ldplayer";
  /// <summary>The index of the instance. Null for a create or copy until the instance exists.</summary>
  public int? InstanceIndex { get; init; }
  /// <summary>The name of the new instance, or of the target.</summary>
  public string InstanceName { get; init; } = string.Empty;
  /// <summary>The index of the copy source.</summary>
  public int? SourceIndex { get; init; }
  /// <summary>True when a create or copy applies the recommended settings.</summary>
  public bool ApplyRecommended { get; init; }
  /// <summary>True for a delete without backup.</summary>
  public bool SkipBackup { get; init; }
  /// <summary>True when the restart of a running instance is confirmed.</summary>
  public bool ConfirmRestart { get; init; }
  /// <summary>One of <see cref="EmulatorJobStates"/>.</summary>
  public string State { get; init; } = EmulatorJobStates.Waiting;
  /// <summary>The current step, for the UI.</summary>
  public string? Step { get; init; }
  /// <summary>One of <see cref="EmulatorErrorCodes"/>.</summary>
  public string? ErrorCode { get; init; }
  /// <summary>The sentence for the operator.</summary>
  public string? ErrorText { get; init; }
  /// <summary>The account backups that a delete made.</summary>
  public IReadOnlyList<string> BackupIds { get; init; } = [];
  /// <summary>One of <see cref="EmulatorBackupResults"/>.</summary>
  public string? BackupResult { get; init; }
  /// <summary>The ID of the bulk action.</summary>
  public string? BatchId { get; init; }
  /// <summary>When the job was requested.</summary>
  public DateTimeOffset RequestedAtUtc { get; init; }
  /// <summary>When the job started.</summary>
  public DateTimeOffset? StartedAtUtc { get; init; }
  /// <summary>When the job ended.</summary>
  public DateTimeOffset? EndedAtUtc { get; init; }
  /// <summary>The device name of the sign-in.</summary>
  public string? RequestedBy { get; init; }
  /// <summary>True when the operator hid the result.</summary>
  public bool Dismissed { get; init; }
}
