using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using GameBot.Domain.Commands.SelfReschedule;
using GameBot.Domain.Queues;

namespace GameBot.Service.Services.QueueExecution;

/// <summary>
/// In-memory record of one currently-running queue. Not persisted; discarded when the run ends.
/// </summary>
internal sealed class QueueRunHandle {
  public required string QueueId { get; init; }

  /// <summary>The name of the queue at the start of the run. The standard log keeps it (feature 228).</summary>
  public string? QueueName { get; init; }

  /// <summary>
  /// Raised after a change of a booking register (feature 226). The resume-state writer listens to it. The event runs
  /// on the thread of the caller, outside the locks, so a handler must be fast and must not throw.
  /// </summary>
  public event Action? Changed;

  /// <summary>
  /// Tells the writer that a register changed. Callers that change <see cref="PendingLiveSchedules"/>,
  /// <see cref="PendingOncePerRun"/>, <see cref="PendingNextCycleStart"/>, or <see cref="EveryStepInjections"/>
  /// directly call it (feature 226).
  /// </summary>
  public void NotifyChanged() => Changed?.Invoke();

  /// <summary>Cancelled by <c>StopAsync</c> (and on host shutdown) to abort the run.</summary>
  public required CancellationTokenSource Cts { get; init; }

  /// <summary>The background orchestration task; assigned right after launch.</summary>
  public Task RunTask { get; set; } = Task.CompletedTask;

  /// <summary>The queue-run execution-log root id for this run.</summary>
  public string? RootExecutionId { get; set; }

  /// <summary>
  /// The emulator session of this run. Null until connected. After a bind of a lost session fails, it is
  /// null again: null means "no bound session" (feature 201).
  /// </summary>
  public string? SessionId { get; set; }

  /// <summary>
  /// The lock of each bind of a lost session and of each rebind of a device recovery (feature 201, FR-011).
  /// It makes sure that the run loop and the liveness watch never bind two sessions for one queue.
  /// </summary>
  public object SessionBindLock { get; } = new();

  private volatile bool _deviceRecoveryReboots;

  /// <summary>
  /// True when the stored <c>deviceRecovery.action</c> of the queue is <c>reboot-instance</c> (feature 201).
  /// The run sets it at the start. The liveness watch sets it from the stored queue at each check. When it
  /// is true, a run with no bound session holds its firings and does not end.
  /// </summary>
  public bool DeviceRecoveryReboots {
    get => _deviceRecoveryReboots;
    set => _deviceRecoveryReboots = value;
  }

  /// <summary>
  /// True after the warning for the first failed bind of the current "no session" period (feature 201,
  /// FR-010a). A bind that succeeds clears it. Read and written only under <see cref="SessionBindLock"/>.
  /// </summary>
  public bool LostSessionWarned { get; set; }

  /// <summary>
  /// The ADB serial this run claimed at start (feature 079). Exclusively held for the run's lifetime,
  /// and surfaced by the monitor so the operator can see which device each concurrent run drives.
  /// </summary>
  public string? DeviceSerial { get; set; }

  public DateTimeOffset StartedAtUtc { get; init; } = DateTimeOffset.UtcNow;

  /// <summary>
  /// The local-clock instant captured once when the run loop starts; the anchor against which
  /// template relative-offset timers are measured (feature 059). Set by the run loop.
  /// </summary>
  public DateTimeOffset RunStartedAt { get; set; }

  /// <summary>
  /// This run's live scheduling state — the entry snapshot it executes plus the work it has already
  /// consumed. Assigned by the run loop once the entries are resolved; null only in the brief window
  /// before that (and in tests that hand-build a handle), where the monitor falls back to projecting
  /// a fresh, nothing-consumed schedule from the linked template.
  /// </summary>
  public QueueRunSchedule? Schedule { get; set; }

  /// <summary>
  /// Live, ephemeral relative schedules requested against this run via the live-schedule endpoint.
  /// Key = sequence id; value = expected fire instant (call time + offset, local clock). Upserts are
  /// most-recent-wins per sequence (FR-011); an entry is removed once fired (fires once, FR-009).
  /// Never persisted — discarded with the handle when the run ends (FR-008).
  /// </summary>
  public ConcurrentDictionary<string, DateTimeOffset> PendingLiveSchedules { get; } =
    new(StringComparer.Ordinal);

  /// <summary>
  /// The outermost parameter scope of the run (the queue layer). Set by the run loop when it starts. The run-next call
  /// builds the scope of an entry from it (feature 184).
  /// </summary>
  public GameBot.Domain.Parameters.ParameterScope? QueueScope { get; set; }

  // ── Run next (feature 184) ───────────────────────────────────────────────────────────────────
  // The register of "run next" requests. In memory only, and discarded with the handle when the run ends (FR-007).
  // At most one request for each entry ID. The run loop takes the requests in the order of adding.

  private readonly List<PendingRunNext> _pendingRunNext = new();
  private readonly object _runNextLock = new();

  /// <summary>
  /// Adds a request. Returns false, and adds nothing, when a request for the same entry already waits.
  /// The check and the write are one step under the lock, so two callers at once add one request.
  /// </summary>
  public bool TryAddRunNext(PendingRunNext request) {
    ArgumentNullException.ThrowIfNull(request);
    lock (_runNextLock) {
      if (_pendingRunNext.Exists(x => string.Equals(x.EntryId, request.EntryId, StringComparison.Ordinal))) return false;
      _pendingRunNext.Add(request);
    }
    Changed?.Invoke();
    return true;
  }

  /// <summary>Returns a copy of the waiting requests, in order. It does not change the register.</summary>
  public IReadOnlyList<PendingRunNext> SnapshotRunNext() {
    lock (_runNextLock) { return _pendingRunNext.ToArray(); }
  }

  /// <summary>True while a request for <paramref name="entryId"/> waits.</summary>
  public bool IsRunNextQueued(string entryId) {
    lock (_runNextLock) {
      return _pendingRunNext.Exists(x => string.Equals(x.EntryId, entryId, StringComparison.Ordinal));
    }
  }

  /// <summary>True while any request waits.</summary>
  public bool HasPendingRunNext {
    get { lock (_runNextLock) { return _pendingRunNext.Count > 0; } }
  }

  /// <summary>Removes and returns the oldest request. Returns false when none waits.</summary>
  public bool TryTakeRunNext(out PendingRunNext request) {
    lock (_runNextLock) {
      if (_pendingRunNext.Count == 0) {
        request = null!;
        return false;
      }
      request = _pendingRunNext[0];
      _pendingRunNext.RemoveAt(0);
    }
    Changed?.Invoke();
    return true;
  }

  /// <summary>
  /// Puts back a request that a liveness hold stopped (feature 106 rule). It goes to the front, so the order stays.
  /// It adds nothing when a request for the same entry waits.
  /// </summary>
  public void PutBackRunNext(PendingRunNext request) {
    ArgumentNullException.ThrowIfNull(request);
    lock (_runNextLock) {
      if (_pendingRunNext.Exists(x => string.Equals(x.EntryId, request.EntryId, StringComparison.Ordinal))) return;
      _pendingRunNext.Insert(0, request);
    }
    Changed?.Invoke();
  }

  /// <summary>Clears the register when the run ends.</summary>
  public void ClearRunNext() {
    lock (_runNextLock) { _pendingRunNext.Clear(); }
  }

  // ── Self-reschedule ephemeral registers (feature 065) ────────────────────────────────────────
  // All four are in-memory only and discarded with the handle — on normal completion AND on
  // stop/abort (FR-010, FR-017). Unlike PendingLiveSchedules (most-recent-wins per sequence), these
  // accumulate so multiple self-reschedules of the same sequence each produce an independent firing.

  /// <summary>Whether this run cycles; lets the coordinator pick the AtQueueStart register (FR-009).</summary>
  public bool CycleExecution { get; set; }

  /// <summary>OncePerRun firings (and the non-cycling AtQueueStart fallback) drained within the current cycle.</summary>
  public ConcurrentQueue<SelfRescheduleEntry> PendingOncePerRun { get; } = new();

  /// <summary>AtQueueStart firings (cycling) drained at the top of the next cycle, before once-per-run.</summary>
  public ConcurrentQueue<SelfRescheduleEntry> PendingNextCycleStart { get; } = new();

  /// <summary>EveryStep registrations, keyed by sequence id so re-registration is idempotent (loop-safe, FR-008).</summary>
  public ConcurrentDictionary<string, SelfRescheduleEntry> EveryStepInjections { get; } =
    new(StringComparer.Ordinal);

  // ── Current-sequence tracking (feature 072) ──────────────────────────────────────────────────
  // The sequence-level "now" indicator for the live monitor. Set at the top of every firing in
  // RunOneSequenceAsync and cleared in its finally, so the monitor can read which sequence is
  // executing right now (across ALL schedule kinds) without touching scheduling behavior. A
  // concurrent monitor read is lock-free for the id (volatile) and lock-guarded for the instant.

  private volatile string? _currentSequenceId;
  private DateTimeOffset? _currentSequenceStartedAt;
  private readonly object _currentLock = new();

  /// <summary>Sequence id currently executing; <c>null</c> between firings. Safe to read concurrently.</summary>
  public string? CurrentSequenceId => _currentSequenceId;

  /// <summary>When the current firing started (local clock); <c>null</c> between firings.</summary>
  public DateTimeOffset? CurrentSequenceStartedAt {
    get { lock (_currentLock) { return _currentSequenceStartedAt; } }
  }

  /// <summary>Marks <paramref name="sequenceId"/> as the sequence executing now (set at firing start).</summary>
  public void SetCurrentSequence(string sequenceId, DateTimeOffset startedAt) {
    lock (_currentLock) { _currentSequenceStartedAt = startedAt; }
    _currentSequenceId = sequenceId;
  }

  /// <summary>Clears the current-sequence indicator (in the firing's finally).</summary>
  public void ClearCurrentSequence() {
    _currentSequenceId = null;
    lock (_currentLock) { _currentSequenceStartedAt = null; }
  }

  // ── Firing group marker (feature 239) ────────────────────────────────────────────────────────
  // The monitor uses it to show the due bookings and to leave out only the run in progress. The calls do not raise
  // Changed (that event writes the resume state), and no scheduling decision reads the value.

  private volatile QueueFiring? _firing;

  /// <summary>The firing group that the run loop handles now; null between groups.</summary>
  public QueueFiring? Firing => _firing;

  /// <summary>Sets the marker of a new firing group. The group is in the state "preparing".</summary>
  public void BeginFiring(QueueFiring firing) {
    ArgumentNullException.ThrowIfNull(firing);
    _firing = firing with { State = QueueFiringState.Preparing };
  }

  /// <summary>Records that the main sequence of the group starts. It does nothing with no marker.</summary>
  public void MarkFiringRunning() => SetFiringState(QueueFiringState.Running);

  /// <summary>Records that the main sequence of the group ended, or that the gate held it. It does nothing with no marker.</summary>
  public void CompleteFiring() => SetFiringState(QueueFiringState.Done);

  /// <summary>Removes the marker.</summary>
  public void ClearFiring() => _firing = null;

  // Only the run loop thread writes the marker, so the read and the write need no lock.
  private void SetFiringState(QueueFiringState state) {
    if (_firing is { } firing) _firing = firing with { State = state };
  }

  // ── Cycle ledger (feature 086) ───────────────────────────────────────────────────────────────

  /// <summary>
  /// This run's bounded record of completed cycles and its derived health counters (issue #180), so a
  /// cycling queue can be told apart from a stalled one without stopping it. Populated by the run loop
  /// and read by the queue endpoints; a pure observer that no scheduling decision consults.
  /// </summary>
  public QueueCycleLedger Cycles { get; } = new();

  /// <summary>
  /// The device-liveness fault episode of this run (feature 106). The gate before each firing group, the
  /// periodic watch and the health projection write to it.
  /// </summary>
  public QueueLivenessEpisode Liveness { get; } = new();

  // ── Failure policy state (feature 087) ───────────────────────────────────────────────────────
  // Run-scoped and in-memory like everything else here: a restarted service re-arms from zero.
  // Written by the policy evaluator on the run-loop thread and by the notifier's continuation on a
  // thread-pool thread; read by the health projection. All lock-guarded.

  private bool _policyTripped;
  private bool _stopRequestedByPolicy;
  private DateTimeOffset? _policyPausedAt;
  private string? _pauseReason;
  private DateTimeOffset? _lastNotificationAt;
  private bool? _lastNotificationSucceeded;
  private string? _lastNotificationError;
  private readonly object _policyLock = new();

  /// <summary>
  /// Completes when a policy pause is released; null while the run is not paused.
  /// <para>
  /// A <see cref="TaskCompletionSource"/> rather than a <see cref="SemaphoreSlim"/> deliberately:
  /// a semaphore is disposable, which would force a disposal lifetime onto this handle that the
  /// monitor's concurrent reads make genuinely awkward to get right. Nothing here needs disposing.
  /// </para>
  /// </summary>
  private TaskCompletionSource<bool>? _pauseGate;

  /// <summary>
  /// True from the moment the failure policy's threshold is crossed until a successful cycle clears
  /// it. This single flag makes both "alert once per episode" and "re-arm after a recovery" true:
  /// continued failures past the threshold find it already set and do nothing.
  /// </summary>
  public bool PolicyTripped {
    get { lock (_policyLock) { return _policyTripped; } }
  }

  /// <summary>Marks the policy as tripped for the current failure episode.</summary>
  public void MarkPolicyTripped() {
    lock (_policyLock) { _policyTripped = true; }
  }

  /// <summary>
  /// Marks the policy as tripped and returns true only when it was not tripped before, in one step
  /// (feature 106, research R-012). Thus the liveness watch and the run loop cannot both act for one
  /// failure episode.
  /// </summary>
  public bool TryMarkPolicyTripped() {
    lock (_policyLock) {
      if (_policyTripped) return false;
      _policyTripped = true;
      return true;
    }
  }

  /// <summary>Re-arms the policy after a successful cycle (or a resume).</summary>
  public void ClearPolicyTripped() {
    lock (_policyLock) { _policyTripped = false; }
  }

  /// <summary>
  /// True when the failure policy — not an operator — requested this run's cancellation. Both paths
  /// cancel the same <see cref="Cts"/>, so the terminating handler has no other way to tell them
  /// apart, and reporting a policy stop as <c>StoppedManually</c> would say a person halted
  /// production when nobody did.
  /// </summary>
  public bool StopRequestedByPolicy {
    get { lock (_policyLock) { return _stopRequestedByPolicy; } }
  }

  /// <summary>Records that the failure policy is about to cancel this run. Set BEFORE cancelling.</summary>
  public void MarkStopRequestedByPolicy() {
    lock (_policyLock) { _stopRequestedByPolicy = true; }
  }

  private bool _stopRequestedByWatchdog;
  private volatile bool _isStartingEmulator;

  /// <summary>
  /// True when the device watchdog requested the cancel of this run. It lets the terminating handler give the stop
  /// reason <c>StoppedByWatchdog</c> and not <c>StoppedManually</c>.
  /// </summary>
  public bool StopRequestedByWatchdog {
    get { lock (_policyLock) { return _stopRequestedByWatchdog; } }
  }

  /// <summary>Records that the device watchdog is about to cancel this run. Set BEFORE the cancel.</summary>
  public void MarkStopRequestedByWatchdog() {
    lock (_policyLock) { _stopRequestedByWatchdog = true; }
  }

  /// <summary>True while the run tries to start its emulator, before it binds a session.</summary>
  public bool IsStartingEmulator {
    get => _isStartingEmulator;
    set => _isStartingEmulator = value;
  }

  /// <summary>When the failure policy paused this run; null when not paused.</summary>
  public DateTimeOffset? PolicyPausedAt {
    get { lock (_policyLock) { return _policyPausedAt; } }
  }

  /// <summary>Why the run is paused; null when not paused.</summary>
  public string? PauseReason {
    get { lock (_policyLock) { return _pauseReason; } }
  }

  /// <summary>
  /// True while the run is parked by the failure policy.
  /// <para>
  /// <b>Distinct from <see cref="IsIdlePaused"/></b> (feature 073), which is a short, self-releasing
  /// hold with a known resume instant. This pause has no resume instant and is released only by an
  /// operator calling resume. The two must never be conflated in a projection.
  /// </para>
  /// </summary>
  public bool IsPolicyPaused {
    get { lock (_policyLock) { return _policyPausedAt is not null; } }
  }

  /// <summary>
  /// Parks the run: records the pause and closes the gate the loop awaits. Idempotent — pausing an
  /// already-paused run does not double-take the gate, which would make it unreleasable.
  /// </summary>
  public void EnterPolicyPause(string reason, DateTimeOffset at) {
    lock (_policyLock) {
      if (_policyPausedAt is not null) return;
      _policyPausedAt = at;
      _pauseReason = reason;
      _pauseGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    }
  }

  /// <summary>
  /// Releases a policy pause and re-arms the policy. Returns false when the run was not paused, so
  /// a caller can report <c>resumed: false</c> rather than pretending it did something.
  /// </summary>
  public bool ResumeFromPolicyPause() {
    TaskCompletionSource<bool>? gate;
    lock (_policyLock) {
      if (_policyPausedAt is null) return false;
      _policyPausedAt = null;
      _pauseReason = null;
      _policyTripped = false;
      gate = _pauseGate;
      _pauseGate = null;
    }
    // TrySet, not Set: a resume racing another resume must not throw.
    gate?.TrySetResult(true);
    return true;
  }

  /// <summary>
  /// Blocks the run loop while the run is policy-paused, releasing immediately when it is not.
  /// <para>
  /// Called at the TOP of a loop iteration, before any due-ness is evaluated. That placement is
  /// deliberate: on resume every still-due firing is simply due, so nothing needs a skip list or
  /// catch-up bookkeeping (feature 087, FR-018a).
  /// </para>
  /// </summary>
  public async Task WaitIfPausedAsync(CancellationToken ct) {
    TaskCompletionSource<bool>? gate;
    lock (_policyLock) { gate = _pauseGate; }
    if (gate is null) return;
    // WaitAsync observes a stop while paused, so a parked run is still stoppable (FR-021).
    await gate.Task.WaitAsync(ct).ConfigureAwait(false);
  }

  /// <summary>Outcome of the most recent notification attempt; null until one is made.</summary>
  public (DateTimeOffset? At, bool? Succeeded, string? Error) LastNotification {
    get { lock (_policyLock) { return (_lastNotificationAt, _lastNotificationSucceeded, _lastNotificationError); } }
  }

  /// <summary>Records a notification attempt's outcome (called from the delivery continuation).</summary>
  public void RecordNotification(DateTimeOffset at, bool succeeded, string? error) {
    lock (_policyLock) {
      _lastNotificationAt = at;
      _lastNotificationSucceeded = succeeded;
      _lastNotificationError = error;
    }
  }

  // ── Idle-pause tracking (feature 073) ────────────────────────────────────────────────────────
  // Transient run state set by the run loop while the game is backed out during an idle gap, so the
  // monitor can surface an explicit "Idle Pause" current item (with a resume time) instead of a
  // blank/hung-looking state. Never persisted; never written to the execution log. Read by the
  // monitor on a different thread than the run loop that writes it, so it is lock-guarded.

  private DateTimeOffset? _idlePausedUntil;
  private DateTimeOffset? _idlePausedAt;
  private readonly object _idleLock = new();

  /// <summary>Resume instant while the run is idle-paused; <c>null</c> when not paused. Concurrency-safe.</summary>
  public DateTimeOffset? IdlePausedUntil {
    get { lock (_idleLock) { return _idlePausedUntil; } }
  }

  /// <summary>
  /// When the current, continuous idle pause began (local clock); <c>null</c> when not paused
  /// (feature 096). Resume-time updates within the same hold do not move it.
  /// </summary>
  public DateTimeOffset? IdlePausedAt {
    get { lock (_idleLock) { return _idlePausedAt; } }
  }

  /// <summary>True while the run is in an idle pause (<see cref="IdlePausedUntil"/> is set).</summary>
  public bool IsIdlePaused {
    get { lock (_idleLock) { return _idlePausedUntil is not null; } }
  }

  /// <summary>
  /// Marks the run as idle-paused until <paramref name="resumeAt"/>. Called when the hold begins and
  /// again on each poll tick to move the resume time; <paramref name="at"/> is recorded as the pause's
  /// start only on the first call of a hold.
  /// </summary>
  public void EnterIdlePause(DateTimeOffset resumeAt, DateTimeOffset at) {
    lock (_idleLock) {
      _idlePausedUntil = resumeAt;
      _idlePausedAt ??= at;
    }
  }

  /// <summary>Clears the idle-pause indicator (when the hold ends or is cancelled).</summary>
  public void ClearIdlePause() {
    lock (_idleLock) {
      _idlePausedUntil = null;
      _idlePausedAt = null;
    }
  }

  // ── Idle close (feature 240) ─────────────────────────────────────────────────────────────────
  // The mark that tells all parts that GameBot closed the emulator for a long gap. It lives longer than one idle
  // hold, because a pause or a template change ends the hold while the emulator stays closed. The run loop writes it.
  // The liveness watch, the device watchdog, and the API read it. In memory only; a restart does not keep it.

  private readonly object _idleCloseLock = new();
  private DateTimeOffset? _idleClosedAt;
  private TimeSpan? _idleCloseGap;
  private DateTimeOffset? _nextIdleStartAt;
  private bool _idleStartAlertSent;

  /// <summary>True while GameBot keeps the emulator closed, until the emulator is ready again.</summary>
  public bool IsEmulatorIdleClosed {
    get { lock (_idleCloseLock) { return _idleClosedAt is not null; } }
  }

  /// <summary>When GameBot closed the emulator (local clock); null when no idle close is active.</summary>
  public DateTimeOffset? IdleClosedAt {
    get { lock (_idleCloseLock) { return _idleClosedAt; } }
  }

  /// <summary>The gap at the time of the close; null when no idle close is active.</summary>
  public TimeSpan? IdleCloseGap {
    get { lock (_idleCloseLock) { return _idleCloseGap; } }
  }

  /// <summary>When the next group of start tries is permitted; null before the first failed group.</summary>
  public DateTimeOffset? NextIdleStartAt {
    get { lock (_idleCloseLock) { return _nextIdleStartAt; } }
  }

  /// <summary>True after the "recovery failed" alert went out for this idle close.</summary>
  public bool IdleStartAlertSent {
    get { lock (_idleCloseLock) { return _idleStartAlertSent; } }
  }

  /// <summary>Sets the mark for a new idle close.</summary>
  /// <param name="at">The time of the close.</param>
  /// <param name="gap">The time to the next task at the close.</param>
  public void EnterIdleClose(DateTimeOffset at, TimeSpan gap) {
    lock (_idleCloseLock) {
      _idleClosedAt = at;
      _idleCloseGap = gap;
      _nextIdleStartAt = null;
      _idleStartAlertSent = false;
    }
  }

  /// <summary>Removes the mark: the emulator is ready again, the close failed, or the run ends.</summary>
  public void ClearIdleClose() {
    lock (_idleCloseLock) {
      _idleClosedAt = null;
      _idleCloseGap = null;
      _nextIdleStartAt = null;
      _idleStartAlertSent = false;
    }
  }

  /// <summary>Sets the time of the next group of start tries, after a failed group.</summary>
  /// <param name="at">The time of the next group.</param>
  public void ScheduleNextIdleStart(DateTimeOffset at) {
    lock (_idleCloseLock) { _nextIdleStartAt = at; }
  }

  /// <summary>Returns true one time for each idle close, so that the alert goes out one time.</summary>
  public bool TryClaimIdleStartAlert() {
    lock (_idleCloseLock) {
      if (_idleStartAlertSent) return false;
      _idleStartAlertSent = true;
      return true;
    }
  }

  // ── Operator pause (feature 171) ─────────────────────────────────────────────────────────────
  // The operator asks for a pause so that a template change can be applied with no sequence in flight. The
  // register is separate from the failure-policy pause (087, gated at the loop top only) and from the idle
  // pause (073, self-releasing), so neither of their behaviors changes. The run loop reaches the gate between
  // two firing groups. Run-scoped and in memory: a restart ends the run, and the pause with it (FR-007).

  private readonly object _operatorLock = new();
  private OperatorPauseState _operatorState;
  private DateTimeOffset? _operatorRequestedAt;
  private DateTimeOffset? _operatorPausedAt;
  private TaskCompletionSource<bool>? _operatorGate;
  private bool _gameBackedOut;

  /// <summary>The state of the operator pause.</summary>
  public OperatorPauseState OperatorPause {
    get { lock (_operatorLock) { return _operatorState; } }
  }

  /// <summary>True from the request until a resume, a cancel, or the end of the run.</summary>
  public bool OperatorPauseRequested => OperatorPause != OperatorPauseState.None;

  /// <summary>When the operator asked for the pause (local clock); null when none is requested.</summary>
  public DateTimeOffset? OperatorPauseRequestedAt {
    get { lock (_operatorLock) { return _operatorRequestedAt; } }
  }

  /// <summary>When the loop reached the gate (local clock); null while "pausing" and when none is requested.</summary>
  public DateTimeOffset? OperatorPausedAt {
    get { lock (_operatorLock) { return _operatorPausedAt; } }
  }

  /// <summary>
  /// Asks for a pause. Returns false when one is already requested (the first time stays), so a repeat call is safe.
  /// </summary>
  public bool RequestOperatorPause(DateTimeOffset at) {
    lock (_operatorLock) {
      if (_operatorState != OperatorPauseState.None) return false;
      _operatorState = OperatorPauseState.Pausing;
      _operatorRequestedAt = at;
      _operatorPausedAt = null;
      _operatorGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      return true;
    }
  }

  /// <summary>
  /// Ends the pause, or cancels the request while the state is "pausing". Returns false when no pause was requested,
  /// so a caller can report <c>resumed: false</c> rather than pretend that it did something.
  /// </summary>
  public bool ReleaseOperatorPause() {
    TaskCompletionSource<bool>? gate;
    lock (_operatorLock) {
      if (_operatorState == OperatorPauseState.None) return false;
      _operatorState = OperatorPauseState.None;
      _operatorRequestedAt = null;
      _operatorPausedAt = null;
      gate = _operatorGate;
      _operatorGate = null;
    }
    // TrySet, not Set: a resume that races another resume must not throw.
    gate?.TrySetResult(true);
    return true;
  }

  /// <summary>Clears the pause when the run ends, so that no waiter stays blocked (FR-007).</summary>
  public void ClearOperatorPause() => ReleaseOperatorPause();

  /// <summary>
  /// The gate of the run loop. When a pause is requested, the state becomes "paused" and the returned task completes on
  /// a resume, a cancel, or the end of the run. When no pause is requested, the task is already complete. A stop request
  /// ends the wait with a cancel, so a paused run can still be stopped.
  /// </summary>
  public Task WaitAtOperatorGateAsync(DateTimeOffset now, CancellationToken ct) {
    TaskCompletionSource<bool>? gate;
    lock (_operatorLock) {
      if (_operatorState == OperatorPauseState.None) return Task.CompletedTask;
      if (_operatorState == OperatorPauseState.Pausing) {
        _operatorState = OperatorPauseState.Paused;
        _operatorPausedAt = now;
      }
      gate = _operatorGate;
    }
    return gate is null ? Task.CompletedTask : gate.Task.WaitAsync(ct);
  }

  // ── Automatic apply of template changes (feature 217) ────────────────────────────────────────
  // A template save sets one flag. The run loop (or the auto-apply service, when the run waits) takes the flag at a
  // safe point and applies all differences. Many saves give one apply. In memory only; discarded with the handle.

  private readonly object _autoApplyLock = new();
  private bool _autoApplyRequested;
  private DateTimeOffset? _autoApplyRequestedAt;
  private AutoApplyResult? _lastAutoApply;

  /// <summary>True from a template save until the apply takes the request.</summary>
  public bool AutoApplyRequested {
    get { lock (_autoApplyLock) { return _autoApplyRequested; } }
  }

  /// <summary>Time of the first request that is not taken yet; null when no request waits.</summary>
  public DateTimeOffset? AutoApplyRequestedAt {
    get { lock (_autoApplyLock) { return _autoApplyRequestedAt; } }
  }

  /// <summary>Sets the request flag. The first time stays when the flag is already set.</summary>
  public void RequestAutoApply(DateTimeOffset at) {
    lock (_autoApplyLock) {
      if (_autoApplyRequested) return;
      _autoApplyRequested = true;
      _autoApplyRequestedAt = at;
    }
  }

  /// <summary>Reads and clears the request flag in one step. Returns false when no request waited.</summary>
  public bool TakeAutoApplyRequest() {
    lock (_autoApplyLock) {
      if (!_autoApplyRequested) return false;
      _autoApplyRequested = false;
      _autoApplyRequestedAt = null;
      return true;
    }
  }

  /// <summary>Sets the flag again after an apply that could not run (the apply lock was busy).</summary>
  public void PutBackAutoApplyRequest(DateTimeOffset at) => RequestAutoApply(at);

  /// <summary>The last automatic apply of this run; null before the first one.</summary>
  public AutoApplyResult? LastAutoApply {
    get { lock (_autoApplyLock) { return _lastAutoApply; } }
  }

  /// <summary>Keeps the result of an automatic apply.</summary>
  public void RecordAutoApply(AutoApplyResult result) {
    ArgumentNullException.ThrowIfNull(result);
    lock (_autoApplyLock) { _lastAutoApply = result; }
  }

  private int _applyActive;

  /// <summary>
  /// Takes the apply lock of the run (feature 171, FR-020). Returns false when another apply holds it. One apply
  /// runs at a time for one run.
  /// </summary>
  public bool TryEnterApply() => Interlocked.CompareExchange(ref _applyActive, 1, 0) == 0;

  /// <summary>Gives back the apply lock.</summary>
  public void ExitApply() => Interlocked.Exchange(ref _applyActive, 0);

  /// <summary>
  /// True when an idle hold (073) stopped early because of a pause request. The game stays backed out while the queue is
  /// paused. On a resume, the run loop brings the game to the front (FR-036).
  /// </summary>
  public bool GameBackedOut {
    get { lock (_operatorLock) { return _gameBackedOut; } }
  }

  /// <summary>Records that the idle hold stopped early and left the game backed out.</summary>
  public void MarkGameBackedOut() {
    lock (_operatorLock) { _gameBackedOut = true; }
  }

  /// <summary>Reads and clears <see cref="GameBackedOut"/> in one step.</summary>
  public bool TakeGameBackedOut() {
    lock (_operatorLock) {
      var was = _gameBackedOut;
      _gameBackedOut = false;
      return was;
    }
  }

  // ── Combined pause projection (feature 096, issue #199) ──────────────────────────────────────

  /// <summary>
  /// The pause the run is in right now, of either kind, for <c>health.paused</c>. The failure-policy
  /// pause wins when both are in force, because it is the one that needs an operator's resume; the
  /// idle pause is read from the same register the monitor projects as its "Idle Pause" item, so the
  /// two views cannot disagree.
  /// </summary>
  public QueuePauseSnapshot SnapshotPause() {
    lock (_policyLock) {
      if (_policyPausedAt is not null) {
        return new QueuePauseSnapshot(true, _policyPausedAt, _pauseReason, QueuePauseKinds.FailurePolicy);
      }
    }
    lock (_operatorLock) {
      if (_operatorState == OperatorPauseState.Paused) {
        return new QueuePauseSnapshot(true, _operatorPausedAt, "operator pause: waiting for resume", QueuePauseKinds.Operator);
      }
    }
    lock (_idleLock) {
      if (_idlePausedUntil is { } until) {
        var reason = string.Format(CultureInfo.InvariantCulture, "idle pause: resumes at {0:HH:mm}", until);
        return new QueuePauseSnapshot(true, _idlePausedAt, reason, QueuePauseKinds.Idle);
      }
    }
    return default;
  }

  private readonly List<SelfRescheduleEntry> _pendingTimerFirings = new();
  private readonly object _timerLock = new();

  /// <summary>
  /// Returns a copy of the pending self-reschedule Timer firings (each with <c>SequenceId</c> +
  /// <c>FireAt</c>) under the same lock that guards the list. Used by the monitor projection to show
  /// upcoming self-reschedule firings without mutating the queue (unlike <see cref="DrainDueTimerFirings"/>).
  /// </summary>
  public IReadOnlyList<SelfRescheduleEntry> SnapshotPendingTimerFirings() {
    lock (_timerLock) { return _pendingTimerFirings.ToArray(); }
  }

  /// <summary>
  /// Adds a resolved Timer firing (fires once at/after its <see cref="SelfRescheduleEntry.FireAt"/>).
  /// Most-recent-wins per sequence: any pending Timer firing already queued for the same
  /// <see cref="SelfRescheduleEntry.SequenceId"/> is replaced, so a self-rescheduling sequence never
  /// stacks duplicate future firings (feature 075). The one exception (feature 125): with
  /// <paramref name="keepEarliest"/>, a booking that has the same non-null run id as the pending booking
  /// and is not earlier than it is dropped, and the result is <see cref="TimerBookingKind.KeptPending"/>.
  /// The check and the write are one step under the lock. Mirrors <see cref="PendingLiveSchedules"/>; the
  /// other self-reschedule registers (<see cref="PendingOncePerRun"/>/<see cref="PendingNextCycleStart"/>)
  /// still accumulate, and <see cref="EveryStepInjections"/> stays idempotent per sequence.
  /// </summary>
  public TimerBookingResult AddTimerFiring(SelfRescheduleEntry entry, bool keepEarliest = false) {
    ArgumentNullException.ThrowIfNull(entry);
    TimerBookingResult result;
    lock (_timerLock) {
      // Feature 125: with keepEarliest, a booking of the same run does not replace an earlier pending
      // booking. A booking of another run, a booking with no run id, and a re-armed booking are replaced.
      if (keepEarliest && entry.RunId is not null) {
        var pending = _pendingTimerFirings.Find(x => string.Equals(x.SequenceId, entry.SequenceId, StringComparison.Ordinal));
        if (pending is not null
            && string.Equals(pending.RunId, entry.RunId, StringComparison.Ordinal)
            && entry.FireAt is { } newAt
            && pending.FireAt is { } pendingAt
            && newAt >= pendingAt) {
          return new TimerBookingResult(TimerBookingKind.KeptPending, pendingAt);
        }
      }
      var removed = _pendingTimerFirings.RemoveAll(x => string.Equals(x.SequenceId, entry.SequenceId, StringComparison.Ordinal));
      _pendingTimerFirings.Add(entry);
      result = new TimerBookingResult(removed > 0 ? TimerBookingKind.Replaced : TimerBookingKind.Added);
    }
    Changed?.Invoke();
    return result;
  }

  /// <summary>
  /// Puts back a held self-reschedule Timer firing with its original <c>FireAt</c> (feature 106, research
  /// R-011). It adds the entry only when the register has no Timer firing for that sequence, so a newer
  /// firing that the sequence booked during the hold wins. The stored entry has no run id (feature 125),
  /// so the first booking of the next run replaces it.
  /// </summary>
  public void RearmTimerFiring(SelfRescheduleEntry entry) {
    ArgumentNullException.ThrowIfNull(entry);
    lock (_timerLock) {
      if (_pendingTimerFirings.Exists(x => string.Equals(x.SequenceId, entry.SequenceId, StringComparison.Ordinal))) return;
      // Feature 125: a re-armed booking is not a booking of the new run, so it has no run id.
      _pendingTimerFirings.Add(entry with { RunId = null });
    }
    Changed?.Invoke();
  }

  /// <summary>Removes and returns the Timer firings whose <c>FireAt</c> is at or before <paramref name="now"/>.</summary>
  public IReadOnlyList<SelfRescheduleEntry> DrainDueTimerFirings(DateTimeOffset now) {
    IReadOnlyList<SelfRescheduleEntry> drained;
    lock (_timerLock) {
      if (_pendingTimerFirings.Count == 0) {
        return Array.Empty<SelfRescheduleEntry>();
      }
      var due = new List<SelfRescheduleEntry>();
      for (var i = _pendingTimerFirings.Count - 1; i >= 0; i--) {
        var entry = _pendingTimerFirings[i];
        if (entry.FireAt is { } fireAt && fireAt <= now) {
          due.Add(entry);
          _pendingTimerFirings.RemoveAt(i);
        }
      }
      if (due.Count == 0) return due;
      drained = due;
    }
    Changed?.Invoke();
    return drained;
  }

  // ── Cancel of pending bookings (feature 123) ─────────────────────────────────────────────────

  /// <summary>
  /// Id prefix of an at-queue-start entry that a liveness hold moved to the next-cycle register. These
  /// entries come from the queue template, not from a self-reschedule action. Cancel keeps them.
  /// </summary>
  public const string AtQueueStartHoldIdPrefix = "at-queue-start:";

  private readonly object _drainLock = new();
  private List<SelfRescheduleEntry>? _inFlightOncePerRun;
  private readonly HashSet<string> _cancelledInFlightIds = new(StringComparer.Ordinal);

  /// <summary>
  /// Records the once-per-run firings that the run loop copied out of <see cref="PendingOncePerRun"/>
  /// and is about to fire. A Cancel can then stop a copied firing that did not start yet.
  /// </summary>
  public void BeginOncePerRunDrain(IReadOnlyList<SelfRescheduleEntry> entries) {
    ArgumentNullException.ThrowIfNull(entries);
    lock (_drainLock) {
      _inFlightOncePerRun = new List<SelfRescheduleEntry>(entries);
      _cancelledInFlightIds.Clear();
    }
  }

  /// <summary>Ends the once-per-run drain and clears the in-flight list and the cancelled ids.</summary>
  public void EndOncePerRunDrain() {
    lock (_drainLock) {
      _inFlightOncePerRun = null;
      _cancelledInFlightIds.Clear();
    }
  }

  /// <summary>
  /// Call this before the drain fires an entry. Returns true when a Cancel marked the entry, so the
  /// loop must skip it. In all cases the entry is no longer in flight after this call, so a Cancel
  /// from the firing itself does not count the entry that is running.
  /// </summary>
  public bool TryConsumeCancelled(string entryId) {
    lock (_drainLock) {
      _inFlightOncePerRun?.RemoveAll(x => string.Equals(x.Id, entryId, StringComparison.Ordinal));
      return _cancelledInFlightIds.Remove(entryId);
    }
  }

  /// <summary>True when a Cancel marked the in-flight once-per-run booking <paramref name="id"/> (feature 239).</summary>
  public bool IsInFlightCancelled(string id) {
    lock (_drainLock) { return _cancelledInFlightIds.Contains(id); }
  }

  /// <summary>
  /// Removes all pending one-time bookings of <paramref name="sequenceId"/>: Timer, once-per-run and
  /// next-cycle-start entries. It also marks the in-flight once-per-run entries of the sequence, so the
  /// drain skips them. It keeps every-step injections, live schedules, template hold entries and the
  /// bookings of other sequences, in their old order. Returns the number of bookings removed.
  /// </summary>
  public int RemovePendingBookings(string sequenceId) {
    var removed = 0;
    lock (_timerLock) {
      removed += _pendingTimerFirings.RemoveAll(x => string.Equals(x.SequenceId, sequenceId, StringComparison.Ordinal));
    }
    removed += RemoveFromQueue(PendingOncePerRun, sequenceId);
    removed += RemoveFromQueue(PendingNextCycleStart, sequenceId);
    lock (_drainLock) {
      if (_inFlightOncePerRun is not null) {
        foreach (var entry in _inFlightOncePerRun) {
          if (string.Equals(entry.SequenceId, sequenceId, StringComparison.Ordinal)
              && _cancelledInFlightIds.Add(entry.Id)) {
            removed++;
          }
        }
      }
    }
    if (removed > 0) Changed?.Invoke();
    return removed;
  }

  private static int RemoveFromQueue(ConcurrentQueue<SelfRescheduleEntry> queue, string sequenceId) {
    var kept = new List<SelfRescheduleEntry>();
    var removed = 0;
    var count = queue.Count;
    for (var i = 0; i < count && queue.TryDequeue(out var entry); i++) {
      var isHold = entry.Id.StartsWith(AtQueueStartHoldIdPrefix, StringComparison.Ordinal);
      if (!isHold && string.Equals(entry.SequenceId, sequenceId, StringComparison.Ordinal)) {
        removed++;
      }
      else {
        kept.Add(entry);
      }
    }
    foreach (var entry in kept) queue.Enqueue(entry);
    return removed;
  }

  // ── Bookings in flight (feature 226) ─────────────────────────────────────────────────────────
  // The loop takes a booking out of its register and then fires it. A save in this time must keep the booking, so
  // that a crash before the end of the firing runs it again at resume. The loop adds the booking here after it took
  // it out, and removes it after the firing ended or after the booking went back to its register.

  private readonly List<InFlightBooking> _inFlight = new();
  private readonly object _inFlightLock = new();

  /// <summary>Records a booking that the loop took out of its register and fires now.</summary>
  public void AddInFlight(InFlightBooking booking) {
    ArgumentNullException.ThrowIfNull(booking);
    lock (_inFlightLock) { _inFlight.Add(booking); }
    Changed?.Invoke();
  }

  /// <summary>Removes a booking that ended its firing, or that went back to its register.</summary>
  public void RemoveInFlight(InFlightBooking booking) {
    ArgumentNullException.ThrowIfNull(booking);
    lock (_inFlightLock) { _inFlight.Remove(booking); }
    Changed?.Invoke();
  }

  /// <summary>Returns a copy of the bookings in flight, in the order of adding.</summary>
  public IReadOnlyList<InFlightBooking> SnapshotInFlight() {
    lock (_inFlightLock) { return _inFlight.ToArray(); }
  }

  /// <summary>True while any Timer firing is still pending (keeps a non-cycling run alive to honor it).</summary>
  public bool HasPendingTimerFirings {
    get { lock (_timerLock) { return _pendingTimerFirings.Count > 0; } }
  }

  /// <summary>
  /// True while this run holds booked work that only the scheduling loop drains: a self-reschedule
  /// Timer, next-cycle-start or once-per-run firing, or a live schedule (feature 092, #198). Lets a
  /// template with only AtQueueStart entries enter the loop when its start pass booked something.
  /// EveryStep injections are excluded — the every-step pass after each firing already runs them.
  /// </summary>
  public bool HasPendingSelfRescheduleWork =>
    HasPendingTimerFirings
    || !PendingNextCycleStart.IsEmpty
    || !PendingOncePerRun.IsEmpty
    || !PendingLiveSchedules.IsEmpty
    || HasPendingRunNext;
}

/// <summary>The register that an in-flight booking came from (feature 226).</summary>
internal enum InFlightKind {
  /// <summary>A self-reschedule Timer firing.</summary>
  Timer,

  /// <summary>A once-per-run firing.</summary>
  OncePerRun,

  /// <summary>A next-cycle-start firing.</summary>
  NextCycleStart,

  /// <summary>A live schedule.</summary>
  LiveSchedule,

  /// <summary>A run-next request.</summary>
  RunNext
}

/// <summary>
/// A booking that the run loop took out of its register and fires now (feature 226). The resume capture puts it back
/// in its register, at the first place.
/// </summary>
/// <param name="Kind">The register of the booking.</param>
/// <param name="Firing">The booking, for a Timer, once-per-run, or next-cycle-start firing.</param>
/// <param name="LiveSequenceId">The sequence of a live schedule.</param>
/// <param name="LiveFireAt">The fire time of a live schedule.</param>
/// <param name="RunNext">The request of a run-next booking.</param>
internal sealed record InFlightBooking(
  InFlightKind Kind,
  SelfRescheduleEntry? Firing = null,
  string? LiveSequenceId = null,
  DateTimeOffset? LiveFireAt = null,
  PendingRunNext? RunNext = null);

/// <summary>
/// One "run next" request (feature 184). Never persisted; it lives on the <see cref="QueueRunHandle"/> until the
/// entry fires or the run ends.
/// </summary>
/// <param name="EntryId">The stable ID of the template entry.</param>
/// <param name="SequenceId">The sequence of the entry, copied from the run plan at request time.</param>
/// <param name="Scope">The parameter scope of the entry, fixed at request time (FR-005).</param>
/// <param name="RequestedAt">The local-clock instant of the request.</param>
internal sealed record PendingRunNext(
  string EntryId,
  string SequenceId,
  GameBot.Domain.Parameters.ParameterScope Scope,
  DateTimeOffset RequestedAt);

/// <summary>
/// One ephemeral, run-scoped self-reschedule firing (feature 065). Never persisted; lives on the
/// <see cref="QueueRunHandle"/> until it fires or the run ends.
/// </summary>
internal sealed record SelfRescheduleEntry(
  string Id,
  string SequenceId,
  SelfRescheduleOption Option,
  DateTimeOffset? FireAt,
  /// <summary>
  /// The parameter scope that the queue run loop gave the run that made the booking (feature 078
  /// FR-015, feature 116). Null means the queue scope. When the scope has the key of a template entry and that
  /// entry is in the run plan when the booking fires, the booked run uses the current values of the entry
  /// (feature 196). Otherwise the booked run uses this kept scope.
  /// </summary>
  GameBot.Domain.Parameters.ParameterScope? Scope = null,
  /// <summary>
  /// The id of the sequence run that made a Timer booking (feature 125). Null for a booking with no
  /// known run, such as a re-armed booking.
  /// </summary>
  string? RunId = null,
  /// <summary>
  /// Set when smart scheduling postponed a Timer booking (feature 189). <c>FireAt</c> is then the booked time,
  /// and this member holds the requested time and the target. Null for a booking that is not postponed.
  /// </summary>
  SmartPostponement? Postponement = null);

/// <summary>Why and from when smart scheduling postponed a Timer booking (feature 189).</summary>
/// <param name="RequestedAt">The time that the <c>reschedule-self</c> step requested.</param>
/// <param name="TargetSequenceId">The sequence of the pending firing that the booking moved to.</param>
/// <param name="TargetKind">The kind of that pending firing.</param>
internal sealed record SmartPostponement(DateTimeOffset RequestedAt, string TargetSequenceId, SmartTargetKind TargetKind);

/// <summary>Kinds of result of <see cref="QueueRunHandle.AddTimerFiring"/> (feature 125).</summary>
internal enum TimerBookingKind {
  /// <summary>The sequence had no pending Timer booking. The new booking was added.</summary>
  Added,

  /// <summary>The new booking replaced the pending booking of the sequence.</summary>
  Replaced,

  /// <summary>The pending booking stayed. The new booking was dropped.</summary>
  KeptPending
}

/// <summary>Result of <see cref="QueueRunHandle.AddTimerFiring"/> (feature 125).</summary>
/// <param name="Kind">What the register did with the new booking.</param>
/// <param name="PendingFireAt">The fire time of the pending booking that stayed. Set only for <see cref="TimerBookingKind.KeptPending"/>.</param>
internal readonly record struct TimerBookingResult(TimerBookingKind Kind, DateTimeOffset? PendingFireAt = null);

/// <summary>Outcome of a queue run, used to build the terminating execution-log entry.</summary>
internal sealed record QueueRunResult(
  QueueStopReason StopReason,
  int SequencesExecuted,
  int SequencesFailed,
  int Cycles,
  string? FailureReason);
