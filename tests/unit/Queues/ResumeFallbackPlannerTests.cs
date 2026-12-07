using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using GameBot.Domain.Queues;
using GameBot.Domain.QueueTemplates;
using GameBot.Service.Services.QueueExecution;
using Xunit;

#pragma warning disable CA2007, CA1861

namespace GameBot.UnitTests.Queues;

/// <summary>
/// Feature 226: the fallback rules of a resume that reads the run records.
/// </summary>
public sealed class ResumeFallbackPlannerTests {
  // 09:00 on 2026-12-07, offset +1 h.
  private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.FromHours(1));
  private static readonly DateOnly Today = new(2026, 12, 7);

  private static QueueTemplateEntry TimeOfDay(string id, int hour, int minute = 0) =>
    new() { EntryId = id, SequenceId = "seq-" + id, ScheduleType = ScheduleType.Timer, TimerTimeOfDay = new TimeOnly(hour, minute) };

  private static QueueTemplateEntry Once(string id) => new() { EntryId = id, SequenceId = "seq-" + id, ScheduleType = ScheduleType.OncePerRun };

  private static Dictionary<string, SequenceRunStatistics> Stats(params (string Sequence, SequenceRunStatus Status, DateTimeOffset EndedAt)[] records) {
    var map = new Dictionary<string, SequenceRunStatistics>(StringComparer.Ordinal);
    foreach (var (sequence, status, endedAt) in records) {
      if (!map.TryGetValue(sequence, out var stats)) {
        stats = new SequenceRunStatistics();
        map[sequence] = stats;
      }
      stats.Apply(new SequenceRunRecord { StartedAt = endedAt.AddSeconds(-10), EndedAt = endedAt, Status = status });
    }
    return map;
  }

  private static ResumeFallbackResult Apply(QueueRunSchedule schedule, Dictionary<string, SequenceRunStatistics> stats, int windowMinutes = 60, bool cycling = false) =>
    ResumeFallbackPlanner.Apply(schedule, stats, Now, TimeSpan.FromMinutes(windowMinutes), cycling);

  [Theory]
  [InlineData(SequenceRunStatus.Success, 8, 5, true)]
  [InlineData(SequenceRunStatus.GoalReached, 8, 5, true)]
  [InlineData(SequenceRunStatus.Failure, 8, 5, false)]
  [InlineData(SequenceRunStatus.Cancelled, 8, 5, false)]
  [InlineData(SequenceRunStatus.Success, 7, 59, false)]
  public void ATimeOfDayEntryIsFiredTodayOnlyForAnOkRecordAfterItsTime(SequenceRunStatus status, int hour, int minute, bool expected) {
    var schedule = new QueueRunSchedule(new List<QueueTemplateEntry> { TimeOfDay("e1", 8) }, Now, cycling: false);
    var stats = Stats(("seq-e1", status, new DateTimeOffset(2026, 12, 7, hour, minute, 0, Now.Offset)));

    var result = Apply(schedule, stats);

    schedule.TimeOfDayFiredOn(0, Today).Should().Be(expected);
    result.Marked.Count.Should().Be(expected ? 1 : 0);
  }

  [Fact]
  public void ARecordOfYesterdayDoesNotCount() {
    var schedule = new QueueRunSchedule(new List<QueueTemplateEntry> { TimeOfDay("e1", 8) }, Now, cycling: false);
    var stats = Stats(("seq-e1", SequenceRunStatus.Success, new DateTimeOffset(2026, 12, 6, 8, 30, 0, Now.Offset)));

    Apply(schedule, stats);

    schedule.TimeOfDayFiredOn(0, Today).Should().BeFalse();
  }

  [Fact]
  public void ATimeOfDayEntryWhoseTimeIsLaterTodayIsNotChanged() {
    var schedule = new QueueRunSchedule(new List<QueueTemplateEntry> { TimeOfDay("e1", 14) }, Now, cycling: false);
    var stats = Stats(("seq-e1", SequenceRunStatus.Success, Now.AddMinutes(-5)));

    var result = Apply(schedule, stats);

    schedule.TimeOfDayFiredOn(0, Today).Should().BeFalse();
    result.Marked.Should().BeEmpty();
  }

  [Theory]
  [InlineData(30, 60, true)]
  [InlineData(60, 60, true)]
  [InlineData(61, 60, false)]
  [InlineData(30, 0, false)]
  public void AOncePerRunEntryIsDoneForAnOkRecordInTheWindow(int minutesAgo, int windowMinutes, bool expected) {
    var schedule = new QueueRunSchedule(new List<QueueTemplateEntry> { Once("e1"), Once("e2") }, Now, cycling: true);
    var stats = Stats(("seq-e1", SequenceRunStatus.Success, Now.AddMinutes(-minutesAgo)));

    var result = Apply(schedule, stats, windowMinutes, cycling: true);

    schedule.OncePerRunCompletedThisCycle(0).Should().Be(expected);
    schedule.OncePerRunCompletedThisCycle(1).Should().BeFalse();
    result.Marked.Select(m => m.Key).Should().Equal(expected ? new[] { "e1" } : Array.Empty<string>());
  }

  [Fact]
  public void AFailedOncePerRunRecordDoesNotCount() {
    var schedule = new QueueRunSchedule(new List<QueueTemplateEntry> { Once("e1") }, Now, cycling: false);
    var stats = Stats(("seq-e1", SequenceRunStatus.Failure, Now.AddMinutes(-5)));

    Apply(schedule, stats);

    schedule.OncePerRunCompletedThisCycle(0).Should().BeFalse();
    schedule.OncePerRunPassDone.Should().BeFalse();
  }

  [Fact]
  public void ANonCyclicRunWithAllOncePerRunEntriesDoneGetsThePassDone() {
    var schedule = new QueueRunSchedule(new List<QueueTemplateEntry> { Once("e1"), Once("e2") }, Now, cycling: false);
    var stats = Stats(("seq-e1", SequenceRunStatus.Success, Now.AddMinutes(-20)), ("seq-e2", SequenceRunStatus.GoalReached, Now.AddMinutes(-10)));

    Apply(schedule, stats, cycling: false);

    schedule.OncePerRunPassDone.Should().BeTrue();
  }

  [Fact]
  public void ACyclicRunGetsNoPassDoneEvenWhenAllEntriesAreDone() {
    var schedule = new QueueRunSchedule(new List<QueueTemplateEntry> { Once("e1") }, Now, cycling: true);
    var stats = Stats(("seq-e1", SequenceRunStatus.Success, Now.AddMinutes(-20)));

    Apply(schedule, stats, cycling: true);

    schedule.OncePerRunPassDone.Should().BeFalse();
    schedule.OncePerRunCompletedThisCycle(0).Should().BeTrue();
  }

  [Fact]
  public void RelativeAtQueueStartAndEveryStepEntriesAreNotChanged() {
    var entries = new List<QueueTemplateEntry> {
      new() { EntryId = "r", SequenceId = "seq-r", ScheduleType = ScheduleType.Timer, TimerRelativeOffset = TimeSpan.FromMinutes(5) },
      new() { EntryId = "s", SequenceId = "seq-s", ScheduleType = ScheduleType.AtQueueStart },
      new() { EntryId = "v", SequenceId = "seq-v", ScheduleType = ScheduleType.EveryStep }
    };
    var schedule = new QueueRunSchedule(entries, Now, cycling: false);
    var stats = Stats(
      ("seq-r", SequenceRunStatus.Success, Now.AddMinutes(-3)),
      ("seq-s", SequenceRunStatus.Success, Now.AddMinutes(-3)),
      ("seq-v", SequenceRunStatus.Success, Now.AddMinutes(-3)));

    var result = Apply(schedule, stats);

    result.Marked.Should().BeEmpty();
    schedule.RelativeFired(0).Should().BeFalse();
    schedule.EntryRan(1).Should().BeFalse();
    schedule.EntryRan(2).Should().BeFalse();
  }
}
