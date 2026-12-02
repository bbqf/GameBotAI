using System;
using System.Threading;
using System.Threading.Tasks;
using GameBot.Domain.Queues;
using Microsoft.Extensions.Logging;

namespace GameBot.Service.Services.QueueExecution;

/// <summary>
/// Applies template changes to running queues with no operator action (feature 217). A template save asks for an
/// apply for each running queue that links to the template. The apply runs only where no firing group is in flight:
/// at the gate of the run loop, or at once when the run waits in an operator pause or a failure-policy pause.
/// Many saves before the gate give one apply with the newest template.
/// </summary>
internal sealed partial class QueueAutoApplyService {
  private readonly IQueueRepository _queues;
  private readonly IQueueRunRegistry _runs;
  private readonly IQueueRuntimeStore _runtime;
  private readonly QueueLiveApplyService _liveApply;
  private readonly TimeProvider _time;
  private readonly ILogger<QueueAutoApplyService> _logger;

  public QueueAutoApplyService(
      IQueueRepository queues,
      IQueueRunRegistry runs,
      IQueueRuntimeStore runtime,
      QueueLiveApplyService liveApply,
      ILogger<QueueAutoApplyService> logger,
      TimeProvider? timeProvider = null) {
    _queues = queues;
    _runs = runs;
    _runtime = runtime;
    _liveApply = liveApply;
    _logger = logger;
    _time = timeProvider ?? TimeProvider.System;
  }

  /// <summary>
  /// Asks for an automatic apply on each running queue that links to <paramref name="templateId"/>. A run that waits in a
  /// pause gets the apply at once. Any other run gets the request flag, and the run loop applies at its next gate.
  /// </summary>
  public async Task RequestForTemplateAsync(string templateId, CancellationToken ct = default) {
    var all = await _queues.ListAsync().ConfigureAwait(false);
    foreach (var queue in all) {
      if (!string.Equals(queue.LinkedTemplateId, templateId, StringComparison.Ordinal)) continue;
      if (_runtime.GetStatus(queue.Id) != QueueExecutionStatus.Running) continue;
      if (!_runs.TryGet(queue.Id, out var handle) || handle.Schedule is null) continue;

      handle.RequestAutoApply(_time.GetLocalNow());
      var caller = handle.OperatorPause == OperatorPauseState.Paused ? AutoApplyCaller.OperatorPaused
        : handle.IsPolicyPaused ? AutoApplyCaller.PolicyPaused
        : (AutoApplyCaller?)null;
      if (caller is null) continue;
      await ApplyNowAsync(handle, caller.Value, ct).ConfigureAwait(false);
    }
  }

  /// <summary>
  /// Called by the run loop at its gate, before the operator pause wait. It applies a waiting request. A failure of the
  /// apply never stops the run: the result stays on the handle, and the queue stays as it was.
  /// </summary>
  public Task TryApplyAtGateAsync(QueueRunHandle handle, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(handle);
    return handle.AutoApplyRequested ? ApplyNowAsync(handle, AutoApplyCaller.RunLoopGate, ct) : Task.CompletedTask;
  }

  private async Task ApplyNowAsync(QueueRunHandle handle, AutoApplyCaller caller, CancellationToken ct) {
    if (!handle.TakeAutoApplyRequest()) return;
    try {
      await _liveApply.AutoApplyAsync(handle.QueueId, caller, ct).ConfigureAwait(false);
    }
    catch (OperationCanceledException) {
      throw;
    }
    catch (Exception ex) {
      LogAutoApplyFault(_logger, handle.QueueId, ex);
    }
  }

  [LoggerMessage(EventId = 1176, Level = LogLevel.Error, Message = "Queue {QueueId}: the automatic apply of template changes faulted")]
  private static partial void LogAutoApplyFault(ILogger logger, string queueId, Exception ex);
}
