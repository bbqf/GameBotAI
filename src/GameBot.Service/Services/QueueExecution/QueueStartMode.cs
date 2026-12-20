namespace GameBot.Service.Services.QueueExecution;

/// <summary>How a queue run starts (feature 226).</summary>
internal enum QueueStartMode {
  /// <summary>
  /// An operator or an API call starts the run. The run does not read the saved resume state. It deletes
  /// the old file at the start. This is the default.
  /// </summary>
  Manual,

  /// <summary>
  /// The resume pass after a service restart starts the run. The run reads the saved resume state and restores it,
  /// or it uses the run records when the state is not usable.
  /// </summary>
  Resume,

  /// <summary>
  /// The device watchdog starts the run again (issue #474). The run reads the saved resume state as for <see cref="Resume"/>
  /// (feature 237), and it keeps the file. The run tries the emulator start again when it fails.
  /// </summary>
  WatchdogRestart
}
