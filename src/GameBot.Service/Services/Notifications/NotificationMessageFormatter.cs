namespace GameBot.Service.Services.Notifications;

/// <summary>
/// Makes the plain text of a queue message (feature 120): <c>&lt;queue&gt; : &lt;sequence&gt; :
/// &lt;circle&gt; &lt;status&gt;</c>. The text has no markup, so a name with a special character
/// cannot break the message. The channel sends it with no parse mode.
/// </summary>
internal static class NotificationMessageFormatter {
  /// <summary>
  /// Shows a client key in an error text only when it looks like a plain key name. A client can
  /// send any text as a key, so a key with another shape could repeat a secret.
  /// </summary>
  public static string SafeKey(string key) =>
    key.Length is > 0 and <= 40 && key.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? key : "(invalid name)";

  /// <summary>The fixed text of the test message.</summary>
  public const string TestMessageText = "GameBot test message";

  private const string Green = "\U0001F7E2";
  private const string Red = "\U0001F534";
  private const string Yellow = "\U0001F7E1";
  private const string Blue = "\U0001F535";

  /// <summary>
  /// Makes the message text. An absent or blank name is replaced by the ID.
  /// </summary>
  public static string Format(
    string? queueName,
    string queueId,
    string? sequenceName,
    string sequenceId,
    NotificationMessageStatus status,
    string? message = null) {
    var queue = string.IsNullOrWhiteSpace(queueName) ? queueId : queueName;
    var sequence = string.IsNullOrWhiteSpace(sequenceName) ? sequenceId : sequenceName;
    var text = $"{queue} : {sequence} : {Circle(status)} {StatusWord(status)}";
    // Feature 214: a goal message adds the text of the goal-reached step.
    return string.IsNullOrWhiteSpace(message) ? text : $"{text} : {message}";
  }

  /// <summary>
  /// Makes the text of a device alert (feature 121). An absent or blank name is replaced by the ID.
  /// </summary>
  /// <param name="queueName">The queue name, or null.</param>
  /// <param name="queueId">The queue ID.</param>
  /// <param name="kind">The alert kind.</param>
  /// <param name="reason">The liveness reason. Used by <see cref="QueueAlertKind.NotLive"/>.</param>
  /// <param name="attempts">The count of attempts. Used by <see cref="QueueAlertKind.RecoveryFailed"/>.</param>
  public static string FormatAlert(string? queueName, string queueId, QueueAlertKind kind, string? reason, int attempts) {
    var queue = string.IsNullOrWhiteSpace(queueName) ? queueId : queueName;
    return kind switch {
      QueueAlertKind.NotLive => $"{Red} {queue} : device not live ({AlertExtraText(kind, reason, attempts)})",
      QueueAlertKind.LiveAgain => $"{Green} {queue} : device live again",
      _ => $"{Red} {queue} : device recovery failed {AlertExtraText(kind, reason, attempts)}"
    };
  }

  /// <summary>
  /// Gives the extra text of a device alert (feature 215). The alert event and the Telegram text use the
  /// same text.
  /// </summary>
  /// <param name="kind">The alert kind.</param>
  /// <param name="reason">The liveness reason. Used by <see cref="QueueAlertKind.NotLive"/>.</param>
  /// <param name="attempts">The count of attempts. Used by <see cref="QueueAlertKind.RecoveryFailed"/>.</param>
  /// <returns>The reason or "unknown" for not live, null for live again, and "after N attempts" for recovery failed.</returns>
  public static string? AlertExtraText(QueueAlertKind kind, string? reason, int attempts) => kind switch {
    QueueAlertKind.NotLive => string.IsNullOrWhiteSpace(reason) ? "unknown" : reason,
    QueueAlertKind.LiveAgain => null,
    _ => $"after {attempts.ToString(System.Globalization.CultureInfo.InvariantCulture)} attempts"
  };

  /// <summary>
  /// Makes the text of a <c>notify</c> step message (feature 183). The text is the queue label, then
  /// " : ", then the author text. An absent or blank name is replaced by the ID. The author text is not
  /// changed, so a text with many lines keeps its lines and the label is on the first line only.
  /// </summary>
  /// <param name="queueName">The queue name, or null.</param>
  /// <param name="queueId">The queue ID. Used when the name is blank.</param>
  /// <param name="text">The author text of the step.</param>
  /// <returns>The text to send. This method does not throw.</returns>
  public static string FormatNotifyText(string? queueName, string queueId, string text) {
    var queue = string.IsNullOrWhiteSpace(queueName) ? queueId : queueName;
    return $"{queue} : {text}";
  }

  public static string Circle(NotificationMessageStatus status) => status switch {
    NotificationMessageStatus.Success => Green,
    NotificationMessageStatus.Recovered => Green,
    NotificationMessageStatus.Failure => Red,
    NotificationMessageStatus.GoalReached => Blue,
    _ => Yellow
  };

  public static string StatusWord(NotificationMessageStatus status) => status switch {
    NotificationMessageStatus.Success => "success",
    NotificationMessageStatus.Recovered => "recovered",
    NotificationMessageStatus.Failure => "failure",
    NotificationMessageStatus.GoalReached => "goal reached",
    _ => "cancelled"
  };
}
