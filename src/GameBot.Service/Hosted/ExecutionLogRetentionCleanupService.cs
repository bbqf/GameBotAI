using System.Diagnostics;
using GameBot.Domain.Alerts;
using GameBot.Domain.Logging;
using GameBot.Service.Services.ExecutionLog;

namespace GameBot.Service.Hosted;

internal sealed partial class ExecutionLogRetentionCleanupService : BackgroundService {
  private readonly IServiceProvider _serviceProvider;
  private readonly ILogger<ExecutionLogRetentionCleanupService> _logger;
  private readonly DateTimeOffset _processStartUtc;

  public ExecutionLogRetentionCleanupService(IServiceProvider serviceProvider, ILogger<ExecutionLogRetentionCleanupService> logger)
    : this(serviceProvider, logger, GetProcessStartUtc()) {
  }

  /// <summary>Test constructor. Sets the process start time that the start sweep uses.</summary>
  internal ExecutionLogRetentionCleanupService(IServiceProvider serviceProvider, ILogger<ExecutionLogRetentionCleanupService> logger, DateTimeOffset processStartUtc) {
    _serviceProvider = serviceProvider;
    _logger = logger;
    _processStartUtc = processStartUtc;
  }

  protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
    // Feature 198 (FR-006): one time at start, close the "running" entries of an earlier service process.
    // The sweep runs also when the retention policy is off.
    try {
      using var scope = _serviceProvider.CreateScope();
      var repository = scope.ServiceProvider.GetRequiredService<IExecutionLogRepository>();
      var closed = await repository.CloseAbandonedRunningAsync(_processStartUtc, stoppingToken).ConfigureAwait(false);
      if (closed > 0) {
        Log.StartSweepClosed(_logger, closed);
      }
    }
    catch (OperationCanceledException) {
      return;
    }
    catch (Exception ex) {
      Log.StartSweepFailed(_logger, ex);
    }

    // Feature 228: the standard log has its own start sweep. A fault in one store does not stop the other.
    try {
      using var scope = _serviceProvider.CreateScope();
      var standard = scope.ServiceProvider.GetService<IStandardLogRepository>();
      if (standard is not null) {
        var closed = await standard.CloseAbandonedRunningAsync(_processStartUtc, stoppingToken).ConfigureAwait(false);
        if (closed > 0) {
          Log.StandardStartSweepClosed(_logger, closed);
        }
      }
    }
    catch (OperationCanceledException) {
      return;
    }
    catch (Exception ex) {
      Log.StartSweepFailed(_logger, ex);
    }

    while (!stoppingToken.IsCancellationRequested) {
      try {
        using var scope = _serviceProvider.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IExecutionLogService>();
        var policy = await svc.GetRetentionAsync(stoppingToken).ConfigureAwait(false);
        var result = await svc.CleanupExpiredAsync(stoppingToken).ConfigureAwait(false);
        if (result.DeletedEntries > 0) {
          Log.CleanupRemoved(_logger, result.DeletedEntries);
        }
        if (result.DeletedStrayFiles > 0) {
          Log.CleanupStrayRemoved(_logger, result.DeletedStrayFiles);
        }
        if (result.FailedDeletes > 0) {
          Log.CleanupDeleteFailed(_logger, result.FailedDeletes, result.FirstError ?? string.Empty);
        }

        // Feature 215: the alert events use the same policy. A fault here does not stop the cycle.
        if (policy.Enabled) {
          await CleanupAlertEventsAsync(scope.ServiceProvider, policy, stoppingToken).ConfigureAwait(false);
        }

        await Task.Delay(TimeSpan.FromMinutes(Math.Max(1, policy.CleanupIntervalMinutes)), stoppingToken).ConfigureAwait(false);
      }
      catch (OperationCanceledException) {
        break;
      }
      catch (Exception ex) {
        Log.CleanupFailed(_logger, ex);
        await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken).ConfigureAwait(false);
      }
    }
  }

  private async Task CleanupAlertEventsAsync(IServiceProvider services, ExecutionLogRetentionPolicy policy, CancellationToken ct) {
    try {
      var store = services.GetRequiredService<IAlertEventStore>();
      var cutoff = DateTimeOffset.UtcNow - TimeSpan.FromDays(Math.Max(1, policy.RetentionDays));
      var removed = await store.DeleteOlderThanAsync(cutoff, ct).ConfigureAwait(false);
      if (removed > 0) {
        Log.AlertCleanupRemoved(_logger, removed);
      }
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested) {
      throw;
    }
    catch (Exception ex) {
      Log.AlertCleanupFailed(_logger, ex.GetType().Name);
    }
  }

  private static DateTimeOffset GetProcessStartUtc() {
    using var process = Process.GetCurrentProcess();
    return new DateTimeOffset(process.StartTime.ToUniversalTime(), TimeSpan.Zero);
  }

  private static partial class Log {
    [LoggerMessage(EventId = 7100, Level = LogLevel.Information, Message = "Execution log cleanup removed {Count} expired entries.")]
    public static partial void CleanupRemoved(ILogger logger, int count);

    [LoggerMessage(EventId = 7101, Level = LogLevel.Warning, Message = "Execution log cleanup cycle failed.")]
    public static partial void CleanupFailed(ILogger logger, Exception ex);

    [LoggerMessage(EventId = 7102, Level = LogLevel.Information, Message = "Execution log start sweep closed {Count} running entries of an earlier service process.")]
    public static partial void StartSweepClosed(ILogger logger, int count);

    [LoggerMessage(EventId = 7103, Level = LogLevel.Warning, Message = "Execution log start sweep failed.")]
    public static partial void StartSweepFailed(ILogger logger, Exception ex);

    [LoggerMessage(EventId = 7104, Level = LogLevel.Information, Message = "Execution log cleanup removed {Count} broken or temporary files.")]
    public static partial void CleanupStrayRemoved(ILogger logger, int count);

    [LoggerMessage(EventId = 12053, Level = LogLevel.Information, Message = "Alert event cleanup removed {Count} events.")]
    public static partial void AlertCleanupRemoved(ILogger logger, int count);

    [LoggerMessage(EventId = 12054, Level = LogLevel.Warning, Message = "Alert event cleanup failed. The next cycle tries again. Error type: {ErrorType}.")]
    public static partial void AlertCleanupFailed(ILogger logger, string errorType);

    [LoggerMessage(EventId = 7107, Level = LogLevel.Information, Message = "Standard log start sweep closed {Count} running entries of an earlier service process.")]
    public static partial void StandardStartSweepClosed(ILogger logger, int count);

    [LoggerMessage(EventId = 7105, Level = LogLevel.Warning, Message = "Execution log cleanup could not delete {Count} files. The next cycle tries again. First error: {Error}")]
    public static partial void CleanupDeleteFailed(ILogger logger, int count, string error);
  }
}
