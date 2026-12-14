using GameBot.Domain.Installs;

namespace GameBot.Service.Services.GameInstall;

/// <summary>The shared values of one run, for all jobs of the run (research.md R-008a).</summary>
internal sealed class InstallRunShared {
  private readonly object _lock = new();

  /// <summary>The folder of the shared download, or null.</summary>
  public string? SharedFileFolder { get; set; }

  /// <summary>The certificate check of the shared file, or null.</summary>
  public CertificateCheck? SharedCertificateCheck { get; set; }

  /// <summary>The answer to the gamepack offer, or null.</summary>
  public bool? GamepackDecision { get; set; }

  /// <summary>The answer to the risk warning, or null.</summary>
  public RiskAcceptance? RiskAcceptance { get; set; }

  /// <summary>Free value for a runner, for example the files of the shared download.</summary>
  public object? RunnerState { get; set; }

  /// <summary>The lock of the shared values.</summary>
  public object Lock => _lock;
}

/// <summary>
/// The job, its device, and the methods that change its state (feature 230). Each change saves the job in the store.
/// </summary>
internal sealed class InstallJobContext {
  private readonly IInstallJobStore _store;
  private readonly TimeProvider _time;
  private readonly object _lock = new();
  private InstallJob _job;
  private TaskCompletionSource<InstallDecision>? _decision;

  public InstallJobContext(InstallJob job, IDeviceInstallShell shell, IInstallJobStore store, InstallRunShared run, string tempFolder, TimeProvider time) {
    _job = job;
    Shell = shell;
    _store = store;
    Run = run;
    TempFolder = tempFolder;
    _time = time;
  }

  /// <summary>The job now.</summary>
  public InstallJob Job {
    get { lock (_lock) return _job; }
  }

  /// <summary>The device of the job.</summary>
  public IDeviceInstallShell Shell { get; }

  /// <summary>The shared values of the run.</summary>
  public InstallRunShared Run { get; }

  /// <summary>The temporary folder of the job: <c>&lt;data&gt;\installs\tmp\&lt;jobId&gt;</c>. Deleted at the job end.</summary>
  public string TempFolder { get; }

  /// <summary>The time now.</summary>
  public DateTimeOffset UtcNow => _time.GetUtcNow();

  /// <summary>The time source.</summary>
  public TimeProvider Time => _time;

  /// <summary>Changes the job and saves it.</summary>
  public InstallJob Update(Func<InstallJob, InstallJob> change) {
    ArgumentNullException.ThrowIfNull(change);
    lock (_lock) {
      _job = change(_job);
      _store.SaveJob(_job);
      return _job;
    }
  }

  /// <summary>Changes the state and the state text.</summary>
  public InstallJob SetState(string state, string? stateText = null) =>
    Update(j => j.State == state && j.StateText == stateText ? j : j with { State = state, StateText = stateText });

  /// <summary>Changes only the state text, for example "Downloading 45%".</summary>
  public InstallJob SetStateText(string? stateText) =>
    Update(j => j.StateText == stateText ? j : j with { StateText = stateText });

  /// <summary>Ends the job with success.</summary>
  /// <param name="state"><c>installed</c> or <c>alreadyCurrent</c>.</param>
  /// <param name="versionName">The installed version name.</param>
  /// <param name="versionCode">The installed version code.</param>
  public InstallJob Succeed(string state, string? versionName, long? versionCode) {
    if (!InstallStates.IsSuccess(state)) throw new ArgumentException("Not a success state.", nameof(state));
    return Update(j => j with {
      State = state,
      StateText = null,
      InstalledVersionName = versionName,
      InstalledVersionCode = versionCode,
      DecisionDeadlineUtc = null,
      SignInDeadlineUtc = null,
      EndedAtUtc = _time.GetUtcNow()
    });
  }

  /// <summary>Ends the job with an error code and its user text.</summary>
  public InstallJob Fail(string endState, string errorCode, string? details, IReadOnlyList<string> values) {
    var info = InstallErrorCodes.Describe(errorCode, values is null ? [] : [.. values]);
    return Update(j => j with {
      State = endState,
      StateText = null,
      ErrorCode = info.Code,
      UserMessage = info.UserMessage,
      FixSteps = info.FixSteps,
      Actions = info.Actions,
      Details = Trunc(details ?? j.Details),
      DecisionDeadlineUtc = null,
      SignInDeadlineUtc = null,
      EndedAtUtc = _time.GetUtcNow()
    });
  }

  /// <summary>
  /// Changes the job to a decision state and waits for the answer of the user (FR-034, FR-039). The wait ends at the
  /// answer, at the deadline (null result), or at a cancel.
  /// </summary>
  /// <param name="state"><c>awaitingRiskDecision</c> or <c>awaitingGamepackDecision</c>.</param>
  /// <param name="limit">The time limit of the wait.</param>
  /// <param name="change">More changes of the job, for example the certificate check.</param>
  /// <param name="ct">Cancels the wait.</param>
  /// <returns>The answer, or null at the deadline.</returns>
  public async Task<InstallDecision?> WaitForDecisionAsync(string state, TimeSpan limit, Func<InstallJob, InstallJob>? change, CancellationToken ct) {
    var tcs = new TaskCompletionSource<InstallDecision>(TaskCreationOptions.RunContinuationsAsynchronously);
    var deadline = _time.GetUtcNow() + limit;
    lock (_lock) {
      _decision = tcs;
      var next = (change ?? (j => j))(_job) with { State = state, StateText = null, DecisionDeadlineUtc = deadline };
      _job = next;
      _store.SaveJob(_job);
    }

    using var timeout = new CancellationTokenSource(limit, _time);
    using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
    try {
      return await tcs.Task.WaitAsync(linked.Token).ConfigureAwait(false);
    }
    catch (OperationCanceledException) when (timeout.IsCancellationRequested && !ct.IsCancellationRequested) {
      return null;
    }
    finally {
      lock (_lock) {
        _decision = null;
        if (_job.DecisionDeadlineUtc is not null && InstallStates.IsActive(_job.State)) {
          _job = _job with { DecisionDeadlineUtc = null };
          _store.SaveJob(_job);
        }
      }
    }
  }

  /// <summary>Gives the answer of the user to the wait. Returns false when the job does not wait in this state.</summary>
  public bool TryCompleteDecision(string state, InstallDecision decision) {
    lock (_lock) {
      if (_decision is null || _job.State != state) return false;
      return _decision.TrySetResult(decision);
    }
  }

  private static string? Trunc(string? text) =>
    text is null || text.Length <= 64 * 1024 ? text : string.Concat(text.AsSpan(0, 64 * 1024), "...");
}

/// <summary>The answer of the user to a decision wait.</summary>
/// <param name="Accepted">True for "Install anyway" or "Get the gamepack first".</param>
/// <param name="AcceptedBy">The user name, or null when the authentication is off.</param>
internal sealed record InstallDecision(bool Accepted, string? AcceptedBy);
