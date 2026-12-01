using System.Globalization;
using System.Collections.Immutable;
using System.Text.Json;

namespace GameBot.Domain.Logging;

public sealed class FileExecutionLogRepository : IExecutionLogRepository, IDisposable {
  private readonly string _dir;
  private readonly SemaphoreSlim _mutex = new(1, 1);
  private ImmutableArray<ExecutionLogEntry> _entries = ImmutableArray<ExecutionLogEntry>.Empty;
  private bool _entriesLoaded;
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) {
    WriteIndented = true
  };

  /// <summary>
  /// Test hook. Runs inside the remove step of DeleteExpiredAsync, after the read of the list
  /// and before the set of the new list.
  /// </summary>
  internal Func<Task>? RemoveStepHookForTests { get; set; }

  /// <summary>Test hook. Replaces the delete of a file, so a test can simulate a locked file.</summary>
  internal Action<string> DeleteFileForTests { get; set; } = File.Delete;

  public FileExecutionLogRepository(string storageRoot) {
    _dir = Path.Combine(storageRoot, "execution-logs");
    Directory.CreateDirectory(_dir);
  }

  public async Task AddAsync(ExecutionLogEntry entry, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(entry);
    var path = Path.Combine(_dir, entry.Id + ".json");
    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      await WriteEntryFileAsync(path, entry, ct).ConfigureAwait(false);
      if (_entriesLoaded) {
        _entries = _entries.Add(entry);
      }
    }
    finally {
      _mutex.Release();
    }
  }

  public async Task UpsertAsync(ExecutionLogEntry entry, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(entry);
    var path = Path.Combine(_dir, entry.Id + ".json");
    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      await WriteEntryFileAsync(path, entry, ct).ConfigureAwait(false);
      if (_entriesLoaded) {
        var replaced = false;
        var builder = ImmutableArray.CreateBuilder<ExecutionLogEntry>(_entries.Length);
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
    }
    finally {
      _mutex.Release();
    }
  }

  public async Task<IReadOnlyList<ExecutionLogEntry>> GetSubtreeAsync(string rootId, CancellationToken ct = default) {
    if (string.IsNullOrWhiteSpace(rootId)) return Array.Empty<ExecutionLogEntry>();
    await EnsureEntriesLoadedAsync(ct).ConfigureAwait(false);
    return _entries
      .Where(e => string.Equals(e.Hierarchy.RootExecutionId, rootId, StringComparison.Ordinal))
      .ToList();
  }

  public async Task<ExecutionLogEntry?> GetAsync(string id, CancellationToken ct = default) {
    if (string.IsNullOrWhiteSpace(id)) return null;
    var path = Path.Combine(_dir, id + ".json");
    if (!File.Exists(path)) return null;
    try {
      using var fs = File.OpenRead(path);
      return await JsonSerializer.DeserializeAsync<ExecutionLogEntry>(fs, JsonOptions, ct).ConfigureAwait(false);
    }
    catch (JsonException) {
      // A file left behind by an interrupted write (e.g. the process was killed between
      // File.Create and SerializeAsync completing) is indistinguishable from "not found" here.
      return null;
    }
  }

  public async Task<ExecutionLogPage> QueryAsync(ExecutionLogQuery query, CancellationToken ct = default) {
    query ??= new ExecutionLogQuery();
    var pageSize = Math.Clamp(query.PageSize <= 0 ? 50 : query.PageSize, 1, 200);
    await EnsureEntriesLoadedAsync(ct).ConfigureAwait(false);

    var entries = new List<ExecutionLogEntry>();
    foreach (var item in _entries) {
      ct.ThrowIfCancellationRequested();
      if (query.FromUtc.HasValue && item.TimestampUtc < query.FromUtc.Value) continue;
      if (query.ToUtc.HasValue && item.TimestampUtc > query.ToUtc.Value) continue;
      if (query.RootsOnly && !string.IsNullOrWhiteSpace(item.Hierarchy.ParentExecutionId)) continue;
      if (!string.IsNullOrWhiteSpace(query.FinalStatus) && !string.Equals(item.FinalStatus, query.FinalStatus, StringComparison.OrdinalIgnoreCase)) continue;
      if (!string.IsNullOrWhiteSpace(query.ObjectType) && !string.Equals(item.ObjectRef.ObjectType, query.ObjectType, StringComparison.OrdinalIgnoreCase)) continue;
      if (!string.IsNullOrWhiteSpace(query.ObjectId) && !string.Equals(item.ObjectRef.ObjectId, query.ObjectId, StringComparison.OrdinalIgnoreCase)) continue;
      if (!string.IsNullOrWhiteSpace(query.Origin) && !string.Equals(item.Origin, query.Origin, StringComparison.OrdinalIgnoreCase)) continue;
      if (!string.IsNullOrWhiteSpace(query.FilterStatus) && !ContainsIgnoreCase(item.FinalStatus, query.FilterStatus)) continue;
      if (!string.IsNullOrWhiteSpace(query.FilterObjectName) && !ContainsIgnoreCase(item.ObjectRef.DisplayNameSnapshot, query.FilterObjectName)) continue;
      if (!string.IsNullOrWhiteSpace(query.FilterTimestamp) && !ContainsIgnoreCase(FormatTimestampSearchText(item.TimestampUtc), query.FilterTimestamp)) continue;
      entries.Add(item);
    }

    var sortBy = (query.SortBy ?? string.Empty).Trim().ToUpperInvariant();
    var direction = (query.SortDirection ?? string.Empty).Trim().ToUpperInvariant();
    var ascending = string.Equals(direction, "ASC", StringComparison.Ordinal);

    var ordered = sortBy switch {
      "OBJECTNAME" => ascending
        ? entries.OrderBy(e => e.ObjectRef.DisplayNameSnapshot, StringComparer.OrdinalIgnoreCase).ThenByDescending(e => e.TimestampUtc).ThenByDescending(e => e.Id)
        : entries.OrderByDescending(e => e.ObjectRef.DisplayNameSnapshot, StringComparer.OrdinalIgnoreCase).ThenByDescending(e => e.TimestampUtc).ThenByDescending(e => e.Id),
      "STATUS" => ascending
        ? entries.OrderBy(e => e.FinalStatus, StringComparer.OrdinalIgnoreCase).ThenByDescending(e => e.TimestampUtc).ThenByDescending(e => e.Id)
        : entries.OrderByDescending(e => e.FinalStatus, StringComparer.OrdinalIgnoreCase).ThenByDescending(e => e.TimestampUtc).ThenByDescending(e => e.Id),
      _ => ascending
        ? entries.OrderBy(e => e.TimestampUtc).ThenByDescending(e => e.Id)
        : entries.OrderByDescending(e => e.TimestampUtc).ThenByDescending(e => e.Id)
    };

    var startIndex = 0;
    var pageToken = string.IsNullOrWhiteSpace(query.PageToken) ? query.Cursor : query.PageToken;
    if (!string.IsNullOrWhiteSpace(pageToken)) {
      if (int.TryParse(pageToken, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed >= 0) {
        startIndex = parsed;
      }
    }

    var orderedList = ordered.ToList();

    if (startIndex >= orderedList.Count) {
      return new ExecutionLogPage(Array.Empty<ExecutionLogEntry>(), null);
    }

    var items = orderedList.Skip(startIndex).Take(pageSize).ToList();
    var nextIndex = startIndex + items.Count;
    var nextCursor = nextIndex < orderedList.Count ? nextIndex.ToString(CultureInfo.InvariantCulture) : null;

    return new ExecutionLogPage(items, nextCursor);
  }

  public async Task<ExecutionLogCleanupResult> DeleteExpiredAsync(DateTimeOffset nowUtc, TimeSpan retention, CancellationToken ct = default) {
    if (retention <= TimeSpan.Zero) {
      throw new ArgumentOutOfRangeException(nameof(retention), "The retention period must be more than zero.");
    }

    await EnsureEntriesLoadedAsync(ct).ConfigureAwait(false);

    // Hold the write lock for the full remove step. Without the lock, an AddAsync or UpsertAsync
    // between the read of the list and the set of the new list is lost from the list (feature 198).
    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      var counters = new CleanupCounters();
      var current = _entries;
      var remaining = ImmutableArray.CreateBuilder<ExecutionLogEntry>(current.Length);
      var entryIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      foreach (var entry in current) {
        ct.ThrowIfCancellationRequested();
        entryIds.Add(entry.Id);
        // The age comes from the timestamp and the current period. The stored RetentionExpiresUtc is not used.
        var expired = !string.Equals(entry.FinalStatus, "running", StringComparison.OrdinalIgnoreCase)
          && entry.TimestampUtc + retention <= nowUtc;
        if (expired && TryDelete(Path.Combine(_dir, entry.Id + ".json"), counters)) {
          counters.DeletedEntries++;
        }
        else {
          remaining.Add(entry);
        }
      }

      DeleteStrayFiles(nowUtc, retention, entryIds, counters, ct);

      if (RemoveStepHookForTests is { } hook) {
        await hook().ConfigureAwait(false);
      }

      _entries = remaining.ToImmutable();

      return counters.ToResult();
    }
    finally {
      _mutex.Release();
    }
  }

  // Deletes the file. A file that is already gone counts as deleted. A failure is counted and kept for the next cycle.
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

  public async Task<int> CloseAbandonedRunningAsync(DateTimeOffset processStartUtc, CancellationToken ct = default) {
    await EnsureEntriesLoadedAsync(ct).ConfigureAwait(false);

    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      var closed = 0;
      var current = _entries;
      var updated = ImmutableArray.CreateBuilder<ExecutionLogEntry>(current.Length);
      foreach (var entry in current) {
        ct.ThrowIfCancellationRequested();
        if (ExecutionLogAbandonedRun.IsAbandoned(entry, processStartUtc)) {
          var closedEntry = ExecutionLogAbandonedRun.Close(entry);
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

  // Writes to a sibling temp file and moves it into place, so a process killed mid-write
  // never leaves a truncated/empty file at the real path (the prior contents, if any, stay
  // intact until the move commits). Caller holds _mutex.
  private static async Task WriteEntryFileAsync(string path, ExecutionLogEntry entry, CancellationToken ct) {
    // ".tmp", not ".json.tmp": Win32 directory enumeration can treat a short pattern extension
    // as a legacy 8.3-style prefix match, so a name merely ending differently after ".json" is
    // not a safe way to keep this out of the "*.json" glob used when loading entries.
    var tempPath = Path.ChangeExtension(path, ".tmp");
    using (var fs = File.Create(tempPath)) {
      await JsonSerializer.SerializeAsync(fs, entry, JsonOptions, ct).ConfigureAwait(false);
    }
    File.Move(tempPath, path, overwrite: true);
  }

  private static bool ContainsIgnoreCase(string source, string value)
    => source.Contains(value, StringComparison.OrdinalIgnoreCase);

  private static string FormatTimestampSearchText(DateTimeOffset timestampUtc) {
    var local = timestampUtc.ToLocalTime();
    return $"{local:O} {local:G} {local:g}";
  }

  private async Task EnsureEntriesLoadedAsync(CancellationToken ct) {
    if (_entriesLoaded) {
      return;
    }

    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      if (_entriesLoaded) {
        return;
      }

      var loaded = ImmutableArray.CreateBuilder<ExecutionLogEntry>();
      foreach (var file in Directory.EnumerateFiles(_dir, "*.json")) {
        ct.ThrowIfCancellationRequested();
        ExecutionLogEntry? item;
        try {
          using var fs = File.OpenRead(file);
          item = await JsonSerializer.DeserializeAsync<ExecutionLogEntry>(fs, JsonOptions, ct).ConfigureAwait(false);
        }
        catch (JsonException) {
          // One file left behind by an interrupted write (e.g. the process was killed between
          // File.Create and SerializeAsync completing) must not take the whole log list down.
          continue;
        }
        if (item is not null) {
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
