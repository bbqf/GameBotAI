using System;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.QueueTemplates;
using GameBot.Service.Services.QueueExecution;
using Xunit;

#pragma warning disable CA2007, CA1861, CA1859

namespace GameBot.UnitTests.Queues;

// Feature 239: the hasDueWork flag (research R-004) and the session of the run.
public sealed partial class QueueMonitorServiceTests {
  [Fact]
  public async Task QueueThatDoesNotRunHasNoDueWorkAndNoSession() {
    var h = new Harness();
    h.AddQueue();
    h.Entry("A", "Alpha");

    var snap = await h.Service.BuildAsync("q1");

    snap.HasDueWork.Should().BeFalse();
    snap.SessionId.Should().BeNull();
  }

  [Fact]
  public async Task TimerInOneHourOrAnIdlePauseIsNoDueWork() {
    var u = new UpNext().Entry("T", ScheduleType.Timer, tod: new TimeOnly(13, 0)).Start(cycle: true);
    u.Handle.SessionId = "s1";

    var snap = await u.Read();
    snap.HasDueWork.Should().BeFalse();
    snap.SessionId.Should().Be("s1");

    u.Handle.EnterIdlePause(Now.AddHours(1), Now);
    (await u.Read()).HasDueWork.Should().BeFalse();
  }

  [Fact]
  public async Task FinishedPassWithOnlyALaterTimerIsNoDueWork() {
    var u = new UpNext().Entry("A").Entry("E", ScheduleType.EveryStep)
      .Entry("T", ScheduleType.Timer, tod: new TimeOnly(13, 0)).Start();
    u.Schedule.MarkOncePerRunPassDone();

    (await u.Read()).HasDueWork.Should().BeFalse();
  }

  [Theory]
  [InlineData("Preparing")]
  [InlineData("Running")]
  [InlineData("Done")]
  public async Task EachMarkerStateIsDueWork(string stateName) {
    var state = Enum.Parse<QueueFiringState>(stateName);
    var u = new UpNext().Start();
    u.Mark(QueueLoopStep.SelfTimer, "A", state);

    (await u.Read()).HasDueWork.Should().BeTrue();
  }

  [Fact]
  public async Task RunningSequenceDueItemAndOpenEntryAreDueWork() {
    var running = new UpNext().Start();
    running.Handle.SetCurrentSequence("A", Now);
    (await running.Read()).HasDueWork.Should().BeTrue();

    var due = new UpNext().Start();
    due.Handle.AddTimerFiring(Booking("A"));
    (await due.Read()).HasDueWork.Should().BeTrue();

    var open = new UpNext().Entry("A").Start();
    (await open.Read()).HasDueWork.Should().BeTrue();
  }

  [Fact]
  public async Task RunWithNoPublishedScheduleIsDueWork() {
    var h = new Harness();
    h.AddQueue();
    h.StartHandle();

    (await h.Service.BuildAsync("q1")).HasDueWork.Should().BeTrue();
  }

  [Fact]
  public async Task CyclingQueueWithOnlyEveryStepEntriesIsDueWork() {
    var u = new UpNext().Entry("E", ScheduleType.EveryStep).Start(cycle: true);

    (await u.Read()).HasDueWork.Should().BeTrue();
  }
}
