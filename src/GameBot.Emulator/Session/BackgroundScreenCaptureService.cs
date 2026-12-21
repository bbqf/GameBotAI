using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using GameBot.Domain.Sessions;
using GameBot.Emulator.Adb;
using Microsoft.Extensions.Logging;

namespace GameBot.Emulator.Session;

/// <summary>
/// Manages per-session background capture loops that continuously capture ADB screenshots
/// and cache the latest frame in both PNG and Bitmap formats for instant consumer access.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class BackgroundScreenCaptureService : IDisposable {
  private readonly ConcurrentDictionary<string, SessionCaptureLoop> _loops = new(StringComparer.OrdinalIgnoreCase);
  private readonly Func<string, IAdbScreenCaptureProvider> _captureProviderFactory;
  private volatile int _captureIntervalMs;
  private readonly ILogger<BackgroundScreenCaptureService> _logger;
  // Feature 106: the liveness data of each session, and the time limit of one capture.
  private readonly IDeviceLivenessTracker? _tracker;
  private readonly int _captureTimeoutMs;
  // Feature 121: at most one unfinished capture for each device, and the pace of the device check.
  private readonly DeviceCaptureGate _gate;
  private readonly int _suspectCheckIntervalMs;
  private readonly int _transportCheckTimeoutMs;
  // Feature 197: the longest time of a stale repeat run (before the effective limit is applied).
  private readonly int _frameMaxAgeMs;
  // Feature 229: the idle time before a loop pauses. 0 means that the loops never pause.
  private volatile int _idleStopMs;
  private bool _disposed;

  /// <summary>
  /// Creates a new background screen capture service.
  /// </summary>
  /// <param name="captureProviderFactory">Factory that creates an ADB capture provider for a given device serial.</param>
  /// <param name="captureIntervalMs">Target capture interval in milliseconds (minimum 50ms).</param>
  /// <param name="logger">Logger instance.</param>
  /// <param name="tracker">Optional. Receives the capture data of each loop (feature 106).</param>
  /// <param name="livenessOptions">Optional. Gives the time limit of one capture (feature 106).</param>
  /// <param name="gate">Optional. The capture gate of the service (feature 121). A private gate is used when null.</param>
  /// <param name="captureIdleStopSeconds">
  /// Optional. The idle time in seconds before a loop pauses (feature 229). 0 (the default) means that the loops never pause.
  /// </param>
  public BackgroundScreenCaptureService(
      Func<string, IAdbScreenCaptureProvider> captureProviderFactory,
      int captureIntervalMs,
      ILogger<BackgroundScreenCaptureService> logger,
      IDeviceLivenessTracker? tracker = null,
      DeviceLivenessOptions? livenessOptions = null,
      DeviceCaptureGate? gate = null,
      int captureIdleStopSeconds = 0) {
    _captureProviderFactory = captureProviderFactory ?? throw new ArgumentNullException(nameof(captureProviderFactory));
    _captureIntervalMs = Math.Max(50, captureIntervalMs);
    _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    _tracker = tracker;
    var normalized = (livenessOptions ?? new DeviceLivenessOptions()).Normalized();
    _captureTimeoutMs = normalized.CaptureTimeoutMs;
    _suspectCheckIntervalMs = normalized.CaptureStallLimitMs;
    _transportCheckTimeoutMs = normalized.TransportCheckTimeoutMs;
    _frameMaxAgeMs = normalized.FrameMaxAgeMs;
    _gate = gate ?? new DeviceCaptureGate();
    _idleStopMs = ToIdleStopMs(captureIdleStopSeconds);
  }

  /// <summary>
  /// Test hook (feature 229). Sets the idle time in milliseconds before a loop pauses, for loops that start after the call.
  /// </summary>
  internal int IdleStopMsForTests {
    set => _idleStopMs = Math.Max(0, value);
  }

  private static int ToIdleStopMs(int seconds) => seconds <= 0 ? 0 : (int)Math.Min(int.MaxValue, seconds * 1000L);

  /// <summary>Starts a background capture loop for the given session and device.</summary>
  public void StartCapture(string sessionId, string deviceSerial) {
    ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
    ArgumentException.ThrowIfNullOrWhiteSpace(deviceSerial);
    ObjectDisposedException.ThrowIf(_disposed, this);

    // Stop existing loop for this session if any
    if (_loops.TryRemove(sessionId, out var existing)) {
      existing.Dispose();
      BackgroundCaptureLog.LoopRestarted(_logger, sessionId);
    }

    // Feature 121 (R-013): a new loop for the serial is a repair of the device, so it clears Suspect.
    _gate.Clear(deviceSerial);
    var provider = _captureProviderFactory(deviceSerial);
    var loop = new SessionCaptureLoop(sessionId, deviceSerial, provider, _captureIntervalMs, _logger, _tracker, _captureTimeoutMs,
      _gate, _suspectCheckIntervalMs, _transportCheckTimeoutMs, _frameMaxAgeMs, _idleStopMs);
    _loops[sessionId] = loop;
    // Before the loop starts, so that the first capture finds a running loop in the tracker.
    _tracker?.LoopStarted(sessionId);
    loop.Start();
    BackgroundCaptureLog.LoopStarted(_logger, sessionId, deviceSerial, _captureIntervalMs);
  }

  /// <summary>Stops the capture loop for the given session and releases its resources.</summary>
  public void StopCapture(string sessionId) {
    if (string.IsNullOrWhiteSpace(sessionId)) return;
    if (_loops.TryRemove(sessionId, out var loop)) {
      _tracker?.LoopStopped(sessionId);
      loop.Dispose();
      BackgroundCaptureLog.LoopStopped(_logger, sessionId);
    }
  }

  /// <summary>
  /// Returns the latest cached frame for a session, or null if unavailable. Feature 229: the call is a frame request.
  /// It resets the idle time of the loop. When the loop is paused, the call starts it again and returns null,
  /// because a paused loop keeps no frame.
  /// </summary>
  public CachedFrame? GetCachedFrame(string sessionId) {
    if (string.IsNullOrWhiteSpace(sessionId)) return null;
    if (!_loops.TryGetValue(sessionId, out var loop)) return null;
    loop.Touch();
    return loop.CurrentFrame;
  }

  /// <summary>
  /// Asks the capture loop of a session for a new capture now (feature 234). Returns false when the session has no
  /// loop. Otherwise it resets the idle time, starts a paused loop, and ends the interval delay of the loop.
  /// </summary>
  public bool RequestCapture(string sessionId) {
    if (string.IsNullOrWhiteSpace(sessionId)) return false;
    if (!_loops.TryGetValue(sessionId, out var loop)) return false;
    loop.RequestCapture();
    return true;
  }

  /// <summary>
  /// Returns the transparent capture data of a session (feature 232), or null when the session has no loop.
  /// The call is not a frame request: it does not reset the idle time of the loop.
  /// </summary>
  public TransparentCaptureState? GetTransparentState(string sessionId) {
    if (string.IsNullOrWhiteSpace(sessionId)) return null;
    return _loops.TryGetValue(sessionId, out var loop) ? loop.TransparentState : null;
  }

  /// <summary>
  /// Keeps the capture loop of a session active until the lease is disposed (feature 229). A sequence run or an open
  /// step-through holds a lease, so the loop does not pause during a step that reads no frame, such as a long delay.
  /// When the loop is paused, the call starts it again. Returns an empty lease when the session has no loop.
  /// </summary>
  /// <param name="sessionId">The session of the loop.</param>
  /// <returns>The lease. Dispose it at the end of the activity. A second dispose has no effect.</returns>
  public IDisposable AcquireActivity(string sessionId) {
    if (string.IsNullOrWhiteSpace(sessionId) || !_loops.TryGetValue(sessionId, out var loop)) return EmptyLease.Instance;
    loop.AddLease();
    return new ActivityLease(loop);
  }

  /// <summary>
  /// Tells whether a session has an open activity lease (feature 230). A sequence run or an open step-through holds a lease.
  /// </summary>
  /// <param name="sessionId">The session of the loop.</param>
  /// <returns>True when the session has a loop with one or more open leases.</returns>
  public bool HasActivity(string sessionId) =>
    !string.IsNullOrWhiteSpace(sessionId) && _loops.TryGetValue(sessionId, out var loop) && loop.HasLease;

  /// <summary>
  /// Tells whether a session on the device has an open activity lease (feature 230). The game install uses it to refuse
  /// an install on an emulator that a sequence run or a step-through uses.
  /// </summary>
  /// <param name="deviceSerial">The ADB serial. The compare ignores the case.</param>
  /// <returns>True when a loop of the device has one or more open leases.</returns>
  public bool HasActivityOnDevice(string deviceSerial) {
    if (string.IsNullOrWhiteSpace(deviceSerial)) return false;
    var serial = deviceSerial.Trim();
    foreach (var loop in _loops.Values) {
      if (loop.HasLease && string.Equals(loop.DeviceSerial, serial, StringComparison.OrdinalIgnoreCase)) return true;
    }
    return false;
  }

  /// <summary>Returns the number of loops that capture now and the number of loops that are paused (feature 229).</summary>
  public (int Active, int Paused) CaptureLoopCounts {
    get {
      var active = 0;
      var paused = 0;
      foreach (var loop in _loops.Values) {
        if (loop.IsPaused) paused++;
        else active++;
      }

      return (active, paused);
    }
  }

  /// <summary>
  /// Updates the idle time before a loop pauses (feature 229). The value applies to all active and future loops.
  /// 0 or a negative value turns off the pause.
  /// </summary>
  public void UpdateIdleStopSeconds(int seconds) {
    var ms = ToIdleStopMs(seconds);
    _idleStopMs = ms;
    foreach (var loop in _loops.Values) {
      loop.UpdateIdleStop(ms);
    }
  }

  private sealed class ActivityLease : IDisposable {
    private SessionCaptureLoop? _loop;

    public ActivityLease(SessionCaptureLoop loop) => _loop = loop;

    public void Dispose() => Interlocked.Exchange(ref _loop, null)?.RemoveLease();
  }

  private sealed class EmptyLease : IDisposable {
    public static readonly EmptyLease Instance = new();

    public void Dispose() { }
  }

  /// <summary>Returns capture metrics for a session, or null if no loop exists.</summary>
  public CaptureMetrics? GetCaptureMetrics(string sessionId) {
    if (string.IsNullOrWhiteSpace(sessionId)) return null;
    return _loops.TryGetValue(sessionId, out var loop) ? loop.GetMetrics() : null;
  }

  /// <summary>Updates the capture interval for all active and future capture loops.</summary>
  public void UpdateCaptureInterval(int intervalMs) {
    var clamped = Math.Max(50, intervalMs);
    _captureIntervalMs = clamped;
    foreach (var loop in _loops.Values) {
      loop.UpdateInterval(clamped);
    }
  }

  /// <summary>Stops all capture loops and releases resources.</summary>
  public void StopAll() {
    foreach (var kvp in _loops.ToArray()) {
      if (_loops.TryRemove(kvp.Key, out var loop)) {
        _tracker?.LoopStopped(kvp.Key);
        loop.Dispose();
      }
    }
  }

  public void Dispose() {
    if (_disposed) return;
    _disposed = true;
    StopAll();
  }
}

/// <summary>Abstracts the ADB screenshot capture for testability.</summary>
public interface IAdbScreenCaptureProvider {
  /// <summary>Captures a screenshot as PNG bytes from the bound device.</summary>
  Task<byte[]?> CaptureScreenshotPngAsync(CancellationToken ct);

  /// <summary>
  /// Asks the device if a <c>screencap</c> process still runs (feature 121). Returns true when it runs,
  /// false when it does not, and null when the provider cannot tell. The default answer is null.
  /// </summary>
  Task<bool?> HasRunningScreencapAsync(int timeoutMs, CancellationToken ct) => Task.FromResult<bool?>(null);
}

/// <summary>Production ADB capture provider using AdbClient.</summary>
[SupportedOSPlatform("windows")]
public sealed class AdbScreenCaptureProvider : IAdbScreenCaptureProvider {
  private readonly AdbClient _adb;

  public AdbScreenCaptureProvider(string deviceSerial, ILogger<AdbClient> adbLogger) {
    _adb = new AdbClient(adbLogger).WithSerial(deviceSerial);
  }

  public async Task<byte[]?> CaptureScreenshotPngAsync(CancellationToken ct) {
    var png = await _adb.GetScreenshotPngAsync(ct).ConfigureAwait(false);
    return png is { Length: > 0 } ? png : null;
  }

  public Task<bool?> HasRunningScreencapAsync(int timeoutMs, CancellationToken ct) =>
    _adb.HasRunningScreencapAsync(timeoutMs, ct);
}

/// <summary>Manages a single background capture loop for one session.</summary>
[SupportedOSPlatform("windows")]
internal sealed class SessionCaptureLoop : IDisposable {
  private readonly string _sessionId;
  private readonly string _deviceSerial;
  private readonly IAdbScreenCaptureProvider _provider;
  private volatile int _intervalMs;
  private readonly ILogger _logger;
  private readonly CancellationTokenSource _cts = new();
  private readonly IDeviceLivenessTracker? _tracker;
  private readonly int _captureTimeoutMs;
  private readonly DeviceCaptureGate _gate;
  private readonly int _suspectCheckIntervalMs;
  private readonly int _transportCheckTimeoutMs;
  private readonly int _frameMaxAgeMs;
  // Feature 197 (research R-003): true after a capture that timed out or failed, false after a capture
  // that the loop kept as a new frame. Only the loop task reads and writes it.
  private bool _lastCaptureFailed;

  // Feature 229: the idle pause. The loop pauses when no lease is open and no frame request came for _idleStopMs.
  private long _lastRequestTicks = Environment.TickCount64;
  private int _activityLeases;
  private int _paused;
  private volatile int _idleStopMs;
  private readonly SemaphoreSlim _wake = new(0, 1);
  // Feature 234: the signal of a capture request. It ends the interval delay of the loop.
  private readonly SemaphoreSlim _captureNow = new(0, 1);

  // Rolling FPS: circular buffer of last 10 capture durations
  private const int RollingWindowSize = 10;
  private readonly long[] _captureDurationsMs = new long[RollingWindowSize];
  private int _rollingIndex;
  private int _rollingCount;
  private readonly object _metricsLock = new();

  private long _frameCount;
  private Task? _loopTask;

  /// <summary>Latest captured frame; read via Volatile.Read for lock-free access.</summary>
  private CachedFrame? _currentFrame;

  public CachedFrame? CurrentFrame => Volatile.Read(ref _currentFrame);

  // Feature 232: the transparent capture data. Only the loop task writes it. Readers use Volatile.Read.
  private TransparentCaptureState _transparentState = TransparentCaptureState.Empty;

  /// <summary>The transparent capture data of the loop (feature 232). Reading it is not a frame request.</summary>
  public TransparentCaptureState TransparentState => Volatile.Read(ref _transparentState);

  public SessionCaptureLoop(
      string sessionId,
      string deviceSerial,
      IAdbScreenCaptureProvider provider,
      int intervalMs,
      ILogger logger,
      IDeviceLivenessTracker? tracker = null,
      int captureTimeoutMs = 10000,
      DeviceCaptureGate? gate = null,
      int suspectCheckIntervalMs = 60000,
      int transportCheckTimeoutMs = 5000,
      int frameMaxAgeMs = 5000,
      int idleStopMs = 0) {
    _idleStopMs = Math.Max(0, idleStopMs);
    _sessionId = sessionId;
    _frameMaxAgeMs = Math.Max(1, frameMaxAgeMs);
    _deviceSerial = deviceSerial;
    _provider = provider;
    _intervalMs = intervalMs;
    _logger = logger;
    _tracker = tracker;
    _captureTimeoutMs = Math.Max(1, captureTimeoutMs);
    _gate = gate ?? new DeviceCaptureGate();
    _suspectCheckIntervalMs = Math.Max(1, suspectCheckIntervalMs);
    _transportCheckTimeoutMs = Math.Max(1, transportCheckTimeoutMs);
  }

  public void Start() {
    _loopTask = Task.Factory.StartNew(
        () => RunLoopAsync(_cts.Token),
        _cts.Token,
        TaskCreationOptions.LongRunning,
        TaskScheduler.Default).Unwrap();
  }

  public void Stop() {
    _cts.Cancel();
    try { _loopTask?.Wait(TimeSpan.FromSeconds(2)); } catch { /* swallow */ }
    // Dispose the last cached bitmap
    var lastFrame = Interlocked.Exchange(ref _currentFrame, null);
    lastFrame?.Bitmap.Dispose();
  }

  public void Dispose() {
    Stop();
    _cts.Dispose();
    _wake.Dispose();
    _captureNow.Dispose();
  }

  /// <summary>Updates the capture interval for this loop. Takes effect on the next iteration.</summary>
  public void UpdateInterval(int intervalMs) => _intervalMs = Math.Max(50, intervalMs);

  /// <summary>True while the loop is paused because of idle time (feature 229).</summary>
  public bool IsPaused => Volatile.Read(ref _paused) == 1;

  /// <summary>Updates the idle time before a pause (feature 229). 0 turns off the pause.</summary>
  public void UpdateIdleStop(int idleStopMs) {
    _idleStopMs = Math.Max(0, idleStopMs);
    if (_idleStopMs == 0) Wake();
  }

  /// <summary>Records a frame request (feature 229). The idle time starts again, and a paused loop starts again.</summary>
  public void Touch() {
    Interlocked.Exchange(ref _lastRequestTicks, Environment.TickCount64);
    Wake();
  }

  /// <summary>The device serial of the loop (feature 230).</summary>
  public string DeviceSerial => _deviceSerial;

  /// <summary>True when one or more activity leases are open (feature 230).</summary>
  public bool HasLease => Volatile.Read(ref _activityLeases) > 0;

  /// <summary>Opens an activity lease (feature 229). The loop does not pause while a lease is open.</summary>
  public void AddLease() {
    Interlocked.Increment(ref _activityLeases);
    Touch();
  }

  /// <summary>Closes an activity lease (feature 229). The idle time starts at the end of the activity.</summary>
  public void RemoveLease() {
    Interlocked.Exchange(ref _lastRequestTicks, Environment.TickCount64);
    Interlocked.Decrement(ref _activityLeases);
  }

  /// <summary>
  /// Asks the loop for a new capture now (feature 234). It records a frame request, starts a paused loop, and ends
  /// the interval delay of the loop. It never starts a second capture while one runs: the loop is one task.
  /// </summary>
  public void RequestCapture() {
    Touch();
    // A paused loop captures at once when it starts again, so it needs no signal.
    if (Volatile.Read(ref _paused) == 1) return;
    try {
      if (_captureNow.CurrentCount == 0) _captureNow.Release();
    }
    catch (SemaphoreFullException) {
      // Another request set the signal already.
    }
    catch (ObjectDisposedException) {
      // The loop stopped.
    }
  }

  // Releases the wait of a paused loop one time. A loop that does not wait ignores the call.
  private void Wake() {
    if (Volatile.Read(ref _paused) != 1) return;
    try {
      if (_wake.CurrentCount == 0) _wake.Release();
    }
    catch (SemaphoreFullException) {
      // Another call released the wait already.
    }
    catch (ObjectDisposedException) {
      // The loop stopped.
    }
  }

  private bool IdleTimeExpired() {
    var idleStopMs = _idleStopMs;
    if (idleStopMs <= 0 || Volatile.Read(ref _activityLeases) > 0) return false;
    return Environment.TickCount64 - Interlocked.Read(ref _lastRequestTicks) >= idleStopMs;
  }

  // Pauses the loop until a frame request or a lease comes (feature 229). Releases the frame first, so the
  // first frame after the pause is always new. Returns false when the loop must stop.
  private async Task<bool> PauseUntilNeededAsync(CancellationToken ct) {
    var idleSeconds = _idleStopMs / 1000;
    var lastFrame = Interlocked.Exchange(ref _currentFrame, null);
    lastFrame?.Bitmap.Dispose();
    // Feature 232: the pause removes the frame, so old transparent data must not cause a wait after the pause.
    Volatile.Write(ref _transparentState, TransparentState.WithNormal());
    Volatile.Write(ref _paused, 1);
    _tracker?.LoopStopped(_sessionId);
    BackgroundCaptureLog.LoopPaused(_logger, _sessionId, idleSeconds);
    try {
      // A request between the idle check and the set of _paused found no waiting loop. Check again.
      while (IdleTimeExpired()) {
        await _wake.WaitAsync(ct).ConfigureAwait(false);
      }
    }
    catch (OperationCanceledException) {
      return false;
    }
    catch (ObjectDisposedException) {
      return false;
    }
    finally {
      Volatile.Write(ref _paused, 0);
    }

    _tracker?.LoopStarted(_sessionId);
    BackgroundCaptureLog.LoopResumed(_logger, _sessionId);
    return !ct.IsCancellationRequested;
  }

  public CaptureMetrics GetMetrics() {
    double? fps;
    lock (_metricsLock) {
      fps = ComputeFps();
    }
    var frame = CurrentFrame;
    return new CaptureMetrics(fps, Interlocked.Read(ref _frameCount), frame?.Timestamp);
  }

  private async Task RunLoopAsync(CancellationToken ct) {
    while (!ct.IsCancellationRequested) {
      // Feature 229: with no frame request and no lease for the idle time, the loop pauses and captures nothing.
      if (IdleTimeExpired() && !await PauseUntilNeededAsync(ct).ConfigureAwait(false)) {
        break;
      }

      // Feature 121 (FR-013): at most one unfinished capture for each device. While another capture
      // is unfinished, or the device is Suspect, this loop starts no screencap process.
      if (!_gate.TryBegin(_deviceSerial)) {
        await WaitWhileBlockedAsync(ct).ConfigureAwait(false);
        continue;
      }
      var sw = Stopwatch.StartNew();
      // Feature 106 (research R-009): each capture gets its own time limit. One hung screencap then
      // is one failed capture, and the loop continues. Before, it stopped the loop for all time.
      using var captureLimit = CancellationTokenSource.CreateLinkedTokenSource(ct);
      captureLimit.CancelAfter(_captureTimeoutMs);
      try {
        var png = await _provider.CaptureScreenshotPngAsync(captureLimit.Token).ConfigureAwait(false);
        if (png is null) {
          _gate.Failed(_deviceSerial);
          _lastCaptureFailed = true;
        }
        else _gate.Completed(_deviceSerial);
        if (png is not null && !ct.IsCancellationRequested) {
          Bitmap? bitmap = null;
          try {
            using var ms = new MemoryStream(png, writable: false);
            using var tmp = new Bitmap(ms);
#pragma warning disable CA2000 // Bitmap ownership transfers to CachedFrame; disposed when frame is swapped out
            bitmap = new Bitmap(tmp); // detach from stream
#pragma warning restore CA2000
          }
          catch {
            bitmap?.Dispose();
            throw;
          }

          var now = DateTimeOffset.UtcNow;
          // Feature 232: a fully transparent capture is not a frame. The current frame, the stale repeat
          // data, and the frame count do not change. The device did answer, so the capture is complete
          // for the gate (done above), and it is a capture with no change for the tracker.
          if (TransparentFrameDetector.IsFullyTransparent(bitmap)) {
            bitmap.Dispose();
            DiscardTransparentCapture(now);
          }
          else {
            EndTransparentPeriod(now);
            KeepCapture(png, bitmap, now);
          }
        }
      }
      catch (OperationCanceledException) when (ct.IsCancellationRequested) {
        _gate.Failed(_deviceSerial);
        break;
      }
      catch (OperationCanceledException ex) {
        // The capture time limit fired, not the loop token: a failed capture. The loop continues.
        // Feature 121: the device process can still run, so the device is Suspect.
        _gate.TimedOut(_deviceSerial);
        _lastCaptureFailed = true;
        BackgroundCaptureLog.CaptureTimedOut(_logger, _sessionId, _captureTimeoutMs, ex);
      }
      catch (Exception ex) {
        _gate.Failed(_deviceSerial);
        _lastCaptureFailed = true;
        BackgroundCaptureLog.CaptureError(_logger, _sessionId, ex);
      }

      sw.Stop();
      RecordCaptureDuration(sw.ElapsedMilliseconds);

      // Delay remainder of interval (no overlapping captures)
      var elapsed = (int)sw.ElapsedMilliseconds;
      var delay = Math.Max(0, _intervalMs - elapsed);
      // Feature 234: a capture request ends the delay at once.
      if (delay > 0 && !ct.IsCancellationRequested) {
        try { await _captureNow.WaitAsync(delay, ct).ConfigureAwait(false); }
        catch (OperationCanceledException) { break; }
        catch (ObjectDisposedException) { break; }
      }
      else {
        try { _captureNow.Wait(0, CancellationToken.None); }
        catch (ObjectDisposedException) { break; }
      }
    }
  }

  // Feature 232: a transparent capture is counted. It is not a frame, so the current frame, the stale repeat
  // data, and the frame count do not change. The tracker gets a capture with no change. Feature 238: the tracker
  // also ends the current normal period.
  private void DiscardTransparentCapture(DateTimeOffset now) {
    var before = TransparentState;
    Volatile.Write(ref _transparentState, before.WithTransparent(now));
    _tracker?.RecordTransparentCapture(_sessionId);
    if (before.CountSinceFrame == 0) {
      BackgroundCaptureLog.TransparentCaptureStarted(_logger, _sessionId, _deviceSerial);
    }
  }

  // Feature 232: the first normal capture after a transparent period ends the period.
  private void EndTransparentPeriod(DateTimeOffset now) {
    var before = TransparentState;
    if (before.CountSinceFrame == 0) return;
    Volatile.Write(ref _transparentState, before.WithNormal());
    var durationMs = before.FirstAt is { } first ? (long)(now - first).TotalMilliseconds : 0L;
    BackgroundCaptureLog.TransparentCaptureEnded(_logger, _sessionId, _deviceSerial, before.CountSinceFrame, durationMs);
  }

  private void KeepCapture(byte[] png, Bitmap bitmap, DateTimeOffset now) {
    // Feature 106 (research R-003): "no change" means the same PNG bytes as the current frame.
    // The first frame of a loop is always a change.
    var previous = CurrentFrame;
    var changed = previous is null || !previous.PngBytes.AsSpan().SequenceEqual(png);
    if (!changed && TryKeepStaleRepeat(previous!, now)) {
      // Feature 197 (FR-002, FR-011): a stale repeat keeps the frame, its id, and its capture time.
      // It is not a completed capture for the liveness tracker. The new bitmap is not used.
      bitmap.Dispose();
      return;
    }

    var frame = new CachedFrame(png, bitmap, now, bitmap.Width, bitmap.Height);
    var oldFrame = Interlocked.Exchange(ref _currentFrame, frame);
    // A stale repeat record shares its bitmap with the frame before it. Dispose a bitmap only
    // when the new frame has a different instance.
    if (oldFrame is not null && !ReferenceEquals(oldFrame.Bitmap, frame.Bitmap)) oldFrame.Bitmap.Dispose();
    _lastCaptureFailed = false;
    Interlocked.Increment(ref _frameCount);
    _tracker?.RecordCapture(_sessionId, changed);
  }

  /// <summary>
  /// Feature 197 (research R-003): the stale repeat rule. A capture with the same bytes as the current frame
  /// is a stale repeat when the capture before it failed, or when the current frame is already a stale
  /// repeat. The repeat run ends after the effective limit (<see cref="FrameFreshness.EffectiveLimitMs"/>),
  /// because a still screen is possible. Returns true when the loop keeps the current frame as a stale
  /// repeat. Returns false when the capture must be a normal new frame.
  /// </summary>
  private bool TryKeepStaleRepeat(CachedFrame previous, DateTimeOffset now) {
    if (!_lastCaptureFailed && !previous.StaleRepeat) return false;
    var since = previous.StaleRepeatSince ?? now;
    var windowMs = FrameFreshness.EffectiveLimitMs(_frameMaxAgeMs, _intervalMs);
    if ((now - since).TotalMilliseconds >= windowMs) return false;
    if (!previous.StaleRepeat) {
      var repeat = previous with { StaleRepeat = true, StaleRepeatSince = since };
      Interlocked.CompareExchange(ref _currentFrame, repeat, previous);
    }
    return true;
  }

  /// <summary>
  /// Waits while the gate refuses a capture. For a Suspect device it waits one check interval, then asks
  /// the device if the <c>screencap</c> process ended. No answer, or a running process, keeps the state.
  /// </summary>
  private async Task WaitWhileBlockedAsync(CancellationToken ct) {
    try {
      if (!_gate.IsSuspect(_deviceSerial)) {
        await Task.Delay(Math.Max(50, _intervalMs), ct).ConfigureAwait(false);
        return;
      }
      await Task.Delay(_suspectCheckIntervalMs, ct).ConfigureAwait(false);
      if (!_gate.IsSuspect(_deviceSerial)) return;
      _gate.RecordCheck(_deviceSerial);
      var running = await _provider.HasRunningScreencapAsync(_transportCheckTimeoutMs, ct).ConfigureAwait(false);
      if (running == false) {
        _gate.Clear(_deviceSerial);
        BackgroundCaptureLog.SuspectCleared(_logger, _sessionId, _deviceSerial);
      }
    }
    catch (OperationCanceledException) {
      // The loop stops. The while condition ends the loop.
    }
    catch (Exception ex) {
      BackgroundCaptureLog.CaptureError(_logger, _sessionId, ex);
    }
  }

  private void RecordCaptureDuration(long durationMs) {
    lock (_metricsLock) {
      _captureDurationsMs[_rollingIndex] = durationMs;
      _rollingIndex = (_rollingIndex + 1) % RollingWindowSize;
      if (_rollingCount < RollingWindowSize) _rollingCount++;
    }
  }

  private double? ComputeFps() {
    if (_rollingCount == 0) return null;
    long total = 0;
    for (var i = 0; i < _rollingCount; i++) total += _captureDurationsMs[i];
    // When capture is near-instant, avgDuration can be 0; use configured interval as floor
    var avgDuration = _rollingCount > 0 ? (double)total / _rollingCount : 0;
    var effectiveInterval = Math.Max(avgDuration, _intervalMs);
    return 1000.0 / effectiveInterval;
  }
}

internal static partial class BackgroundCaptureLog {
  [LoggerMessage(EventId = 5001, Level = LogLevel.Information, Message = "Background capture loop started for session {SessionId} device {DeviceSerial} interval {IntervalMs}ms")]
  public static partial void LoopStarted(ILogger logger, string sessionId, string deviceSerial, int intervalMs);

  [LoggerMessage(EventId = 5002, Level = LogLevel.Information, Message = "Background capture loop stopped for session {SessionId}")]
  public static partial void LoopStopped(ILogger logger, string sessionId);

  [LoggerMessage(EventId = 5003, Level = LogLevel.Debug, Message = "Background capture loop restarted for session {SessionId}")]
  public static partial void LoopRestarted(ILogger logger, string sessionId);

  [LoggerMessage(EventId = 5004, Level = LogLevel.Debug, Message = "Background capture failed for session {SessionId}")]
  public static partial void CaptureError(ILogger logger, string sessionId, Exception ex);

  [LoggerMessage(EventId = 5005, Level = LogLevel.Debug, Message = "Background capture for session {SessionId} did not complete in {TimeoutMs} ms. The loop continues.")]
  public static partial void CaptureTimedOut(ILogger logger, string sessionId, int timeoutMs, Exception ex);

  [LoggerMessage(EventId = 5006, Level = LogLevel.Information, Message = "Background capture for session {SessionId}: the screencap process of device {DeviceSerial} ended. Captures start again.")]
  public static partial void SuspectCleared(ILogger logger, string sessionId, string deviceSerial);

  [LoggerMessage(EventId = 5007, Level = LogLevel.Information, Message = "Background capture loop paused for session {SessionId} after {IdleSeconds} s with no frame request.")]
  public static partial void LoopPaused(ILogger logger, string sessionId, int idleSeconds);

  [LoggerMessage(EventId = 5008, Level = LogLevel.Information, Message = "Background capture loop resumed for session {SessionId}.")]
  public static partial void LoopResumed(ILogger logger, string sessionId);

  [LoggerMessage(EventId = 5009, Level = LogLevel.Warning, Message = "Capture of session {SessionId} device {DeviceSerial} is fully transparent. The frame is discarded.")]
  public static partial void TransparentCaptureStarted(ILogger logger, string sessionId, string deviceSerial);

  [LoggerMessage(EventId = 5010, Level = LogLevel.Information, Message = "Transparent captures of session {SessionId} device {DeviceSerial} ended after {Count} captures in {DurationMs} ms.")]
  public static partial void TransparentCaptureEnded(ILogger logger, string sessionId, string deviceSerial, int count, long durationMs);
}
