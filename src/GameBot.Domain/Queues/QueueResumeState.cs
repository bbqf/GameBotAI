using System;
using System.Collections.Generic;

namespace GameBot.Domain.Queues;

/// <summary>
/// The saved state of one queue run (feature 226). The run loop writes it at each change of its schedule state.
/// A resume after a service restart reads it, so work that is done does not run again.
/// </summary>
public sealed record QueueResumeState {
  /// <summary>The schema version that this build writes and reads.</summary>
  public const int CurrentSchemaVersion = 1;

  /// <summary>The schema version of the file. A value other than <see cref="CurrentSchemaVersion"/> is not compatible.</summary>
  public int SchemaVersion { get; init; } = CurrentSchemaVersion;

  /// <summary>The queue of the file. It must be the same as the queue ID of the file name.</summary>
  public string QueueId { get; init; } = string.Empty;

  /// <summary>The linked template of the run. A different template at restore makes the file not compatible.</summary>
  public string TemplateId { get; init; } = string.Empty;

  /// <summary>The local time of the save. The run uses it only in log lines.</summary>
  public DateTimeOffset SavedAt { get; init; }

  /// <summary>The anchor of relative-offset timers.</summary>
  public DateTimeOffset RunStartedAt { get; init; }

  /// <summary>True when the once-per-run pass has run at least one time.</summary>
  public bool OncePerRunPassDone { get; init; }

  /// <summary>One item for each entry key that has consumed state.</summary>
  public IReadOnlyList<ResumeEntryState> Entries { get; init; } = Array.Empty<ResumeEntryState>();

  /// <summary>Pending self-reschedule Timer firings.</summary>
  public IReadOnlyList<ResumeBooking> TimerFirings { get; init; } = Array.Empty<ResumeBooking>();

  /// <summary>Pending once-per-run firings, in order.</summary>
  public IReadOnlyList<ResumeBooking> OncePerRunFirings { get; init; } = Array.Empty<ResumeBooking>();

  /// <summary>Pending next-cycle-start firings, in order. Items of an at-queue-start hold are not saved.</summary>
  public IReadOnlyList<ResumeBooking> NextCycleStartFirings { get; init; } = Array.Empty<ResumeBooking>();

  /// <summary>Every-step injections.</summary>
  public IReadOnlyList<ResumeBooking> EveryStepInjections { get; init; } = Array.Empty<ResumeBooking>();

  /// <summary>Pending live schedules.</summary>
  public IReadOnlyList<ResumeLiveSchedule> LiveSchedules { get; init; } = Array.Empty<ResumeLiveSchedule>();

  /// <summary>The run-next register, in order.</summary>
  public IReadOnlyList<ResumeRunNext> RunNextRequests { get; init; } = Array.Empty<ResumeRunNext>();
}

/// <summary>The consumed state of one template entry (feature 226).</summary>
public sealed record ResumeEntryState {
  /// <summary>The stable entry key of the run plan.</summary>
  public string Key { get; init; } = string.Empty;

  /// <summary>
  /// The schedule of the entry when it was saved: <c>&lt;ScheduleType&gt;|&lt;time of day HH:mm:ss or empty&gt;|&lt;relative offset or empty&gt;</c>.
  /// A different value at restore drops the state.
  /// </summary>
  public string ScheduleSignature { get; init; } = string.Empty;

  /// <summary>The day on which the time-of-day timer last fired.</summary>
  public DateOnly? TimeOfDayFiredOn { get; init; }

  /// <summary>The due time of an armed daily retry. Set together with <see cref="DailyRetryAttempt"/>.</summary>
  public DateTimeOffset? DailyRetryDueAt { get; init; }

  /// <summary>The attempt number of an armed daily retry.</summary>
  public int? DailyRetryAttempt { get; init; }

  /// <summary>True when the relative-offset timer fired in this run.</summary>
  public bool RelativeFired { get; init; }

  /// <summary>True when the once-per-run entry ran in the current cycle.</summary>
  public bool OncePerRunDoneThisCycle { get; init; }

  /// <summary>True when the entry ran outside the once-per-run pass.</summary>
  public bool RanThisRun { get; init; }
}

/// <summary>One saved booking of a self-reschedule register (feature 226).</summary>
public sealed record ResumeBooking {
  /// <summary>The booking ID.</summary>
  public string Id { get; init; } = string.Empty;

  /// <summary>The sequence to run. Required.</summary>
  public string SequenceId { get; init; } = string.Empty;

  /// <summary>The name of a <c>SelfRescheduleOption</c>.</summary>
  public string Option { get; init; } = string.Empty;

  /// <summary>The fire time. Required for a Timer firing.</summary>
  public DateTimeOffset? FireAt { get; init; }

  /// <summary>The entry key of the booking scope, or null for the queue scope.</summary>
  public string? EntryKey { get; init; }

  /// <summary>The smart postponement of the booking, or null.</summary>
  public ResumePostponement? Postponement { get; init; }
}

/// <summary>The smart postponement of a Timer booking (feature 189).</summary>
public sealed record ResumePostponement {
  /// <summary>The time that the step requested.</summary>
  public DateTimeOffset RequestedAt { get; init; }

  /// <summary>The sequence of the pending firing that the booking moved to.</summary>
  public string TargetSequenceId { get; init; } = string.Empty;

  /// <summary>The name of the kind of that pending firing.</summary>
  public string TargetKind { get; init; } = string.Empty;
}

/// <summary>One saved live schedule (feature 226).</summary>
public sealed record ResumeLiveSchedule {
  /// <summary>The sequence to run. Required.</summary>
  public string SequenceId { get; init; } = string.Empty;

  /// <summary>The fire time.</summary>
  public DateTimeOffset FireAt { get; init; }
}

/// <summary>One saved run-next request (feature 226).</summary>
public sealed record ResumeRunNext {
  /// <summary>The entry ID. Dropped at restore when the entry is not in the plan.</summary>
  public string EntryId { get; init; } = string.Empty;

  /// <summary>The sequence of the entry.</summary>
  public string SequenceId { get; init; } = string.Empty;

  /// <summary>The time of the request.</summary>
  public DateTimeOffset RequestedAt { get; init; }
}
