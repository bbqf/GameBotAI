namespace GameBot.Domain.Logging;

public interface IExecutionLogRepository {
  Task AddAsync(ExecutionLogEntry entry, CancellationToken ct = default);

  /// <summary>
  /// Writes the entry, replacing any existing entry with the same <see cref="ExecutionLogEntry.Id"/>
  /// (used to finalize an in-progress root execution without creating a duplicate row).
  /// </summary>
  Task UpsertAsync(ExecutionLogEntry entry, CancellationToken ct = default);

  Task<ExecutionLogEntry?> GetAsync(string id, CancellationToken ct = default);

  /// <summary>
  /// Returns the entry identified by <paramref name="rootId"/> together with all descendant
  /// entries (those whose <see cref="ExecutionHierarchyContext.RootExecutionId"/> equals it),
  /// for building a nested execution tree. Empty when the root is unknown.
  /// </summary>
  Task<IReadOnlyList<ExecutionLogEntry>> GetSubtreeAsync(string rootId, CancellationToken ct = default);

  Task<ExecutionLogPage> QueryAsync(ExecutionLogQuery query, CancellationToken ct = default);

  /// <summary>
  /// Deletes each entry that is older than <paramref name="retention"/> (age from the timestamp of the entry)
  /// and has a status other than "running". Also deletes old broken .json files and old .tmp files.
  /// A failed delete keeps the entry for the next cycle.
  /// </summary>
  Task<ExecutionLogCleanupResult> DeleteExpiredAsync(DateTimeOffset nowUtc, TimeSpan retention, CancellationToken ct = default);

  /// <summary>
  /// Closes each entry that has the status "running" and a timestamp before
  /// <paramref name="processStartUtc"/> (see <see cref="ExecutionLogAbandonedRun"/>).
  /// Writes the closed entry to its file and to the list. Returns the number of closed entries.
  /// </summary>
  Task<int> CloseAbandonedRunningAsync(DateTimeOffset processStartUtc, CancellationToken ct = default);
}
