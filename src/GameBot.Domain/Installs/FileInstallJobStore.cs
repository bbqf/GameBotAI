using System.Text.Json;
using GameBot.Domain.Logging;

namespace GameBot.Domain.Installs;

/// <summary>
/// Keeps the install jobs and runs as one JSON file each (feature 230, data-model.md). The store loads the files one time,
/// keeps them in memory, and writes each change with <see cref="AtomicFileWriter"/>. It keeps the 100 newest jobs and
/// the runs of these jobs. A damaged file is ignored.
/// </summary>
public sealed class FileInstallJobStore : IInstallJobStore {
  /// <summary>The number of jobs that the store keeps.</summary>
  public const int MaxJobs = 100;

  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

  private readonly string _jobsDir;
  private readonly string _runsDir;
  private readonly object _lock = new();
  private readonly Dictionary<string, InstallJob> _jobs = new(StringComparer.Ordinal);
  private readonly Dictionary<string, InstallRun> _runs = new(StringComparer.Ordinal);

  /// <summary>Creates the store and loads the files of <c>&lt;storageRoot&gt;\installs</c>.</summary>
  /// <param name="storageRoot">The data folder of the service.</param>
  public FileInstallJobStore(string storageRoot) {
    ArgumentException.ThrowIfNullOrWhiteSpace(storageRoot);
    var root = Path.Combine(storageRoot, "installs");
    _jobsDir = Path.Combine(root, "jobs");
    _runsDir = Path.Combine(root, "runs");
    Directory.CreateDirectory(_jobsDir);
    Directory.CreateDirectory(_runsDir);
    foreach (var job in LoadAll<InstallJob>(_jobsDir)) _jobs[job.Id] = job;
    foreach (var run in LoadAll<InstallRun>(_runsDir)) _runs[run.Id] = run;
  }

  /// <inheritdoc />
  public void SaveJob(InstallJob job) {
    ArgumentNullException.ThrowIfNull(job);
    lock (_lock) {
      Write(_jobsDir, job.Id, job);
      _jobs[job.Id] = job;
      Trim();
    }
  }

  /// <inheritdoc />
  public InstallJob? GetJob(string id) {
    if (string.IsNullOrWhiteSpace(id)) return null;
    lock (_lock) return _jobs.TryGetValue(id, out var job) ? job : null;
  }

  /// <inheritdoc />
  public IReadOnlyList<InstallJob> ListJobs(int limit, string? deviceSerial = null, string? gameId = null, string? runId = null) {
    var max = Math.Clamp(limit, 1, MaxJobs);
    lock (_lock) {
      return _jobs.Values
        .Where(j => string.IsNullOrWhiteSpace(deviceSerial) || string.Equals(j.DeviceSerial, deviceSerial.Trim(), StringComparison.OrdinalIgnoreCase))
        .Where(j => string.IsNullOrWhiteSpace(gameId) || string.Equals(j.GameId, gameId, StringComparison.Ordinal))
        .Where(j => string.IsNullOrWhiteSpace(runId) || string.Equals(j.RunId, runId, StringComparison.Ordinal))
        .OrderByDescending(j => j.CreatedAtUtc)
        .ThenByDescending(j => j.Order)
        .Take(max)
        .ToList();
    }
  }

  /// <inheritdoc />
  public void SaveRun(InstallRun run) {
    ArgumentNullException.ThrowIfNull(run);
    lock (_lock) {
      Write(_runsDir, run.Id, run);
      _runs[run.Id] = run;
    }
  }

  /// <inheritdoc />
  public InstallRun? GetRun(string id) {
    if (string.IsNullOrWhiteSpace(id)) return null;
    lock (_lock) return _runs.TryGetValue(id, out var run) ? run : null;
  }

  /// <inheritdoc />
  public int MarkInterruptedAtStartup(DateTimeOffset nowUtc) {
    var info = InstallErrorCodes.Describe(InstallErrorCodes.Interrupted);
    var changed = 0;
    lock (_lock) {
      foreach (var job in _jobs.Values.Where(j => InstallStates.IsActive(j.State)).ToList()) {
        var updated = job with {
          State = InstallStates.Interrupted,
          StateText = null,
          ErrorCode = info.Code,
          UserMessage = info.UserMessage,
          FixSteps = info.FixSteps,
          Actions = info.Actions,
          DecisionDeadlineUtc = null,
          SignInDeadlineUtc = null,
          EndedAtUtc = nowUtc
        };
        Write(_jobsDir, updated.Id, updated);
        _jobs[updated.Id] = updated;
        changed++;
      }

      foreach (var run in _runs.Values.Where(r => r.State == InstallRunStates.Running).ToList()) {
        var jobs = run.JobIds.Select(id => _jobs.TryGetValue(id, out var j) ? j : null).OfType<InstallJob>().ToList();
        var updated = run with {
          State = InstallRunStates.Interrupted,
          Summary = InstallRunSummary.From(jobs),
          EndedAtUtc = nowUtc
        };
        Write(_runsDir, updated.Id, updated);
        _runs[updated.Id] = updated;
      }
    }
    return changed;
  }

  // Keeps the newest jobs. A job in an active state is never removed. A run with no kept job is removed.
  private void Trim() {
    if (_jobs.Count <= MaxJobs) return;
    var remove = _jobs.Values
      .Where(j => InstallStates.IsEnd(j.State))
      .OrderBy(j => j.CreatedAtUtc)
      .ThenBy(j => j.Order)
      .Take(_jobs.Count - MaxJobs)
      .ToList();
    foreach (var job in remove) {
      _jobs.Remove(job.Id);
      TryDelete(Path.Combine(_jobsDir, job.Id + ".json"));
    }

    var keptRuns = new HashSet<string>(_jobs.Values.Select(j => j.RunId), StringComparer.Ordinal);
    foreach (var runId in _runs.Keys.Where(id => !keptRuns.Contains(id)).ToList()) {
      _runs.Remove(runId);
      TryDelete(Path.Combine(_runsDir, runId + ".json"));
    }
  }

  private static void Write<T>(string dir, string id, T value) =>
    AtomicFileWriter.WriteAllBytesAtomic(Path.Combine(dir, SafeFileName(id) + ".json"), JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions));

  private static string SafeFileName(string id) {
    if (id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.Contains("..", StringComparison.Ordinal)) {
      throw new ArgumentException("The id is not a valid file name.", nameof(id));
    }
    return id;
  }

  private static List<T> LoadAll<T>(string dir) where T : class {
    var result = new List<T>();
    foreach (var file in Directory.EnumerateFiles(dir, "*.json")) {
      try {
        var value = JsonSerializer.Deserialize<T>(File.ReadAllBytes(file), JsonOptions);
        if (value is not null) result.Add(value);
      }
      catch (JsonException) {
        // A damaged file is ignored (data-model.md, store rules).
      }
      catch (IOException) {
        // A locked file is ignored.
      }
    }
    return result;
  }

  private static void TryDelete(string path) {
    try { File.Delete(path); }
    catch (IOException) { }
    catch (UnauthorizedAccessException) { }
  }
}
