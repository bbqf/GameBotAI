using GameBot.Domain.AccountBackups;

namespace GameBot.Service.Services.AccountBackups;

/// <summary>The state of one running account job. The runners change the job only through this object.</summary>
internal sealed class AccountJobContext {
  private readonly IAccountJobStore _store;
  private readonly object _lock = new();
  private AccountJob _job;

  public AccountJobContext(AccountJob job, IAccountDeviceShell shell, AccountDataDeclaration declaration, AccountBackup? backup,
    IAccountJobStore store, string tempFolder, TimeProvider time) {
    _job = job;
    Shell = shell;
    Declaration = declaration;
    Backup = backup;
    _store = store;
    TempFolder = tempFolder;
    Time = time;
  }

  /// <summary>The current job.</summary>
  public AccountJob Job {
    get { lock (_lock) return _job; }
  }

  /// <summary>The device shell.</summary>
  public IAccountDeviceShell Shell { get; }

  /// <summary>The effective declaration of the game.</summary>
  public AccountDataDeclaration Declaration { get; }

  /// <summary>The backup of a restore job.</summary>
  public AccountBackup? Backup { get; }

  /// <summary>The temporary folder of the job: <c>account-backups\tmp\&lt;jobId&gt;</c>.</summary>
  public string TempFolder { get; }

  /// <summary>The clock.</summary>
  public TimeProvider Time { get; }

  /// <summary>True when the user asked for a cancel.</summary>
  public bool CancelRequested { get; set; }

  /// <summary>The uid of the package on the device, for a restore.</summary>
  public int? PackageUid { get; set; }

  /// <summary>True when the temporary folder must stay (a failed undo, FR-048).</summary>
  public bool KeepTempFolder { get; set; }

  /// <summary>Changes the job and saves it.</summary>
  public AccountJob Update(Func<AccountJob, AccountJob> change) {
    ArgumentNullException.ThrowIfNull(change);
    lock (_lock) {
      _job = change(_job);
      _store.Save(_job);
      return _job;
    }
  }

  /// <summary>Sets an active state and saves the job before the step (R-009).</summary>
  public void SetState(string state) => Update(j => j with { State = state, StateText = AccountJobStates.Text(state) });
}

/// <summary>The work of one job kind. The service runs it after the busy checks, the start, and the root change.</summary>
internal interface IAccountJobRunner {
  /// <summary>The job kind: see <see cref="AccountJobKinds"/>.</summary>
  string Kind { get; }

  /// <summary>Does the work. A failure throws <see cref="AccountJobFailedException"/>.</summary>
  Task RunAsync(AccountJobContext context, CancellationToken ct);
}
