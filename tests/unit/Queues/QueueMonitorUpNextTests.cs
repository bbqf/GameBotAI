using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Commands.SelfReschedule;
using GameBot.Domain.Parameters;
using GameBot.Domain.QueueTemplates;
using GameBot.Service.Services.QueueExecution;
using Xunit;

#pragma warning disable CA2007, CA1861, CA1859

namespace GameBot.UnitTests.Queues;

// Feature 239: the rules P-1 to P-10 of the "Up next" list.
public sealed partial class QueueMonitorServiceTests {
  private sealed class UpNext {
    public Harness H { get; } = new();
    public QueueRunHandle Handle { get; private set; } = null!;
    public QueueRunSchedule Schedule { get; private set; } = null!;

    public UpNext Entry(string id, ScheduleType type = ScheduleType.OncePerRun, TimeOnly? tod = null, TimeSpan? rel = null) {
      H.Entry(id, "name-" + id, type, tod, rel);
      H.Template.Entries[^1].EntryId = "e-" + id;
      return this;
    }

    public UpNext Start(bool cycle = false) {
      H.AddQueue(cycle: cycle);
      Handle = H.StartHandle(cycle: cycle);
      Schedule = H.PublishSchedule(Handle);
      return this;
    }

    public InFlightBooking Fly(InFlightKind kind, string sequenceId) {
      var flight = new InFlightBooking(kind, Booking(sequenceId));
      Handle.AddInFlight(flight);
      return flight;
    }

    public void Mark(QueueLoopStep step, string sequenceId, QueueFiringState state, InFlightBooking? booking = null, string? entryKey = null) {
      Handle.BeginFiring(new QueueFiring(step, sequenceId, entryKey, booking));
      if (state == QueueFiringState.Running) Handle.MarkFiringRunning();
      if (state == QueueFiringState.Done) Handle.CompleteFiring();
    }

    public async Task<QueueMonitorSnapshot> Read() => await H.Service.BuildAsync("q1");

    public async Task<string[]> Ids() => (await Read()).Upcoming.Select(i => i.SequenceId).ToArray();
  }

  private static int _bookingNumber;

  private static SelfRescheduleEntry Booking(string sequenceId, TimeSpan? fromNow = null, SelfRescheduleOption option = SelfRescheduleOption.Timer) =>
    new("b" + System.Threading.Interlocked.Increment(ref _bookingNumber), sequenceId, option,
      option == SelfRescheduleOption.Timer ? Now + (fromNow ?? TimeSpan.FromMinutes(-1)) : null);

  [Fact]
  public async Task PreparedTimerBookingShowsFirstAndTheHelperShowsAtTheEnd() {
    var u = new UpNext().Entry("H", ScheduleType.BeforeEachRun).Start();
    var a = u.Fly(InFlightKind.Timer, "A");
    u.Handle.AddTimerFiring(Booking("B", TimeSpan.FromHours(1)));
    u.Mark(QueueLoopStep.SelfTimer, "A", QueueFiringState.Preparing, a);
    u.Handle.SetCurrentSequence("H", Now);

    var snap = await u.Read();

    snap.Upcoming.Select(i => i.SequenceId).Should().Equal("A", "B", "H");
    snap.Upcoming[0].RelativeLabel.Should().Be("due");
    snap.Upcoming[0].ScheduleKind.Should().Be(ScheduleKind.SelfReschedule);
  }

  [Fact]
  public async Task RunningTimerBookingDoesNotShow() {
    var u = new UpNext().Start();
    var a = u.Fly(InFlightKind.Timer, "A");
    u.Handle.AddTimerFiring(Booking("B", TimeSpan.FromHours(1)));
    u.Mark(QueueLoopStep.SelfTimer, "A", QueueFiringState.Running, a);

    (await u.Ids()).Should().Equal("B");
  }

  [Fact]
  public async Task DueTimersInFlightShowInRunOrder() {
    var u = new UpNext().Start();
    var a = u.Fly(InFlightKind.Timer, "A");
    u.Fly(InFlightKind.Timer, "B");
    u.Fly(InFlightKind.Timer, "C");
    u.Mark(QueueLoopStep.SelfTimer, "A", QueueFiringState.Running, a);

    (await u.Ids()).Should().Equal("B", "C");
  }

  [Fact]
  public async Task LaterBookingOfTheRunningSequenceStays() {
    var u = new UpNext().Start();
    var a = u.Fly(InFlightKind.Timer, "A");
    u.Handle.AddTimerFiring(Booking("A", TimeSpan.FromHours(1)));
    u.Mark(QueueLoopStep.SelfTimer, "A", QueueFiringState.Running, a);

    var snap = await u.Read();

    snap.Upcoming.Should().ContainSingle().Which.ExpectedAt.Should().Be(Now.AddHours(1));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task DailyEntryShowsDueWhilePreparedAndTomorrowWhileItRuns(bool preparing) {
    var u = new UpNext().Entry("D", ScheduleType.Timer, tod: new TimeOnly(11, 0)).Entry("A").Start();
    u.Mark(QueueLoopStep.TimeOfDay, "D", preparing ? QueueFiringState.Preparing : QueueFiringState.Running, entryKey: "e-D");

    var snap = await u.Read();

    var daily = snap.Upcoming.Single(i => i.SequenceId == "D");
    if (preparing) {
      snap.Upcoming[0].SequenceId.Should().Be("D");
      daily.RelativeLabel.Should().Be("due");
    }
    else {
      snap.Upcoming.Select(i => i.SequenceId).Should().Equal("A", "D");
      daily.ExpectedAt.Should().Be(Now.AddHours(23));
    }
  }

  [Fact]
  public async Task RunningRelativeEntryDoesNotShow() {
    var u = new UpNext().Entry("R", ScheduleType.Timer, rel: TimeSpan.Zero).Start();
    u.Mark(QueueLoopStep.Relative, "R", QueueFiringState.Running, entryKey: "e-R");

    (await u.Ids()).Should().BeEmpty();
  }

  [Fact]
  public async Task ItemsOfAnEarlierStepComeAfterTheRestOfTheIteration() {
    var u = new UpNext().Entry("D", ScheduleType.Timer, tod: new TimeOnly(11, 0)).Entry("A").Entry("B").Start();
    u.Mark(QueueLoopStep.OncePerRun, "A", QueueFiringState.Running, entryKey: "e-A");

    (await u.Ids()).Should().Equal("B", "D");
  }

  [Fact]
  public async Task DueTimersInTheRegisterShowInReverseRegisterOrder() {
    var u = new UpNext().Start();
    u.Handle.AddTimerFiring(Booking("A"));
    u.Handle.AddTimerFiring(Booking("B"));

    (await u.Ids()).Should().Equal("B", "A");
  }

  [Theory]
  [InlineData(null, "D,N,A,B")]
  [InlineData("TimeOfDay", "D,N,A,B")]
  [InlineData("SelfTimer", "A,N,B,D")]
  [InlineData("RunNextInPass", "N,A,B,D")]
  [InlineData("OncePerRunBooking", "D,N,A,B")]
  public async Task RunNextRequestHasThePlaceOfTheCurrentStep(string? step, string expected) {
    var u = new UpNext().Entry("D", ScheduleType.Timer, tod: new TimeOnly(11, 0)).Entry("A").Entry("B").Start(cycle: true);
    if (step is not null) u.Mark(Enum.Parse<QueueLoopStep>(step), "X", QueueFiringState.Done);
    u.Handle.TryAddRunNext(new PendingRunNext("e-N", "N", ParameterScope.Empty, Now));

    (await u.Ids()).Should().Equal(expected.Split(','));
  }

  [Fact]
  public async Task RunNextRequestFollowsThePreparedEntry() {
    var u = new UpNext().Entry("A").Entry("B").Start();
    u.Mark(QueueLoopStep.OncePerRun, "A", QueueFiringState.Preparing, entryKey: "e-A");
    u.Handle.TryAddRunNext(new PendingRunNext("e-N", "N", ParameterScope.Empty, Now));

    (await u.Ids()).Should().Equal("A", "N", "B");
  }

  [Fact]
  public async Task BookingRegistersAndRetriesShowWithTheirValues() {
    var u = new UpNext().Entry("D", ScheduleType.Timer, tod: new TimeOnly(11, 0)).Start(cycle: true);
    u.Schedule.MarkTimeOfDayFired(0, DateOnly.FromDateTime(Now.DateTime));
    u.Schedule.ArmDailyRetry(0, Now, 1);
    u.Handle.PendingNextCycleStart.Enqueue(Booking("N", option: SelfRescheduleOption.AtQueueStart));
    u.Handle.PendingNextCycleStart.Enqueue(Booking("S", option: SelfRescheduleOption.AtQueueStart) with { Id = "at-queue-start:0" });
    u.Handle.PendingOncePerRun.Enqueue(Booking("O", option: SelfRescheduleOption.OncePerRun));

    var items = (await u.Read()).Upcoming;

    items.Select(i => i.SequenceId).Should().Equal("N", "S", "D", "O", "D");
    items[0].RelativeLabel.Should().Be("next cycle");
    items[1].ScheduleKind.Should().Be(ScheduleKind.AtQueueStart);
    items[1].Reason.Should().Be("At queue start");
    items[2].Reason.Should().Be("At 11:00, retry");
    items[2].RelativeLabel.Should().Be("due");
    items[3].RelativeLabel.Should().Be("end of cycle");
    items[4].ExpectedAt.Should().Be(Now.AddHours(23));
  }

  [Fact]
  public async Task RetryThatIsNotDueShowsWithItsTimeAndARunningRetryDoesNotShow() {
    var u = new UpNext().Entry("D", ScheduleType.Timer, tod: new TimeOnly(13, 0)).Start();
    u.Schedule.ArmDailyRetry(0, Now.AddMinutes(5), 1);
    (await u.Read()).Upcoming[0].ExpectedAt.Should().Be(Now.AddMinutes(5));

    u.Mark(QueueLoopStep.DailyRetry, "D", QueueFiringState.Running, entryKey: "e-D");
    (await u.Read()).Upcoming.Should().ContainSingle().Which.Reason.Should().Be("At 13:00");
  }

  [Fact]
  public async Task OncePerRunBookingNeverShowsAfterThePassOfAQueueThatDoesNotCycle() {
    var u = new UpNext().Entry("A").Start();
    u.Schedule.MarkOncePerRunPassDone();
    u.Handle.PendingOncePerRun.Enqueue(Booking("O", option: SelfRescheduleOption.OncePerRun));

    (await u.Ids()).Should().BeEmpty();
    (await u.Read()).HasDueWork.Should().BeFalse();
  }

  [Fact]
  public async Task CancelledInFlightBookingDoesNotShowAndADoubleShowsOneTime() {
    var u = new UpNext().Start(cycle: true);
    var cancelled = Booking("C", option: SelfRescheduleOption.OncePerRun);
    var twice = Booking("O", option: SelfRescheduleOption.OncePerRun);
    u.Handle.AddInFlight(new InFlightBooking(InFlightKind.OncePerRun, cancelled));
    u.Handle.AddInFlight(new InFlightBooking(InFlightKind.OncePerRun, twice));
    u.Handle.BeginOncePerRunDrain(new[] { cancelled, twice });
    u.Handle.RemovePendingBookings("C");
    u.Handle.PendingOncePerRun.Enqueue(twice);

    (await u.Ids()).Should().Equal("O");
  }

  [Fact]
  public async Task TheLastEntryOfACycleShowsTheNextCycle() {
    var u = new UpNext().Entry("A").Entry("B").Start(cycle: true);
    u.Schedule.MarkOncePerRunCompleted(0);
    u.Mark(QueueLoopStep.OncePerRun, "B", QueueFiringState.Running, entryKey: "e-B");

    (await u.Ids()).Should().Equal("A", "B");
  }

  [Fact]
  public async Task AtQueueStartEntriesThatDidNotRunShowFirst() {
    var u = new UpNext()
      .Entry("S1", ScheduleType.AtQueueStart).Entry("S2", ScheduleType.AtQueueStart).Entry("S3", ScheduleType.AtQueueStart)
      .Entry("R", ScheduleType.Timer, rel: TimeSpan.FromHours(1));
    u.H.AddQueue();
    var handle = u.H.StartHandle();
    handle.RunStartedAt = default;
    handle.BeginFiring(new QueueFiring(QueueLoopStep.AtQueueStart, "S2", "e-S2"));
    handle.MarkFiringRunning();

    var snap = await u.H.Service.BuildAsync("q1");

    snap.Upcoming.Select(i => i.SequenceId).Should().Equal("S3", "R");
    snap.Upcoming[0].RelativeLabel.Should().Be("next");
    snap.Upcoming[1].RelativeLabel.Should().BeNull();
    snap.Upcoming[1].ExpectedAt.Should().Be(Now.AddHours(1));
  }

  [Fact]
  public async Task ProjectionOfALargeQueueIsFast() {
    var u = new UpNext();
    for (var i = 0; i < 100; i++) u.Entry("E" + i);
    u.Start(cycle: true);
    for (var i = 0; i < 100; i++) u.Handle.AddTimerFiring(Booking("T" + i, TimeSpan.FromMinutes(i - 50)));
    for (var i = 0; i < 10; i++) await u.Read();

    var watch = Stopwatch.StartNew();
    for (var i = 0; i < 50; i++) await u.Read();
    watch.Stop();

    (watch.Elapsed.TotalMilliseconds / 50).Should().BeLessThan(5);
  }
}
