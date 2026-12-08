using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;

namespace GameBot.Domain.Logging;

/// <summary>
/// Keeps the standard log in one file for each entry: <c>&lt;storageRoot&gt;/standard-logs/&lt;Id&gt;.json</c>.
/// The list is loaded one time and kept in memory.
/// </summary>
public sealed class FileStandardLogRepository : IStandardLogRepository, IDisposable {
  /// <summary>The message of an entry that was still running when the service stopped.</summary>
  public const string AbandonedMessage = "The service stopped before the run ended.";

  private readonly string _dir;
  private readonly SemaphoreSlim _mutex = new(1, 1);
  private ImmutableArray<StandardLogEntry> _entries = ImmutableArray<StandardLogEntry>.Empty;
  private bool _entriesLoaded;
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) {
    WriteIndented = true
  };

  /// <summary>Test hook. Replaces the delete of a file, so a test can simulate a locked file.</summary>
  internal Action<string> DeleteFileForTests { get; set; } = File.Delete;

  public FileStandardLogRepository(string storageRoot) {
    _dir = Path.Combine(storageRoot, "standard-logs");
    Directory.CreateDirectory(_dir);
  }

  public async Task UpsertAsync(StandardLogEntry entry, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(entry);
    await EnsureEntriesLoadedAsync(ct).ConfigureAwait(false);
    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      await WriteEntryFileAsync(Path.Combine(_dir, entry.Id + ".json"), entry, ct).ConfigureAwait(false);
      var builder = ImmutableArray.CreateBuilder<StandardLogEntry>(_entries.Length + 1);
      var replaced = false;
      foreach (var existing in _entries) {
        if (!replaced && string.Equals(existing.Id, entry.Id, StringComparison.Ordinal)) {
          builder.Add(entry);
          replaced = true;
        }
        else {
          builder.Add(existing);
        }
      }

      if (!replaced) builder.Add(entry);
      _entries = builder.ToImmutable();
    }
    finally {
      _mutex.Release();
    }
  }

  public async Task<StandardLogEntry?> GetAsync(string id, CancellationToken ct = default) {
    if (string.IsNullOrWhiteSpace(id)) return null;
    await EnsureEntriesLoadedAsync(ct).ConfigureAwait(false);
    foreach (var entry in _entries) {
      if (string.Equals(entry.Id, id, StringComparison.Ordinal)) return entry;
    }

    return null;
  }

  public async Task<StandardLogPage> QueryAsync(StandardLogQuery query, CancellationToken ct = default) {
    query ??= new StandardLogQuery();
    var pageSize = Math.Clamp(query.PageSize <= 0 ? 50 : query.PageSize, 1, 200);
    await EnsureEntriesLoadedAsync(ct).ConfigureAwait(false);

    var kind = string.IsNullOrWhiteSpace(query.Kind) ? StandardLogKinds.Sequence : query.Kind;
    var matches = new List<StandardLogEntry>();
    foreach (var item in _entries) {
      ct.ThrowIfCancellationRequested();
      if (!string.Equals(item.Kind, kind, StringComparison.OrdinalIgnoreCase)) continue;
      if (!string.IsNullOrWhiteSpace(query.QueueId) && !string.Equals(item.QueueId, query.QueueId, StringComparison.Ordinal)) continue;
      if (!string.IsNullOrWhiteSpace(query.Origin) && !string.Equals(item.Origin, query.Origin, StringComparison.OrdinalIgnoreCase)) continue;
      if (!string.IsNullOrWhiteSpace(query.FilterObjectName)
          && !ContainsIgnoreCase(item.SequenceName, query.FilterObjectName)
          && !ContainsIgnoreCase(item.QueueName, query.FilterObjectName)) continue;
      if (!string.IsNullOrWhiteSpace(query.FilterStatus) && !MatchesStatus(item, query.FilterStatus)) continue;
      if (!string.IsNullOrWhiteSpace(query.FilterTimestamp) && !ContainsIgnoreCase(FormatTimestampSearchText(item.StartedAtUtc), query.FilterTimestamp)) continue;
      matches.Add(item);
    }

    var ordered = matches
      .OrderByDescending(e => e.StartedAtUtc)
      .ThenByDescending(e => e.Id, StringComparer.Ordinal)
      .ToList();

    var startIndex = 0;
    if (!string.IsNullOrWhiteSpace(query.Cursor)
        && int.TryParse(query.Cursor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
        && parsed >= 0) {
      startIndex = parsed;
    }

    if (startIndex >= ordered.Count) {
      return new StandardLogPage(Array.Empty<StandardLogEntry>(), null);
    }

    var items = ordered.Skip(startIndex).Take(pageSize).ToList();
    var nextIndex = startIndex + items.Count;
    var nextCursor = nextIndex < ordered.Count ? nextIndex.ToString(CultureInfo.InvariantCulture) : null;
    return new StandardLogPage(items, nextCursor);
  }

  public async Task<ExecutionLogCleanupResult> DeleteExpiredAsync(DateTimeOffset nowUtc, TimeSpan retention, CancellationToken ct = default) {
    if (retention <= TimeSpan.Zero) {
      throw new ArgumentOutOfRangeException(nameof(retention), "The retention period must be more than zero.");
    }

    await EnsureEntriesLoadedAsync(ct).ConfigureAwait(false);
    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      var counters = new CleanupCounters();
      var remaining = ImmutableArray.CreateBuilder<StandardLogEntry>(_entries.Length);
      var entryIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      foreach (var entry in _entries) {
        ct.ThrowIfCancellationRequested();
        entryIds.Add(entry.Id);
        var expired = !string.Equals(entry.Result, StandardLogResults.Running, StringComparison.OrdinalIgnoreCase)
          && entry.StartedAtUtc + retention <= nowUtc;
        if (expired && TryDelete(Path.Combine(_dir, entry.Id + ".json"), counters)) {
          counters.DeletedEntries++;
        }
        else {
          remaining.Add(entry);
        }
      }

      DeleteStrayFiles(nowUtc, retention, entryIds, counters, ct);
      _entries = remaining.ToImmutable();
      return counters.ToResult();
    }
    finally {
      _mutex.Release();
    }
  }

  public async Task<int> CloseAbandonedRunningAsync(DateTimeOffset processStartUtc, CancellationToken ct = default) {
    await EnsureEntriesLoadedAsync(ct).ConfigureAwait(false);
    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      var closed = 0;
      var updated = ImmutableArray.CreateBuilder<StandardLogEntry>(_entries.Length);
      foreach (var entry in _entries) {
        ct.ThrowIfCancellationRequested();
        if (string.Equals(entry.Result, StandardLogResults.Running, StringComparison.OrdinalIgnoreCase)
            && entry.StartedAtUtc < processStartUtc) {
          var closedEntry = new StandardLogEntry {
            Id = entry.Id,
            Kind = entry.Kind,
            QueueId = entry.QueueId,
            QueueName = entry.QueueName,
            SequenceId = entry.SequenceId,
            SequenceName = entry.SequenceName,
            StartedAtUtc = entry.StartedAtUtc,
            EndedAtUtc = entry.StartedAtUtc,
            Result = StandardLogResults.Failure,
            GoalReached = false,
            Message = AbandonedMessage,
            Origin = entry.Origin,
            HasVerboseEntry = entry.HasVerboseEntry,
            VerboseRootId = entry.VerboseRootId,
            RetentionExpiresUtc = entry.RetentionExpiresUtc
          };
          await WriteEntryFileAsync(Path.Combine(_dir, entry.Id + ".json"), closedEntry, ct).ConfigureAwait(false);
          updated.Add(closedEntry);
          closed++;
        }
        else {
          updated.Add(entry);
        }
      }

      if (closed > 0) {
        _entries = updated.ToImmutable();
      }

      return closed;
    }
    finally {
      _mutex.Release();
    }
  }

  public void Dispose() {
    _mutex.Dispose();
  }

  private static bool MatchesStatus(StandardLogEntry item, string filter) {
    if (string.Equals(filter, "goalReached", StringComparison.OrdinalIgnoreCase)) return item.GoalReached;
    if (string.Equals(filter, StandardLogResults.Failure, StringComparison.OrdinalIgnoreCase)) {
      return string.Equals(item.Result, StandardLogResults.Failure, StringComparison.OrdinalIgnoreCase)
        || string.Equals(item.Result, StandardLogResults.Cancelled, StringComparison.OrdinalIgnoreCase);
    }

    return string.Equals(item.Result, filter, StringComparison.OrdinalIgnoreCase);
  }

  private bool TryDelete(string file, CleanupCounters counters) {
    try {
      DeleteFileForTests(file);
      return true;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      counters.FailedDeletes++;
      counters.FirstError ??= ex.Message;
      return false;
    }
  }

  // Deletes old .tmp files and old .json files that are not an entry in the list (broken files).
  private void DeleteStrayFiles(DateTimeOffset nowUtc, TimeSpan retention, HashSet<string> entryIds, CleanupCounters counters, CancellationToken ct) {
    var candidates = Directory.EnumerateFiles(_dir)
      .Where(f => {
        var ext = Path.GetExtension(f);
        if (string.Equals(ext, ".tmp", StringComparison.OrdinalIgnoreCase)) return true;
        return string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase)
          && !entryIds.Contains(Path.GetFileNameWithoutExtension(f));
      })
      .ToList();
    foreach (var file in candidates) {
      ct.ThrowIfCancellationRequested();
      if (File.GetLastWriteTimeUtc(file) + retention > nowUtc.UtcDateTime) continue;
      if (TryDelete(file, counters)) {
        counters.DeletedStrayFiles++;
      }
    }
  }

  private sealed class CleanupCounters {
    public int DeletedEntries;
    public int DeletedStrayFiles;
    public int FailedDeletes;
    public string? FirstError;

    public ExecutionLogCleanupResult ToResult() => new(DeletedEntries, DeletedStrayFiles, FailedDeletes, FirstError);
  }

  // Writes to a temp file and moves it into place, so a stopped process never leaves a broken file.
  // The caller holds the mutex.
  private static async Task WriteEntryFileAsync(string path, StandardLogEntry entry, CancellationToken ct) {
    var tempPath = Path.ChangeExtension(path, ".tmp");
    using (var fs = File.Create(tempPath)) {
      await JsonSerializer.SerializeAsync(fs, entry, JsonOptions, ct).ConfigureAwait(false);
    }

    File.Move(tempPath, path, overwrite: true);
  }

  private static bool ContainsIgnoreCase(string? source, string value)
    => source is not null && source.Contains(value, StringComparison.OrdinalIgnoreCase);

  private static string FormatTimestampSearchText(DateTimeOffset timestampUtc) {
    var local = timestampUtc.ToLocalTime();
    return $"{local:O} {local:G} {local:g}";
  }

  private async Task EnsureEntriesLoadedAsync(CancellationToken ct) {
    if (_entriesLoaded) return;

    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      if (_entriesLoaded) return;

      var loaded = ImmutableArray.CreateBuilder<StandardLogEntry>();
      foreach (var file in Directory.EnumerateFiles(_dir, "*.json")) {
        ct.ThrowIfCancellationRequested();
        StandardLogEntry? item;
        try {
          using var fs = File.OpenRead(file);
          item = await JsonSerializer.DeserializeAsync<StandardLogEntry>(fs, JsonOptions, ct).ConfigureAwait(false);
        }
        catch (JsonException) {
          // A file from an interrupted write must not stop the whole list.
          continue;
        }

        if (item is not null && !string.IsNullOrWhiteSpace(item.Id)) {
          loaded.Add(item);
        }
      }

      _entries = loaded.ToImmutable();
      _entriesLoaded = true;
    }
    finally {
      _mutex.Release();
    }
  }
}
