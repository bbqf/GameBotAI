using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using FluentAssertions;
using GameBot.Domain.Commands.SelfReschedule;
using GameBot.Domain.Parameters;
using GameBot.Domain.Queues;
using GameBot.Domain.QueueTemplates;
using GameBot.Service.Services.QueueExecution;
using Xunit;

#pragma warning disable CA2007, CA1861, CA2000

namespace GameBot.UnitTests.Queues;

/// <summary>
/// Feature 226: the capture of the schedule state of a run, and the restore of a saved state.
/// </summary>
public sealed class QueueResumeStateMapperTests {
  private static readonly DateTimeOffset Now = new(2026, 12, 7, 10, 0, 0, TimeSpan.FromHours(1));
  private static readonly DateOnly Today = new(2026, 12, 7);
  private static readonly ParameterScope QueueScope = ParameterScope.Empty;

  private static QueueTemplateEntry Entry(string id, ScheduleType type, TimeOnly? tod = null, TimeSpan? offset = null) =>
    new() { EntryId = id, SequenceId = "seq-" + id, ScheduleType = type, TimerTimeOfDay = tod, TimerRelativeOffset = offset };

  private static List<QueueTemplateEntry> Entries() => new() {
    Entry("e1", ScheduleType.Timer, tod: new TimeOnly(8, 0)),
    Entry("e2", ScheduleType.Timer, offset: TimeSpan.FromHours(2)),
    Entry("e3", ScheduleType.OncePerRun),
    Entry("e4", ScheduleType.EveryStep),
    Entry("e5", ScheduleType.AtQueueStart)
  };

  private static QueueRunHandle NewHandle() => new() { QueueId = "q1", Cts = new CancellationTokenSource() };

  private static ParameterScope EntryScope(QueueTemplateEntry entry) => QueueScope.ChildForEntry(entry.EntryId, entry.ParameterValues);

  private static SelfRescheduleEntry Booking(string id, string sequence, SelfRescheduleOption option, DateTimeOffset? fireAt = null, string? entryKey = null) =>
    new(id, sequence, option, fireAt, entryKey is null ? null : QueueScope.ChildForEntry(entryKey, null));

  // ── Capture ───────────────────────────────────────────────────────────────

  [Fact]
  public void CaptureGivesOneStateForEachKeyWithConsumedWork() {
    var schedule = new QueueRunSchedule(Entries(), Now.AddHours(-4), cycling: false);
    schedule.MarkTimeOfDayFired(0, Today);
    schedule.ArmDailyRetry(0, Now.AddMinutes(30), 2);
    schedule.MarkRelativeFired(1);
    schedule.MarkOncePerRunCompleted(2);
    schedule.MarkOncePerRunPassDone();
    schedule.MarkEntryRan(schedule.Entries[3]);

    var state = QueueResumeStateMapper.Capture("q1", "t1", schedule, NewHandle(), Now);

    state.QueueId.Should().Be("q1");
    state.TemplateId.Should().Be("t1");
    state.SavedAt.Should().Be(Now);
    state.RunStartedAt.Should().Be(Now.AddHours(-4));
    state.OncePerRunPassDone.Should().BeTrue();
    state.Entries.Select(e => e.Key).Should().BeEquivalentTo("e1", "e2", "e3", "e4");

    var e1 = state.Entries.Single(e => e.Key == "e1");
    e1.ScheduleSignature.Should().Be("Timer|08:00:00|");
    e1.TimeOfDayFiredOn.Should().Be(Today);
    e1.DailyRetryDueAt.Should().Be(Now.AddMinutes(30));
    e1.DailyRetryAttempt.Should().Be(2);

    var e2 = state.Entries.Single(e => e.Key == "e2");
    e2.ScheduleSignature.Should().Be("Timer||02:00:00");
    e2.RelativeFired.Should().BeTrue();

    state.Entries.Single(e => e.Key == "e3").OncePerRunDoneThisCycle.Should().BeTrue();
    state.Entries.Single(e => e.Key == "e3").ScheduleSignature.Should().Be("OncePerRun||");
    state.Entries.Single(e => e.Key == "e4").RanThisRun.Should().BeTrue();
  }

  [Fact]
  public void CaptureGivesTheBookingsOfEachRegisterInOrder() {
    var schedule = new QueueRunSchedule(Entries(), Now, cycling: true);
    var handle = NewHandle();
    handle.AddTimerFiring(Booking("t1", "s-timer", SelfRescheduleOption.Timer, Now.AddHours(4), "e1"));
    handle.PendingOncePerRun.Enqueue(Booking("o1", "s-o1", SelfRescheduleOption.OncePerRun));
    handle.PendingOncePerRun.Enqueue(Booking("o2", "s-o2", SelfRescheduleOption.OncePerRun));
    handle.PendingNextCycleStart.Enqueue(Booking("n1", "s-n1", SelfRescheduleOption.AtQueueStart));
    handle.EveryStepInjections["s-es"] = Booking("x1", "s-es", SelfRescheduleOption.EveryStep);
    handle.PendingLiveSchedules["s-live"] = Now.AddMinutes(90);
    handle.TryAddRunNext(new PendingRunNext("e3", "seq-e3", EntryScope(schedule.Entries[2]), Now));

    var state = QueueResumeStateMapper.Capture("q1", "t1", schedule, handle, Now);

    state.TimerFirings.Should().ContainSingle().Which.Should().BeEquivalentTo(new ResumeBooking {
      Id = "t1", SequenceId = "s-timer", Option = "Timer", FireAt = Now.AddHours(4), EntryKey = "e1"
    });
    state.OncePerRunFirings.Select(b => b.Id).Should().Equal("o1", "o2");
    state.NextCycleStartFirings.Select(b => b.Id).Should().Equal("n1");
    state.EveryStepInjections.Select(b => b.Id).Should().Equal("x1");
    state.LiveSchedules.Should().ContainSingle().Which.Should().BeEquivalentTo(new ResumeLiveSchedule { SequenceId = "s-live", FireAt = Now.AddMinutes(90) });
    state.RunNextRequests.Should().ContainSingle().Which.EntryId.Should().Be("e3");
  }

  [Fact]
  public void CaptureKeepsTheEntryKeyOfTheScopeAndNullForTheQueueScope() {
    var schedule = new QueueRunSchedule(Entries(), Now, cycling: false);
    var handle = NewHandle();
    handle.PendingOncePerRun.Enqueue(Booking("o1", "s1", SelfRescheduleOption.OncePerRun));
    handle.PendingOncePerRun.Enqueue(Booking("o2", "s2", SelfRescheduleOption.OncePerRun, entryKey: "e3"));

    var state = QueueResumeStateMapper.Capture("q1", "t1", schedule, handle, Now);

    state.OncePerRunFirings.Select(b => b.EntryKey).Should().Equal(null, "e3");
  }

  [Fact]
  public void CaptureDoesNotSaveABookingOfAnAtQueueStartHold() {
    var schedule = new QueueRunSchedule(Entries(), Now, cycling: true);
    var handle = NewHandle();
    handle.PendingNextCycleStart.Enqueue(Booking(QueueRunHandle.AtQueueStartHoldIdPrefix + "4", "seq-e5", SelfRescheduleOption.AtQueueStart));
    handle.PendingNextCycleStart.Enqueue(Booking("n1", "s-n1", SelfRescheduleOption.AtQueueStart));

    var state = QueueResumeStateMapper.Capture("q1", "t1", schedule, handle, Now);

    state.NextCycleStartFirings.Select(b => b.Id).Should().Equal("n1");
  }

  [Fact]
  public void CaptureDoesNotSaveTheRunIdAndKeepsThePostponement() {
    var schedule = new QueueRunSchedule(Entries(), Now, cycling: false);
    var handle = NewHandle();
    handle.AddTimerFiring(new SelfRescheduleEntry("t1", "s1", SelfRescheduleOption.Timer, Now.AddHours(1), null, "run-1",
      new SmartPostponement(Now, "s2", SmartTargetKind.TemplateTimer)));

    var state = QueueResumeStateMapper.Capture("q1", "t1", schedule, handle, Now);

    var booking = state.TimerFirings.Single();
    booking.Postponement.Should().BeEquivalentTo(new ResumePostponement { RequestedAt = Now, TargetSequenceId = "s2", TargetKind = "TemplateTimer" });
  }

  [Fact]
  public void CaptureKeepsABookingInFlightInItsRegisterAtTheFirstPlace() {
    var schedule = new QueueRunSchedule(Entries(), Now, cycling: false);
    var handle = NewHandle();
    var inFlightTimer = Booking("t1", "s-timer", SelfRescheduleOption.Timer, Now.AddMinutes(-5));
    var inFlightOpr = Booking("o1", "s-o1", SelfRescheduleOption.OncePerRun);
    handle.AddInFlight(new InFlightBooking(InFlightKind.Timer, inFlightTimer));
    handle.AddInFlight(new InFlightBooking(InFlightKind.OncePerRun, inFlightOpr));
    handle.AddInFlight(new InFlightBooking(InFlightKind.LiveSchedule, LiveSequenceId: "s-live", LiveFireAt: Now.AddMinutes(-1)));
    handle.AddInFlight(new InFlightBooking(InFlightKind.RunNext, RunNext: new PendingRunNext("e3", "seq-e3", QueueScope, Now)));
    handle.PendingOncePerRun.Enqueue(Booking("o2", "s-o2", SelfRescheduleOption.OncePerRun));

    var state = QueueResumeStateMapper.Capture("q1", "t1", schedule, handle, Now);

    state.TimerFirings.Select(b => b.Id).Should().Equal("t1");
    state.OncePerRunFirings.Select(b => b.Id).Should().Equal("o1", "o2");
    state.LiveSchedules.Select(l => l.SequenceId).Should().Equal("s-live");
    state.RunNextRequests.Select(r => r.EntryId).Should().Equal("e3");
  }

  [Fact]
  public void ABookingInFlightIsNotSavedTwiceWhenTheSequenceBookedAgain() {
    var schedule = new QueueRunSchedule(Entries(), Now, cycling: false);
    var handle = NewHandle();
    handle.AddInFlight(new InFlightBooking(InFlightKind.Timer, Booking("t-old", "s-timer", SelfRescheduleOption.Timer, Now.AddMinutes(-5))));
    handle.AddTimerFiring(Booking("t-new", "s-timer", SelfRescheduleOption.Timer, Now.AddHours(2)));

    var state = QueueResumeStateMapper.Capture("q1", "t1", schedule, handle, Now);

    state.TimerFirings.Select(b => b.Id).Should().Equal("t-new");
  }

  // ── Restore ───────────────────────────────────────────────────────────────

  private static (QueueResumeState State, QueueRunSchedule Schedule, QueueRunHandle Handle) Restore(
      QueueResumeState state, out ResumeRestoreResult result) {
    var schedule = new QueueRunSchedule(Entries(), state.RunStartedAt, cycling: false);
    var handle = NewHandle();
    result = QueueResumeStateMapper.Restore(state, schedule, handle, EntryScope, QueueScope);
    return (state, schedule, handle);
  }

  private static ResumeEntryState E(string key, string signature, DateOnly? day = null, bool relative = false, bool oncePerRun = false, bool ran = false) =>
    new() { Key = key, ScheduleSignature = signature, TimeOfDayFiredOn = day, RelativeFired = relative, OncePerRunDoneThisCycle = oncePerRun, RanThisRun = ran };

  private static QueueResumeState Saved(params ResumeEntryState[] entries) =>
    new() { QueueId = "q1", TemplateId = "t1", SavedAt = Now, RunStartedAt = Now.AddHours(-4), Entries = entries };

  [Fact]
  public void RestoreUsesTheStateOfAnEntryWithTheSameKeyAndSignature() {
    var state = Saved(
      E("e1", "Timer|08:00:00|", day: Today),
      E("e2", "Timer||02:00:00", relative: true),
      E("e3", "OncePerRun||", oncePerRun: true),
      E("e4", "EveryStep||", ran: true)) with { OncePerRunPassDone = true };

    var (_, schedule, _) = Restore(state, out var result);

    result.RestoredEntryKeys.Should().BeEquivalentTo("e1", "e2", "e3", "e4");
    result.Dropped.Should().BeEmpty();
    schedule.TimeOfDayFiredOn(0, Today).Should().BeTrue();
    schedule.RelativeFired(1).Should().BeTrue();
    schedule.OncePerRunCompletedThisCycle(2).Should().BeTrue();
    schedule.EntryRan(3).Should().BeTrue();
    schedule.OncePerRunPassDone.Should().BeTrue();
    schedule.RunStartedAt.Should().Be(Now.AddHours(-4));
  }

  [Fact]
  public void RestoreDropsTheStateWhenTheSignatureIsDifferent() {
    var state = Saved(E("e1", "Timer|09:00:00|", day: Today));

    var (_, schedule, _) = Restore(state, out var result);

    schedule.TimeOfDayFiredOn(0, Today).Should().BeFalse();
    result.RestoredEntryKeys.Should().BeEmpty();
    result.Dropped.Should().ContainSingle().Which.Id.Should().Be("e1");
  }

  [Fact]
  public void RestoreDropsTheStateOfAKeyThatIsNotInThePlan() {
    var state = Saved(E("gone", "Timer|08:00:00|", day: Today));

    var (_, _, _) = Restore(state, out var result);

    result.Dropped.Should().ContainSingle().Which.Id.Should().Be("gone");
  }

  [Fact]
  public void RestoreDoesNotRestoreTheRanMarkOfAnAtQueueStartEntry() {
    var state = Saved(E("e5", "AtQueueStart||", ran: true));

    var (_, schedule, _) = Restore(state, out var result);

    schedule.EntryRan(4).Should().BeFalse();
    result.RestoredEntryKeys.Should().Contain("e5");
  }

  [Fact]
  public void RestoreGivesTheQueueScopeToABookingWithNoEntryKeyAndTheEntryScopeToABookingWithAKey() {
    var state = Saved() with {
      OncePerRunFirings = [
        new ResumeBooking { Id = "o1", SequenceId = "s1", Option = "OncePerRun" },
        new ResumeBooking { Id = "o2", SequenceId = "s2", Option = "OncePerRun", EntryKey = "e3" },
        new ResumeBooking { Id = "o3", SequenceId = "s3", Option = "OncePerRun", EntryKey = "gone" }
      ]
    };

    var (_, _, handle) = Restore(state, out var result);

    var restored = handle.PendingOncePerRun.ToArray();
    restored.Select(b => b.Id).Should().Equal("o1", "o2");
    restored[0].Scope!.EntryKey.Should().BeNull();
    restored[1].Scope!.EntryKey.Should().Be("e3");
    result.RestoredBookings.Should().Be(2);
    result.Dropped.Should().ContainSingle().Which.Id.Should().Be("o3");
  }

  [Fact]
  public void RestoreGivesATimerFiringNoRunIdAndKeepsItsTimeAndPostponement() {
    var fireAt = Now.AddHours(4);
    var state = Saved() with {
      TimerFirings = [
        new ResumeBooking {
          Id = "t1", SequenceId = "s1", Option = "Timer", FireAt = fireAt, EntryKey = "e1",
          Postponement = new ResumePostponement { RequestedAt = Now, TargetSequenceId = "s2", TargetKind = "DailyRetry" }
        }
      ]
    };

    var (_, _, handle) = Restore(state, out _);

    var firing = handle.SnapshotPendingTimerFirings().Single();
    firing.RunId.Should().BeNull();
    firing.FireAt.Should().Be(fireAt);
    firing.Option.Should().Be(SelfRescheduleOption.Timer);
    firing.Postponement.Should().Be(new SmartPostponement(Now, "s2", SmartTargetKind.DailyRetry));
  }

  [Fact]
  public void RestorePutsBackTheLiveSchedulesAndTheEveryStepInjections() {
    var state = Saved() with {
      LiveSchedules = [new ResumeLiveSchedule { SequenceId = "s-live", FireAt = Now.AddMinutes(10) }],
      EveryStepInjections = [new ResumeBooking { Id = "x1", SequenceId = "s-es", Option = "EveryStep" }]
    };

    var (_, _, handle) = Restore(state, out _);

    handle.PendingLiveSchedules.Should().ContainKey("s-live").WhoseValue.Should().Be(Now.AddMinutes(10));
    handle.EveryStepInjections.Should().ContainKey("s-es");
  }

  [Fact]
  public void RestoreDropsAnAtQueueStartHoldBooking() {
    var state = Saved() with {
      NextCycleStartFirings = [
        new ResumeBooking { Id = QueueRunHandle.AtQueueStartHoldIdPrefix + "4", SequenceId = "seq-e5", Option = "AtQueueStart" },
        new ResumeBooking { Id = "n1", SequenceId = "s-n1", Option = "AtQueueStart" }
      ]
    };

    var (_, _, handle) = Restore(state, out var result);

    handle.PendingNextCycleStart.ToArray().Select(b => b.Id).Should().Equal("n1");
    result.Dropped.Should().ContainSingle();
  }

  [Fact]
  public void RestoreDropsARunNextRequestOfAnEntryThatIsNotInThePlan() {
    var state = Saved() with {
      RunNextRequests = [
        new ResumeRunNext { EntryId = "e3", SequenceId = "seq-e3", RequestedAt = Now },
        new ResumeRunNext { EntryId = "gone", SequenceId = "s-gone", RequestedAt = Now }
      ]
    };

    var (_, _, handle) = Restore(state, out var result);

    handle.SnapshotRunNext().Select(r => r.EntryId).Should().Equal("e3");
    handle.SnapshotRunNext().Single().Scope.EntryKey.Should().Be("e3");
    result.Dropped.Should().ContainSingle().Which.Id.Should().Be("gone");
  }

  [Fact]
  public void RestoreDoesNotRaiseAChangeEventOfTheSchedule() {
    var schedule = new QueueRunSchedule(Entries(), Now.AddHours(-4), cycling: false);
    var raised = 0;
    schedule.Changed += () => raised++;
    var state = Saved(E("e1", "Timer|08:00:00|", day: Today)) with { OncePerRunPassDone = true };

    QueueResumeStateMapper.Restore(state, schedule, NewHandle(), EntryScope, QueueScope);

    raised.Should().Be(0);
  }

  [Fact]
  public void ThePartialPassRuleNeedsOneDoneAndOneOpenOncePerRunEntry() {
    var entries = new List<QueueTemplateEntry> { Entry("a", ScheduleType.OncePerRun), Entry("b", ScheduleType.OncePerRun) };
    var schedule = new QueueRunSchedule(entries, Now, cycling: true);
    schedule.IsPartialOncePerRunPass().Should().BeFalse("no entry is done");

    schedule.MarkOncePerRunCompleted(0);
    schedule.IsPartialOncePerRunPass().Should().BeTrue();

    schedule.MarkOncePerRunCompleted(1);
    schedule.IsPartialOncePerRunPass().Should().BeFalse("all entries are done");
  }
}
