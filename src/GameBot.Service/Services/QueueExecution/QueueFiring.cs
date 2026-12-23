namespace GameBot.Service.Services.QueueExecution;

/// <summary>
/// The step of one run loop iteration that fires a group (feature 239). The values are in the order of one
/// iteration.
/// </summary>
internal enum QueueLoopStep {
  /// <summary>The at-queue-start pass, before the loop.</summary>
  AtQueueStart,

  /// <summary>Bookings for the start of the next cycle.</summary>
  NextCycleStart,

  /// <summary>Time-of-day entries that are due.</summary>
  TimeOfDay,

  /// <summary>Armed retries of daily entries that are due.</summary>
  DailyRetry,

  /// <summary>Relative entries that are due.</summary>
  Relative,

  /// <summary>Live schedules that are due.</summary>
  LiveSchedule,

  /// <summary>Run-next requests.</summary>
  RunNext,

  /// <summary>Self-reschedule timers that are due.</summary>
  SelfTimer,

  /// <summary>The once-per-run pass.</summary>
  OncePerRun,

  /// <summary>Run-next requests that drain inside the once-per-run pass.</summary>
  RunNextInPass,

  /// <summary>Bookings for the end of the cycle.</summary>
  OncePerRunBooking
}

/// <summary>The state of the firing group that the run loop handles (feature 239).</summary>
internal enum QueueFiringState {
  /// <summary>The group started. The main sequence did not start.</summary>
  Preparing,

  /// <summary>The main sequence runs.</summary>
  Running,

  /// <summary>The registers and the schedule are up to date, or will be before the next read.</summary>
  Done
}

/// <summary>
/// The firing group that the run loop handles now (feature 239). The monitor reads it. It is an observer: no
/// scheduling decision reads it.
/// </summary>
/// <param name="Step">The step of the loop that fires the group.</param>
/// <param name="SequenceId">The main sequence of the group.</param>
/// <param name="EntryKey">The plan key, for a template entry.</param>
/// <param name="Booking">The booking, for a group that came from a register.</param>
/// <param name="State">The state of the group.</param>
internal sealed record QueueFiring(
  QueueLoopStep Step,
  string SequenceId,
  string? EntryKey = null,
  InFlightBooking? Booking = null,
  QueueFiringState State = QueueFiringState.Preparing);
