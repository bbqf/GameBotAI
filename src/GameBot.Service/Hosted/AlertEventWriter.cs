using GameBot.Domain.Alerts;

namespace GameBot.Service.Hosted;

/// <summary>
/// Writes the alert events to the day files (feature 215). The worker adds an event to memory and to a
/// channel. This service reads the channel and writes one line for each event, so the worker never
/// waits for the disk (FR-007).
/// </summary>
internal sealed partial class AlertEventWriter : BackgroundService {
  private readonly IAlertEventStore _store;
  private readonly ILogger<AlertEventWriter> _logger;

  public AlertEventWriter(IAlertEventStore store, ILogger<AlertEventWriter> logger) {
    _store = store;
    _logger = logger;
  }

  protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
    try {
      _store.OnSkippedLines = (file, count) => Log.LinesSkipped(_logger, file, count);
      await _store.EnsureLoadedAsync(stoppingToken).ConfigureAwait(false);
      await foreach (var e in _store.PendingWrites.ReadAllAsync(stoppingToken).ConfigureAwait(false)) {
        try {
          await _store.WriteAsync(e, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) {
          throw;
        }
        catch (Exception ex) {
          Log.WriteFailed(_logger, DayFileName(e), ex.GetType().Name);
        }
      }
    }
    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) {
      // The host stops. Events that wait for the disk are lost. This is accepted.
    }
    catch (Exception ex) {
      Log.WriteFailed(_logger, "alert-events", ex.GetType().Name);
    }
  }

  private static string DayFileName(AlertEvent e) =>
    $"alert-events-{e.OccurredAtUtc.UtcDateTime:yyyyMMdd}.jsonl";

  private static partial class Log {
    [LoggerMessage(EventId = 12051, Level = LogLevel.Warning, Message = "The alert event file {File} could not be written. Error type: {ErrorType}.")]
    public static partial void WriteFailed(ILogger logger, string file, string errorType);

    [LoggerMessage(EventId = 12052, Level = LogLevel.Warning, Message = "The alert event file {File} has {Count} lines that cannot be read. The lines are skipped.")]
    public static partial void LinesSkipped(ILogger logger, string file, int count);
  }
}
