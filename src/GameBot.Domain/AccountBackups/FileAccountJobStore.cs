using System.Text.Json;
using GameBot.Domain.Logging;

namespace GameBot.Domain.AccountBackups;

/// <summary>
/// Keeps the account jobs as one JSON file each in <c>&lt;data&gt;\account-backups\jobs</c> (data-model.md). The store
/// keeps the 100 newest jobs. A damaged file is ignored.
/// </summary>
public sealed class FileAccountJobStore : IAccountJobStore {
  /// <summary>The number of jobs that the store keeps.</summary>
  public const int MaxJobs = 100;

  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

  private readonly string _dir;
  private readonly object _lock = new();
  private readonly Dictionary<string, AccountJob> _jobs = new(StringComparer.Ordinal);

  /// <summary>Creates the store and loads the files.</summary>
  /// <param name="storageRoot">The data folder of the service.</param>
  public FileAccountJobStore(string storageRoot) {
    ArgumentException.ThrowIfNullOrWhiteSpace(storageRoot);
    _dir = Path.Combine(storageRoot, "account-backups", "jobs");
    Directory.CreateDirectory(_dir);
    foreach (var file in Directory.EnumerateFiles(_dir, "*.json")) {
      try {
        var job = JsonSerializer.Deserialize<AccountJob>(File.ReadAllBytes(file), JsonOptions);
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
  public void Save(AccountJob job) {
    ArgumentNullException.ThrowIfNull(job);
    lock (_lock) {
      Write(job);
      _jobs[job.Id] = job;
      Trim();
    }
  }

  /// <inheritdoc />
  public AccountJob? Find(string id) {
    if (string.IsNullOrWhiteSpace(id)) return null;
    lock (_lock) return _jobs.TryGetValue(id, out var job) ? job : null;
  }

  /// <inheritdoc />
  public IReadOnlyList<AccountJob> List(int limit) {
    var max = Math.Clamp(limit, 1, MaxJobs);
    lock (_lock) return _jobs.Values.OrderByDescending(j => j.CreatedAtUtc).Take(max).ToList();
  }

  /// <inheritdoc />
  public IReadOnlyList<AccountJob> ListActive() {
    lock (_lock) return _jobs.Values.Where(j => AccountJobStates.IsActive(j.State)).OrderBy(j => j.CreatedAtUtc).ToList();
  }

  /// <inheritdoc />
  public int MarkInterruptedAtStartup(DateTimeOffset nowUtc) {
    var info = AccountErrorCodes.Describe(AccountErrorCodes.Interrupted);
    var changed = 0;
    lock (_lock) {
      foreach (var job in _jobs.Values.Where(j => AccountJobStates.IsActive(j.State) && !AccountJobStates.IsFileChange(j.State)).ToList()) {
        var updated = job with {
          State = AccountJobStates.Interrupted,
          StateText = null,
          ErrorCode = info.Code,
          // A job before the file change did not change the account.
          UserMessage = "The service stopped during the work. Nothing changed on the emulator.",
          FixSteps = ["Start the work again."],
          EndedAtUtc = nowUtc
        };
        Write(updated);
        _jobs[updated.Id] = updated;
        changed++;
      }
    }
    return changed;
  }

  private void Trim() {
    if (_jobs.Count <= MaxJobs) return;
    var remove = _jobs.Values.Where(j => AccountJobStates.IsEnd(j.State)).OrderBy(j => j.CreatedAtUtc).Take(_jobs.Count - MaxJobs).ToList();
    foreach (var job in remove) {
      _jobs.Remove(job.Id);
      try { File.Delete(Path.Combine(_dir, job.Id + ".json")); }
      catch (IOException) { }
      catch (UnauthorizedAccessException) { }
    }
  }

  private void Write(AccountJob job) {
    if (job.Id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || job.Id.Contains("..", StringComparison.Ordinal)) {
      throw new ArgumentException("The id is not a valid file name.", nameof(job));
    }
    AtomicFileWriter.WriteAllBytesAtomic(Path.Combine(_dir, job.Id + ".json"), JsonSerializer.SerializeToUtf8Bytes(job, JsonOptions));
  }
}
