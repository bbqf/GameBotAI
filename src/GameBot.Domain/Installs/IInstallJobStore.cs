namespace GameBot.Domain.Installs;

/// <summary>
/// Keeps the install jobs and the install runs (feature 230). File layout: <c>&lt;data&gt;\installs\jobs\&lt;id&gt;.json</c>
/// and <c>&lt;data&gt;\installs\runs\&lt;id&gt;.json</c>.
/// </summary>
public interface IInstallJobStore {
  /// <summary>Saves the job. A job with the same id is replaced. The store then keeps only the 100 newest jobs.</summary>
  void SaveJob(InstallJob job);

  /// <summary>Gives the job with the id, or null.</summary>
  InstallJob? GetJob(string id);

  /// <summary>Gives the jobs, newest first, with the optional filters.</summary>
  /// <param name="limit">The maximum number of jobs, 1 to 100.</param>
  /// <param name="deviceSerial">Only jobs of this serial, when set. The compare ignores the case.</param>
  /// <param name="gameId">Only jobs of this game, when set.</param>
  /// <param name="runId">Only jobs of this run, when set.</param>
  IReadOnlyList<InstallJob> ListJobs(int limit, string? deviceSerial = null, string? gameId = null, string? runId = null);

  /// <summary>Saves the run. A run with the same id is replaced.</summary>
  void SaveRun(InstallRun run);

  /// <summary>Gives the run with the id, or null.</summary>
  InstallRun? GetRun(string id);

  /// <summary>
  /// Changes each active job (also <c>queued</c>) to <c>interrupted</c>, and each running run to <c>interrupted</c>.
  /// The service calls it one time at start.
  /// </summary>
  /// <param name="nowUtc">The end time of the changed jobs.</param>
  /// <returns>The number of changed jobs.</returns>
  int MarkInterruptedAtStartup(DateTimeOffset nowUtc);
}
