namespace GameBot.Domain.Sessions;

/// <summary>
/// The limits of the device liveness check (feature 106, issue #220). All values are in milliseconds.
/// The configuration section is <see cref="SectionName"/>. Use <see cref="Normalized"/> before you read
/// a value: it sets each value to at least its minimum.
/// </summary>
public sealed class DeviceLivenessOptions {
  /// <summary>The configuration section of these options.</summary>
  public const string SectionName = "Service:DeviceLiveness";

  /// <summary>Minimum of <see cref="StaleLimitMs"/>.</summary>
  public const int MinStaleLimitMs = 1000;

  /// <summary>Minimum of <see cref="CaptureStallLimitMs"/>.</summary>
  public const int MinCaptureStallLimitMs = 1000;

  /// <summary>Minimum of <see cref="InputTimeoutMs"/>.</summary>
  public const int MinInputTimeoutMs = 100;

  /// <summary>Minimum of <see cref="CaptureTimeoutMs"/>.</summary>
  public const int MinCaptureTimeoutMs = 100;

  /// <summary>Minimum of <see cref="TransportCheckTimeoutMs"/>.</summary>
  public const int MinTransportCheckTimeoutMs = 100;

  /// <summary>Minimum of <see cref="QueueGracePeriodMs"/>.</summary>
  public const int MinQueueGracePeriodMs = 0;

  /// <summary>Minimum of <see cref="QueueCheckIntervalMs"/>.</summary>
  public const int MinQueueCheckIntervalMs = 1000;

  /// <summary>Minimum of <see cref="AlertAfterMs"/>.</summary>
  public const int MinAlertAfterMs = 1000;

  /// <summary>Minimum of <see cref="RecoveryStaggerMs"/>.</summary>
  public const int MinRecoveryStaggerMs = 0;

  /// <summary>Minimum of <see cref="RebootReadyTimeoutMs"/>.</summary>
  public const int MinRebootReadyTimeoutMs = 1000;

  /// <summary>Minimum of <see cref="FrameMaxAgeMs"/>.</summary>
  public const int MinFrameMaxAgeMs = 1000;

  /// <summary>Minimum of <see cref="TransparentWaitMs"/>.</summary>
  public const int MinTransparentWaitMs = 0;

  /// <summary>Maximum of <see cref="TransparentWaitMs"/>.</summary>
  public const int MaxTransparentWaitMs = 60000;

  /// <summary>
  /// The longest time that a step or a screenshot endpoint waits for a normal frame while the newest captures are
  /// fully transparent (feature 232). 0 turns off the wait. Range 0 to 60000. Default 10000 (10 s).
  /// </summary>
  public int TransparentWaitMs { get; set; } = 10000;

  /// <summary>Minimum of <see cref="TransparentClearMs"/>.</summary>
  public const int MinTransparentClearMs = 0;

  /// <summary>Maximum of <see cref="TransparentClearMs"/>.</summary>
  public const int MaxTransparentClearMs = 600000;

  /// <summary>
  /// After a step failed with <c>capture_transparent</c>, the device is not live (<c>capture_transparent</c>)
  /// until the capture loop gives normal captures for longer than this value (feature 238). 0 turns the rule off.
  /// Range 0 to 600000. Default 60000 (60 s).
  /// </summary>
  public int TransparentClearMs { get; set; } = 60000;

  /// <summary>Minimum of <see cref="StaleFrameWaitMs"/>.</summary>
  public const int MinStaleFrameWaitMs = 0;

  /// <summary>Maximum of <see cref="StaleFrameWaitMs"/>.</summary>
  public const int MaxStaleFrameWaitMs = 60000;

  /// <summary>
  /// The longest time that a screen condition leaf waits for a usable frame before it fails with
  /// <c>stale_frame</c> (feature 234). The wait limit is <c>max(effective frame age limit, StaleFrameWaitMs)</c>.
  /// During the wait, the leaf asks for a new capture. 0 keeps the limit of the frame age only.
  /// Range 0 to 60000. Default 10000 (10 s).
  /// </summary>
  public int StaleFrameWaitMs { get; set; } = 10000;

  /// <summary>
  /// A step does not use a frame that is older than <c>max(FrameMaxAgeMs, 2 × capture interval)</c>
  /// (feature 197). It is also the longest time of a stale repeat run of the capture loop. Default 5000 (5 s).
  /// </summary>
  public int FrameMaxAgeMs { get; set; } = 5000;

  /// <summary>
  /// The service sends the "device not live" alert when one episode is older than this value.
  /// Default 300000 (5 min).
  /// </summary>
  public int AlertAfterMs { get; set; } = 300000;

  /// <summary>
  /// The least time between the starts of two instance reboots in the service. Default 180000 (3 min).
  /// </summary>
  public int RecoveryStaggerMs { get; set; } = 180000;

  /// <summary>
  /// The limit to wait for the device after a reboot, and for the live state after a session rebind.
  /// Default 180000 (3 min).
  /// </summary>
  public int RebootReadyTimeoutMs { get; set; } = 180000;

  /// <summary>
  /// The frame is stale when its bytes did not change for longer than this value. Default 300000 (5 min).
  /// </summary>
  public int StaleLimitMs { get; set; } = 300000;

  /// <summary>
  /// The capture is stalled when no capture completed for longer than this value. Default 60000 (60 s).
  /// </summary>
  public int CaptureStallLimitMs { get; set; } = 60000;

  /// <summary>The time limit of one input action. Default 10000 (10 s).</summary>
  public int InputTimeoutMs { get; set; } = 10000;

  /// <summary>
  /// The time limit of one direct capture and of one capture of the capture loop. Default 10000 (10 s).
  /// </summary>
  public int CaptureTimeoutMs { get; set; } = 10000;

  /// <summary>The time limit of <c>adb get-state</c> in the health call. Default 5000 (5 s).</summary>
  public int TransportCheckTimeoutMs { get; set; } = 5000;

  /// <summary>
  /// A queue records the fault episode when the device stays not live for longer than this value.
  /// Default 120000 (2 min).
  /// </summary>
  public int QueueGracePeriodMs { get; set; } = 120000;

  /// <summary>
  /// The interval of the queue liveness check. It is also the wait of the queue after a held firing.
  /// Default 30000 (30 s).
  /// </summary>
  public int QueueCheckIntervalMs { get; set; } = 30000;

  /// <summary>
  /// Returns a copy in which each value is at least its minimum. This method does not change this
  /// object, and it never throws.
  /// </summary>
  public DeviceLivenessOptions Normalized() => new() {
    StaleLimitMs = Math.Max(MinStaleLimitMs, StaleLimitMs),
    CaptureStallLimitMs = Math.Max(MinCaptureStallLimitMs, CaptureStallLimitMs),
    InputTimeoutMs = Math.Max(MinInputTimeoutMs, InputTimeoutMs),
    CaptureTimeoutMs = Math.Max(MinCaptureTimeoutMs, CaptureTimeoutMs),
    TransportCheckTimeoutMs = Math.Max(MinTransportCheckTimeoutMs, TransportCheckTimeoutMs),
    QueueGracePeriodMs = Math.Max(MinQueueGracePeriodMs, QueueGracePeriodMs),
    QueueCheckIntervalMs = Math.Max(MinQueueCheckIntervalMs, QueueCheckIntervalMs),
    AlertAfterMs = Math.Max(MinAlertAfterMs, AlertAfterMs),
    RecoveryStaggerMs = Math.Max(MinRecoveryStaggerMs, RecoveryStaggerMs),
    RebootReadyTimeoutMs = Math.Max(MinRebootReadyTimeoutMs, RebootReadyTimeoutMs),
    FrameMaxAgeMs = Math.Max(MinFrameMaxAgeMs, FrameMaxAgeMs),
    TransparentWaitMs = Math.Clamp(TransparentWaitMs, MinTransparentWaitMs, MaxTransparentWaitMs),
    StaleFrameWaitMs = Math.Clamp(StaleFrameWaitMs, MinStaleFrameWaitMs, MaxStaleFrameWaitMs),
    TransparentClearMs = Math.Clamp(TransparentClearMs, MinTransparentClearMs, MaxTransparentClearMs)
  };
}
