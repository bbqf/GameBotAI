using System.Globalization;
using System.Text.Json;

namespace GameBot.Domain.Logging;

/// <summary>
/// Keeps the execution log in one file for each entry: <c>&lt;storageRoot&gt;/execution-logs/&lt;Id&gt;.json</c>.
/// Feature 229: the store keeps only a small summary of each entry in memory. It reads the full entry
/// from its file when a caller needs the details.
/// </summary>
public sealed class FileExecutionLogRepository : IExecutionLogRepository, IExecutionLogStoreStats, IDisposable {
  private const int MaxParallelFileReads = 8;
  private const int FileReadAttempts = 3;
  private static readonly TimeSpan FileReadRetryDelay = TimeSpan.FromMilliseconds(20);

  private readonly string _dir;
  private readonly SemaphoreSlim _mutex = new(1, 1);
  // All reads and writes of _summaries and _pool occur while the store holds _mutex.
  private readonly Dictionary<string, ExecutionLogSummary> _summaries = new(StringComparer.OrdinalIgnoreCase);
  private readonly Dictionary<string, string> _pool = new(StringComparer.Ordinal);
  private volatile bool _entriesLoaded;
  private volatile int _summaryCount;
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) {
    WriteIndented = true
  };

  /// <summary>
  /// Test hook. Runs inside the remove step of DeleteExpiredAsync, after the delete of the expired files
  /// and before the remove of their summaries.
  /// </summary>
  internal Func<Task>? RemoveStepHookForTests { get; set; }

  /// <summary>Test hook. Replaces the delete of a file, so a test can simulate a locked file.</summary>
  internal Action<string> DeleteFileForTests { get; set; } = File.Delete;

  public FileExecutionLogRepository(string storageRoot) {
    _dir = Path.Combine(storageRoot, "execution-logs");
    Directory.CreateDirectory(_dir);
  }

  /// <inheritdoc />
  public int SummaryCount => _entriesLoaded ? _summaryCount : 0;

  public async Task AddAsync(ExecutionLogEntry entry, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(entry);
    await WriteAndSetAsync(entry, ct).ConfigureAwait(false);
  }

  public async Task UpsertAsync(ExecutionLogEntry entry, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(entry);
    await WriteAndSetAsync(entry, ct).ConfigureAwait(false);
  }

  // Writes the file. When the store is loaded, sets the summary of the entry. The dictionary is not copied.
  private async Task WriteAndSetAsync(ExecutionLogEntry entry, CancellationToken ct) {
    var path = Path.Combine(_dir, entry.Id + ".json");
    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      await WriteEntryFileAsync(path, entry, ct).ConfigureAwait(false);
      if (_entriesLoaded) {
        SetSummary(ExecutionLogSummary.From(entry));
      }
    }
    finally {
      _mutex.Release();
    }
  }

  public async Task<IReadOnlyList<ExecutionLogEntry>> GetSubtreeAsync(string rootId, CancellationToken ct = default) {
    if (string.IsNullOrWhiteSpace(rootId)) return Array.Empty<ExecutionLogEntry>();
    await EnsureEntriesLoadedAsync(ct).ConfigureAwait(false);

    string[] ids;
    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      ids = _summaries.Values
        .Where(s => string.Equals(s.RootExecutionId, rootId, StringComparison.Ordinal))
        .OrderBy(s => s.TimestampUtc)
        .ThenBy(s => s.Id, StringComparer.Ordinal)
        .Select(s => s.Id)
        .ToArray();
    }
    finally {
      _mutex.Release();
    }

    return await ReadEntriesAsync(ids, ct).ConfigureAwait(false);
  }

  public async Task<ExecutionLogEntry?> GetAsync(string id, CancellationToken ct = default) {
    if (string.IsNullOrWhiteSpace(id)) return null;
    var (entry, _) = await ReadEntryFileAsync(id, ct).ConfigureAwait(false);
    return entry;
  }

  public async Task<ExecutionLogPage> QueryAsync(ExecutionLogQuery query, CancellationToken ct = default) {
    query ??= new ExecutionLogQuery();
    var pageSize = Math.Clamp(query.PageSize <= 0 ? 50 : query.PageSize, 1, 200);
    await EnsureEntriesLoadedAsync(ct).ConfigureAwait(false);

    var startIndex = 0;
    var pageToken = string.IsNullOrWhiteSpace(query.PageToken) ? query.Cursor : query.PageToken;
    if (!string.IsNullOrWhiteSpace(pageToken)
        && int.TryParse(pageToken, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
        && parsed >= 0) {
      startIndex = parsed;
    }

    string[] pageIds;
    string? nextCursor;
    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      var matches = new List<ExecutionLogSummary>();
      foreach (var item in _summaries.Values) {
        ct.ThrowIfCancellationRequested();
        if (Matches(item, query)) matches.Add(item);
      }

      var ordered = Order(matches, query).ToList();
      if (startIndex >= ordered.Count) {
        return new ExecutionLogPage(Array.Empty<ExecutionLogEntry>(), null);
      }

      pageIds = ordered.Skip(startIndex).Take(pageSize).Select(s => s.Id).ToArray();
      var nextIndex = startIndex + pageIds.Length;
      nextCursor = nextIndex < ordered.Count ? nextIndex.ToString(CultureInfo.InvariantCulture) : null;
    }
    finally {
      _mutex.Release();
    }

    var items = await ReadEntriesAsync(pageIds, ct).ConfigureAwait(false);
    return new ExecutionLogPage(items, nextCursor);
  }

  private static bool Matches(ExecutionLogSummary item, ExecutionLogQuery query) {
    if (query.FromUtc.HasValue && item.TimestampUtc < query.FromUtc.Value) return false;
    if (query.ToUtc.HasValue && item.TimestampUtc > query.ToUtc.Value) return false;
    if (query.RootsOnly && !string.IsNullOrWhiteSpace(item.ParentExecutionId)) return false;
    if (!string.IsNullOrWhiteSpace(query.FinalStatus) && !string.Equals(item.FinalStatus, query.FinalStatus, StringComparison.OrdinalIgnoreCase)) return false;
    if (!string.IsNullOrWhiteSpace(query.ObjectType) && !string.Equals(item.ObjectType, query.ObjectType, StringComparison.OrdinalIgnoreCase)) return false;
    if (!string.IsNullOrWhiteSpace(query.ObjectId) && !string.Equals(item.ObjectId, query.ObjectId, StringComparison.OrdinalIgnoreCase)) return false;
    if (!string.IsNullOrWhiteSpace(query.Origin) && !string.Equals(item.Origin, query.Origin, StringComparison.OrdinalIgnoreCase)) return false;
    if (!string.IsNullOrWhiteSpace(query.FilterStatus) && !ContainsIgnoreCase(item.FinalStatus, query.FilterStatus)) return false;
    if (!string.IsNullOrWhiteSpace(query.FilterObjectName) && !ContainsIgnoreCase(item.DisplayNameSnapshot, query.FilterObjectName)) return false;
    if (!string.IsNullOrWhiteSpace(query.FilterTimestamp) && !ContainsIgnoreCase(FormatTimestampSearchText(item.TimestampUtc), query.FilterTimestamp)) return false;
    return true;
  }

  private static IOrderedEnumerable<ExecutionLogSummary> Order(List<ExecutionLogSummary> entries, ExecutionLogQuery query) {
    var sortBy = (query.SortBy ?? string.Empty).Trim().ToUpperInvariant();
    var direction = (query.SortDirection ?? string.Empty).Trim().ToUpperInvariant();
    var ascending = string.Equals(direction, "ASC", StringComparison.Ordinal);

    return sortBy switch {
      "OBJECTNAME" => ascending
        ? entries.OrderBy(e => e.DisplayNameSnapshot, StringComparer.OrdinalIgnoreCase).ThenByDescending(e => e.TimestampUtc).ThenByDescending(e => e.Id)
        : entries.OrderByDescending(e => e.DisplayNameSnapshot, StringComparer.OrdinalIgnoreCase).ThenByDescending(e => e.TimestampUtc).ThenByDescending(e => e.Id),
      "STATUS" => ascending
        ? entries.OrderBy(e => e.FinalStatus, StringComparer.OrdinalIgnoreCase).ThenByDescending(e => e.TimestampUtc).ThenByDescending(e => e.Id)
        : entries.OrderByDescending(e => e.FinalStatus, StringComparer.OrdinalIgnoreCase).ThenByDescending(e => e.TimestampUtc).ThenByDescending(e => e.Id),
      _ => ascending
        ? entries.OrderBy(e => e.TimestampUtc).ThenByDescending(e => e.Id)
        : entries.OrderByDescending(e => e.TimestampUtc).ThenByDescending(e => e.Id)
    };
  }

  // Reads the full entries of the ids, at most MaxParallelFileReads at the same time, and keeps the order of
  // the ids. A missing or damaged file removes its summary and is not in the result.
  private async Task<IReadOnlyList<ExecutionLogEntry>> ReadEntriesAsync(string[] ids, CancellationToken ct) {
    if (ids.Length == 0) return Array.Empty<ExecutionLogEntry>();
    var results = new ExecutionLogEntry?[ids.Length];
    var gone = new System.Collections.Concurrent.ConcurrentBag<string>();
    await Parallel.ForEachAsync(
      Enumerable.Range(0, ids.Length),
      new ParallelOptions { MaxDegreeOfParallelism = MaxParallelFileReads, CancellationToken = ct },
      async (index, token) => {
        var (entry, isGone) = await ReadEntryFileAsync(ids[index], token).ConfigureAwait(false);
        results[index] = entry;
        if (isGone) gone.Add(ids[index]);
      }).ConfigureAwait(false);

    if (!gone.IsEmpty) {
      await RemoveSummariesAsync(gone, ct).ConfigureAwait(false);
    }

    var list = new List<ExecutionLogEntry>(ids.Length);
    foreach (var entry in results) {
      if (entry is not null) list.Add(entry);
    }

    return list;
  }

  private async Task RemoveSummariesAsync(IEnumerable<string> ids, CancellationToken ct) {
    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      foreach (var id in ids) {
        // A write after the failed read can make a new valid file. Keep the summary when the file is valid now.
        var path = Path.Combine(_dir, id + ".json");
        try {
          if (!File.Exists(path) || await TryReadSummaryAsync(path, ct).ConfigureAwait(false) is null) {
            _summaries.Remove(id);
          }
        }
        catch (IOException) {
          // The file is locked. Keep the summary. The next read tries again.
        }
      }
      _summaryCount = _summaries.Count;
    }
    finally {
      _mutex.Release();
    }
  }

  // Reads one entry file. IsGone is true when the file does not exist or is damaged. A file that another
  // process holds for a short time (a write that moves a new file into place) is read again.
  private async Task<(ExecutionLogEntry? Entry, bool IsGone)> ReadEntryFileAsync(string id, CancellationToken ct) {
    var path = Path.Combine(_dir, id + ".json");
    for (var attempt = 1; ; attempt++) {
      if (!File.Exists(path)) return (null, true);
      try {
        using var fs = File.OpenRead(path);
        var entry = await JsonSerializer.DeserializeAsync<ExecutionLogEntry>(fs, JsonOptions, ct).ConfigureAwait(false);
        return (entry, entry is null);
      }
      catch (JsonException) {
        // A file left behind by an interrupted write (e.g. the process was killed between
        // File.Create and SerializeAsync completing) is indistinguishable from "not found" here.
        return (null, true);
      }
      catch (FileNotFoundException) {
        return (null, true);
      }
      catch (IOException) when (attempt < FileReadAttempts) {
        await Task.Delay(FileReadRetryDelay, ct).ConfigureAwait(false);
      }
      catch (IOException) {
        // The file stays locked. Keep the summary, so the next request can read it.
        return (null, false);
      }
    }
  }

  public async Task<ExecutionLogCleanupResult> DeleteExpiredAsync(DateTimeOffset nowUtc, TimeSpan retention, CancellationToken ct = default) {
    if (retention <= TimeSpan.Zero) {
      throw new ArgumentOutOfRangeException(nameof(retention), "The retention period must be more than zero.");
    }

    await EnsureEntriesLoadedAsync(ct).ConfigureAwait(false);

    // Hold the write lock for the full remove step. Without the lock, an AddAsync or UpsertAsync
    // during the remove step can be lost from the summaries (feature 198).
    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      var counters = new CleanupCounters();
      var removed = new List<string>();
      foreach (var summary in _summaries.Values) {
        ct.ThrowIfCancellationRequested();
        // The age comes from the timestamp and the current period. The stored RetentionExpiresUtc is not used.
        var expired = !string.Equals(summary.FinalStatus, "running", StringComparison.OrdinalIgnoreCase)
          && summary.TimestampUtc + retention <= nowUtc;
        if (expired && TryDelete(Path.Combine(_dir, summary.Id + ".json"), counters)) {
          counters.DeletedEntries++;
          removed.Add(summary.Id);
        }
      }

      if (RemoveStepHookForTests is { } hook) {
        await hook().ConfigureAwait(false);
      }

      foreach (var id in removed) {
        _summaries.Remove(id);
      }
      _summaryCount = _summaries.Count;

      DeleteStrayFiles(nowUtc, retention, counters, ct);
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

  // Deletes old .tmp files and old .json files that have no summary (broken files). The caller holds _mutex.
  private void DeleteStrayFiles(DateTimeOffset nowUtc, TimeSpan retention, CleanupCounters counters, CancellationToken ct) {
    var candidates = Directory.EnumerateFiles(_dir)
      .Where(f => {
        var ext = Path.GetExtension(f);
        if (string.Equals(ext, ".tmp", StringComparison.OrdinalIgnoreCase)) return true;
        return string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase)
          && !_summaries.ContainsKey(Path.GetFileNameWithoutExtension(f));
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
      var candidates = _summaries.Values
        .Where(s => string.Equals(s.FinalStatus, "running", StringComparison.OrdinalIgnoreCase)
          && s.TimestampUtc < processStartUtc)
        .Select(s => s.Id)
        .ToList();

      var closed = 0;
      foreach (var id in candidates) {
        ct.ThrowIfCancellationRequested();
        var (entry, isGone) = await ReadEntryFileAsync(id, ct).ConfigureAwait(false);
        if (entry is null) {
          if (isGone) {
            _summaries.Remove(id);
            _summaryCount = _summaries.Count;
          }
          continue;
        }

        if (!ExecutionLogAbandonedRun.IsAbandoned(entry, processStartUtc)) continue;
        var closedEntry = ExecutionLogAbandonedRun.Close(entry);
        await WriteEntryFileAsync(Path.Combine(_dir, id + ".json"), closedEntry, ct).ConfigureAwait(false);
        SetSummary(ExecutionLogSummary.From(closedEntry));
        closed++;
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

  // Sets the summary with pooled strings, so equal values use one string instance. The caller holds _mutex.
  private void SetSummary(ExecutionLogSummary summary) {
    var pooled = summary with {
      FinalStatus = Pool(summary.FinalStatus),
      ObjectType = Pool(summary.ObjectType),
      ObjectId = Pool(summary.ObjectId),
      DisplayNameSnapshot = Pool(summary.DisplayNameSnapshot),
      RootExecutionId = ShareId(summary.RootExecutionId, summary.Id),
      ParentExecutionId = summary.ParentExecutionId is null ? null : ShareId(summary.ParentExecutionId, summary.Id),
      Origin = summary.Origin is null ? null : Pool(summary.Origin)
    };
    _summaries[pooled.Id] = pooled;
    _summaryCount = _summaries.Count;
  }

  // Uses the id string of the entry itself or of the referenced entry, when it is in memory. The ids are not
  // put into the pool, because the pool keeps its strings for all time and the ids change with each run.
  private string ShareId(string referencedId, string ownId) {
    if (string.Equals(referencedId, ownId, StringComparison.Ordinal)) return ownId;
    return _summaries.TryGetValue(referencedId, out var referenced)
      && string.Equals(referenced.Id, referencedId, StringComparison.Ordinal)
      ? referenced.Id
      : referencedId;
  }

  // Keeps one instance of each value. Use it only for values with a small number of different values:
  // status, object type, object id, object name, and origin.
  private string Pool(string value) {
    if (_pool.TryGetValue(value, out var existing)) return existing;
    _pool[value] = value;
    return value;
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

  // Reads the summary part of one file. Returns null for a damaged or incomplete file.
  private static async Task<ExecutionLogSummary?> TryReadSummaryAsync(string file, CancellationToken ct) {
    try {
      using var fs = File.OpenRead(file);
      var item = await JsonSerializer.DeserializeAsync<ExecutionLogSummaryFile>(fs, JsonOptions, ct).ConfigureAwait(false);
      return item?.ToSummary();
    }
    catch (JsonException) {
      // One file left behind by an interrupted write must not take the whole log list down.
      return null;
    }
    catch (FileNotFoundException) {
      return null;
    }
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

      foreach (var file in Directory.EnumerateFiles(_dir, "*.json")) {
        ct.ThrowIfCancellationRequested();
        var summary = await TryReadSummaryAsync(file, ct).ConfigureAwait(false);
        if (summary is not null) {
          SetSummary(summary);
        }
      }

      _entriesLoaded = true;
    }
    finally {
      _mutex.Release();
    }
  }
}
