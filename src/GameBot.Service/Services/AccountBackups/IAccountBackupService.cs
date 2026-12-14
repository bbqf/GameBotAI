using GameBot.Domain.AccountBackups;

namespace GameBot.Service.Services.AccountBackups;

/// <summary>The body of <c>POST /api/account-backups</c>.</summary>
internal sealed record StartBackupRequest {
  public string? GameId { get; init; }
  public int? InstanceIndex { get; init; }
  public string? DeviceSerial { get; init; }
  public string? Name { get; init; }
  public IReadOnlyList<string>? Confirmations { get; init; }
}

/// <summary>The body of <c>POST /api/account-backups/restores</c>.</summary>
internal sealed record StartRestoreRequest {
  public string? BackupId { get; init; }
  public int? InstanceIndex { get; init; }
  public string? DeviceSerial { get; init; }
  public IReadOnlyList<string>? Confirmations { get; init; }
}

/// <summary>The body of <c>POST /api/account-backups/precheck</c>.</summary>
internal sealed record PrecheckRequest {
  public string? Kind { get; init; }
  public string? GameId { get; init; }
  public string? BackupId { get; init; }
  public int? InstanceIndex { get; init; }
  public string? DeviceSerial { get; init; }
}

/// <summary>The answer of the precheck (research.md R-012).</summary>
internal sealed record PrecheckResult {
  public required string InstanceName { get; init; }
  public bool InstanceStopped { get; init; }
  public bool? GameInstalled { get; init; }
  public string? TargetVersionName { get; init; }
  public string? BackupVersionName { get; init; }
  public IReadOnlyList<string> NeedsConfirmation { get; init; } = [];
  public string? BlockingError { get; init; }
}

/// <summary>One emulator of <c>GET /api/account-backups/emulators</c>.</summary>
internal sealed record AccountEmulator(int? Index, string Name, string State, string DeviceSerial, string? BusyBy, bool? RootMode);

/// <summary>An API error, for the problem details answer.</summary>
internal sealed record AccountApiError(int StatusCode, string Code, string Detail, IReadOnlyList<string> FixSteps, IReadOnlyList<string> Actions, string? JobId = null) {
  /// <summary>Makes an error with the user text of <see cref="AccountErrorCodes"/>.</summary>
  public static AccountApiError FromCode(int statusCode, string code, string? jobId = null, params string[] values) {
    var info = AccountErrorCodes.Describe(code, values);
    return new AccountApiError(statusCode, code, info.UserMessage, info.FixSteps, info.Actions, jobId);
  }

  /// <summary>Makes an error with a free text.</summary>
  public static AccountApiError Plain(int statusCode, string code, string detail) => new(statusCode, code, detail, [], []);
}

/// <summary>A result or an API error.</summary>
internal sealed record AccountResult<T>(T? Value, AccountApiError? Error) where T : class {
  public static AccountResult<T> Ok(T value) => new(value, null);
  public static AccountResult<T> Fail(AccountApiError error) => new(null, error);
}

/// <summary>Starts, follows, and cancels the backups and restores of game accounts (feature 231).</summary>
internal interface IAccountBackupService {
  /// <summary>False when the host is not Windows or ADB is off.</summary>
  bool IsSupported { get; }

  /// <summary>Gives the confirmations and the blocking errors of a backup or a restore. Changes nothing.</summary>
  Task<AccountResult<PrecheckResult>> PrecheckAsync(PrecheckRequest request, CancellationToken ct);

  /// <summary>Starts a backup job.</summary>
  Task<AccountResult<AccountJob>> StartBackupAsync(StartBackupRequest request, string? startedBy, CancellationToken ct);

  /// <summary>Starts a restore job.</summary>
  Task<AccountResult<AccountJob>> StartRestoreAsync(StartRestoreRequest request, string? startedBy, CancellationToken ct);

  /// <summary>Gives the job, or null.</summary>
  AccountJob? FindJob(string id);

  /// <summary>Gives the jobs, newest first.</summary>
  IReadOnlyList<AccountJob> ListJobs(int limit);

  /// <summary>True when an active restore job uses the backup.</summary>
  bool IsBackupInUse(string backupId);

  /// <summary>Cancels an active job.</summary>
  Task<AccountResult<AccountJob>> CancelAsync(string id, CancellationToken ct);

  /// <summary>Gives the emulators with their root setting.</summary>
  Task<(bool LdPlayerFound, IReadOnlyList<AccountEmulator> Items)> ListEmulatorsAsync(CancellationToken ct);
}
