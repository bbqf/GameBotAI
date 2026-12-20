using GameBot.Service.Services.QueueExecution;

namespace GameBot.Service.Hosted;

/// <summary>
/// Waits for the queue runs to end when the service stops (feature 237). The runs are not hosted services, and
/// <c>Program.cs</c> disposes the services after the host stop. Without this wait, a run could use a disposed service,
/// or lose its end entry and its last resume state save.
/// </summary>
internal sealed partial class QueueShutdownService : IHostedService {
  // Resolved at stop time, so a service stop with no run does not build the queue engine (FR-009).
  private readonly IServiceProvider _serviceProvider;
  private readonly ILogger<QueueShutdownService> _logger;

  public QueueShutdownService(IServiceProvider serviceProvider, ILogger<QueueShutdownService> logger) {
    _serviceProvider = serviceProvider;
    _logger = logger;
  }

  public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

  public async Task StopAsync(CancellationToken cancellationToken) {
    try {
      var registry = _serviceProvider.GetRequiredService<IQueueRunRegistry>();
      var count = registry.Snapshot().Count;
      if (count == 0) return;
      ShutdownWaitStarted(_logger, count);
      var engine = _serviceProvider.GetRequiredService<IQueueExecutionService>();
      var left = await engine.StopAllForShutdownAsync(cancellationToken).ConfigureAwait(false);
      foreach (var queueId in left) RunDidNotEnd(_logger, queueId);
    }
    catch (Exception ex) {
      WaitFailed(_logger, ex);
    }
  }

  [LoggerMessage(EventId = 7320, Level = LogLevel.Information, Message = "Service stop: waiting for {Count} queue run(s) to end.")]
  private static partial void ShutdownWaitStarted(ILogger logger, int Count);

  [LoggerMessage(EventId = 7321, Level = LogLevel.Warning, Message = "Service stop: the run of queue {QueueId} did not end in the shutdown time limit.")]
  private static partial void RunDidNotEnd(ILogger logger, string QueueId);

  [LoggerMessage(EventId = 7322, Level = LogLevel.Warning, Message = "Service stop: the wait for the queue runs failed.")]
  private static partial void WaitFailed(ILogger logger, Exception ex);
}
