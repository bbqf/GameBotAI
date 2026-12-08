namespace GameBot.Domain.Logging;

/// <summary>The settings of the execution logs. The file is <c>config/execution-log-settings.json</c>.</summary>
public sealed class ExecutionLogSettings {
  /// <summary>True when GameBot writes the verbose log for new runs.</summary>
  public bool VerboseEnabled { get; init; }

  /// <summary>The time of the last change. Null when the file does not exist.</summary>
  public DateTimeOffset? UpdatedAtUtc { get; init; }
}
