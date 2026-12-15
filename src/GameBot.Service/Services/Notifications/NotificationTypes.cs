using System;
using System.Collections.Generic;
using GameBot.Domain.Notifications;

namespace GameBot.Service.Services.Notifications;

/// <summary>The result of a queue entry run, as the notification code sees it (feature 120).</summary>
internal enum NotificationRunStatus {
  Success,
  Failure,
  Cancelled,

  /// <summary>A goal-reached step ended the run (feature 214).</summary>
  GoalReached
}

/// <summary>The status word in a message. <c>Recovered</c> follows an open failure streak.</summary>
internal enum NotificationMessageStatus {
  Success,
  Failure,
  Cancelled,
  Recovered,

  /// <summary>A goal-reached step ended the run (feature 214).</summary>
  GoalReached
}

/// <summary>One field of a target type. The UI builds its form from the field list.</summary>
internal sealed record NotificationField(string Key, string Label, bool Secret, bool Required);

/// <summary>
/// The result of one send to one target. <see cref="Reason"/> is safe text and never has a secret.
/// </summary>
internal sealed record NotificationSendResult(bool Succeeded, string? Reason) {
  public static NotificationSendResult Ok() => new(true, null);

  public static NotificationSendResult Failed(string reason) => new(false, reason);
}

/// <summary>
/// One finished queue entry run. The engine writes it to the dispatcher (feature 120). It has no
/// names: the worker reads the names when it sends.
/// </summary>
internal sealed record QueueNotificationJob(
  string QueueId,
  string SequenceId,
  NotificationRunStatus Status,
  DateTimeOffset RaisedAt,
  string? Message = null);

/// <summary>The kind of a queue alert (feature 121).</summary>
internal enum QueueAlertKind {
  /// <summary>The device stayed not live for longer than the alert time.</summary>
  NotLive,

  /// <summary>The device is live again after a not-live alert.</summary>
  LiveAgain,

  /// <summary>The last allowed recovery attempt failed.</summary>
  RecoveryFailed
}

/// <summary>
/// An alert about the device of a queue (feature 121). The worker sends it to all enabled targets. It
/// ignores the notification level of the queue and the failure streaks. It is never dropped.
/// </summary>
/// <param name="QueueId">The queue. The worker reads the name when it sends.</param>
/// <param name="Kind">The kind of the alert.</param>
/// <param name="Reason">The liveness reason for <see cref="QueueAlertKind.NotLive"/>. Null for the other kinds.</param>
/// <param name="RaisedAt">The local time of the claim.</param>
/// <param name="Attempts">The count of finished recovery attempts. Used by <see cref="QueueAlertKind.RecoveryFailed"/>.</param>
/// <param name="OnCompleted">
/// Called one time when the sends end and at least one target existed: the time, the result (true when at
/// least one target accepted the message) and a safe error text. It is not called when no target exists.
/// </param>
internal sealed record QueueAlert(
  string QueueId,
  QueueAlertKind Kind,
  string? Reason,
  DateTimeOffset RaisedAt,
  int Attempts = 0,
  Action<DateTimeOffset, bool, string?>? OnCompleted = null);

/// <summary>
/// An alert that is not about a queue, for example a failed emulator job (feature 234). The worker sends the text to all
/// enabled targets and records an alert event. It is never dropped.
/// </summary>
/// <param name="Source">The source of the alert, for example <c>emulator</c>. It is the kind of the alert event.</param>
/// <param name="Text">The text of the message.</param>
internal sealed record SystemAlert(string Source, string Text);

/// <summary>The state of a <see cref="TextSendOutcome"/> (issue #335).</summary>
internal enum TextSendState {
  /// <summary>No enabled target exists, or the target list cannot be read.</summary>
  NoTarget,

  /// <summary>At least one target accepted the message.</summary>
  Delivered,

  /// <summary>Targets exist and none accepted the message, or the send could not start.</summary>
  Failed
}

/// <summary>
/// The result of a <see cref="TextSend"/>. <see cref="Reason"/> is safe text and never has a secret.
/// </summary>
internal sealed record TextSendOutcome(TextSendState State, string? Reason) {
  public static TextSendOutcome NoTarget() => new(TextSendState.NoTarget, null);

  public static TextSendOutcome Delivered() => new(TextSendState.Delivered, null);

  public static TextSendOutcome Failed(string reason) => new(TextSendState.Failed, reason);
}

/// <summary>
/// A request to send one plain text to all enabled targets (issue #335). The worker sets
/// <see cref="Completion"/> one time, also on a fault.
/// </summary>
internal sealed record TextSend(
  string Text,
  string ScopeKey,
  string SequenceId,
  TaskCompletionSource<TextSendOutcome> Completion);

/// <summary>
/// An item in the one channel of the dispatcher. It is a run job, an alert, a text send, or a reset
/// control message. A reset message, an alert, and a text send are never dropped.
/// </summary>
internal sealed class NotificationWork {
  private NotificationWork(QueueNotificationJob? job, string? resetQueueId, QueueAlert? alert, TextSend? text, SystemAlert? system = null) {
    Job = job;
    ResetQueueId = resetQueueId;
    Alert = alert;
    Text = text;
    SystemNotice = system;
  }

  /// <summary>The system alert, or null (feature 234).</summary>
  public SystemAlert? SystemNotice { get; }

  public static NotificationWork ForSystemAlert(SystemAlert alert) => new(null, null, null, null, alert);

  public QueueNotificationJob? Job { get; }

  public string? ResetQueueId { get; }

  public QueueAlert? Alert { get; }

  public TextSend? Text { get; }

  public static NotificationWork ForJob(QueueNotificationJob job) => new(job, null, null, null);

  public static NotificationWork ForReset(string queueId) => new(null, queueId, null, null);

  public static NotificationWork ForAlert(QueueAlert alert) => new(null, null, alert, null);

  public static NotificationWork ForText(TextSend text) => new(null, null, null, text);
}

/// <summary>
/// A channel is one target type, for example Telegram (feature 120). A new type needs one class and
/// one DI registration. <see cref="SendAsync"/> MUST NOT throw and MUST NOT put a secret in the reason.
/// </summary>
internal interface INotificationChannel {
  string Type { get; }

  string DisplayName { get; }

  IReadOnlyList<NotificationField> Fields { get; }

  /// <summary>Returns null when the target is valid, else a safe error text.</summary>
  string? Validate(NotificationTarget target);

  Task<NotificationSendResult> SendAsync(NotificationTarget target, string text, CancellationToken ct);
}

/// <summary>
/// The entry point for the queue engine and the queue endpoints (feature 120). Both methods write to
/// one channel that one worker reads, and both return at once.
/// </summary>
internal interface INotificationDispatcher {
  /// <summary>Hands one finished run to the worker. Never blocks and never throws.</summary>
  void Enqueue(QueueNotificationJob job);

  /// <summary>
  /// Closes all open failure streaks of a queue, with no message. The level route calls it after a
  /// save of level None. The delete route calls it after a queue delete. Never dropped.
  /// </summary>
  void ResetStreaks(string queueId);

  /// <summary>
  /// Hands one device alert to the worker (feature 121). The item is never dropped, is not part of
  /// <c>MaxQueuedJobs</c>, never blocks, and never throws.
  /// </summary>
  void SendAlert(QueueAlert alert);

  /// <summary>
  /// Sends one plain text to all enabled targets (issue #335). Returns a task at once, never throws,
  /// and never blocks the caller thread. The task ends when the sends end.
  /// </summary>
  Task<TextSendOutcome> SendText(string text, string scopeKey, string sequenceId, CancellationToken ct);

  /// <summary>
  /// Hands one system alert to the worker (feature 234). The item is never dropped, never blocks, and never throws. The
  /// default does nothing, so a fake of the dispatcher needs no change.
  /// </summary>
  void SendSystemAlert(SystemAlert alert) { }
}

/// <summary>Limits of the dispatcher and the send. The defaults are the values of the design.</summary>
internal sealed class NotificationDispatchLimits {
  /// <summary>Above this count of run jobs that wait, <c>Enqueue</c> drops the new job.</summary>
  public int MaxQueuedJobs { get; init; } = 256;

  /// <summary>Above this count of send tasks that run, the worker drops the message.</summary>
  public int MaxParallelSends { get; init; } = 64;

  /// <summary>One total limit for the send of one message to all targets.</summary>
  public TimeSpan SendTimeout { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>Options of the notification feature. Section <c>Service:Notifications</c>.</summary>
internal sealed class NotificationOptions {
  public const string SectionName = "Service:Notifications";

  /// <summary>Base URL of the Telegram Bot API. Tests point it to a fake handler.</summary>
  public string TelegramBaseUrl { get; set; } = "https://api.telegram.org";

  /// <summary>Time limit of one Telegram attempt.</summary>
  public TimeSpan TelegramAttemptTimeout { get; set; } = TimeSpan.FromSeconds(10);

  /// <summary>Pause between the two Telegram attempts.</summary>
  public TimeSpan TelegramRetryPause { get; set; } = TimeSpan.FromSeconds(1);
}
