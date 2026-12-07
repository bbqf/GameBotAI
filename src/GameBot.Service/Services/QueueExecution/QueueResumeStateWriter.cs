using System;
using System.Threading;
using System.Threading.Tasks;
using GameBot.Domain.Queues;

namespace GameBot.Service.Services.QueueExecution;

/// <summary>
/// Writes the resume state of one running queue (feature 226). Many change signals give few writes: a signal sets
/// a flag, and one background task writes the newest state. One gate makes sure that one write runs at a time.
/// A store exception never leaves the writer: it goes to the error callback (log event 7315).
/// </summary>
internal sealed class QueueResumeStateWriter : IDisposable {
  private readonly IQueueResumeStateStore _store;
  private readonly Func<QueueResumeState> _capture;
  private readonly Action<Exception> _onError;
  private readonly SemaphoreSlim _gate = new(1, 1);
  private int _dirty;
  private int _flushScheduled;
  private volatile bool _closed;

  /// <summary>Creates the writer.</summary>
  /// <param name="store">The store that keeps the file.</param>
  /// <param name="capture">Takes the state of the run now.</param>
  /// <param name="onError">Called with each exception of the capture or of the store.</param>
  public QueueResumeStateWriter(IQueueResumeStateStore store, Func<QueueResumeState> capture, Action<Exception> onError) {
    _store = store ?? throw new ArgumentNullException(nameof(store));
    _capture = capture ?? throw new ArgumentNullException(nameof(capture));
    _onError = onError ?? throw new ArgumentNullException(nameof(onError));
  }

  /// <summary>
  /// Asks for a save. It returns at once. When no background write is queued, it starts one. It does nothing after
  /// <see cref="FinishAsync"/>.
  /// </summary>
  public void RequestSave() {
    if (_closed) return;
    Volatile.Write(ref _dirty, 1);
    if (Interlocked.CompareExchange(ref _flushScheduled, 1, 0) != 0) return;
    _ = Task.Run(BackgroundFlushAsync);
  }

  /// <summary>Writes at once when a save was requested and not written yet. A store exception does not leave the method.</summary>
  public async Task SaveNowAsync() {
    if (_closed || Volatile.Read(ref _dirty) == 0) return;
    await FlushAsync().ConfigureAwait(false);
  }

  /// <summary>
  /// Ends the writer. A write that runs finishes first. When <paramref name="saveLast"/> is true, one last write
  /// follows with the newest state. After this call, no write happens, so a later delete of the file stays done.
  /// </summary>
  public async Task FinishAsync(bool saveLast) {
    _closed = true;
    await _gate.WaitAsync().ConfigureAwait(false);
    try {
      if (saveLast) await WriteOnceAsync().ConfigureAwait(false);
    }
    finally {
      _gate.Release();
    }
  }

  private async Task BackgroundFlushAsync() {
    try {
      await FlushAsync().ConfigureAwait(false);
    }
    finally {
      Volatile.Write(ref _flushScheduled, 0);
      // A request that came after the last write but before the flag reset must not be lost.
      if (!_closed && Volatile.Read(ref _dirty) != 0 && Interlocked.CompareExchange(ref _flushScheduled, 1, 0) == 0) {
        _ = Task.Run(BackgroundFlushAsync);
      }
    }
  }

  private async Task FlushAsync() {
    try {
      await _gate.WaitAsync().ConfigureAwait(false);
    }
    catch (ObjectDisposedException) {
      return;
    }
    try {
      while (!_closed && Interlocked.Exchange(ref _dirty, 0) != 0) {
        await WriteOnceAsync().ConfigureAwait(false);
      }
    }
    finally {
      _gate.Release();
    }
  }

  /// <summary>Ends the writer and frees the gate. A save request after this call does nothing.</summary>
  public void Dispose() {
    _closed = true;
    _gate.Dispose();
  }

  private async Task WriteOnceAsync() {
    try {
      Volatile.Write(ref _dirty, 0);
      var state = _capture();
      await _store.SaveAsync(state).ConfigureAwait(false);
    }
    catch (Exception ex) {
      _onError(ex);
    }
  }
}
