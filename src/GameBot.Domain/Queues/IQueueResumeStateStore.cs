using System.Threading;
using System.Threading.Tasks;

namespace GameBot.Domain.Queues;

/// <summary>
/// The result of a load of the saved state of a queue (feature 226).
/// </summary>
/// <param name="State">The state, or null when there is no usable file.</param>
/// <param name="Problem"><c>missing</c>, <c>damaged</c>, <c>version</c>, or <c>queue</c> when <paramref name="State"/> is null.</param>
public sealed record QueueResumeStateLoadResult(QueueResumeState? State, string? Problem);

/// <summary>
/// Keeps the saved state of each running queue (feature 226), so a resume after a service restart can skip work that is done.
/// </summary>
public interface IQueueResumeStateStore {
  /// <summary>Reads the state of the queue. It never throws for a missing or damaged file.</summary>
  Task<QueueResumeStateLoadResult> LoadAsync(string queueId, CancellationToken ct = default);

  /// <summary>Writes the state of the queue. A crash never leaves a half-written file.</summary>
  Task SaveAsync(QueueResumeState state, CancellationToken ct = default);

  /// <summary>Deletes the file of the queue. It gives no error when there is no file.</summary>
  Task DeleteAsync(string queueId, CancellationToken ct = default);
}
