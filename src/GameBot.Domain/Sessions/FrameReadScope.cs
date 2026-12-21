using System;
using System.Globalization;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace GameBot.Domain.Sessions;

/// <summary>
/// The frame freshness gate of one sequence run with a session (feature 197). It is ambient for the time
/// of the run, the same pattern as <c>ImageDetectionPassScope</c> and <c>OcrTextEvaluationScope</c>.
/// <para>
/// Each place that decodes the frame in memory for a step calls <see cref="Admit"/>. With no scope,
/// <see cref="Admit"/> is true and records nothing, so triggers and the other readers do not change.
/// With a scope, it records the read in <see cref="LastRead"/> and refuses a stale frame. The reader then
/// returns no frame.
/// </para>
/// </summary>
public sealed class FrameReadScope {
  private static readonly AsyncLocal<FrameReadScope?> Ambient = new();
  private readonly Func<CancellationToken, Task<bool>>? _waitForFresh;
  private readonly Func<TransparentCaptureState?>? _transparentState;
  private FrameReadInfo? _lastRead;
  private long _notBeforeTicks = long.MinValue;
  // Feature 232: the TotalCount of the transparent state at the end of the previous step, the wait sum of the
  // current step, and the result of the last wait.
  private long _transparentBase;
  private long _transparentWaitMs;
  private int _transparentBlocked;
  // Feature 234: the start of the current check, its wait sum, and its wait limit.
  private readonly Func<bool>? _requestCapture;
  private long _checkStartedTicks = long.MinValue;
  private long _frameWaitMs;
  private long _frameWaitLimitMs;
  // Feature 238: called when a wait ends because the newest captures stay transparent.
  private readonly Action? _onTransparentFault;

  /// <summary>Creates a scope.</summary>
  /// <param name="maxAgeMs">The effective limit (<see cref="FrameFreshness.EffectiveLimitMs"/>).</param>
  /// <param name="clock">The clock of the age calculation. <see cref="TimeProvider.System"/> when null.</param>
  /// <param name="waitForFresh">
  /// Waits for a fresh frame. Returns true when the frame is fresh or no frame exists, and false when the
  /// frame is still stale after <paramref name="maxAgeMs"/>. Null: no wait.
  /// </param>
  /// <param name="transparentState">
  /// Gives the transparent capture data of the session of the run (feature 232). Null: no transparent data.
  /// </param>
  /// <param name="transparentWaitMs">The longest wait for a normal frame in a transparent period (feature 232). 0 turns off the wait.</param>
  public FrameReadScope(
      int maxAgeMs,
      TimeProvider? clock = null,
      Func<CancellationToken, Task<bool>>? waitForFresh = null,
      Func<TransparentCaptureState?>? transparentState = null,
      int transparentWaitMs = 0,
      Func<bool>? requestCapture = null,
      int staleFrameWaitMs = 0,
      Action? onTransparentFault = null) {
    _onTransparentFault = onTransparentFault;
    MaxAgeMs = Math.Max(0, maxAgeMs);
    Clock = clock ?? TimeProvider.System;
    _waitForFresh = waitForFresh;
    _transparentState = transparentState;
    TransparentWaitMs = Math.Max(0, transparentWaitMs);
    _requestCapture = requestCapture;
    StaleFrameWaitMs = Math.Max(0, staleFrameWaitMs);
  }

  /// <summary>
  /// The longest wait of one screen leaf check for a usable frame, in milliseconds (feature 234). The wait
  /// limit is <c>max(<see cref="MaxAgeMs"/>, StaleFrameWaitMs)</c>. 0 keeps the age limit only.
  /// </summary>
  public int StaleFrameWaitMs { get; }

  /// <summary>
  /// The wait limit of a check in milliseconds (feature 234). With <paramref name="transparentNewer"/>, the newest
  /// capture is transparent: the limit is 0 when <see cref="TransparentWaitMs"/> is 0, and the longest of the
  /// three limits otherwise.
  /// </summary>
  public int WaitLimitMs(bool transparentNewer) {
    var limit = Math.Max(MaxAgeMs, StaleFrameWaitMs);
    if (!transparentNewer) return limit;
    return TransparentWaitMs == 0 ? 0 : Math.Max(limit, TransparentWaitMs);
  }

  /// <summary>The time when the current check started (feature 234). Null before the first <see cref="BeginCheck"/>.</summary>
  public DateTimeOffset? CheckStartedAt {
    get {
      var ticks = Volatile.Read(ref _checkStartedTicks);
      return ticks == long.MinValue ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
    }
  }

  /// <summary>The time that the frame gate waited in the current check, in milliseconds (feature 234).</summary>
  public long FrameWaitMs => Interlocked.Read(ref _frameWaitMs);

  /// <summary>The wait limit of the current check, in milliseconds (feature 234).</summary>
  public long FrameWaitLimitMs {
    get => Interlocked.Read(ref _frameWaitLimitMs);
    set => Interlocked.Exchange(ref _frameWaitLimitMs, value);
  }

  /// <summary>Starts a screen leaf check: sets the start time, resets the wait sum, and sets the wait limit (feature 234).</summary>
  public void BeginCheck() {
    Volatile.Write(ref _checkStartedTicks, Clock.GetUtcNow().UtcTicks);
    Interlocked.Exchange(ref _frameWaitMs, 0);
    Interlocked.Exchange(ref _frameWaitLimitMs, WaitLimitMs(false));
  }

  /// <summary>Adds waited time to the wait sum of the current check (feature 234).</summary>
  public void AddFrameWait(long ms) {
    if (ms > 0) Interlocked.Add(ref _frameWaitMs, ms);
  }

  /// <summary>True when the current check has time left in its wait limit (feature 234).</summary>
  public bool WaitTimeLeft() =>
    CheckStartedAt is { } started && (Clock.GetUtcNow() - started).TotalMilliseconds < FrameWaitLimitMs;

  /// <summary>
  /// Asks the capture loop of the session for a new capture (feature 234). False when the scope has no such
  /// function or the session has no capture loop.
  /// </summary>
  public bool RequestCapture() => _requestCapture?.Invoke() ?? false;

  /// <summary>The longest wait for a normal frame in a transparent period, in milliseconds (feature 232). 0 turns off the wait.</summary>
  public int TransparentWaitMs { get; }

  /// <summary>
  /// True when the last wait for a frame ended because the newest capture stayed transparent (feature 232).
  /// The next wait resets it.
  /// </summary>
  public bool TransparentBlocked {
    get => Volatile.Read(ref _transparentBlocked) == 1;
    set => Volatile.Write(ref _transparentBlocked, value ? 1 : 0);
  }

  /// <summary>The transparent capture data of the session now, or null when the scope has no such data (feature 232).</summary>
  public TransparentCaptureState? CurrentTransparentState() => _transparentState?.Invoke();

  /// <summary>
  /// The count of transparent captures since the end of the previous step, with no reset (feature 232).
  /// 0 when the scope has no transparent data.
  /// </summary>
  public int TransparentCountSinceStepEnd {
    get {
      var state = CurrentTransparentState();
      if (state is null) return 0;
      var count = state.TotalCount - Interlocked.Read(ref _transparentBase);
      return count <= 0 ? 0 : (int)Math.Min(int.MaxValue, count);
    }
  }

  /// <summary>Adds time that the frame gate waited because of transparent captures to the sum of the current step (feature 232).</summary>
  public void AddTransparentWait(long ms) {
    if (ms > 0) Interlocked.Add(ref _transparentWaitMs, ms);
  }

  /// <summary>
  /// The count of transparent captures and the wait sum since the end of the previous step (feature 232).
  /// It resets the wait sum. Call it before <see cref="MarkStepEnded"/>.
  /// </summary>
  public (int Count, long WaitMs) TakeStepTransparency() {
    var count = TransparentCountSinceStepEnd;
    var wait = Interlocked.Exchange(ref _transparentWaitMs, 0);
    return (count, wait);
  }

  /// <summary>The effective limit of the frame age, in milliseconds.</summary>
  public int MaxAgeMs { get; }

  /// <summary>The clock of the age calculation.</summary>
  public TimeProvider Clock { get; }

  /// <summary>The data of the last admitted or refused frame. Null before the first read.</summary>
  public FrameReadInfo? LastRead {
    get => Volatile.Read(ref _lastRead);
    set => Volatile.Write(ref _lastRead, value);
  }

  /// <summary>
  /// The not-before time (feature 223): the time when the previous step of the run ended. Null until the
  /// first <see cref="MarkStepEnded"/>. A screen leaf of a condition accepts only a frame that was
  /// captured at or after this time.
  /// </summary>
  public DateTimeOffset? NotBefore {
    get {
      var ticks = Volatile.Read(ref _notBeforeTicks);
      return ticks == long.MinValue ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
    }
  }

  /// <summary>Sets <see cref="NotBefore"/> to the time of the clock. Call it when a step ends.</summary>
  public void MarkStepEnded() {
    Volatile.Write(ref _notBeforeTicks, Clock.GetUtcNow().UtcTicks);
    // Feature 232: the next step counts the transparent captures from here.
    Interlocked.Exchange(ref _transparentBase, CurrentTransparentState()?.TotalCount ?? 0);
  }

  /// <summary>
  /// True when <see cref="NotBefore"/> is set, the capture time of <paramref name="read"/> is known, and
  /// the capture time is earlier than <see cref="NotBefore"/>.
  /// </summary>
  public bool IsBeforeNotBefore(FrameReadInfo? read) =>
    NotBefore is { } notBefore && read?.CapturedAt is { } capturedAt && capturedAt < notBefore;

  /// <summary>The scope of the current async flow, or null.</summary>
  public static FrameReadScope? Current => Ambient.Value;

  /// <summary>
  /// Makes <paramref name="scope"/> current until the returned handle is disposed. The dispose makes the
  /// earlier scope current again.
  /// </summary>
  public static IDisposable Push(FrameReadScope scope) {
    ArgumentNullException.ThrowIfNull(scope);
    var previous = Ambient.Value;
    Ambient.Value = scope;
    return new Restore(previous);
  }

  /// <summary>
  /// The gate of a frame read. No scope: true, and nothing is recorded. Scope: the read is recorded in
  /// <see cref="LastRead"/>, and the result is false for a stale frame.
  /// </summary>
  [SupportedOSPlatform("windows")]
  public static bool Admit(CachedFrame frame) {
    ArgumentNullException.ThrowIfNull(frame);
    var scope = Current;
    if (scope is null) return true;
    var info = FrameFreshness.Describe(frame, scope.Clock.GetUtcNow(), scope.MaxAgeMs);
    scope.LastRead = info;
    return !info.Stale;
  }

  /// <summary>
  /// Waits for a fresh frame with the wait delegate. True when the frame is fresh or no frame exists, or
  /// when the scope has no wait delegate. False when the frame is still stale after <see cref="MaxAgeMs"/>.
  /// When the result is false and <see cref="TransparentBlocked"/> is true, the scope calls the transparent
  /// fault callback (feature 238). An exception of the callback does not change the result.
  /// </summary>
  public async Task<bool> EnsureFreshAsync(CancellationToken ct) {
    if (_waitForFresh is null) return true;
    var fresh = await _waitForFresh(ct).ConfigureAwait(false);
    if (!fresh && TransparentBlocked && _onTransparentFault is not null) {
      try {
        _onTransparentFault();
      } catch (Exception) {
        // The step failure stays capture_transparent, also when the fault record fails.
      }
    }
    return fresh;
  }

  /// <summary>
  /// The text of a <c>stale_frame</c> failure (contract section 5):
  /// <c>stale_frame: the frame &lt;id&gt; is &lt;n&gt; ms old (limit &lt;limit&gt; ms).</c>
  /// For a frame from before <see cref="NotBefore"/>, the text names that cause (feature 223).
  /// </summary>
  public string StaleMessage() {
    var read = LastRead;
    if (TransparentBlocked) {
      // Feature 232 (contract section 3): the newest captures are fully transparent.
      var count = CurrentTransparentState()?.CountSinceFrame ?? 0;
      var limitMs = Math.Max(Math.Max(MaxAgeMs, StaleFrameWaitMs), TransparentWaitMs);
      return read is null
        ? string.Format(
          CultureInfo.InvariantCulture,
          "capture_transparent: no normal frame, {0} transparent captures (limit {1} ms).",
          count,
          limitMs)
        : string.Format(
          CultureInfo.InvariantCulture,
          "capture_transparent: the newest normal frame {0} is {1} ms old, and {2} transparent captures came after it (limit {3} ms).",
          read.FrameId,
          read.AgeMs,
          count,
          limitMs);
    }


    if (IsBeforeNotBefore(read)) {
      return string.Format(
        CultureInfo.InvariantCulture,
        "stale_frame: the frame {0} is {1} ms old (captured before the end of the previous step){2}.",
        read!.FrameId,
        read.AgeMs,
        WaitSuffix());
    }
    return string.Format(
      CultureInfo.InvariantCulture,
      "stale_frame: the frame {0} is {1} ms old (limit {2} ms){3}.",
      read?.FrameId ?? "none",
      read?.AgeMs ?? 0,
      MaxAgeMs,
      WaitSuffix());
  }

  // Feature 234 (contract section 4): the wait data and the hint. Empty when the check did not wait.
  private string WaitSuffix() {
    var waited = FrameWaitMs;
    if (waited <= 0) return string.Empty;
    return string.Format(
      CultureInfo.InvariantCulture,
      "; no new frame in {0} ms (limit {1} ms). Check the screen capture of the device, or increase Service:DeviceLiveness:StaleFrameWaitMs",
      waited,
      FrameWaitLimitMs);
  }

  private sealed class Restore : IDisposable {
    private readonly FrameReadScope? _previous;
    private bool _disposed;

    public Restore(FrameReadScope? previous) => _previous = previous;

    public void Dispose() {
      if (_disposed) return;
      _disposed = true;
      Ambient.Value = _previous;
    }
  }
}
