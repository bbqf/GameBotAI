using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GameBot.Domain.QueueTemplates;

namespace GameBot.Service.Services.QueueExecution;

/// <summary>
/// The "Up next" list of the queue monitor (feature 239). The due items come first, in the order in which the run
/// loop runs them. The items with a later time come after them, by time. The "before each run" and "after every step"
/// sequences come last, one time each. The builder reads the handle and the schedule of the run, and changes nothing.
/// </summary>
internal static class QueueUpcomingBuilder {
  private const string RescheduledReason = "Rescheduled by a sequence";

  /// <summary>The result of the builder.</summary>
  /// <param name="Items">The "Up next" items, with their order numbers.</param>
  /// <param name="HasDueWork">True when the run has work now (data-model of feature 239, section 4).</param>
  internal sealed record Result(IReadOnlyList<QueueMonitorItem> Items, bool HasDueWork);

  /// <summary>One due item with its sort key.</summary>
  private sealed record Due(QueueMonitorItem Item, int Pass, QueueLoopStep Step, int Index, bool Prepared = false);

  /// <summary>The data that all sources read.</summary>
  private sealed class Context {
    public required QueueRunHandle Handle { get; init; }
    public required QueueRunPlan Plan { get; init; }
    public required QueueRunSchedule Schedule { get; init; }
    public required IReadOnlyDictionary<string, string> Names { get; init; }
    public required DateTimeOffset Now { get; init; }
    public required bool Cycling { get; init; }
    public required QueueFiring? Firing { get; init; }
    public QueueMonitorItem? Current { get; init; }
    public List<Due> Due { get; } = new();
    public List<Due> RunNext { get; } = new();
    public List<QueueMonitorItem> Later { get; } = new();

    /// <summary>The step of the marker for the pass rule. A drain inside the once-per-run pass counts as the pass.</summary>
    public QueueLoopStep? Step => Firing?.Step == QueueLoopStep.RunNextInPass ? QueueLoopStep.OncePerRun : Firing?.Step;

    public int MarkerIndex => Firing?.EntryKey is { } key ? Plan.IndexOfKey(key) : -1;

    public bool Prepared => Firing is { State: QueueFiringState.Preparing };
  }

  /// <summary>Builds the list and the due-work flag of a running queue.</summary>
  public static Result Build(
    QueueRunHandle handle, QueueRunSchedule schedule, IReadOnlyDictionary<string, string> names,
    DateTimeOffset now, bool cycling, QueueMonitorItem? current) {
    var context = new Context {
      Handle = handle, Schedule = schedule, Plan = schedule.Plan, Names = names, Now = now, Cycling = cycling,
      Current = current, Firing = handle.Firing
    };

    // The registers are read first and the in-flight list second, so a booking never shows two times.
    var liveSchedules = handle.PendingLiveSchedules.ToArray();
    var timers = handle.SnapshotPendingTimerFirings();
    var runNext = handle.SnapshotRunNext();
    var nextCycle = handle.PendingNextCycleStart.ToArray();
    var oncePerRun = handle.PendingOncePerRun.ToArray();
    var inFlight = handle.SnapshotInFlight();

    AddAtQueueStart(context);
    AddNextCycle(context, nextCycle, inFlight);
    AddTemplateTimers(context);
    AddDailyRetries(context);
    AddLiveSchedules(context, liveSchedules, inFlight);
    AddRunNext(context, runNext, inFlight);
    AddSelfTimers(context, timers, inFlight);
    AddOncePerRun(context);
    AddOncePerRunBookings(context, oncePerRun, inFlight);

    var due = OrderDue(context);
    var later = context.Later.OrderBy(i => i.ExpectedAt).ToList();
    if (due.Count == 0 && later.Count > 0 && later[0].RelativeLabel is null) {
      later[0] = later[0] with { RelativeLabel = "waiting" };
    }

    var items = due.Concat(later)
      .Concat(HelperItems(context, context.Plan.BeforeEachRun, ScheduleKind.BeforeEachRun))
      .Concat(HelperItems(context, context.Plan.EveryStep, ScheduleKind.EveryStep))
      .Select((item, i) => item with { Order = i }).ToList();
    return new Result(items, HasDueWork(context, due.Count));
  }

  private static bool HasDueWork(Context c, int dueCount) =>
    c.Handle.Schedule is null
    || !string.IsNullOrEmpty(c.Handle.CurrentSequenceId)
    || c.Firing is not null
    || dueCount > 0
    || (c.Plan.EveryStep.Count > 0 && c.Plan.OncePerRun.Count == 0 && (c.Cycling || !c.Schedule.OncePerRunPassDone));

  // ── Sort ──────────────────────────────────────────────────────────────────────────────────

  private static int PassOf(Context c, QueueLoopStep step, bool sameStepRestOfIteration) {
    if (c.Step is not { } current) return 0;
    if (step > current) return 0;
    if (step < current) return 1;
    return sameStepRestOfIteration ? 0 : 1;
  }

  private static List<QueueMonitorItem> OrderDue(Context c) {
    var ordered = c.Due.OrderBy(d => d.Pass).ThenBy(d => d.Step).ThenBy(d => d.Index).ToList();
    PlaceRunNext(c, ordered);

    // The first once-per-run item is "next", the others are "up next". The same is true for the at-queue-start items.
    var seen = new HashSet<ScheduleKind>();
    return ordered.Select(d => {
      var item = d.Item;
      if (item.RelativeLabel is null && item.ScheduleKind is ScheduleKind.OncePerRun or ScheduleKind.AtQueueStart) {
        item = item with { RelativeLabel = seen.Add(item.ScheduleKind) ? "next" : "up next" };
      }
      return item;
    }).ToList();
  }

  // The run loop drains run-next requests also after each group of the once-per-run pass (rule P-3).
  private static void PlaceRunNext(Context c, List<Due> ordered) {
    if (c.RunNext.Count == 0) return;
    var step = c.Firing?.Step;
    if (step == QueueLoopStep.OncePerRun) {
      var prepared = c.Prepared ? ordered.FindIndex(d => d.Prepared) : -1;
      ordered.InsertRange(prepared + 1, c.RunNext);
    }
    else if (step == QueueLoopStep.RunNextInPass) {
      ordered.InsertRange(0, c.RunNext);
    }
    else if (step == QueueLoopStep.SelfTimer
             && ordered.FindIndex(d => d.Pass == 0 && d.Step == QueueLoopStep.OncePerRun) is var first && first >= 0) {
      ordered.InsertRange(first + 1, c.RunNext);
    }
    else {
      var pass = step is QueueLoopStep.SelfTimer or QueueLoopStep.OncePerRunBooking ? 1 : 0;
      var at = ordered.FindIndex(d => d.Pass > pass || (d.Pass == pass && d.Step > QueueLoopStep.RunNext));
      ordered.InsertRange(at < 0 ? ordered.Count : at, c.RunNext.Select(r => r with { Pass = pass }));
    }
  }

  // ── Sources ───────────────────────────────────────────────────────────────────────────────

  private static void AddAtQueueStart(Context c) {
    if (c.Firing is not { Step: QueueLoopStep.AtQueueStart } firing) return;
    var marker = c.MarkerIndex;
    for (var i = 0; i < c.Plan.Entries.Count; i++) {
      var entry = c.Plan.Entries[i];
      if (entry.ScheduleType != ScheduleType.AtQueueStart || i < marker) continue;
      if (i == marker && firing.State != QueueFiringState.Preparing) continue;
      var item = NewItem(entry.SequenceId, c.Names, ScheduleKind.AtQueueStart, ReasonFor(ScheduleKind.AtQueueStart, entry),
        expectedAt: null, relativeLabel: null, repeats: false);
      c.Due.Add(new Due(item, 0, QueueLoopStep.AtQueueStart, i, i == marker));
    }
  }

  // The bookings of one kind: the in-flight ones first, then the register, each ID one time (rules P-1, P-8).
  private static List<(SelfRescheduleEntry Firing, bool InFlight)> Bookings(
    Context c, InFlightKind kind, IEnumerable<SelfRescheduleEntry> register, IReadOnlyList<InFlightBooking> inFlight) {
    var result = new List<(SelfRescheduleEntry, bool)>();
    var ids = new HashSet<string>(StringComparer.Ordinal);
    foreach (var flight in inFlight) {
      if (flight.Kind != kind || flight.Firing is not { } firing) continue;
      ids.Add(firing.Id);
      if (!IsRunning(c, flight)) result.Add((firing, true));
    }
    result.AddRange(register.Where(f => ids.Add(f.Id)).Select(f => (f, false)));
    return result;
  }

  private static bool IsRunning(Context c, InFlightBooking flight) =>
    c.Firing is { State: QueueFiringState.Running } firing && ReferenceEquals(firing.Booking, flight);

  private static bool IsPrepared(Context c, SelfRescheduleEntry booking) =>
    c.Prepared && ReferenceEquals(c.Firing!.Booking?.Firing, booking);

  private static void AddNextCycle(Context c, SelfRescheduleEntry[] register, IReadOnlyList<InFlightBooking> inFlight) {
    var index = 0;
    foreach (var (booking, _) in Bookings(c, InFlightKind.NextCycleStart, register, inFlight)) {
      var held = booking.Id.StartsWith(QueueRunHandle.AtQueueStartHoldIdPrefix, StringComparison.Ordinal);
      var item = held
        ? NewItem(booking.SequenceId, c.Names, ScheduleKind.AtQueueStart, ReasonFor(ScheduleKind.AtQueueStart, null), null, "due", false)
        : NewItem(booking.SequenceId, c.Names, ScheduleKind.SelfReschedule, RescheduledReason, null, "next cycle", false);
      c.Due.Add(new Due(item, PassOf(c, QueueLoopStep.NextCycleStart, true), QueueLoopStep.NextCycleStart,
        index++, IsPrepared(c, booking)));
    }
  }

  private static void AddTemplateTimers(Context c) {
    for (var i = 0; i < c.Plan.Entries.Count; i++) {
      var entry = c.Plan.Entries[i];
      if (entry.ScheduleType != ScheduleType.Timer) continue;
      if (entry.TimerTimeOfDay is { } tod) AddTimeOfDay(c, i, entry, tod);
      else if (entry.TimerRelativeOffset is { } offset) AddRelative(c, i, entry, offset);
    }
  }

  private static bool IsMarkerEntry(Context c, int index, QueueLoopStep step) =>
    c.Firing?.Step == step && index == c.MarkerIndex;

  private static void AddTimeOfDay(Context c, int index, QueueTemplateEntry entry, TimeOnly tod) {
    var dueAt = c.Schedule.NextTimeOfDayDue(index, tod, c.Now);
    var marker = IsMarkerEntry(c, index, QueueLoopStep.TimeOfDay);
    // The run in progress does not have its "fired" mark yet, so the item shows the time of the next day.
    if (marker && c.Firing!.State == QueueFiringState.Running) {
      dueAt = new DateTimeOffset(DateOnly.FromDateTime(c.Now.DateTime).AddDays(1).ToDateTime(tod), c.Now.Offset);
    }
    var due = dueAt <= c.Now;
    var item = NewItem(entry.SequenceId, c.Names, ScheduleKind.TimerTimeOfDay, ReasonFor(ScheduleKind.TimerTimeOfDay, entry),
      dueAt, due ? "due" : null, false);
    AddTimed(c, item, due, QueueLoopStep.TimeOfDay, index, marker);
  }

  private static void AddRelative(Context c, int index, QueueTemplateEntry entry, TimeSpan offset) {
    if (c.Schedule.RelativeFired(index)) return;
    var marker = IsMarkerEntry(c, index, QueueLoopStep.Relative);
    if (marker && c.Firing!.State == QueueFiringState.Running) return;
    var expectedAt = c.Schedule.RunStartedAt + offset;
    var due = expectedAt <= c.Now;
    var item = NewItem(entry.SequenceId, c.Names, ScheduleKind.TimerRelative, ReasonFor(ScheduleKind.TimerRelative, entry),
      expectedAt, due ? "due" : null, false);
    AddTimed(c, item, due, QueueLoopStep.Relative, index, marker);
  }

  private static void AddTimed(Context c, QueueMonitorItem item, bool due, QueueLoopStep step, int index, bool marker) {
    if (!due) {
      c.Later.Add(item);
      return;
    }
    var prepared = marker && c.Prepared;
    c.Due.Add(new Due(item, PassOf(c, step, prepared || index > c.MarkerIndex), step, index, prepared));
  }

  private static void AddDailyRetries(Context c) {
    var order = 0;
    foreach (var (index, dueAt, _) in c.Schedule.SnapshotDailyRetries()) {
      if (index >= c.Plan.Entries.Count) continue;
      var entry = c.Plan.Entries[index];
      var marker = IsMarkerEntry(c, index, QueueLoopStep.DailyRetry);
      if (marker && c.Firing!.State == QueueFiringState.Running) continue;
      var due = dueAt <= c.Now;
      var item = NewItem(entry.SequenceId, c.Names, ScheduleKind.TimerTimeOfDay,
        string.Format(CultureInfo.InvariantCulture, "At {0:HH:mm}, retry", entry.TimerTimeOfDay),
        dueAt, due ? "due" : null, false);
      if (!due) {
        c.Later.Add(item);
        continue;
      }
      var prepared = marker && c.Prepared;
      c.Due.Add(new Due(item, PassOf(c, QueueLoopStep.DailyRetry, true), QueueLoopStep.DailyRetry,
        prepared ? -1 : order++, prepared));
    }
  }

  private static void AddLiveSchedules(
    Context c, KeyValuePair<string, DateTimeOffset>[] register, IReadOnlyList<InFlightBooking> inFlight) {
    var seen = new HashSet<(string, DateTimeOffset)>();
    var index = 0;
    void Add(string sequenceId, DateTimeOffset fireAt, bool prepared) {
      var due = fireAt <= c.Now;
      var item = NewItem(sequenceId, c.Names, ScheduleKind.LiveSchedule, ReasonFor(ScheduleKind.LiveSchedule, null),
        fireAt, due ? "due" : null, false);
      if (!due) c.Later.Add(item);
      else c.Due.Add(new Due(item, PassOf(c, QueueLoopStep.LiveSchedule, true), QueueLoopStep.LiveSchedule, index++, prepared));
    }

    foreach (var flight in inFlight) {
      if (flight is not { Kind: InFlightKind.LiveSchedule, LiveSequenceId: { } sequenceId, LiveFireAt: { } fireAt }) continue;
      seen.Add((sequenceId, fireAt));
      if (!IsRunning(c, flight)) Add(sequenceId, fireAt, c.Prepared && ReferenceEquals(c.Firing!.Booking, flight));
    }
    foreach (var pair in register) {
      if (seen.Add((pair.Key, pair.Value))) Add(pair.Key, pair.Value, false);
    }
  }

  private static void AddRunNext(Context c, IReadOnlyList<PendingRunNext> register, IReadOnlyList<InFlightBooking> inFlight) {
    var ids = new HashSet<string>(StringComparer.Ordinal);
    void Add(PendingRunNext request) {
      var item = NewItem(request.SequenceId, c.Names, ScheduleKind.RunNext, ReasonFor(ScheduleKind.RunNext, null), null, "next", false);
      c.RunNext.Add(new Due(item, 0, QueueLoopStep.RunNext, c.RunNext.Count));
    }

    foreach (var flight in inFlight) {
      if (flight is not { Kind: InFlightKind.RunNext, RunNext: { } request }) continue;
      ids.Add(request.EntryId);
      if (!IsRunning(c, flight)) Add(request);
    }
    foreach (var request in register) {
      if (ids.Add(request.EntryId)) Add(request);
    }
  }

  private static void AddSelfTimers(
    Context c, IReadOnlyList<SelfRescheduleEntry> register, IReadOnlyList<InFlightBooking> inFlight) {
    var index = 0;
    // The drain reads the register from its end, so the due timers of the register run in reverse order.
    foreach (var (firing, flying) in Bookings(c, InFlightKind.Timer, register.Reverse(), inFlight)) {
      if (firing.FireAt is not { } fireAt) continue;
      var due = flying || fireAt <= c.Now;
      var item = SelfTimerItem(c, firing, fireAt, due);
      if (!due) c.Later.Add(item);
      else c.Due.Add(new Due(item, PassOf(c, QueueLoopStep.SelfTimer, flying), QueueLoopStep.SelfTimer, index++, IsPrepared(c, firing)));
    }
  }

  private static QueueMonitorItem SelfTimerItem(Context c, SelfRescheduleEntry firing, DateTimeOffset fireAt, bool due) {
    var item = NewItem(firing.SequenceId, c.Names, ScheduleKind.SelfReschedule, RescheduledReason,
      fireAt, due ? "due" : null, false);
    // Feature 189: a postponed firing shows the booked time as ExpectedAt and the requested time in the reason.
    if (firing.Postponement is not { } postponement) return item;
    return item with {
      Reason = string.Format(CultureInfo.InvariantCulture,
        "Rescheduled by a sequence, postponed from {0:HH:mm} (smart scheduling)", postponement.RequestedAt),
      RequestedAt = postponement.RequestedAt
    };
  }

  // The once-per-run entries that did not run in this cycle. After the last one, a cycling queue shows the next cycle.
  private static void AddOncePerRun(Context c) {
    if (c.Schedule.OncePerRunPassDone && !c.Cycling) return;
    var all = c.Plan.OncePerRun;
    var open = all.Where(x => !c.Schedule.OncePerRunCompletedThisCycle(x.Position)).ToList();
    var nextCycle = false;
    if (c.Firing is null) {
      if (open.Count == 0 && c.Cycling) open = all.ToList();
      var running = open.FindIndex(x => string.Equals(x.Entry.SequenceId, c.Current?.SequenceId, StringComparison.Ordinal));
      if (running >= 0) open.RemoveAt(running);
    }
    else {
      if (c.Firing is { Step: QueueLoopStep.OncePerRun, State: QueueFiringState.Running }) {
        open.RemoveAll(x => string.Equals(x.Key, c.Firing.EntryKey, StringComparison.Ordinal));
      }
      if (open.Count == 0 && c.Cycling) {
        open = all.ToList();
        nextCycle = c.Step is QueueLoopStep.OncePerRun or QueueLoopStep.OncePerRunBooking;
      }
    }

    foreach (var planEntry in open) {
      var item = NewItem(planEntry.Entry.SequenceId, c.Names, ScheduleKind.OncePerRun,
        ReasonFor(ScheduleKind.OncePerRun, planEntry.Entry), null, null, Repeats(ScheduleKind.OncePerRun, c.Cycling));
      var prepared = c.Prepared && IsMarkerEntry(c, planEntry.Position, QueueLoopStep.OncePerRun) && !nextCycle;
      var pass = nextCycle ? 1 : PassOf(c, QueueLoopStep.OncePerRun, prepared || planEntry.Position > c.MarkerIndex);
      c.Due.Add(new Due(item, pass, QueueLoopStep.OncePerRun, planEntry.Position, prepared));
    }
  }

  private static void AddOncePerRunBookings(Context c, SelfRescheduleEntry[] register, IReadOnlyList<InFlightBooking> inFlight) {
    // On a queue that does not cycle, a booking after the once-per-run pass never runs (rule P-6).
    var neverRuns = !c.Cycling && (c.Schedule.OncePerRunPassDone || c.Firing?.Step == QueueLoopStep.OncePerRunBooking);
    var index = 0;
    foreach (var (booking, flying) in Bookings(c, InFlightKind.OncePerRun, register, inFlight)) {
      if (flying ? c.Handle.IsInFlightCancelled(booking.Id) : neverRuns) continue;
      var item = NewItem(booking.SequenceId, c.Names, ScheduleKind.SelfReschedule, RescheduledReason, null, "end of cycle", false);
      c.Due.Add(new Due(item, PassOf(c, QueueLoopStep.OncePerRunBooking, flying), QueueLoopStep.OncePerRunBooking,
        index++, IsPrepared(c, booking)));
    }
  }

  // The helper sequences have no time of their own, so they show one time each at the end (features 060 and 095).
  private static IEnumerable<QueueMonitorItem> HelperItems(Context c, IReadOnlyList<QueueTemplateEntry> entries, ScheduleKind kind) =>
    entries.Select(e => NewItem(e.SequenceId, c.Names, kind, ReasonFor(kind, e), null, null, Repeats(kind, c.Cycling)));

  // ── Item helpers ──────────────────────────────────────────────────────────────────────────

  internal static QueueMonitorItem NewItem(
    string sequenceId, IReadOnlyDictionary<string, string> names, ScheduleKind kind, string reason,
    DateTimeOffset? expectedAt, string? relativeLabel, bool repeats) {
    var resolved = names.TryGetValue(sequenceId, out var n) ? n : null;
    return new QueueMonitorItem(sequenceId, resolved, Stale: resolved is null, kind, reason,
      expectedAt, relativeLabel, repeats, Order: 0);
  }

  internal static ScheduleKind KindFor(QueueTemplateEntry entry) => entry.ScheduleType switch {
    ScheduleType.AtQueueStart => ScheduleKind.AtQueueStart,
    ScheduleType.EveryStep => ScheduleKind.EveryStep,
    ScheduleType.BeforeEachRun => ScheduleKind.BeforeEachRun,
    ScheduleType.Timer => entry.TimerTimeOfDay is not null ? ScheduleKind.TimerTimeOfDay : ScheduleKind.TimerRelative,
    _ => ScheduleKind.OncePerRun
  };

  internal static string ReasonFor(ScheduleKind kind, QueueTemplateEntry? entry) => kind switch {
    ScheduleKind.AtQueueStart => "At queue start",
    ScheduleKind.EveryStep => "After Every Step",
    ScheduleKind.BeforeEachRun => "Before Each Run",
    ScheduleKind.TimerTimeOfDay => entry?.TimerTimeOfDay is { } tod ? $"At {tod:HH:mm}" : "Timed",
    ScheduleKind.TimerRelative => entry?.TimerRelativeOffset is { } off ? $"+{off} after start" : "Timed",
    ScheduleKind.LiveSchedule => "Scheduled live",
    ScheduleKind.SelfReschedule => RescheduledReason,
    ScheduleKind.RunNext => "Run next",
    _ => "Once per run"
  };

  // OncePerRun/EveryStep recur every cycle on a cycling queue; timed/live/self-reschedule fire once.
  internal static bool Repeats(ScheduleKind kind, bool cycling) =>
    cycling && kind is ScheduleKind.OncePerRun or ScheduleKind.EveryStep;
}
