using System;
using System.Collections.Generic;
using GameBot.Domain.Queues;

namespace GameBot.Service.Services.QueueExecution;

/// <summary>One entry that the fallback marked as done (feature 226).</summary>
/// <param name="Key">The entry key of the plan.</param>
/// <param name="SequenceId">The sequence of the entry.</param>
internal sealed record ResumeFallbackMark(string Key, string SequenceId);

/// <summary>The result of <see cref="ResumeFallbackPlanner.Apply"/> (feature 226).</summary>
/// <param name="Marked">The entries that the planner marked as done, in plan order.</param>
internal sealed record ResumeFallbackResult(IReadOnlyList<ResumeFallbackMark> Marked);

/// <summary>
/// The fallback of a resume when the saved state is not usable (feature 226). It reads the run records of the queue
/// and marks the work that is already done, so a restart does not repeat it. A record with the status
/// <c>Failure</c> or <c>Cancelled</c> never counts, so a failed run is not skipped.
/// </summary>
internal static class ResumeFallbackPlanner {
  /// <summary>
  /// Marks a time-of-day timer as fired today when its sequence ended with <c>Success</c> or <c>GoalReached</c> today at or
  /// after the timer time. Marks a once-per-run entry as done when its sequence ended with one of these statuses in the
  /// last <paramref name="window"/>. Marks the once-per-run pass as done for a non-cycling run when all once-per-run
  /// entries are done. The method does not change relative-offset, at-queue-start, and every-step entries.
  /// </summary>
  /// <param name="schedule">The new schedule of the run.</param>
  /// <param name="stats">The run records of the queue, keyed by sequence ID.</param>
  /// <param name="now">The local time of the resume.</param>
  /// <param name="window">The window for once-per-run entries. A zero window turns this rule off.</param>
  /// <param name="cycling">True when the run cycles.</param>
  public static ResumeFallbackResult Apply(
      QueueRunSchedule schedule,
      IReadOnlyDictionary<string, SequenceRunStatistics> stats,
      DateTimeOffset now,
      TimeSpan window,
      bool cycling) {
    ArgumentNullException.ThrowIfNull(schedule);
    ArgumentNullException.ThrowIfNull(stats);
    var marked = new List<ResumeFallbackMark>();
    var plan = schedule.Plan;
    var today = DateOnly.FromDateTime(now.DateTime);

    foreach (var (entry, index) in plan.Timers) {
      if (entry.TimerTimeOfDay is not { } tod) continue;
      var dueAt = new DateTimeOffset(today.ToDateTime(tod), now.Offset);
      if (dueAt > now) continue;
      if (!EndedOk(stats, entry.SequenceId, dueAt, now)) continue;
      schedule.MarkTimeOfDayFired(index, today);
      marked.Add(new ResumeFallbackMark(plan.Keys[index], entry.SequenceId));
    }

    var onceCount = 0;
    var onceDone = 0;
    foreach (var (entry, index) in plan.OncePerRun) {
      onceCount++;
      if (window <= TimeSpan.Zero) continue;
      if (!EndedOk(stats, entry.SequenceId, now - window, now)) continue;
      schedule.MarkOncePerRunCompleted(index);
      marked.Add(new ResumeFallbackMark(plan.Keys[index], entry.SequenceId));
      onceDone++;
    }

    if (!cycling && onceCount > 0 && onceDone == onceCount) schedule.MarkOncePerRunPassDone();
    return new ResumeFallbackResult(marked);
  }

  private static bool EndedOk(IReadOnlyDictionary<string, SequenceRunStatistics> stats, string sequenceId, DateTimeOffset from, DateTimeOffset to) =>
    stats.TryGetValue(sequenceId, out var s)
    && (s.HasRunInWindow(SequenceRunStatus.Success, from, to) || s.HasRunInWindow(SequenceRunStatus.GoalReached, from, to));
}
