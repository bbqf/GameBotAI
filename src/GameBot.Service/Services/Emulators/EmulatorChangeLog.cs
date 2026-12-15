using GameBot.Domain.Logging;
using GameBot.Service.Services.Notifications;

namespace GameBot.Service.Services.Emulators;

/// <summary>
/// Writes the service log, the standard log, and the alerts of the emulator management (feature 234, research.md R-012).
/// No entry has identity values (IMEI, MAC, Android ID).
/// </summary>
internal sealed partial class EmulatorChangeLog {
  private readonly IStandardLogRepository _standardLog;
  private readonly INotificationDispatcher? _notifier;
  private readonly ILogger<EmulatorChangeLog> _logger;
  private readonly TimeProvider _time;

  public EmulatorChangeLog(IStandardLogRepository standardLog, INotificationDispatcher? notifier, ILogger<EmulatorChangeLog> logger, TimeProvider? time = null) {
    _standardLog = standardLog;
    _notifier = notifier;
    _logger = logger;
    _time = time ?? TimeProvider.System;
  }

  /// <summary>Writes one entry for a done action: the service log and the standard log.</summary>
  /// <param name="action">The action, for example "Settings change".</param>
  /// <param name="instance">The name of the instance.</param>
  /// <param name="index">The index of the instance, or null.</param>
  /// <param name="changes">The old and new values as one short text.</param>
  public async Task WriteDoneAsync(string action, string instance, int? index, string changes) {
    ActionDone(_logger, action, instance, index ?? -1, changes);
    await WriteStandardAsync($"{action} of emulator \"{instance}\": done" + (changes.Length > 0 ? ": " + changes : string.Empty), success: true).ConfigureAwait(false);
  }

  /// <summary>Writes one entry for a failed action, and sends one alert.</summary>
  /// <param name="action">The action.</param>
  /// <param name="instance">The name of the instance.</param>
  /// <param name="index">The index of the instance, or null.</param>
  /// <param name="code">The error code.</param>
  /// <param name="sentence">The sentence for the operator.</param>
  /// <param name="changes">The old and new values as one short text.</param>
  public async Task WriteFailedAsync(string action, string instance, int? index, string code, string sentence, string changes) {
    ActionFailed(_logger, action, instance, index ?? -1, code, changes);
    await WriteStandardAsync($"{action} of emulator \"{instance}\": failed: {code}" + (changes.Length > 0 ? ": " + changes : string.Empty), success: false).ConfigureAwait(false);
    _notifier?.SendSystemAlert(new SystemAlert(GameBot.Domain.Alerts.AlertEventKinds.Emulator, $"Emulator {instance}: {sentence}"));
  }

  /// <summary>Writes the service log entry for a change of the recommended settings.</summary>
  /// <param name="typeId">The type ID.</param>
  /// <param name="changes">The old and new values as one short text.</param>
  public void WriteRecommendedChanged(string typeId, string changes) => RecommendedChanged(_logger, typeId, changes);

  private async Task WriteStandardAsync(string message, bool success) {
    var now = _time.GetUtcNow();
    try {
      await _standardLog.UpsertAsync(new StandardLogEntry {
        Id = "emulator-" + Guid.NewGuid().ToString("N"),
        Kind = StandardLogKinds.Emulator,
        StartedAtUtc = now,
        EndedAtUtc = now,
        Result = success ? StandardLogResults.Success : StandardLogResults.Failure,
        Message = message.Length <= 500 ? message : message[..500]
      }).ConfigureAwait(false);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) {
      LogWriteFailed(_logger, ex);
    }
  }

  [LoggerMessage(EventId = 23400, Level = LogLevel.Information, Message = "Emulator action done: {Action}. Emulator {Name} ({Index}). {Changes}")]
  private static partial void ActionDone(ILogger logger, string action, string name, int index, string changes);

  [LoggerMessage(EventId = 23401, Level = LogLevel.Warning, Message = "Emulator action failed: {Action}. Emulator {Name} ({Index}). Code {Code}. {Changes}")]
  private static partial void ActionFailed(ILogger logger, string action, string name, int index, string code, string changes);

  [LoggerMessage(EventId = 23402, Level = LogLevel.Information, Message = "The recommended settings of {TypeId} changed. {Changes}")]
  private static partial void RecommendedChanged(ILogger logger, string typeId, string changes);

  [LoggerMessage(EventId = 23403, Level = LogLevel.Warning, Message = "GameBot cannot write the standard log entry of the emulator management.")]
  private static partial void LogWriteFailed(ILogger logger, Exception ex);
}
