namespace GameBot.Domain.Logging;

/// <summary>
/// The result of one execution log cleanup cycle.
/// </summary>
/// <param name="DeletedEntries">Number of entries that the cleanup removed from disk and from the list.</param>
/// <param name="DeletedStrayFiles">Number of broken .json files and .tmp files that the cleanup removed.</param>
/// <param name="FailedDeletes">Number of files that the cleanup could not delete.</param>
/// <param name="FirstError">Message of the first failed delete, or null when no delete failed.</param>
public sealed record ExecutionLogCleanupResult(
  int DeletedEntries,
  int DeletedStrayFiles,
  int FailedDeletes,
  string? FirstError) {
  public static ExecutionLogCleanupResult None { get; } = new(0, 0, 0, null);
}
