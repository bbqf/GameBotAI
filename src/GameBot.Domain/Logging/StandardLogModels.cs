namespace GameBot.Domain.Logging;

/// <summary>The values of <see cref="StandardLogEntry.Kind"/>.</summary>
public static class StandardLogKinds {
  /// <summary>One run of one sequence.</summary>
  public const string Sequence = "sequence";

  /// <summary>One run of one queue. The page does not show it. The Monitor page reads it.</summary>
  public const string Queue = "queue";

  /// <summary>One game install on one emulator (feature 230).</summary>
  public const string Install = "install";

  /// <summary>One backup, restore, or change of a game account backup (feature 231).</summary>
  public const string AccountBackup = "account-backup";

  /// <summary>One change of an emulator instance, or one emulator job (feature 234).</summary>
  public const string Emulator = "emulator";
}

/// <summary>The values of <see cref="StandardLogEntry.Result"/>.</summary>
public static class StandardLogResults {
  public const string Running = "running";
  public const string Success = "success";
  public const string Failure = "failure";
  public const string Cancelled = "cancelled";
}

/// <summary>
/// One entry of the standard log. The entry is stored in one file, <c>standard-logs/&lt;Id&gt;.json</c>.
/// The standard log is always on. It has one entry for each sequence run.
/// </summary>
public sealed class StandardLogEntry {
  /// <summary>
  /// The sequence execution id for the kind "sequence". The run id for the kind "queue".
  /// </summary>
  public string Id { get; init; } = string.Empty;

  /// <summary>The kind of the entry: see <see cref="StandardLogKinds"/>.</summary>
  public string Kind { get; init; } = StandardLogKinds.Sequence;

  /// <summary>The id of the queue. Null for a direct run or a step-through run.</summary>
  public string? QueueId { get; init; }

  /// <summary>The name of the queue at the time of the run. Null when <see cref="QueueId"/> is null.</summary>
  public string? QueueName { get; init; }

  /// <summary>The id of the sequence. Null for the kind "queue".</summary>
  public string? SequenceId { get; init; }

  /// <summary>The name of the sequence at the time of the run. Null for the kind "queue".</summary>
  public string? SequenceName { get; init; }

  /// <summary>The time of the start call. The retention age comes from this field.</summary>
  public DateTimeOffset StartedAtUtc { get; init; }

  /// <summary>The time of the finalize call. Null while the result is "running".</summary>
  public DateTimeOffset? EndedAtUtc { get; init; }

  /// <summary>The result of the run: see <see cref="StandardLogResults"/>.</summary>
  public string Result { get; init; } = StandardLogResults.Running;

  /// <summary>True when the run reached its goal. Only with the result "success".</summary>
  public bool GoalReached { get; init; }

  /// <summary>The last error message or the cancellation text. Not more than 500 characters.</summary>
  public string? Message { get; init; }

  /// <summary>"step-through" or null, as <see cref="ExecutionLogEntry.Origin"/>.</summary>
  public string? Origin { get; init; }

  /// <summary>True when a verbose entry exists for this run.</summary>
  public bool HasVerboseEntry { get; init; }

  /// <summary>The id of the verbose root entry that contains this run. Null when there is no verbose entry.</summary>
  public string? VerboseRootId { get; init; }

  /// <summary>The same formula as the verbose entry. Informative only. The cleanup uses the age.</summary>
  public DateTimeOffset RetentionExpiresUtc { get; init; } = DateTimeOffset.MaxValue;
}

/// <summary>The query of the standard log.</summary>
public sealed class StandardLogQuery {
  /// <summary>The kind of the entries. The default is "sequence".</summary>
  public string? Kind { get; init; } = StandardLogKinds.Sequence;

  /// <summary>Exact match on the queue id.</summary>
  public string? QueueId { get; init; }

  /// <summary>Contains match, no case, on the sequence name or the queue name.</summary>
  public string? FilterObjectName { get; init; }

  /// <summary>"running", "success", "failure" (also gives "cancelled"), or "goalReached".</summary>
  public string? FilterStatus { get; init; }

  /// <summary>Contains match on the local text of the start time.</summary>
  public string? FilterTimestamp { get; init; }

  /// <summary>Exact match, no case, on the origin.</summary>
  public string? Origin { get; init; }

  /// <summary>The size of a page, from 1 to 200. The default is 50.</summary>
  public int PageSize { get; init; } = 50;

  /// <summary>The start index, as in the verbose list.</summary>
  public string? Cursor { get; init; }
}

/// <summary>One page of the standard log.</summary>
public sealed record StandardLogPage(IReadOnlyList<StandardLogEntry> Items, string? NextCursor);
