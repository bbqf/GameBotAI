namespace GameBot.Domain.AccountBackups;

/// <summary>The values of <see cref="AccountBackup.Reason"/>.</summary>
public static class AccountBackupReasons {
  /// <summary>A user made the backup.</summary>
  public const string Manual = "manual";

  /// <summary>A user imported the backup from a file.</summary>
  public const string Import = "import";
}

/// <summary>One file of a backup (data-model.md). The file is in <c>files\&lt;location&gt;\&lt;path&gt;</c>.</summary>
public sealed record AccountBackupFile {
  /// <summary><c>private</c> or <c>shared</c>.</summary>
  public string Location { get; init; } = AccountDataLocations.Private;

  /// <summary>The real relative path, with no <c>*</c>.</summary>
  public string Path { get; init; } = string.Empty;

  /// <summary>The size in bytes.</summary>
  public long Size { get; init; }

  /// <summary>The SHA-256 value: 64 lowercase hex characters.</summary>
  public string Sha256 { get; init; } = string.Empty;
}

/// <summary>One backup of the account files of one game from one emulator (FR-030, data-model.md).</summary>
public sealed record AccountBackup {
  /// <summary>The format version of <c>backup.json</c>.</summary>
  public const int CurrentFormatVersion = 1;

  /// <summary>The largest length of a name.</summary>
  public const int MaxNameLength = 100;

  /// <summary>The largest length of a note.</summary>
  public const int MaxNoteLength = 1000;

  /// <summary>The largest number of files.</summary>
  public const int MaxFiles = 200;

  /// <summary>The format version.</summary>
  public int FormatVersion { get; init; } = CurrentFormatVersion;

  /// <summary>32 hex characters.</summary>
  public string Id { get; init; } = string.Empty;

  /// <summary>1 to 100 characters.</summary>
  public string Name { get; init; } = string.Empty;

  /// <summary>Not more than 1000 characters.</summary>
  public string? Note { get; init; }

  /// <summary>The game record, when it exists on this service.</summary>
  public string? GameId { get; init; }

  /// <summary>The game name at the time of the backup.</summary>
  public string GameName { get; init; } = string.Empty;

  /// <summary>The package name.</summary>
  public string PackageName { get; init; } = string.Empty;

  /// <summary>The LDPlayer instance name of the source.</summary>
  public string SourceInstanceName { get; init; } = string.Empty;

  /// <summary>The LDPlayer index of the source.</summary>
  public int? SourceInstanceIndex { get; init; }

  /// <summary>The device serial of the source.</summary>
  public string SourceDeviceSerial { get; init; } = string.Empty;

  /// <summary>The game version name on the source.</summary>
  public string? GameVersionName { get; init; }

  /// <summary>The game version code on the source.</summary>
  public long GameVersionCode { get; init; }

  /// <summary>The time of the backup.</summary>
  public DateTimeOffset CreatedAtUtc { get; init; }

  /// <summary>See <see cref="AccountBackupReasons"/>.</summary>
  public string Reason { get; init; } = AccountBackupReasons.Manual;

  /// <summary>The time of the import.</summary>
  public DateTimeOffset? ImportedAtUtc { get; init; }

  /// <summary>The files: 1 to 200 items.</summary>
  public IReadOnlyList<AccountBackupFile> Files { get; init; } = [];

  /// <summary>Checks a name.</summary>
  /// <param name="name">The name.</param>
  /// <returns>Null when the name is valid, or a sentence that tells the problem.</returns>
  public static string? ValidateName(string? name) {
    if (string.IsNullOrWhiteSpace(name)) return "The name is empty.";
    if (name.Trim().Length > MaxNameLength) return $"The name is longer than {MaxNameLength} characters.";
    return null;
  }

  /// <summary>Checks a note.</summary>
  /// <param name="note">The note, or null.</param>
  /// <returns>Null when the note is valid, or a sentence that tells the problem.</returns>
  public static string? ValidateNote(string? note) =>
    note is not null && note.Length > MaxNoteLength ? $"The note is longer than {MaxNoteLength} characters." : null;
}
