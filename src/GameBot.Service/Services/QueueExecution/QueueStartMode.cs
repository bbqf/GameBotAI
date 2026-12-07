namespace GameBot.Service.Services.QueueExecution;

/// <summary>How a queue run starts (feature 226).</summary>
internal enum QueueStartMode {
  /// <summary>
  /// An operator, an API call, or a watchdog starts the run. The run does not read the saved resume state. It deletes
  /// the old file at the start. This is the default.
  /// </summary>
  Manual,

  /// <summary>
  /// The resume pass after a service restart starts the run. The run reads the saved resume state and restores it,
  /// or it uses the run records when the state is not usable.
  /// </summary>
  Resume
}
