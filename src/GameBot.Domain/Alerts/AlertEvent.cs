namespace GameBot.Domain.Alerts;

/// <summary>The kinds of an alert event.</summary>
public static class AlertEventKinds {
  /// <summary>A message about the result of a sequence run in a queue.</summary>
  public const string Run = "run";

  /// <summary>A device alert of a queue.</summary>
  public const string Device = "device";

  /// <summary>The text of a notify step.</summary>
  public const string Notify = "notify";

  /// <summary>A failure of an emulator job or an emulator change (feature 234).</summary>
  public const string Emulator = "emulator";
}

/// <summary>The status keys of an alert event and the text that the UI shows for each key.</summary>
public static class AlertEventStatuses {
  /// <summary>The run ended with success.</summary>
  public const string Success = "success";

  /// <summary>The run ended with a failure.</summary>
  public const string Failure = "failure";

  /// <summary>The run was cancelled.</summary>
  public const string Cancelled = "cancelled";

  /// <summary>The run ended with success after a failure.</summary>
  public const string Recovered = "recovered";

  /// <summary>The run reached its goal.</summary>
  public const string GoalReached = "goalReached";

  /// <summary>The device of the queue is not live.</summary>
  public const string NotLive = "notLive";

  /// <summary>The device of the queue is live again.</summary>
  public const string LiveAgain = "liveAgain";

  /// <summary>The recovery of the device failed.</summary>
  public const string RecoveryFailed = "recoveryFailed";

  /// <summary>The text of a notify step.</summary>
  public const string Message = "message";

  /// <summary>All status keys.</summary>
  public static IReadOnlyList<string> All { get; } = [
    Success, Failure, Cancelled, Recovered, GoalReached, NotLive, LiveAgain, RecoveryFailed, Message
  ];

  /// <summary>Gives the display text of a status key.</summary>
  /// <param name="key">One of the status keys.</param>
  /// <returns>The display text. An unknown key gives the key itself.</returns>
  public static string TextOf(string key) => key switch {
    Success => "Success",
    Failure => "Failure",
    Cancelled => "Cancelled",
    Recovered => "Recovered",
    GoalReached => "Goal reached",
    NotLive => "Not live",
    LiveAgain => "Live again",
    RecoveryFailed => "Recovery failed",
    Message => "Message",
    _ => key
  };
}

/// <summary>
/// One message that the notification worker decided to send (feature 215). The record is read-only
/// after the store gets it.
/// </summary>
public sealed record AlertEvent {
  /// <summary>The longest <see cref="Text"/>. A longer text is cut.</summary>
  public const int MaxTextLength = 4000;

  /// <summary>A unique ID (GUID, "N" format).</summary>
  public string Id { get; init; } = string.Empty;

  /// <summary>The time of the record, UTC.</summary>
  public DateTimeOffset OccurredAtUtc { get; init; }

  /// <summary>One of <see cref="AlertEventKinds"/>.</summary>
  public string Kind { get; init; } = AlertEventKinds.Run;

  /// <summary>One of <see cref="AlertEventStatuses"/>.</summary>
  public string Status { get; init; } = AlertEventStatuses.Message;

  /// <summary>The queue ID. Null only for a notify text outside a queue.</summary>
  public string? QueueId { get; init; }

  /// <summary>The queue name at the time of the record, or null.</summary>
  public string? QueueName { get; init; }

  /// <summary>The sequence ID. Null for a device alert.</summary>
  public string? SequenceId { get; init; }

  /// <summary>The sequence name at the time of the record, or null.</summary>
  public string? SequenceName { get; init; }

  /// <summary>The extra text, or null. At most <see cref="MaxTextLength"/> characters.</summary>
  public string? Text { get; init; }

  /// <summary>Makes a new event with a new ID.</summary>
  /// <param name="occurredAtUtc">The time of the record.</param>
  /// <param name="kind">One of <see cref="AlertEventKinds"/>.</param>
  /// <param name="status">One of <see cref="AlertEventStatuses"/>.</param>
  /// <param name="queueId">The queue ID, or null.</param>
  /// <param name="queueName">The queue name. A blank name becomes null.</param>
  /// <param name="sequenceId">The sequence ID, or null.</param>
  /// <param name="sequenceName">The sequence name. A blank name becomes null.</param>
  /// <param name="text">The extra text. A text that is too long is cut and ends with "…".</param>
  /// <returns>The new event. This method does not throw.</returns>
  public static AlertEvent Create(
    DateTimeOffset occurredAtUtc,
    string kind,
    string status,
    string? queueId,
    string? queueName,
    string? sequenceId,
    string? sequenceName,
    string? text) {
    return new AlertEvent {
      Id = Guid.NewGuid().ToString("N"),
      OccurredAtUtc = occurredAtUtc.ToUniversalTime(),
      Kind = kind,
      Status = status,
      QueueId = queueId,
      QueueName = string.IsNullOrWhiteSpace(queueName) ? null : queueName,
      SequenceId = sequenceId,
      SequenceName = string.IsNullOrWhiteSpace(sequenceName) ? null : sequenceName,
      Text = CutText(text)
    };
  }

  private static string? CutText(string? text) {
    if (text is null) return null;
    return text.Length <= MaxTextLength ? text : string.Concat(text.AsSpan(0, MaxTextLength - 1), "…");
  }
}
