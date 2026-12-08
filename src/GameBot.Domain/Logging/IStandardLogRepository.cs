namespace GameBot.Domain.Logging;

public interface IStandardLogRepository {
  /// <summary>Writes the entry. An entry with the same id is replaced.</summary>
  Task UpsertAsync(StandardLogEntry entry, CancellationToken ct = default);

  /// <summary>Gives the entry with the id, or null when it does not exist.</summary>
  Task<StandardLogEntry?> GetAsync(string id, CancellationToken ct = default);

  /// <summary>Gives one page of entries, newest start time first.</summary>
  Task<StandardLogPage> QueryAsync(StandardLogQuery query, CancellationToken ct = default);

  /// <summary>
  /// Deletes each entry that is older than <paramref name="retention"/> (age from the start time) and does not
  /// have the result "running". Also deletes old broken .json files and old .tmp files.
  /// </summary>
  Task<ExecutionLogCleanupResult> DeleteExpiredAsync(DateTimeOffset nowUtc, TimeSpan retention, CancellationToken ct = default);

  /// <summary>
  /// Sets the result "failure" on each entry that has the result "running" and started before
  /// <paramref name="processStartUtc"/>. Gives the number of changed entries.
  /// </summary>
  Task<int> CloseAbandonedRunningAsync(DateTimeOffset processStartUtc, CancellationToken ct = default);
}
