namespace GameBot.Domain.AccountBackups;

/// <summary>Keeps the account jobs (feature 231).</summary>
public interface IAccountJobStore {
  /// <summary>Saves the job. A job with the same id is replaced.</summary>
  /// <param name="job">The job.</param>
  void Save(AccountJob job);

  /// <summary>Gives the job, or null.</summary>
  /// <param name="id">The job id.</param>
  AccountJob? Find(string id);

  /// <summary>Gives the jobs, newest first.</summary>
  /// <param name="limit">1 to 100.</param>
  IReadOnlyList<AccountJob> List(int limit);

  /// <summary>Gives the jobs in an active state.</summary>
  IReadOnlyList<AccountJob> ListActive();

  /// <summary>
  /// Changes each active job of the last service run that is not in a file change state to <c>interrupted</c>. The jobs in
  /// <c>writing</c>, <c>verifying</c>, and <c>undoing</c> stay for the recovery.
  /// </summary>
  /// <param name="nowUtc">The end time.</param>
  /// <returns>The number of changed jobs.</returns>
  int MarkInterruptedAtStartup(DateTimeOffset nowUtc);
}
