namespace GameBot.Domain.Logging;

/// <summary>The number of items that the execution log store keeps in memory (feature 229).</summary>
public interface IExecutionLogStoreStats {
  /// <summary>
  /// The number of execution log summaries in memory. The value is 0 before the first load of the store.
  /// </summary>
  int SummaryCount { get; }
}

/// <summary>The number of items that the standard log store keeps in memory (feature 229).</summary>
public interface IStandardLogStoreStats {
  /// <summary>
  /// The number of standard log entries in memory. The value is 0 before the first load of the store.
  /// </summary>
  int EntryCount { get; }
}
