namespace GameBot.Domain.Config;

/// <summary>
/// Global application configuration settings for the GameBot domain layer.
/// <para>
/// <b>Tap Retry Algorithm</b>: Primitive tap steps use a wait-and-retry loop before execution.
/// The system waits <see cref="CaptureIntervalMs"/> before the initial detection check, then
/// retries up to <see cref="TapRetryCount"/> times. Between retries the wait time is multiplied
/// by <see cref="TapRetryProgression"/> (i.e. <c>nextWait = currentWait × TapRetryProgression</c>).
/// </para>
/// </summary>
public sealed class AppConfig {
  /// <summary>
  /// Global safety ceiling on the number of iterations a loop step may execute.
  /// Applied when no per-loop <see cref="Commands.LoopConfig.MaxIterations"/> override is
  /// set on the step.  Must be greater than zero.
  /// </summary>
  public int LoopMaxIterations { get; set; } = 1000;

  /// <summary>
  /// Base wait time in milliseconds between retry cycles and the initial detection check.
  /// Also used by <c>BackgroundScreenCaptureService</c> as the capture interval.
  /// Maps to <c>GAMEBOT_CAPTURE_INTERVAL_MS</c> environment variable.
  /// Clamped to a minimum of 50 ms at startup.
  /// </summary>
  public int CaptureIntervalMs { get; set; } = 500;

  /// <summary>The default of <see cref="CaptureIdleStopSeconds"/> (feature 229).</summary>
  public const int DefaultCaptureIdleStopSeconds = 60;

  /// <summary>
  /// The idle time in seconds before the background capture of a session pauses (feature 229).
  /// The capture pauses when no sequence runs on the session and no request asks for a frame
  /// for this time. Maps to <c>GAMEBOT_CAPTURE_IDLE_STOP_SECONDS</c>. Default 60. The value 0 turns off the pause.
  /// </summary>
  public int CaptureIdleStopSeconds { get; set; } = DefaultCaptureIdleStopSeconds;

  /// <summary>
  /// Reads a value of <c>GAMEBOT_CAPTURE_IDLE_STOP_SECONDS</c> (feature 229). Null or a negative value gives
  /// the default 60. The value 0 is kept, because it turns off the pause.
  /// </summary>
  /// <param name="value">The value from the configuration, or null when it is absent or not a number.</param>
  public static int NormalizeCaptureIdleStopSeconds(int? value) =>
    value is { } v && v >= 0 ? v : DefaultCaptureIdleStopSeconds;

  /// <summary>
  /// Maximum number of retry cycles for primitive tap image detection.
  /// <c>0</c> = single detection check with no retries; negative values fall back to default 3.
  /// Maps to <c>GAMEBOT_TAP_RETRY_COUNT</c> environment variable.
  /// </summary>
  public int TapRetryCount { get; set; } = 3;

  /// <summary>
  /// Multiplier applied to the wait time after each unsuccessful retry cycle.
  /// <c>1.0</c> = constant interval; values &gt; 1 create exponential backoff.
  /// Must be positive (&gt; 0); invalid values fall back to default 1.0.
  /// Maps to <c>GAMEBOT_TAP_RETRY_PROGRESSION</c> environment variable.
  /// </summary>
  public double TapRetryProgression { get; set; } = 1.0;

  /// <summary>
  /// Maximum random per-axis offset in pixels applied independently to the X and Y coordinate
  /// of every tap and swipe endpoint immediately before it is sent to the device.
  /// <c>0</c> disables jitter (coordinates pass through unchanged); negative values fall back
  /// to the default 5. Maps to <c>GAMEBOT_TAP_JITTER_RADIUS_PX</c> environment variable.
  /// </summary>
  public int TapJitterRadiusPx { get; set; } = 5;

  /// <summary>
  /// Maximum number of ADB retries per operation.
  /// Maps to <c>GAMEBOT_ADB_RETRIES</c> environment variable. Default 2.
  /// </summary>
  public int AdbRetries { get; set; } = 2;

  /// <summary>
  /// Delay in milliseconds between ADB retry attempts.
  /// Maps to <c>GAMEBOT_ADB_RETRY_DELAY_MS</c> environment variable. Default 100.
  /// </summary>
  public int AdbRetryDelayMs { get; set; } = 100;

  /// <summary>The default of <see cref="TextInputCharDelayMs"/> (feature 195).</summary>
  public const int DefaultTextInputCharDelayMs = 100;

  /// <summary>The maximum of <see cref="TextInputCharDelayMs"/> (feature 195).</summary>
  public const int MaxTextInputCharDelayMs = 2000;

  /// <summary>
  /// The pause in milliseconds between two characters of a <c>TextInput</c> step (feature 195).
  /// Maps to <c>GAMEBOT_TEXT_INPUT_CHAR_DELAY_MS</c>. Default 100. The range is 0 to 2000.
  /// The value 0 sends the characters with no pause.
  /// </summary>
  public int TextInputCharDelayMs { get; set; } = DefaultTextInputCharDelayMs;

  /// <summary>
  /// Puts a value of <c>GAMEBOT_TEXT_INPUT_CHAR_DELAY_MS</c> into the range 0 to 2000 (feature 195).
  /// Null or a negative value gives the default 100. A value larger than 2000 gives 2000.
  /// </summary>
  /// <param name="value">The value from the configuration, or null when it is absent or not a number.</param>
  public static int NormalizeTextInputCharDelayMs(int? value) {
    if (value is not { } v || v < 0) return DefaultTextInputCharDelayMs;
    return Math.Min(v, MaxTextInputCharDelayMs);
  }

  /// <summary>
  /// Timeout in milliseconds for a single emulator responsiveness probe
  /// (<c>getprop sys.boot_completed</c>) used by the ensure-emulator-running action (feature 070).
  /// Maps to <c>GAMEBOT_EMULATOR_PROBE_TIMEOUT_MS</c>. Default 10000. Binders clamp to a small minimum
  /// and fall back to the default on invalid/non-numeric values.
  /// </summary>
  public int EmulatorProbeTimeoutMs { get; set; } = 10000;

  /// <summary>
  /// Maximum time in milliseconds to wait for an emulator instance to reach boot-complete after a
  /// start or restart (feature 070). Maps to <c>GAMEBOT_EMULATOR_BOOT_WAIT_MS</c>. Default 300000.
  /// Binders clamp this to be at least <see cref="EmulatorProbeTimeoutMs"/> and fall back to the
  /// default on invalid values.
  /// <para>
  /// Was 120000, which a cold LDPlayer start outran: on 2026-09-07 all three queues began a run while
  /// their instances were still booting, gave up with <c>recovery_timed_out</c>, and stayed stopped.
  /// The wait costs nothing when the emulator is already healthy - the first poll returns immediately -
  /// so it is sized for the slow case.
  /// </para>
  /// </summary>
  public int EmulatorBootWaitMs { get; set; } = 300000;

  /// <summary>
  /// Interval in milliseconds between health polls while waiting for an emulator to become healthy
  /// after a (re)start (feature 070). Maps to <c>GAMEBOT_EMULATOR_POLL_INTERVAL_MS</c>. Default 3000.
  /// Binders clamp to a minimum of 100 and fall back to the default on invalid values.
  /// </summary>
  public int EmulatorPollIntervalMs { get; set; } = 3000;

  /// <summary>
  /// How often, in milliseconds, to re-check that every running queue's emulator is still answering
  /// ADB. Maps to <c>GAMEBOT_QUEUE_DEVICE_WATCHDOG_INTERVAL_MS</c>. Default 60000; <c>0</c> disables
  /// the watchdog entirely.
  /// <para>
  /// An emulator can die mid-run without anything noticing: the session keeps reporting healthy and
  /// the queue keeps firing sequences whose input goes nowhere, so a run can burn hours achieving
  /// nothing. Only a queue start brings an instance back up, so the watchdog restarts the run.
  /// </para>
  /// </summary>
  public int QueueDeviceWatchdogIntervalMs { get; set; } = 60000;

  /// <summary>
  /// Consecutive failed probes before the watchdog restarts a queue's run. Maps to
  /// <c>GAMEBOT_QUEUE_DEVICE_WATCHDOG_STRIKES</c>. Default 3. More than one is required because ADB
  /// drops a device briefly for reasons that resolve on their own, and a restart costs the run its
  /// live self-reschedules.
  /// </summary>
  public int QueueDeviceWatchdogStrikes { get; set; } = 3;

  /// <summary>
  /// Minimum time in milliseconds between two watchdog restarts of the same queue. Maps to
  /// <c>GAMEBOT_QUEUE_DEVICE_WATCHDOG_COOLDOWN_MS</c>. Default 600000. Stops a host whose emulator
  /// cannot come back from being restarted in a tight loop.
  /// </summary>
  public int QueueDeviceWatchdogCooldownMs { get; set; } = 600000;

  /// <summary>Default of <see cref="QueueDeviceWatchdogStartAttempts"/>.</summary>
  public const int DefaultQueueDeviceWatchdogStartAttempts = 3;

  /// <summary>Largest value of <see cref="QueueDeviceWatchdogStartAttempts"/>.</summary>
  public const int MaxQueueDeviceWatchdogStartAttempts = 10;

  /// <summary>Default of <see cref="QueueDeviceWatchdogStartRetryDelayMs"/>.</summary>
  public const int DefaultQueueDeviceWatchdogStartRetryDelayMs = 60000;

  /// <summary>Largest value of <see cref="QueueDeviceWatchdogStartRetryDelayMs"/>.</summary>
  public const int MaxQueueDeviceWatchdogStartRetryDelayMs = 600000;

  /// <summary>
  /// How many times a watchdog restart tries the emulator start, the first try included. Maps to
  /// <c>GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_ATTEMPTS</c>. Default 3. Range 1 to 10.
  /// </summary>
  public int QueueDeviceWatchdogStartAttempts { get; set; } = DefaultQueueDeviceWatchdogStartAttempts;

  /// <summary>
  /// Wait in milliseconds between two tries of the emulator start of a watchdog restart. Maps to
  /// <c>GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_RETRY_DELAY_MS</c>. Default 60000. Range 0 to 600000.
  /// </summary>
  public int QueueDeviceWatchdogStartRetryDelayMs { get; set; } = DefaultQueueDeviceWatchdogStartRetryDelayMs;

  /// <summary>
  /// Puts a value of <c>GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_ATTEMPTS</c> into the range 1 to 10.
  /// Null or a value below 1 gives the default 3. A value above 10 gives 10.
  /// </summary>
  /// <param name="value">The value from the configuration, or null when it is absent or not a number.</param>
  public static int NormalizeQueueDeviceWatchdogStartAttempts(int? value) {
    if (value is not { } v || v < 1) return DefaultQueueDeviceWatchdogStartAttempts;
    return Math.Min(v, MaxQueueDeviceWatchdogStartAttempts);
  }

  /// <summary>
  /// Puts a value of <c>GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_RETRY_DELAY_MS</c> into the range 0 to 600000.
  /// Null gives the default 60000. A negative value gives 0. A value above 600000 gives 600000.
  /// </summary>
  /// <param name="value">The value from the configuration, or null when it is absent or not a number.</param>
  public static int NormalizeQueueDeviceWatchdogStartRetryDelayMs(int? value) {
    if (value is not { } v) return DefaultQueueDeviceWatchdogStartRetryDelayMs;
    return Math.Clamp(v, 0, MaxQueueDeviceWatchdogStartRetryDelayMs);
  }

  /// <summary>
  /// How long to wait, in milliseconds, before re-firing a time-of-day timer entry whose sequence
  /// failed. Maps to <c>GAMEBOT_QUEUE_DAILY_RETRY_DELAY_MS</c>. Default 1800000 (30 minutes).
  /// <para>
  /// A time-of-day entry fires at most once per calendar day, so before this existed a single failed
  /// firing - one flaky image detection, one popup in the way - cost the whole day's task with no way
  /// to notice or recover until the next day's slot.
  /// </para>
  /// </summary>
  public int QueueDailyRetryDelayMs { get; set; } = 1800000;

  /// <summary>
  /// How many times to re-fire a failed time-of-day timer entry before giving up until its next
  /// day's slot. Maps to <c>GAMEBOT_QUEUE_DAILY_RETRY_MAX_ATTEMPTS</c>. Default 3; <c>0</c> disables
  /// daily retries entirely (the pre-feature behaviour).
  /// </summary>
  public int QueueDailyRetryMaxAttempts { get; set; } = 3;

  /// <summary>The default of <see cref="QueueResumeFallbackWindowMinutes"/>.</summary>
  public const int DefaultQueueResumeFallbackWindowMinutes = 60;

  /// <summary>The largest value of <see cref="QueueResumeFallbackWindowMinutes"/> (24 hours).</summary>
  public const int MaxQueueResumeFallbackWindowMinutes = 1440;

  /// <summary>
  /// The window in minutes of the fallback of a resume after a service restart (feature 226). When the saved state
  /// is not usable, a once-per-run entry whose sequence ended with <c>success</c> or <c>goalReached</c> in this
  /// window counts as done. Maps to <c>GAMEBOT_QUEUE_RESUME_FALLBACK_WINDOW_MINUTES</c>. Range 0 to 1440, default 60.
  /// 0 turns off this rule.
  /// </summary>
  public int QueueResumeFallbackWindowMinutes { get; set; } = DefaultQueueResumeFallbackWindowMinutes;

  /// <summary>
  /// Reads a value of <c>GAMEBOT_QUEUE_RESUME_FALLBACK_WINDOW_MINUTES</c> (feature 226). A value from 0 to 1440 is
  /// kept. A value out of range, or a value that is not a number, gives the default 60.
  /// </summary>
  /// <param name="value">The value from the configuration, or null when it is absent or not a number.</param>
  public static int NormalizeQueueResumeFallbackWindowMinutes(int? value) =>
    value is { } v && v >= 0 && v <= MaxQueueResumeFallbackWindowMinutes ? v : DefaultQueueResumeFallbackWindowMinutes;
}
