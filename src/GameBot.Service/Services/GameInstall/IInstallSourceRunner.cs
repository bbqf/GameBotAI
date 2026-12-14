namespace GameBot.Service.Services.GameInstall;

/// <summary>
/// Installs a game from one source type (feature 230). The job service gives the runner a job that is in the state
/// <c>checking</c>, on a device that is ready and claimed. The runner sets the end state with
/// <see cref="InstallJobContext.Succeed"/> or throws <see cref="InstallJobFailedException"/>.
/// </summary>
internal interface IInstallSourceRunner {
  /// <summary>The source type of the runner, a value of <c>InstallSourceTypes</c>.</summary>
  string SourceType { get; }

  /// <summary>
  /// Checks the request values of the source before the run starts, for example the file names or the saved source.
  /// </summary>
  /// <returns>Null when the values are good, or the API error.</returns>
  Task<InstallApiError?> ValidateRequestAsync(StartInstallRequest request, CancellationToken ct) => Task.FromResult<InstallApiError?>(null);

  /// <summary>Runs the install of the job.</summary>
  /// <param name="context">The job, its device, and the methods that change its state.</param>
  /// <param name="ct">Cancels the install.</param>
  Task RunAsync(InstallJobContext context, CancellationToken ct);
}

/// <summary>Ends a job with an error code of <c>InstallErrorCodes</c> (feature 230).</summary>
internal sealed class InstallJobFailedException : Exception {
  public InstallJobFailedException() : this("install_failed") { }

  public InstallJobFailedException(string message) : this(message, null, []) { }

  public InstallJobFailedException(string message, Exception? innerException) : base(message, innerException) {
    ErrorCode = message;
    Values = [];
  }

  /// <summary>Makes the exception.</summary>
  /// <param name="errorCode">The error code.</param>
  /// <param name="details">The technical text for the closed "Details" part, or null.</param>
  /// <param name="values">The values of the user sentence.</param>
  public InstallJobFailedException(string errorCode, string? details, params string[] values) : base(errorCode) {
    ErrorCode = errorCode;
    Details = details;
    Values = values ?? [];
  }

  /// <summary>The error code.</summary>
  public string ErrorCode { get; }

  /// <summary>The technical text, or null.</summary>
  public string? Details { get; }

  /// <summary>The values of the user sentence.</summary>
  public IReadOnlyList<string> Values { get; }

  /// <summary>The end state of the job. <c>failed</c> unless a timeout or a cancel gives another state.</summary>
  public string EndState { get; init; } = GameBot.Domain.Installs.InstallStates.Failed;
}
