using GameBot.Domain.Alerts;
using GameBot.Domain.Commands;
using GameBot.Domain.Commands.Notify;
using GameBot.Domain.Notifications;
using GameBot.Domain.Queues;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GameBot.Service.Services.Notifications;

/// <summary>
/// The one reader of the work channel and the only owner of the failure streak state (feature 120,
/// FR-023). It reads the level of the queue when it handles a job, applies the level and streak rules
/// of research R-003, and starts the sends for the message. It never waits for a send, so a stuck
/// target cannot delay the next job. Sends to one target for one queue and sequence pair run in the
/// order of the jobs (FR-024).
/// </summary>
internal sealed partial class QueueNotificationWorker : BackgroundService {
  private readonly QueueNotificationDispatcher _dispatcher;
  private readonly IQueueRepository _queues;
  private readonly ISequenceRepository _sequences;
  private readonly INotificationTargetStore _targets;
  private readonly IAlertEventStore _alertEvents;
  private readonly Dictionary<string, INotificationChannel> _channels;
  private readonly NotificationDispatchLimits _limits;
  private readonly ILogger<QueueNotificationWorker> _logger;
  private readonly NotificationStreakState _streaks = new();
  private readonly NotificationLastSentState _lastSent = new();
  private readonly Dictionary<string, SendChain> _chains = new(StringComparer.Ordinal);
  private int _activeSends;

  // Feature 215: the last message that the alert event log got. The event log acts as one extra target
  // that gets all run messages and all device alerts. Only the worker thread uses this field.
  private LastSentMessage? _lastRecorded;

  public QueueNotificationWorker(
    QueueNotificationDispatcher dispatcher,
    IQueueRepository queues,
    ISequenceRepository sequences,
    INotificationTargetStore targets,
    IAlertEventStore alertEvents,
    IEnumerable<INotificationChannel> channels,
    ILogger<QueueNotificationWorker> logger,
    NotificationDispatchLimits? limits = null) {
    _dispatcher = dispatcher;
    _queues = queues;
    _sequences = sequences;
    _targets = targets;
    _alertEvents = alertEvents;
    _channels = channels.ToDictionary(c => c.Type, StringComparer.OrdinalIgnoreCase);
    _limits = limits ?? new NotificationDispatchLimits();
    _logger = logger;
  }

  /// <summary>The streak state. Tests read it. Only the worker writes it.</summary>
  internal NotificationStreakState Streaks => _streaks;

  /// <summary>The count of send tasks that run now.</summary>
  internal int ActiveSends => Volatile.Read(ref _activeSends);

  protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
    try {
      await foreach (var work in _dispatcher.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false)) {
        await HandleAsync(work).ConfigureAwait(false);
      }
    }
    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) {
      // The host stops. Jobs that wait are lost. This is accepted.
    }
  }

  /// <summary>Handles one work item. Never throws.</summary>
  internal async Task HandleAsync(NotificationWork work) {
    try {
      if (work.ResetQueueId is { } resetId) {
        var removed = _streaks.RemoveQueue(resetId);
        Log.StreaksReset(_logger, resetId, removed);
        return;
      }

      if (work.Alert is { } alert) {
        await HandleAlertAsync(alert).ConfigureAwait(false);
        return;
      }

      if (work.Text is { } text) {
        await HandleTextAsync(text).ConfigureAwait(false);
        return;
      }

      if (work.SystemNotice is { } system) {
        HandleSystemAlert(system);
        return;
      }

      if (work.Job is { } job) {
        try {
          await HandleJobAsync(job).ConfigureAwait(false);
        }
        finally {
          _dispatcher.MarkJobHandled();
        }
      }
    }
    catch (Exception ex) {
      Log.HandleFaulted(_logger, ex.GetType().Name);
    }
  }

  private async Task HandleJobAsync(QueueNotificationJob job) {
    ExecutionQueue? queue;
    try {
      queue = await _queues.GetAsync(job.QueueId).ConfigureAwait(false);
    }
    catch (Exception ex) {
      Log.QueueReadFailed(_logger, job.QueueId, ex.GetType().Name);
      return;
    }

    // A job for a deleted queue is dropped. A job for a level None queue changes no state.
    if (queue is null || queue.NotificationLevel == NotificationLevel.None) return;

    // Feature 122: one read of the sequence gives the name and the exclude option. If the read fails,
    // the option is treated as off.
    var (sequenceName, excludeSuccess) = await ReadSequenceAsync(job.SequenceId).ConfigureAwait(false);
    var message = Decide(queue.NotificationLevel, job, excludeSuccess);
    if (message is null) return;

    var text = NotificationMessageFormatter.Format(queue.Name, queue.Id, sequenceName, job.SequenceId, message.Value, job.Message);
    StartSend(text, job, message.Value, queue.Name, sequenceName);
  }

  // Feature 121: a device alert goes to all enabled targets. It ignores the level of the queue and the
  // streak state, and it is never dropped by the send cap. The worker does not wait for the sends.
  private async Task HandleAlertAsync(QueueAlert alert) {
    string? queueName = null;
    try {
      queueName = (await _queues.GetAsync(alert.QueueId).ConfigureAwait(false))?.Name;
    }
    catch (Exception ex) {
      Log.QueueReadFailed(_logger, alert.QueueId, ex.GetType().Name);
    }

    var text = NotificationMessageFormatter.FormatAlert(queueName, alert.QueueId, alert.Kind, alert.Reason, alert.Attempts);
    RecordAlert(alert, queueName, text);
    List<NotificationTarget> targets;
    try {
      targets = _targets.List().Where(t => t.Enabled).ToList();
    }
    catch (Exception ex) {
      Log.SendFaulted(_logger, ex.GetType().Name);
      return;
    }

    if (targets.Count == 0) {
      Log.AlertNoTarget(_logger, alert.QueueId, alert.Kind);
      return;
    }

    // Feature 126: an alert is never dropped. It is the last message sent to each target.
    var alertMessage = new LastSentMessage(alert.QueueId, "alert", "alert", text);
    foreach (var target in targets) _lastSent.Record(target.Id, alertMessage);

    var sends = targets.Select(target => ChainSend(target, text, alert.QueueId, "alert")).ToList();
    _ = Task.Run(async () => {
      try {
        var results = await Task.WhenAll(sends).ConfigureAwait(false);
        var ok = results.Any(r => r.Succeeded);
        var error = ok ? null : results.Select(r => r.Reason).FirstOrDefault(r => !string.IsNullOrEmpty(r)) ?? "unknown";
        alert.OnCompleted?.Invoke(DateTimeOffset.Now, ok, error);
      }
      catch (Exception ex) {
        Log.SendFaulted(_logger, ex.GetType().Name);
      }
    });
  }

  // Feature 234: a system alert goes to all enabled targets and is recorded as an alert event. It is never dropped
  // by the send cap. The worker does not wait for the sends.
  private void HandleSystemAlert(SystemAlert alert) {
    try {
      _alertEvents.Append(AlertEvent.Create(
        DateTimeOffset.UtcNow, alert.Source, AlertEventStatuses.Failure, null, null, null, null, alert.Text));
    }
    catch (Exception ex) {
      Log.RecordFailed(_logger, ex.GetType().Name);
    }

    List<NotificationTarget> targets;
    try {
      targets = _targets.List().Where(t => t.Enabled).ToList();
    }
    catch (Exception ex) {
      Log.SendFaulted(_logger, ex.GetType().Name);
      return;
    }

    if (targets.Count == 0) return;
    var sends = targets.Select(target => ChainSend(target, alert.Text, "system", alert.Source)).ToList();
    _ = Task.Run(async () => {
      try {
        await Task.WhenAll(sends).ConfigureAwait(false);
      }
      catch (Exception ex) {
        Log.SendFaulted(_logger, ex.GetType().Name);
      }
    });
  }

  // Issue #335: a notify step with no url sends its text to all enabled targets. Feature 183: the text
  // starts with the queue name and " : ". A step that runs outside a queue (scope "adhoc") sends the
  // plain text. It ignores the queue level, the streaks, and the last-sent state. The worker does not
  // wait for the sends. It sets the completion exactly one time, also on a fault.
  private async Task HandleTextAsync(TextSend send) {
    try {
      var (text, queueName) = await LabelTextAsync(send).ConfigureAwait(false);
      await RecordTextAsync(send, queueName).ConfigureAwait(false);
      List<NotificationTarget> targets;
      try {
        targets = _targets.List().Where(t => t.Enabled).ToList();
      }
      catch (Exception ex) {
        Log.SendFaulted(_logger, ex.GetType().Name);
        send.Completion.TrySetResult(TextSendOutcome.NoTarget());
        return;
      }

      if (targets.Count == 0) {
        send.Completion.TrySetResult(TextSendOutcome.NoTarget());
        return;
      }

      // The worker thread chains here, so the sends for one target keep the order of the steps.
      var sends = targets.Select(target => ChainSend(target, text, send.ScopeKey, $"notify:{send.SequenceId}")).ToList();
      _ = Task.Run(async () => {
        try {
          var results = await Task.WhenAll(sends).ConfigureAwait(false);
          var failed = results.Count(r => !r.Succeeded);
          if (failed < results.Length) {
            if (failed > 0) Log.TextPartiallyDelivered(_logger, send.SequenceId, failed, results.Length);
            send.Completion.TrySetResult(TextSendOutcome.Delivered());
          }
          else {
            var reason = results.Select(r => r.Reason).FirstOrDefault(r => !string.IsNullOrEmpty(r)) ?? "unknown";
            send.Completion.TrySetResult(TextSendOutcome.Failed(reason));
          }
        }
        catch (Exception ex) {
          Log.SendFaulted(_logger, ex.GetType().Name);
          send.Completion.TrySetResult(TextSendOutcome.Failed(ex.GetType().Name));
        }
      });
    }
    catch (Exception ex) {
      Log.SendFaulted(_logger, ex.GetType().Name);
      send.Completion.TrySetResult(TextSendOutcome.Failed(ex.GetType().Name));
    }
  }

  // Feature 183: adds the queue label. A run outside a queue has no label. A missing queue, a blank
  // name, or a failed read gives the queue ID as the label, so the message is never dropped.
  private async Task<(string Text, string? QueueName)> LabelTextAsync(TextSend send) {
    if (string.Equals(send.ScopeKey, NotifyPayload.AdhocScope, StringComparison.Ordinal)) return (send.Text, null);

    string? queueName = null;
    try {
      queueName = (await _queues.GetAsync(send.ScopeKey).ConfigureAwait(false))?.Name;
    }
    catch (Exception ex) {
      Log.QueueReadFailed(_logger, send.ScopeKey, ex.GetType().Name);
    }

    return (NotificationMessageFormatter.FormatNotifyText(queueName, send.ScopeKey, send.Text), queueName);
  }

  // The state table of research R-003, for levels Failure and Success+Failure.
  // Feature 122: a sequence with the exclude option gets no plain "success" message. A "recovered"
  // message for an open streak is still sent.
  private NotificationMessageStatus? Decide(NotificationLevel level, QueueNotificationJob job, bool excludeSuccess) {
    switch (job.Status) {
      case NotificationRunStatus.Cancelled:
        // A cancelled run sends a message and changes no streak.
        return NotificationMessageStatus.Cancelled;

      case NotificationRunStatus.GoalReached:
        // Feature 214: a goal sends a message at both levels. It changes no streak: a goal does not
        // open a streak and does not close one, so there is no "recovered" message for it.
        return NotificationMessageStatus.GoalReached;

      case NotificationRunStatus.Failure:
        // Feature 126: the streak decides only the "recovered" message. A repeated failure is dropped
        // later, for each target, when the last message sent to the target is the same (StartSend).
        _streaks.Open(job.QueueId, job.SequenceId);
        return NotificationMessageStatus.Failure;

      default:
        if (_streaks.IsOpen(job.QueueId, job.SequenceId)) {
          _streaks.Close(job.QueueId, job.SequenceId);
          return NotificationMessageStatus.Recovered;
        }

        return level == NotificationLevel.SuccessAndFailure && !excludeSuccess ? NotificationMessageStatus.Success : null;
    }
  }

  private static string StatusKey(NotificationMessageStatus status) => status switch {
    NotificationMessageStatus.Failure => "failure",
    NotificationMessageStatus.Success => "success",
    NotificationMessageStatus.Recovered => "recovered",
    NotificationMessageStatus.GoalReached => "goalReached",
    _ => "cancelled"
  };

  private async Task<(string? Name, bool ExcludeSuccess)> ReadSequenceAsync(string sequenceId) {
    try {
      var sequence = await _sequences.GetAsync(sequenceId).ConfigureAwait(false);
      return (sequence?.Name, sequence?.ExcludeFromSuccessNotifications ?? false);
    }
    catch (Exception ex) {
      Log.SequenceReadFailed(_logger, sequenceId, ex.GetType().Name);
      return (null, false);
    }
  }

  // Starts one send task and does not wait for it. The task never touches the streak state.
  private void StartSend(string text, QueueNotificationJob job, NotificationMessageStatus status, string? queueName, string? sequenceName) {
    if (Interlocked.Increment(ref _activeSends) > _limits.MaxParallelSends) {
      Interlocked.Decrement(ref _activeSends);
      Log.SendDropped(_logger, job.QueueId, job.SequenceId, _limits.MaxParallelSends);
      return;
    }

    // Feature 215: the record comes before the read of the target list, so it also works with no target.
    var message = new LastSentMessage(job.QueueId, job.SequenceId, StatusKey(status), text);
    RecordRun(job, status, message, queueName, sequenceName);

    List<NotificationTarget> targets;
    try {
      targets = _targets.List().Where(t => t.Enabled).ToList();
    }
    catch (Exception ex) {
      Log.SendFaulted(_logger, ex.GetType().Name);
      Interlocked.Decrement(ref _activeSends);
      return;
    }

    // Feature 126: a failure goes to a target only when the last message sent to it is not the same.
    if (status == NotificationMessageStatus.Failure) {
      targets = targets.Where(t => !_lastSent.IsSame(t.Id, message)).ToList();
    }

    if (targets.Count == 0) {
      Interlocked.Decrement(ref _activeSends);
      return;
    }

    foreach (var target in targets) _lastSent.Record(target.Id, message);

    // The worker thread chains here, in the order of the jobs. This gives the send order for each
    // target, queue and sequence (FR-024). Different targets and different pairs run in parallel.
    var sends = targets.Select(target => ChainSend(target, text, job.QueueId, job.SequenceId)).ToList();
    _ = Task.Run(async () => {
      try {
        await Task.WhenAll(sends).ConfigureAwait(false);
      }
      catch (Exception ex) {
        Log.SendFaulted(_logger, ex.GetType().Name);
      }
      finally {
        Interlocked.Decrement(ref _activeSends);
      }
    });
  }

  // Feature 215: records one run message. A failure that is the same as the last recorded message is
  // skipped, the same as for a Telegram target. This method never throws, so a store fault cannot stop a send.
  private void RecordRun(QueueNotificationJob job, NotificationMessageStatus status, LastSentMessage message, string? queueName, string? sequenceName) {
    try {
      if (status == NotificationMessageStatus.Failure && _lastRecorded == message) return;
      _lastRecorded = message;
      var extra = status == NotificationMessageStatus.GoalReached ? job.Message : null;
      _alertEvents.Append(AlertEvent.Create(
        DateTimeOffset.UtcNow, AlertEventKinds.Run, AlertStatusKey(status), job.QueueId, queueName, job.SequenceId, sequenceName,
        string.IsNullOrWhiteSpace(extra) ? null : extra));
    }
    catch (Exception ex) {
      Log.RecordFailed(_logger, ex.GetType().Name);
    }
  }

  // Feature 215: records one device alert. It never throws.
  private void RecordAlert(QueueAlert alert, string? queueName, string text) {
    try {
      _lastRecorded = new LastSentMessage(alert.QueueId, "alert", "alert", text);
      var status = alert.Kind switch {
        QueueAlertKind.NotLive => AlertEventStatuses.NotLive,
        QueueAlertKind.LiveAgain => AlertEventStatuses.LiveAgain,
        _ => AlertEventStatuses.RecoveryFailed
      };
      _alertEvents.Append(AlertEvent.Create(
        DateTimeOffset.UtcNow, AlertEventKinds.Device, status, alert.QueueId, queueName, null, null,
        NotificationMessageFormatter.AlertExtraText(alert.Kind, alert.Reason, alert.Attempts)));
    }
    catch (Exception ex) {
      Log.RecordFailed(_logger, ex.GetType().Name);
    }
  }

  // Feature 215: records one notify text. It does not change the last recorded message. It never throws.
  private async Task RecordTextAsync(TextSend send, string? queueName) {
    try {
      var (sequenceName, _) = await ReadSequenceAsync(send.SequenceId).ConfigureAwait(false);
      var adhoc = string.Equals(send.ScopeKey, NotifyPayload.AdhocScope, StringComparison.Ordinal);
      _alertEvents.Append(AlertEvent.Create(
        DateTimeOffset.UtcNow, AlertEventKinds.Notify, AlertEventStatuses.Message, adhoc ? null : send.ScopeKey, queueName,
        send.SequenceId, sequenceName, send.Text));
    }
    catch (Exception ex) {
      Log.RecordFailed(_logger, ex.GetType().Name);
    }
  }

  private static string AlertStatusKey(NotificationMessageStatus status) => status switch {
    NotificationMessageStatus.Success => AlertEventStatuses.Success,
    NotificationMessageStatus.Failure => AlertEventStatuses.Failure,
    NotificationMessageStatus.Recovered => AlertEventStatuses.Recovered,
    NotificationMessageStatus.GoalReached => AlertEventStatuses.GoalReached,
    _ => AlertEventStatuses.Cancelled
  };

  // A send waits for the earlier send of the same target, queue and sequence. That earlier send ends
  // at its own time limit, so a stuck target delays only later messages of the same pair.
  private Task<NotificationSendResult> ChainSend(NotificationTarget target, string text, string queueId, string sequenceKey) {
    var key = $"{target.Id}\u001f{queueId}\u001f{sequenceKey}";
    Task previous;
    Task<NotificationSendResult> current;
    lock (_chains) {
      if (_chains.TryGetValue(key, out var chain)) {
        previous = chain.Tail;
        chain.Pending++;
      }
      else {
        previous = Task.CompletedTask;
        chain = new SendChain { Pending = 1 };
        _chains[key] = chain;
      }

      current = Task.Run(() => RunChainedAsync(previous, key, target, text));
      chain.Tail = current;
    }

    return current;
  }

  private async Task<NotificationSendResult> RunChainedAsync(Task previous, string key, NotificationTarget target, string text) {
    try {
      try {
        await previous.ConfigureAwait(false);
      }
      catch (Exception) {
        // The earlier send handles its own errors. Nothing more to do here.
      }

      // Each message has one time limit. It starts when the send starts.
      using var limit = new CancellationTokenSource(_limits.SendTimeout);
      return await SendOneAsync(target, text, limit.Token).ConfigureAwait(false);
    }
    finally {
      lock (_chains) {
        if (_chains.TryGetValue(key, out var chain) && --chain.Pending == 0) _chains.Remove(key);
      }
    }
  }

  private sealed class SendChain {
    public Task Tail { get; set; } = Task.CompletedTask;

    public int Pending { get; set; }
  }

  private async Task<NotificationSendResult> SendOneAsync(NotificationTarget target, string text, CancellationToken limit) {
    if (!_channels.TryGetValue(target.Type, out var channel)) {
      Log.UnknownType(_logger, target.Id, target.Type);
      return NotificationSendResult.Failed("unknown target type");
    }

    try {
      var send = channel.SendAsync(target, text, limit);
      // WaitAsync ends at the limit also when the channel ignores the token.
      var result = await send.WaitAsync(_limits.SendTimeout, limit).ConfigureAwait(false);
      if (!result.Succeeded) {
        Log.TargetFailed(_logger, target.Id, target.Name, result.Reason ?? "unknown");
      }
      return result;
    }
    catch (Exception ex) when (ex is TimeoutException || (ex is OperationCanceledException && limit.IsCancellationRequested)) {
      // The limit source cancels its token at the same time limit. No manual cancel is necessary.
      Log.TargetTimedOut(_logger, target.Id, target.Name);
      return NotificationSendResult.Failed("time limit");
    }
    catch (Exception ex) {
      Log.TargetFaulted(_logger, target.Id, target.Name, ex.GetType().Name);
      return NotificationSendResult.Failed(ex.GetType().Name);
    }
  }

  private static partial class Log {
    [LoggerMessage(EventId = 12030, Level = LogLevel.Debug, Message = "Streaks of queue {QueueId} reset. Removed keys: {Removed}.")]
    public static partial void StreaksReset(ILogger logger, string queueId, int removed);

    [LoggerMessage(EventId = 12031, Level = LogLevel.Warning, Message = "The notification worker could not handle one item. Error type: {ErrorType}.")]
    public static partial void HandleFaulted(ILogger logger, string errorType);

    [LoggerMessage(EventId = 12032, Level = LogLevel.Warning, Message = "The queue {QueueId} could not be read for a notification. Error type: {ErrorType}.")]
    public static partial void QueueReadFailed(ILogger logger, string queueId, string errorType);

    [LoggerMessage(EventId = 12033, Level = LogLevel.Warning, Message = "The sequence {SequenceId} could not be read for a notification. The ID is used as the name. The option to exclude success notifications is treated as off. Error type: {ErrorType}.")]
    public static partial void SequenceReadFailed(ILogger logger, string sequenceId, string errorType);

    [LoggerMessage(EventId = 12034, Level = LogLevel.Warning, Message = "Notification dropped: {Cap} sends already run. Queue {QueueId}, sequence {SequenceId}.")]
    public static partial void SendDropped(ILogger logger, string queueId, string sequenceId, int cap);

    [LoggerMessage(EventId = 12035, Level = LogLevel.Warning, Message = "A notification send task faulted. Error type: {ErrorType}.")]
    public static partial void SendFaulted(ILogger logger, string errorType);

    [LoggerMessage(EventId = 12036, Level = LogLevel.Warning, Message = "Target {TargetId} has the unknown type {TargetType}. The target is skipped.")]
    public static partial void UnknownType(ILogger logger, string targetId, string targetType);

    [LoggerMessage(EventId = 12037, Level = LogLevel.Warning, Message = "Notification to target {TargetId} ({TargetName}) failed: {Reason}")]
    public static partial void TargetFailed(ILogger logger, string targetId, string targetName, string reason);

    [LoggerMessage(EventId = 12038, Level = LogLevel.Warning, Message = "Notification to target {TargetId} ({TargetName}) did not end within the time limit. The message is dropped for this target.")]
    public static partial void TargetTimedOut(ILogger logger, string targetId, string targetName);

    [LoggerMessage(EventId = 12040, Level = LogLevel.Information, Message = "No notification target is available for the {Kind} alert of queue {QueueId}. The alert is not sent.")]
    public static partial void AlertNoTarget(ILogger logger, string queueId, QueueAlertKind kind);

    [LoggerMessage(EventId = 12041, Level = LogLevel.Warning, Message = "The notify text of sequence {SequenceId} reached some targets. {Failed} of {Total} targets did not accept it.")]
    public static partial void TextPartiallyDelivered(ILogger logger, string sequenceId, int failed, int total);

    [LoggerMessage(EventId = 12050, Level = LogLevel.Warning, Message = "The alert event could not be recorded. The message is sent. Error type: {ErrorType}.")]
    public static partial void RecordFailed(ILogger logger, string errorType);

    [LoggerMessage(EventId = 12039, Level = LogLevel.Warning, Message = "Notification to target {TargetId} ({TargetName}) faulted. Error type: {ErrorType}.")]
    public static partial void TargetFaulted(ILogger logger, string targetId, string targetName, string errorType);
  }
}
