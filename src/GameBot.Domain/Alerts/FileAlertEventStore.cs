using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;

namespace GameBot.Domain.Alerts;

/// <summary>
/// The store of the alert events (feature 215). All events of the retention period are in memory. The
/// disk holds one JSON Lines file for each UTC day in <c>&lt;storageRoot&gt;\alert-events</c>.
/// </summary>
public sealed class FileAlertEventStore : IAlertEventStore, IDisposable {
  private const string FilePrefix = "alert-events-";
  private const string FileExtension = ".jsonl";
  private const string DayFormat = "yyyyMMdd";

  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) {
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
  };

  private readonly string _directory;
  private readonly object _memoryLock = new();
  private readonly SemaphoreSlim _fileLock = new(1, 1);
  private readonly Channel<AlertEvent> _pending = Channel.CreateUnbounded<AlertEvent>(new UnboundedChannelOptions {
    SingleReader = true
  });

  private ImmutableArray<AlertEvent> _events = ImmutableArray<AlertEvent>.Empty;
  private bool _loaded;

  // The time of the last clear. An event at or before this time is not kept and not written.
  private DateTimeOffset _clearedAtUtc = DateTimeOffset.MinValue;

  /// <summary>Makes a store for the folder <c>&lt;storageRoot&gt;\alert-events</c>.</summary>
  /// <param name="storageRoot">The data folder.</param>
  public FileAlertEventStore(string storageRoot) {
    _directory = Path.Combine(storageRoot, "alert-events");
  }

  /// <summary>
  /// Called at load for each file that has lines that cannot be read. The first value is the file name.
  /// The second value is the count of skipped lines.
  /// </summary>
  public Action<string, int>? OnSkippedLines { get; set; }

  /// <summary>Releases the file lock.</summary>
  public void Dispose() => _fileLock.Dispose();

  /// <inheritdoc />
  public ChannelReader<AlertEvent> PendingWrites => _pending.Reader;

  /// <inheritdoc />
  public void Append(AlertEvent e) {
    try {
      ArgumentNullException.ThrowIfNull(e);
      lock (_memoryLock) {
        if (e.OccurredAtUtc <= _clearedAtUtc) return;
        _events = Insert(_events, e);
      }

      _pending.Writer.TryWrite(e);
    }
    catch (Exception) {
      // The store must never stop a send (FR-007). The caller has no use for the error.
    }
  }

  /// <inheritdoc />
  public IReadOnlyList<AlertEvent> Snapshot() {
    EnsureLoaded();
    lock (_memoryLock) {
      return _events;
    }
  }

  /// <inheritdoc />
  public Task EnsureLoadedAsync(CancellationToken ct) {
    ct.ThrowIfCancellationRequested();
    EnsureLoaded();
    return Task.CompletedTask;
  }

  /// <inheritdoc />
  public async Task WriteAsync(AlertEvent e, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(e);
    var path = FilePathOfDay(e.OccurredAtUtc);
    var line = JsonSerializer.Serialize(e, JsonOptions) + "\n";
    await _fileLock.WaitAsync(ct).ConfigureAwait(false);
    try {
      // The clear also holds the file lock, so this value cannot change during the write.
      if (e.OccurredAtUtc <= _clearedAtUtc) return;
      Directory.CreateDirectory(_directory);
      var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read, 4096, useAsync: true);
      await using (stream.ConfigureAwait(false)) {
        await stream.WriteAsync(Encoding.UTF8.GetBytes(line), ct).ConfigureAwait(false);
      }
    }
    finally {
      _fileLock.Release();
    }
  }

  /// <inheritdoc />
  public async Task<int> DeleteOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken ct) {
    EnsureLoaded();
    var cutoff = cutoffUtc.ToUniversalTime();
    var cutoffDay = cutoff.UtcDateTime.Date;

    await _fileLock.WaitAsync(ct).ConfigureAwait(false);
    try {
      if (Directory.Exists(_directory)) {
        foreach (var file in Directory.GetFiles(_directory, FilePrefix + "*" + FileExtension)) {
          ct.ThrowIfCancellationRequested();
          if (!TryDayOfFile(file, out var day)) continue;
          if (day < cutoffDay) {
            File.Delete(file);
          }
          else if (day == cutoffDay) {
            RewriteBoundaryFile(file, cutoff);
          }
        }
      }

      lock (_memoryLock) {
        var kept = _events.Where(x => x.OccurredAtUtc >= cutoff).ToImmutableArray();
        var removed = _events.Length - kept.Length;
        _events = kept;
        return removed;
      }
    }
    finally {
      _fileLock.Release();
    }
  }

  /// <inheritdoc />
  public async Task<int> ClearAsync(CancellationToken ct) {
    EnsureLoaded();
    await _fileLock.WaitAsync(ct).ConfigureAwait(false);
    try {
      var cutoff = DateTimeOffset.UtcNow;

      // The files go first. When a delete fails, the memory does not change and the call throws.
      if (Directory.Exists(_directory)) {
        foreach (var file in Directory.GetFiles(_directory, FilePrefix + "*" + FileExtension)) {
          ct.ThrowIfCancellationRequested();
          if (TryDayOfFile(file, out _)) File.Delete(file);
        }
      }

      int removed;
      ImmutableArray<AlertEvent> kept;
      lock (_memoryLock) {
        _clearedAtUtc = cutoff;
        kept = _events.Where(x => x.OccurredAtUtc > cutoff).ToImmutableArray();
        removed = _events.Length - kept.Length;
        _events = kept;
      }

      // An event with a time after the clear stays. Write it again, because its file is deleted.
      foreach (var e in kept) {
        Directory.CreateDirectory(_directory);
        await File.AppendAllTextAsync(FilePathOfDay(e.OccurredAtUtc), JsonSerializer.Serialize(e, JsonOptions) + "\n", new UTF8Encoding(false), ct).ConfigureAwait(false);
      }

      return removed;
    }
    finally {
      _fileLock.Release();
    }
  }

  private static void RewriteBoundaryFile(string file, DateTimeOffset cutoff) {
    var kept = new List<string>();
    var changed = false;
    foreach (var line in File.ReadLines(file)) {
      if (string.IsNullOrWhiteSpace(line)) continue;
      if (TryParse(line, out var e) && e.OccurredAtUtc >= cutoff) {
        kept.Add(line);
      }
      else {
        changed = true;
      }
    }

    if (!changed) return;
    var temp = file + ".tmp";
    File.WriteAllLines(temp, kept, new UTF8Encoding(false));
    File.Move(temp, file, overwrite: true);
  }

  private void EnsureLoaded() {
    lock (_memoryLock) {
      if (_loaded) return;
    }

    var loaded = new List<AlertEvent>();
    var skipped = new List<(string File, int Count)>();
    if (Directory.Exists(_directory)) {
      var files = Directory.GetFiles(_directory, FilePrefix + "*" + FileExtension)
        .Where(f => TryDayOfFile(f, out _))
        .OrderBy(f => f, StringComparer.Ordinal);
      foreach (var file in files) {
        var bad = 0;
        foreach (var line in ReadLinesShared(file)) {
          if (string.IsNullOrWhiteSpace(line)) continue;
          if (TryParse(line, out var e)) {
            loaded.Add(e);
          }
          else {
            bad++;
          }
        }

        if (bad > 0) skipped.Add((Path.GetFileName(file), bad));
      }
    }

    var report = false;
    lock (_memoryLock) {
      if (!_loaded) {
        var known = new HashSet<string>(_events.Select(x => x.Id), StringComparer.Ordinal);
        var merged = _events.AddRange(loaded.Where(x => known.Add(x.Id)));
        _events = merged.OrderBy(x => x.OccurredAtUtc).ToImmutableArray();
        _loaded = true;
        report = true;
      }
    }

    if (!report) return;
    foreach (var (file, count) in skipped) {
      try {
        OnSkippedLines?.Invoke(file, count);
      }
      catch (Exception) {
        // The warning callback must not stop the load.
      }
    }
  }

  private static IEnumerable<string> ReadLinesShared(string path) {
    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
    using var reader = new StreamReader(stream, Encoding.UTF8);
    while (reader.ReadLine() is { } line) yield return line;
  }

  private static ImmutableArray<AlertEvent> Insert(ImmutableArray<AlertEvent> events, AlertEvent e) {
    var index = events.Length;
    while (index > 0 && events[index - 1].OccurredAtUtc > e.OccurredAtUtc) index--;
    return events.Insert(index, e);
  }

  private static bool TryParse(string line, out AlertEvent e) {
    try {
      var parsed = JsonSerializer.Deserialize<AlertEvent>(line, JsonOptions);
      if (parsed is not null && !string.IsNullOrEmpty(parsed.Id)) {
        e = parsed;
        return true;
      }
    }
    catch (JsonException) {
      // A broken line is skipped.
    }

    e = null!;
    return false;
  }

  private string FilePathOfDay(DateTimeOffset at) =>
    Path.Combine(_directory, FilePrefix + at.UtcDateTime.ToString(DayFormat, CultureInfo.InvariantCulture) + FileExtension);

  private static bool TryDayOfFile(string path, out DateTime day) {
    var name = Path.GetFileName(path);
    day = default;
    if (!name.StartsWith(FilePrefix, StringComparison.Ordinal) || !name.EndsWith(FileExtension, StringComparison.Ordinal)) return false;
    var part = name.Substring(FilePrefix.Length, name.Length - FilePrefix.Length - FileExtension.Length);
    return DateTime.TryParseExact(part, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
  }
}
