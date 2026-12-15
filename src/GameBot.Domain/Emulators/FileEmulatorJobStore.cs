using System.Text.Json;
using GameBot.Domain.Logging;

namespace GameBot.Domain.Emulators;

/// <summary>
/// Keeps the emulator jobs as one JSON file each in <c>&lt;data&gt;\emulators\jobs</c>. The store keeps the 100 newest
/// jobs. A damaged file is ignored.
/// </summary>
public sealed class FileEmulatorJobStore : IEmulatorJobStore {
  /// <summary>The number of jobs that the store keeps.</summary>
  public const int MaxJobs = 100;

  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

  private readonly string _dir;
  private readonly object _lock = new();
  private readonly Dictionary<string, EmulatorJob> _jobs = new(StringComparer.Ordinal);

  /// <summary>Creates the store and loads the files.</summary>
  /// <param name="storageRoot">The data folder of the service.</param>
  public FileEmulatorJobStore(string storageRoot) {
    ArgumentException.ThrowIfNullOrWhiteSpace(storageRoot);
    _dir = Path.Combine(storageRoot, "emulators", "jobs");
    Directory.CreateDirectory(_dir);
    foreach (var file in Directory.EnumerateFiles(_dir, "*.json")) {
      try {
        var job = JsonSerializer.Deserialize<EmulatorJob>(File.ReadAllBytes(file), JsonOptions);
        if (job is not null && !string.IsNullOrWhiteSpace(job.Id)) _jobs[job.Id] = job;
      }
      catch (JsonException) {
        // A damaged file is ignored.
      }
      catch (IOException) {
        // A locked file is ignored.
      }
    }
  }

  /// <inheritdoc />
  public void Save(EmulatorJob job) {
    ArgumentNullException.ThrowIfNull(job);
    if (job.Id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || job.Id.Contains("..", StringComparison.Ordinal)) {
      throw new ArgumentException("The id is not a valid file name.", nameof(job));
    }
    lock (_lock) {
      AtomicFileWriter.WriteAllBytesAtomic(Path.Combine(_dir, job.Id + ".json"), JsonSerializer.SerializeToUtf8Bytes(job, JsonOptions));
      _jobs[job.Id] = job;
      Trim();
    }
  }

  /// <inheritdoc />
  public EmulatorJob? Find(string id) {
    if (string.IsNullOrWhiteSpace(id)) return null;
    lock (_lock) return _jobs.TryGetValue(id, out var job) ? job : null;
  }

  /// <inheritdoc />
  public IReadOnlyList<EmulatorJob> List(int limit) {
    var max = Math.Clamp(limit, 1, MaxJobs);
    lock (_lock) return _jobs.Values.OrderByDescending(j => j.RequestedAtUtc).Take(max).ToList();
  }

  /// <inheritdoc />
  public IReadOnlyList<EmulatorJob> FindUnfinished() {
    lock (_lock) return _jobs.Values.Where(j => EmulatorJobStates.IsActive(j.State)).OrderBy(j => j.RequestedAtUtc).ToList();
  }

  private void Trim() {
    if (_jobs.Count <= MaxJobs) return;
    var remove = _jobs.Values.Where(j => !EmulatorJobStates.IsActive(j.State)).OrderBy(j => j.RequestedAtUtc).Take(_jobs.Count - MaxJobs).ToList();
    foreach (var job in remove) {
      _jobs.Remove(job.Id);
      try { File.Delete(Path.Combine(_dir, job.Id + ".json")); }
      catch (IOException) { }
      catch (UnauthorizedAccessException) { }
    }
  }
}
