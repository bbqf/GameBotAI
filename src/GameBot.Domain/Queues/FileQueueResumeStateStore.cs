using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace GameBot.Domain.Queues;

/// <summary>
/// File-backed <see cref="IQueueResumeStateStore"/> (feature 226). It keeps one JSON file for each queue at
/// <c>&lt;dataRoot&gt;/queue-resume-state/&lt;queueId&gt;.json</c>. Each write goes to a temporary file first and then
/// replaces the file, so a crash cannot leave a half-written file. A read problem never causes an exception:
/// the result tells the problem, and the run uses the run records instead.
/// </summary>
public sealed class FileQueueResumeStateStore : IQueueResumeStateStore, IDisposable {
  /// <summary>The name of the folder under the data root.</summary>
  public const string FolderName = "queue-resume-state";

  private static readonly JsonSerializerOptions JsonOptions = new() {
    WriteIndented = true,
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
  };

  private readonly string _folder;
  private readonly SemaphoreSlim _gate = new(1, 1);

  /// <summary>Creates the store on <paramref name="dataRoot"/>.</summary>
  public FileQueueResumeStateStore(string dataRoot) {
    ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
    _folder = Path.Combine(dataRoot, FolderName);
    Directory.CreateDirectory(_folder);
  }

  /// <summary>The folder that holds the state files.</summary>
  public string FolderPath => _folder;

  /// <inheritdoc />
  public async Task<QueueResumeStateLoadResult> LoadAsync(string queueId, CancellationToken ct = default) {
    EnsureSafeQueueId(queueId);
    await _gate.WaitAsync(ct).ConfigureAwait(false);
    try {
      var path = PathFor(queueId);
      if (!File.Exists(path)) return new QueueResumeStateLoadResult(null, "missing");
      try {
        var text = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);
        var state = JsonSerializer.Deserialize<QueueResumeState>(text, JsonOptions);
        if (state is null) return new QueueResumeStateLoadResult(null, "damaged");
        if (state.SchemaVersion != QueueResumeState.CurrentSchemaVersion) return new QueueResumeStateLoadResult(null, "version");
        if (!string.Equals(state.QueueId, queueId, StringComparison.Ordinal)) return new QueueResumeStateLoadResult(null, "queue");
        return new QueueResumeStateLoadResult(Clean(state), null);
      }
      catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException) {
        return new QueueResumeStateLoadResult(null, "damaged");
      }
    }
    finally {
      _gate.Release();
    }
  }

  /// <inheritdoc />
  public async Task SaveAsync(QueueResumeState state, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(state);
    EnsureSafeQueueId(state.QueueId);
    await _gate.WaitAsync(ct).ConfigureAwait(false);
    try {
      Directory.CreateDirectory(_folder);
      var path = PathFor(state.QueueId);
      var temp = path + ".tmp";
      await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(state, JsonOptions), ct).ConfigureAwait(false);
      File.Move(temp, path, overwrite: true);
    }
    finally {
      _gate.Release();
    }
  }

  /// <inheritdoc />
  public async Task DeleteAsync(string queueId, CancellationToken ct = default) {
    EnsureSafeQueueId(queueId);
    await _gate.WaitAsync(ct).ConfigureAwait(false);
    try {
      var path = PathFor(queueId);
      if (File.Exists(path)) File.Delete(path);
      if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp");
    }
    finally {
      _gate.Release();
    }
  }

  /// <inheritdoc />
  public void Dispose() => _gate.Dispose();

  private string PathFor(string queueId) => Path.Combine(_folder, queueId + ".json");

  // Queue IDs come from the queue repository, so a bad ID is a defect in the code. The check stops a path
  // outside the folder. The rule is the same as the rule of FileSequenceRunStatisticsStore.
  private static void EnsureSafeQueueId(string queueId) {
    ArgumentException.ThrowIfNullOrWhiteSpace(queueId);
    if (queueId.Contains("..", StringComparison.Ordinal)
        || queueId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
        || queueId.Contains('/', StringComparison.Ordinal)
        || queueId.Contains('\\', StringComparison.Ordinal)) {
      throw new ArgumentException($"Queue id '{queueId}' is not a safe file name.", nameof(queueId));
    }
  }

  // A list that is missing or has a null item reads as empty. An item with a missing required member is dropped.
  private static QueueResumeState Clean(QueueResumeState state) => state with {
    Entries = (state.Entries ?? []).Where(e => e is not null && !string.IsNullOrEmpty(e.Key)).ToList(),
    TimerFirings = CleanBookings(state.TimerFirings),
    OncePerRunFirings = CleanBookings(state.OncePerRunFirings),
    NextCycleStartFirings = CleanBookings(state.NextCycleStartFirings),
    EveryStepInjections = CleanBookings(state.EveryStepInjections),
    LiveSchedules = (state.LiveSchedules ?? []).Where(l => l is not null && !string.IsNullOrEmpty(l.SequenceId)).ToList(),
    RunNextRequests = (state.RunNextRequests ?? [])
      .Where(r => r is not null && !string.IsNullOrEmpty(r.EntryId) && !string.IsNullOrEmpty(r.SequenceId))
      .ToList()
  };

  private static List<ResumeBooking> CleanBookings(IReadOnlyList<ResumeBooking>? bookings) =>
    (bookings ?? []).Where(b => b is not null && !string.IsNullOrEmpty(b.SequenceId)).ToList();
}
