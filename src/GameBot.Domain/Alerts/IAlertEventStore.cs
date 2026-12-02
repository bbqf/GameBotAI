using System.Threading.Channels;

namespace GameBot.Domain.Alerts;

/// <summary>
/// The store of the alert events (feature 215). It keeps the events in memory and writes them to day
/// files on disk.
/// </summary>
public interface IAlertEventStore {
  /// <summary>
  /// Adds an event to memory and queues it for the disk write. It does not block and it does not throw.
  /// </summary>
  /// <param name="e">The event to add.</param>
  void Append(AlertEvent e);

  /// <summary>Gives all events in time order, oldest first. A read never waits for a write.</summary>
  /// <returns>A snapshot. The caller must not change it.</returns>
  IReadOnlyList<AlertEvent> Snapshot();

  /// <summary>
  /// A callback for the load. It gets the file name and the count of lines that cannot be read. The
  /// writer service sets it before the load.
  /// </summary>
  Action<string, int>? OnSkippedLines { get; set; }

  /// <summary>The events that wait for the disk write. The writer service is the one reader.</summary>
  ChannelReader<AlertEvent> PendingWrites { get; }

  /// <summary>Appends one line for the event to the day file. It throws when the write fails.</summary>
  /// <param name="e">The event to write.</param>
  /// <param name="ct">The cancellation token.</param>
  Task WriteAsync(AlertEvent e, CancellationToken ct);

  /// <summary>Loads the day files one time. A second call does nothing.</summary>
  /// <param name="ct">The cancellation token.</param>
  Task EnsureLoadedAsync(CancellationToken ct);

  /// <summary>
  /// Removes the events that are older than the cutoff, from memory and from the files.
  /// </summary>
  /// <param name="cutoffUtc">The events before this time are removed.</param>
  /// <param name="ct">The cancellation token.</param>
  /// <returns>The count of removed events. The method throws when a file cannot be changed.</returns>
  Task<int> DeleteOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken ct);

  /// <summary>
  /// Removes all events up to now, from memory and from the files (feature 216). An event with an earlier
  /// time that comes after the clear is not kept.
  /// </summary>
  /// <param name="ct">The cancellation token.</param>
  /// <returns>The count of removed events. The method throws when a file cannot be deleted.</returns>
  Task<int> ClearAsync(CancellationToken ct);
}
