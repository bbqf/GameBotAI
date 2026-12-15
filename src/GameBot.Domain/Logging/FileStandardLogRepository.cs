using System.Globalization;
using System.Text.Json;

namespace GameBot.Domain.Logging;

/// <summary>
/// Keeps the standard log in one file for each entry: <c>&lt;storageRoot&gt;/standard-logs/&lt;Id&gt;.json</c>.
/// The store loads the entries one time and keeps them in memory, in a dictionary with the key Id.
/// Feature 229: a write sets one item. It does not copy the full list. An entry has no details, so
/// its size is small.
/// </summary>
public sealed class FileStandardLogRepository : IStandardLogRepository, IStandardLogStoreStats, IDisposable {
  /// <summary>The message of an entry that was still running when the service stopped.</summary>
  public const string AbandonedMessage = "The service stopped before the run ended.";

  private readonly string _dir;
  private readonly SemaphoreSlim _mutex = new(1, 1);
  // All reads and writes of _entries occur while the store holds _mutex.
  private readonly Dictionary<string, StandardLogEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
  private volatile bool _entriesLoaded;
  private volatile int _entryCount;
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) {
    WriteIndented = true
  };

  /// <summary>Test hook. Replaces the delete of a file, so a test can simulate a locked file.</summary>
  internal Action<string> DeleteFileForTests { get; set; } = File.Delete;

  public FileStandardLogRepository(string storageRoot) {
    _dir = Path.Combine(storageRoot, "standard-logs");
    Directory.CreateDirectory(_dir);
  }

  /// <inheritdoc />
  public int EntryCount => _entriesLoaded ? _entryCount : 0;

  public async Task UpsertAsync(StandardLogEntry entry, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(entry);
    await EnsureEntriesLoadedAsync(ct).ConfigureAwait(false);
    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      await WriteEntryFileAsync(Path.Combine(_dir, entry.Id + ".json"), entry, ct).ConfigureAwait(false);
      _entries[entry.Id] = entry;
      _entryCount = _entries.Count;
    }
    finally {
      _mutex.Release();
    }
  }

  public async Task<StandardLogEntry?> GetAsync(string id, CancellationToken ct = default) {
    if (string.IsNullOrWhiteSpace(id)) return null;
    await EnsureEntriesLoadedAsync(ct).ConfigureAwait(false);
    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      return _entries.TryGetValue(id, out var entry) && string.Equals(entry.Id, id, StringComparison.Ordinal) ? entry : null;
    }
    finally {
      _mutex.Release();
    }
  }

  public async Task<StandardLogPage> QueryAsync(StandardLogQuery query, CancellationToken ct = default) {
    query ??= new StandardLogQuery();
    var pageSize = Math.Clamp(query.PageSize <= 0 ? 50 : query.PageSize, 1, 200);
    await EnsureEntriesLoadedAsync(ct).ConfigureAwait(false);

    var kind = string.IsNullOrWhiteSpace(query.Kind) ? StandardLogKinds.Sequence : query.Kind;
    var matches = new List<StandardLogEntry>();
    await _mutex.WaitAsync(ct).ConfigureAwait(false);
    try {
      foreach (var item in _entries.Values) {
        ct.ThrowIfCancellationRequested();
        if (!string.Equals(item.Kind, kind, StringComparison.OrdinalIgnoreCase)) continue;
        if (!string.IsNullOrWhiteSpace(query.QueueId) && !string.Equals(item.QueueId, query.QueueId, StringComparison.Ordinal)) continue;
        if (!string.IsNullOrWhiteSpace(query.Origin) && !string.Equals(item.Origin, query.Origin, StringComparison.OrdinalIgnoreCase)) continue;
        if (!string.IsNullOrWhiteSpace(query.FilterObjectName)
            && !ContainsIgnoreCase(item.SequenceName, query.FilterObjectName)
            && !ContainsIgnoreCase(item.QueueName, query.FilterObjectName)
            // An install or emulator entry has no sequence name. Its message has the game name or the emulator name.
            && !((string.Equals(item.Kind, StandardLogKinds.Install, StringComparison.OrdinalIgnoreCase) || string.Equals(item.Kind, StandardLogKinds.Emulator, StringComparison.OrdinalIgnoreCase)) && ContainsIgnoreCase(item.Message, query.FilterObjectName))) continue;
        if (!string.IsNullOrWhiteSpace(query.FilterStatus) && !MatchesStatus(item, query.FilterStatus)) continue;
        if (!string.IsNullOrWhiteSpace(query.FilterTimestamp) && !ContainsIgnoreCase(FormatTimestampSearchText(item.StartedAtUtc), query.FilterTimestamp)) continue;
        matches.Add(item);
      }
    }
    finally {
      _mutex.Release();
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
      var removed = new List<string>();
      foreach (var entry in _entries.Values) {
        ct.ThrowIfCancellationRequested();
        var expired = !string.Equals(entry.Result, StandardLogResults.Running, StringComparison.OrdinalIgnoreCase)
          && entry.StartedAtUtc + retention <= nowUtc;
        if (expired && TryDelete(Path.Combine(_dir, entry.Id + ".json"), counters)) {
          counters.DeletedEntries++;
          removed.Add(entry.Id);
        }
      }

      foreach (var id in removed) {
        _entries.Remove(id);
      }
      _entryCount = _entries.Count;

      DeleteStrayFiles(nowUtc, retention, counters, ct);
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
      var candidates = _entries.Values
        .Where(entry => string.Equals(entry.Result, StandardLogResults.Running, StringComparison.OrdinalIgnoreCase)
          && entry.StartedAtUtc < processStartUtc)
        .ToList();
      foreach (var entry in candidates) {
        ct.ThrowIfCancellationRequested();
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
        _entries[entry.Id] = closedEntry;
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

  // Deletes old .tmp files and old .json files that are not an entry in the list (broken files). The caller holds _mutex.
  private void DeleteStrayFiles(DateTimeOffset nowUtc, TimeSpan retention, CleanupCounters counters, CancellationToken ct) {
    var candidates = Directory.EnumerateFiles(_dir)
      .Where(f => {
        var ext = Path.GetExtension(f);
        if (string.Equals(ext, ".tmp", StringComparison.OrdinalIgnoreCase)) return true;
        return string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase)
          && !_entries.ContainsKey(Path.GetFileNameWithoutExtension(f));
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
          _entries[item.Id] = item;
        }
      }

      _entryCount = _entries.Count;
      _entriesLoaded = true;
    }
    finally {
      _mutex.Release();
    }
  }
}
