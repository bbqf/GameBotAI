using GameBot.Domain.Installs;

namespace GameBot.Service.Services.GameInstall;

/// <summary>The body of <c>POST /api/installs</c> (contracts/game-install-api.md).</summary>
internal sealed record StartInstallRequest {
  public string? GameId { get; init; }
  public IReadOnlyList<int>? InstanceIndexes { get; init; }
  public IReadOnlyList<string>? DeviceSerials { get; init; }
  public string? SourceType { get; init; }
  public IReadOnlyList<string>? FileNames { get; init; }
  public string? SavedSourceId { get; init; }
  public int? TimeoutMinutes { get; init; }
}

/// <summary>An error of the API, for the problem details answer.</summary>
/// <param name="StatusCode">The HTTP status.</param>
/// <param name="Code">The error code, the <c>title</c> of the problem details.</param>
/// <param name="Detail">The user sentence.</param>
/// <param name="FixSteps">The fix steps.</param>
/// <param name="Actions">The buttons of the wizard.</param>
/// <param name="RunId">The ID of the active run, for <c>install_in_progress</c>.</param>
internal sealed record InstallApiError(int StatusCode, string Code, string Detail, IReadOnlyList<string> FixSteps, IReadOnlyList<string> Actions, string? RunId = null) {
  /// <summary>Makes an error with the user text of <see cref="InstallErrorCodes"/>.</summary>
  public static InstallApiError FromCode(int statusCode, string code, string? runId = null, params string[] values) {
    var info = InstallErrorCodes.Describe(code, values);
    return new InstallApiError(statusCode, code, info.UserMessage, info.FixSteps, info.Actions, runId);
  }

  /// <summary>Makes an error with a free text and no buttons.</summary>
  public static InstallApiError Plain(int statusCode, string code, string detail) => new(statusCode, code, detail, [], []);
}

/// <summary>A run and its jobs, in run order.</summary>
internal sealed record InstallRunView(InstallRun Run, IReadOnlyList<InstallJob> Jobs);

/// <summary>The answer of <c>GET /api/installs/status</c>.</summary>
internal sealed record InstallStatus {
  public required string GameId { get; init; }
  public int? InstanceIndex { get; init; }
  public string? InstanceName { get; init; }
  public required string DeviceSerial { get; init; }
  public required string DeviceState { get; init; }
  public bool? Installed { get; init; }
  public string? InstalledVersionName { get; init; }
  public long? InstalledVersionCode { get; init; }
  public string InstallSource { get; init; } = "unknown";
  public DateTimeOffset? InstalledAtUtc { get; init; }
  public bool? HasPlayStore { get; init; }
  public bool? HasGoogleAccount { get; init; }
  public bool HasTrustedCertificate { get; init; }
  public string? ActiveJobId { get; init; }
  public string? ActiveRunId { get; init; }
}

/// <summary>A result or an API error.</summary>
internal sealed record InstallResult<T>(T? Value, InstallApiError? Error) where T : class {
  public static InstallResult<T> Ok(T value) => new(value, null);
  public static InstallResult<T> Fail(InstallApiError error) => new(null, error);
}

/// <summary>Starts, follows, and cancels the game installs (feature 230).</summary>
internal interface IGameInstallService {
  /// <summary>False when the host is not Windows or ADB is off. The endpoints then give <c>501 not_supported</c>.</summary>
  bool IsSupported { get; }

  /// <summary>Makes one run with one job for each emulator, and starts the run in the background.</summary>
  Task<InstallResult<InstallRunView>> StartAsync(StartInstallRequest request, string? startedBy, CancellationToken ct);

  /// <summary>Gives the job, or null.</summary>
  InstallJob? Get(string id);

  /// <summary>Gives the jobs, newest first.</summary>
  IReadOnlyList<InstallJob> List(int limit, string? deviceSerial, string? gameId, string? runId);

  /// <summary>Gives the run and its jobs, or null.</summary>
  InstallRunView? GetRun(string runId);

  /// <summary>Cancels a job in an active state.</summary>
  Task<InstallResult<InstallJob>> CancelAsync(string id, CancellationToken ct);

  /// <summary>Cancels the job that runs and the jobs that did not start.</summary>
  Task<InstallResult<InstallRunView>> CancelRunAsync(string runId, CancellationToken ct);

  /// <summary>Continues a job in <c>awaitingRiskDecision</c> (FR-034).</summary>
  Task<InstallResult<InstallJob>> AcceptRiskAsync(string id, string? acceptedBy, CancellationToken ct);

  /// <summary>Answers the gamepack offer of a job in <c>awaitingGamepackDecision</c> (FR-039).</summary>
  Task<InstallResult<InstallJob>> AnswerGamepackOfferAsync(string id, bool getGamepack, string? answeredBy, CancellationToken ct);

  /// <summary>Gives the emulator list of the wizard.</summary>
  Task<EmulatorList> ListEmulatorsAsync(CancellationToken ct);

  /// <summary>Gives the data of the first wizard step.</summary>
  Task<InstallResult<InstallStatus>> GetStatusAsync(string? gameId, int? instanceIndex, string? deviceSerial, CancellationToken ct);

  /// <summary>Gives a PNG of the emulator of an active job (research.md R-005).</summary>
  Task<InstallResult<byte[]>> GetScreenAsync(string id, CancellationToken ct);
}
