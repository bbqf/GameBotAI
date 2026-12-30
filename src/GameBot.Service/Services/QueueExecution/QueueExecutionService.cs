using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GameBot.Domain.Parameters;
using GameBot.Domain.Queues;
using GameBot.Domain.QueueTemplates;
using GameBot.Domain.Sessions;
using GameBot.Emulator.Session;
using GameBot.Service.Services.EnsureEmulatorRunning;
using GameBot.Service.Services.EnsureGameRunning;
using GameBot.Service.Services.ExecutionLog;
using GameBot.Service.Services.Liveness;
using GameBot.Service.Services.Notifications;
using GameBot.Service.Services.SequenceExecution;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GameBot.Service.Services.QueueExecution;

/// <summary>
/// Executes queues for real: loads the linked template, connects to the bound emulator, runs the
/// template's sequences in order (optionally cycling), and writes one terminating queue-run
/// execution-log entry with the stop reason. Replaces the placeholder start/stop behavior.
///
/// Schedule types:
///   AtQueueStart — executed once at run start, in template order, before any timer evaluation and
///                 before the first OncePerRun step; counts toward executed (feature 060).
///   OncePerRun  — executed in template order as the regular "step"; defines run completion.
///   EveryStep   — executed after EVERY firing the run performs — at-start, once-per-run, timer,
///                 relative, live and self-reschedule alike — never after itself; not counted.
///                 Feature 060 originally scoped this to OncePerRun steps only, which left the
///                 entry dormant for the whole life of a long-running non-cycling queue once its
///                 once-per-run pass was done (the recovery-guard starvation bug).
///   Timer       — evaluated at each iteration boundary; either an absolute time-of-day (fires at
///                 most once per calendar day) or a relative offset / live schedule (feature 059).
///   BeforeEachRun — executed in template order immediately before each timed, live, or
///                 self-rescheduled firing, also when several firings are due in one wake-up
///                 (feature 188, #393); never before once-per-run, at-start or every-step executions;
///                 not counted (feature 095, #202).
///
/// A cycling run re-evaluates timers on every cycle. A non-cyclic run runs its once-per-run steps
/// once and then, if any relative-offset timer or live schedule is still pending, stays alive and
/// keeps re-evaluating (polling) until those fire or the run is stopped — so a "+10s" relative timer
/// on a non-cyclic queue actually becomes due instead of the run completing instantly (feature 059).
/// </summary>
internal sealed class QueueExecutionService : IQueueExecutionService {
  private readonly IQueueRepository _queues;
  private readonly IQueueRuntimeStore _runtime;
  private readonly IQueueTemplateRepository _templates;
  private readonly ISequenceExecutionService _sequenceExecution;
  private readonly ISessionManager _sessions;
  private readonly BackgroundScreenCaptureService? _captureService;
  private readonly IExecutionLogService _log;
  private readonly ILogger<QueueExecutionService> _logger;
  private readonly TimeProvider _timeProvider;
  private readonly CancellationToken _appStopping;
  private readonly IQueueRunRegistry _registry;
  // Exclusive per-emulator ownership (feature 079): claimed before the run launches, released when it
  // ends, so two queues can never drive one screen. When not injected (tests) the service owns a
  // private registry, so claims are still enforced between the queues it starts.
  private readonly IDeviceClaimRegistry _deviceClaims;
  // Foregrounds the game when an idle pause resumes (feature 073). Same handler the
  // ensure-game-running sequence step uses; reused directly here so the scheduler can bring the game
  // back without routing through a watchdog-subject sequence. Null only in tests that omit it.
  private readonly IEnsureGameRunningActionHandler? _ensureGameRunning;
  // Cold-start the queue's LDPlayer instance before binding the device session (feature 074). Reuses
  // the feature-070 ensure-emulator-running handler. Null only in tests that omit it (and when null the
  // pre-session cold-start is skipped, degrading to the pre-074 behavior).
  private readonly IEnsureEmulatorRunningActionHandler? _ensureEmulatorRunning;

  // Confirms the linked game is in front before each firing. Optional: when it is not wired the run
  // behaves exactly as it did before the guard existed.
  private readonly IGameForegroundGuard? _foregroundGuard;

  // Read per firing to pick up a sequence's own watchdog bound. Optional: without it every sequence
  // gets the default bound, as before.
  private readonly GameBot.Domain.Commands.ISequenceRepository? _sequences;

  // Daily-retry bounds (delay and attempt cap) live here; defaults apply when no config is injected.
  private readonly GameBot.Domain.Config.AppConfig _config;

  /// <summary>
  /// Acts on the queue's failure policy when a cycle completes (feature 087). Optional so the many
  /// hand-built test instances of this service keep compiling; null simply means no policy is ever
  /// evaluated, which is also the behaviour for a queue that has not configured one.
  /// </summary>
  private readonly QueueFailurePolicyEvaluator? _failurePolicy;

  /// <summary>
  /// Durable record of live runs, read at the next service start to resume opted-in queues (feature
  /// 098, #203). Optional for the same reason as <see cref="_failurePolicy"/>: null simply records
  /// nothing, which is how the service behaved before the feature existed.
  /// </summary>
  private readonly IQueueRunStateStore? _runState;

  /// <summary>
  /// Keeps the run statistics of each sequence that the queue runs (feature 105). Optional, so the
  /// test harnesses keep their constructor calls. When it is null, the queue records no statistics.
  /// </summary>
  private readonly ISequenceRunStatisticsStore? _runStatistics;

  /// <summary>
  /// Keeps the saved schedule state of each running queue for a resume after a service restart (feature 226).
  /// Optional, so the test harnesses keep their constructor calls. When it is null, the run saves nothing and
  /// a resume does the full catch-up, as before the feature.
  /// </summary>
  private readonly IQueueResumeStateStore? _resumeState;

  /// <summary>
  /// The device liveness of the run session (feature 106). Optional, so the test harnesses keep their
  /// constructor calls. When it is null, the queue has no liveness gate and no liveness watch.
  /// </summary>
  private readonly ISessionLivenessService? _liveness;

  /// <summary>
  /// Applies the template changes that a save asked for (feature 217). Optional, so the test harnesses keep their
  /// constructor calls. When it is null, the run applies no template change by itself.
  /// </summary>
  private readonly QueueAutoApplyService? _autoApply;

  /// <summary>
  /// Receives one job for each finished queue entry run (feature 120). Optional, so the test
  /// harnesses keep their constructor calls. When it is null, the queue sends no notification.
  /// </summary>
  private readonly INotificationDispatcher? _notifications;

  /// <summary>
  /// Runs the optional device recovery of a queue (feature 121). Optional, so the test harnesses keep
  /// their constructor calls. When it is null, a queue never repairs its device.
  /// </summary>
  private readonly QueueDeviceRecoveryRunner? _recoveryRunner;

  /// <summary>
  /// Closes the emulator of a queue during a long gap (feature 240). Optional, so the test harnesses keep their
  /// constructor calls. When it is null, the queue does only the usual idle pause.
  /// </summary>
  private readonly QueueIdleEmulatorCloser? _idleCloser;

  // How often a non-cyclic run re-checks pending relative/live timers while waiting for one to become
  // due. Small enough that a firing lands within roughly an iteration interval of the offset, large
  // enough to avoid a busy-wait. (feature 059)
  private static readonly TimeSpan RelativeTimerPollInterval = TimeSpan.FromMilliseconds(250);

  // Per-sequence watchdog: the queue runs one sequence at a time on a single emulator, so a single
  // sequence stuck in a step that never returns (e.g. a WaitForImage whose target never appears, or a
  // lost ADB connection that does not surface as an exception) would otherwise freeze the entire queue
  // indefinitely — starving every timer-scheduled sequence behind it. A firing that exceeds this bound
  // is cancelled and treated as a non-fatal per-sequence failure so the run continues. Generous enough
  // that any legitimate tap/wait sequence completes well within it.
  private static readonly TimeSpan SequenceWatchdogTimeout = TimeSpan.FromMilliseconds(GameBot.Domain.Commands.SequenceTimeLimits.DefaultWatchdogTimeoutMs);

  // Android KEYCODE_HOME. Sent to back the game out to the device home screen during an idle pause
  // (feature 073); HOME leaves the game running in the background, mirroring the go-to-home-screen
  // sequence step.
  private const int AndroidKeyCodeHome = 3;

  // Feature 240: the wait between two groups of start tries after a failed start (research R-006).
  private static readonly TimeSpan IdleStartRetryInterval = TimeSpan.FromMinutes(10);

  // Feature 240: the checks for the game after a start, and the longest wait for it (research R-013).
  private static readonly TimeSpan GameFrontPollInterval = TimeSpan.FromSeconds(5);
  private static readonly TimeSpan GameFrontMaxWait = TimeSpan.FromSeconds(60);

  // Feature 240: the report that ends an open fault episode with no message, while GameBot keeps the emulator closed.
  private static readonly DeviceLivenessReport ClosedEmulatorReport = new(
    DeviceLivenessStates.Unknown, null, null, null, false, null, null, false);

  // Feature 106: the ID prefix of an at-queue-start entry that a liveness hold moved to the
  // next-cycle-start register. No self-reschedule action made such an entry.
  private const string AtQueueStartHoldIdPrefix = QueueRunHandle.AtQueueStartHoldIdPrefix;

  public QueueExecutionService(
    IQueueRepository queues,
    IQueueRuntimeStore runtime,
    IQueueTemplateRepository templates,
    ISequenceExecutionService sequenceExecution,
    ISessionManager sessions,
    IExecutionLogService log,
    ILogger<QueueExecutionService> logger,
    IQueueRunRegistry registry,
    IHostApplicationLifetime? lifetime = null,
    BackgroundScreenCaptureService? captureService = null,
    TimeProvider? timeProvider = null,
    IEnsureGameRunningActionHandler? ensureGameRunning = null,
    IEnsureEmulatorRunningActionHandler? ensureEmulatorRunning = null,
    IDeviceClaimRegistry? deviceClaims = null,
    IGameForegroundGuard? foregroundGuard = null,
    GameBot.Domain.Commands.ISequenceRepository? sequences = null,
    GameBot.Domain.Config.AppConfig? config = null,
    QueueFailurePolicyEvaluator? failurePolicy = null,
    IQueueRunStateStore? runState = null,
    ISequenceRunStatisticsStore? runStatistics = null,
    ISessionLivenessService? liveness = null,
    INotificationDispatcher? notifications = null,
    QueueDeviceRecoveryRunner? recoveryRunner = null,
    QueueAutoApplyService? autoApply = null,
    IQueueResumeStateStore? resumeState = null,
    QueueIdleEmulatorCloser? idleCloser = null) {
    _idleCloser = idleCloser;
    _queues = queues;
    _runtime = runtime;
    _templates = templates;
    _sequenceExecution = sequenceExecution;
    _sessions = sessions;
    _captureService = captureService;
    _log = log;
    _logger = logger;
    _registry = registry;
    _timeProvider = timeProvider ?? TimeProvider.System;
    _appStopping = lifetime?.ApplicationStopping ?? CancellationToken.None;
    _ensureGameRunning = ensureGameRunning;
    _ensureEmulatorRunning = ensureEmulatorRunning;
    _deviceClaims = deviceClaims ?? new DeviceClaimRegistry();
    _foregroundGuard = foregroundGuard;
    _sequences = sequences;
    _config = config ?? new GameBot.Domain.Config.AppConfig();
    _failurePolicy = failurePolicy;
    _runState = runState;
    _runStatistics = runStatistics;
    _liveness = liveness;
    _notifications = notifications;
    _recoveryRunner = recoveryRunner;
    _autoApply = autoApply;
    _resumeState = resumeState;
  }

  public bool IsRunning(string queueId) => _registry.IsRunning(queueId);

  /// <summary>
  /// Decides what a cancelled run should report as its stop reason (feature 087).
  /// <para>
  /// An operator stop and a failure-policy stop both cancel the run's single
  /// <see cref="QueueRunHandle.Cts"/>, so the cancellation itself carries no attribution. The
  /// handle's marker, set by the evaluator before it cancels, is the only distinguishing signal —
  /// and the distinction matters: reporting a policy stop as <c>StoppedManually</c> would tell an
  /// operator a person halted production when nobody did.
  /// </para>
  /// </summary>
  private static QueueStopReason AttributeCancellation(QueueRunHandle handle) =>
    handle.StopRequestedByPolicy
      ? QueueStopReason.StoppedByFailurePolicy
      : handle.StopRequestedByWatchdog
        ? QueueStopReason.StoppedByWatchdog
        : QueueStopReason.StoppedManually;

  public LiveScheduleResult ScheduleRelative(string queueId, string sequenceId, TimeSpan offset) {
    if (!_registry.TryGet(queueId, out var handle))
      return new LiveScheduleResult(LiveScheduleOutcome.NotRunning, default);

    var fireAt = _timeProvider.GetLocalNow() + offset;
    // Upsert: a new schedule for the same sequence replaces a still-pending one (FR-011).
    handle.PendingLiveSchedules[sequenceId] = fireAt;
    handle.NotifyChanged();
    return new LiveScheduleResult(LiveScheduleOutcome.Scheduled, fireAt);
  }

  public RunNextResult RunNext(string queueId, string entryId) {
    // The run publishes its schedule and its queue scope when the loop starts. Before that, there is nothing to ask.
    if (!_registry.TryGet(queueId, out var handle) || handle.Schedule is not { } schedule || handle.QueueScope is not { } queueScope)
      return new RunNextResult(RunNextOutcome.NotRunning);

    var plan = schedule.Plan;
    var index = string.IsNullOrEmpty(entryId) || entryId.StartsWith(QueueRunPlan.IndexKeyPrefix, StringComparison.Ordinal)
      ? -1
      : plan.IndexOfKey(entryId);
    if (index < 0) return new RunNextResult(RunNextOutcome.EntryNotAvailable);

    var entry = plan.Entries[index];
    var now = _timeProvider.GetLocalNow();
    var state = QueueEntryStateReader.Read(handle, schedule, index, now, QueueEntryStateReader.PendingBookingSequences(handle));
    switch (state) {
      case QueueEntryState.Queued: return new RunNextResult(RunNextOutcome.AlreadyQueued, entry.SequenceId);
      case QueueEntryState.Running: return new RunNextResult(RunNextOutcome.EntryRunning, entry.SequenceId);
      case QueueEntryState.Scheduled: return new RunNextResult(RunNextOutcome.EntryScheduled, entry.SequenceId);
    }

    // The scope is fixed now, so a later live apply does not change a request that waits (FR-005).
    // The scope also has the key of the entry (feature 196, FR-011). Thus a booking that the run-next run
    // makes uses the current values of the entry when the booking fires.
    var scope = queueScope.ChildForEntry(plan.Keys[index], entry.ParameterValues);
    // The add is one step under the lock. A second caller at the same time gets "already queued".
    if (!handle.TryAddRunNext(new PendingRunNext(entryId, entry.SequenceId, scope, now)))
      return new RunNextResult(RunNextOutcome.AlreadyQueued, entry.SequenceId);

    QueueExecutionLog.RunNextQueued(_logger, queueId, entryId, entry.SequenceId, now);
    return new RunNextResult(RunNextOutcome.Queued, entry.SequenceId);
  }

  public Task<QueueStartOutcome> StartAsync(string queueId, CancellationToken ct = default) =>
    StartAsync(queueId, QueueStartMode.Manual, ct);

  public async Task<QueueStartOutcome> StartAsync(string queueId, QueueStartMode mode, CancellationToken ct = default) {
    var queue = await _queues.GetAsync(queueId).ConfigureAwait(false);
    if (queue is null) return QueueStartOutcome.NotFound;

    var cts = CancellationTokenSource.CreateLinkedTokenSource(_appStopping);
    var handle = new QueueRunHandle {
      QueueId = queueId,
      QueueName = queue.Name,
      Cts = cts,
      CycleExecution = queue.CycleExecution,
      DeviceSerial = queue.EmulatorSerial
    };
    if (!_registry.TryAdd(queueId, handle)) {
      cts.Dispose();
      return QueueStartOutcome.AlreadyRunning;
    }

    // Feature 079 (FR-008/FR-009/FR-012): one run per device. Claim before launching, so a refusal
    // leaves the queue Stopped with no run and no residue in the run registry. TryClaim is atomic, so
    // two simultaneous starts for one serial cannot both win. Released in RunAsync's finally, which
    // covers completion, manual stop, failure, cancellation and host shutdown (FR-011).
    if (!_deviceClaims.TryClaim(queue.EmulatorSerial, queueId, queue.Name)) {
      _registry.Remove(queueId, out _);
      cts.Dispose();
      return QueueStartOutcome.DeviceInUse;
    }

    // Resolve the linked template once and materialize its entries into the runtime store so the
    // entries shown by GET match what the run executes. The run reuses this same snapshot; the
    // display layer instead reads the runtime store, and auto-load on display is suppressed once
    // the queue is Running (see QueuesEndpoints.MaybeAutoLoadAsync). Without this, a queue started
    // before it was ever displayed reports zero entries despite a populated linked template.
    QueueTemplate? template;
    try {
      template = string.IsNullOrEmpty(queue.LinkedTemplateId)
        ? null
        : await _templates.GetAsync(queue.LinkedTemplateId).ConfigureAwait(false);
    }
    catch {
      // The run never launched, so RunAsync's finally will not run: undo the claim and the registry
      // entry here rather than leaking the device until the service restarts (feature 079, FR-011).
      _deviceClaims.Release(queue.EmulatorSerial, queueId);
      _registry.Remove(queueId, out _);
      cts.Dispose();
      throw;
    }
    if (template is not null) {
      // Materialize ALL entries (including disabled ones) into the runtime store: the template
      // editor renders from these runtime entries and merges each entry's schedule/enabled state
      // from the template detail BY POSITION, so disabled entries must stay present and in order
      // for the operator to see and re-enable them. Execution excludes disabled entries in RunAsync,
      // where the template is read directly (077).
      // Feature 171: each runtime entry keeps the ID of its template entry (empty for an old template, which
      // then gets a generated ID until the operator upgrades the template).
      _runtime.ReplaceEntries(queueId, template.Entries.Select(e => new QueueEntry { EntryId = e.EntryId, SequenceId = e.SequenceId }));
    }

    // Recorded before the run launches, not at shutdown, so a crash or host reboot still leaves the
    // queue recorded as Running for the next service start to resume (feature 098).
    await RecordRunningAsync(queueId).ConfigureAwait(false);

    _runtime.SetStatus(queueId, QueueExecutionStatus.Running);
    handle.RunTask = Task.Run(() => RunAsync(queue, template, handle, mode, cts.Token), CancellationToken.None);
    return QueueStartOutcome.Started;
  }

  public async Task<QueueStartOutcome> RestartForWatchdogAsync(string queueId, CancellationToken ct = default) {
    if (_registry.TryGet(queueId, out var handle)) {
      // The marker is set BEFORE the cancel, so the run reports the stop reason StoppedByWatchdog.
      handle.MarkStopRequestedByWatchdog();
      await CancelAndWaitAsync(handle).ConfigureAwait(false);
    }
    return await StartAsync(queueId, QueueStartMode.WatchdogRestart, ct).ConfigureAwait(false);
  }

  public async Task<IReadOnlyList<string>> StopAllForShutdownAsync(CancellationToken ct) {
    var handles = _registry.Snapshot();
    if (handles.Count == 0) return Array.Empty<string>();
    foreach (var handle in handles) {
      try { await handle.Cts.CancelAsync().ConfigureAwait(false); }
      catch (ObjectDisposedException) { /* the run ended and disposed its CTS */ }
    }
    var tasks = handles.Select(static async h => {
      try { await h.RunTask.ConfigureAwait(false); }
      catch { /* run faults are recorded by the run itself */ }
    }).ToArray();
    try {
      await Task.WhenAll(tasks).WaitAsync(ct).ConfigureAwait(false);
      return Array.Empty<string>();
    }
    catch (OperationCanceledException) {
      return handles.Where(h => !h.RunTask.IsCompleted).Select(h => h.QueueId).ToList();
    }
  }

  public bool IsStartingEmulator(string queueId) =>
    _registry.TryGet(queueId, out var handle) && handle.IsStartingEmulator;

  public bool IsEmulatorIdleClosed(string queueId) =>
    _registry.TryGet(queueId, out var handle) && handle.IsEmulatorIdleClosed;

  public async Task StopAsync(string queueId, CancellationToken ct = default) {
    if (!_registry.TryGet(queueId, out var handle)) return; // not running → no-op (FR-022)
    await CancelAndWaitAsync(handle).ConfigureAwait(false);
  }

  private static async Task CancelAndWaitAsync(QueueRunHandle handle) {
    try {
      await handle.Cts.CancelAsync().ConfigureAwait(false);
    }
    catch (ObjectDisposedException) {
      // run already completed and disposed its CTS; nothing to cancel
    }
    try {
      await handle.RunTask.ConfigureAwait(false);
    }
    catch {
      // run faults are recorded in the run's own finalize/logging; stop itself never throws
    }
  }

  private async Task RunAsync(ExecutionQueue queue, QueueTemplate? template, QueueRunHandle handle, QueueStartMode mode, CancellationToken ct) {
    var rootId = await _log.LogQueueStartAsync(queue.Id, queue.Name, CancellationToken.None).ConfigureAwait(false);
    handle.RootExecutionId = rootId;

    var reason = QueueStopReason.CompletedFullRun;
    string? failureReason = null;
    var executed = 0;
    var failed = 0;
    var cycles = 0;
    string? sessionId = null;
    // Feature 106: the liveness watch of this run; started after the session binds.
    CancellationTokenSource? watchCts = null;
    Task? watchTask = null;
    // Feature 226: the writer of the resume state; made after the schedule of the run exists.
    QueueResumeStateWriter? resumeWriter = null;

    try {
      // 1. Template was resolved once by StartAsync (FR-002) and reused here for the whole run.
      if (template is null) {
        reason = QueueStopReason.Failure;
        failureReason = "no template to run (the queue has no linked template, or it could not be resolved)";
      }
      else {
        // Partition entries by schedule type (FR-001) into one immutable plan, taken at run start. Once-per-run
        // and timer partitions carry each entry's position and key: the key is what the run's
        // QueueRunSchedule records consumed work under (feature 171), so the monitor can project exactly what
        // is left, and a live apply can swap the plan without a change of any timer.
        // Disabled entries (Enabled == false) are excluded once here, so every schedule partition
        // (AtQueueStart/OncePerRun/EveryStep/Timer) and the monitor projection all skip them (077).
        var plan = QueueRunPlan.Build(template.Entries, version: 0);

        // Feature 078: the outermost parameter layer is derived from the queue's own configuration, so
        // three queues that already differ by emulator serial drive one shared sequence with no extra
        // setup. Each firing layers its entry's values on top (FR-010, FR-012).
        var queueScope = ParameterScope.FromQueue(queue);
        handle.QueueScope = queueScope;
        // Feature 196: the entry layer also has the key of the entry in the run plan. A reschedule-self booking
        // keeps this scope, and the key lets the booked run find the current values of the entry (#409).
        ParameterScope EntryScope(QueueTemplateEntry entry) {
          var key = plan.KeyFor(entry);
          if (key is null) {
            return entry.ParameterValues.Count > 0
              ? queueScope.Child(ParameterScopeLayers.Entry, entry.ParameterValues, null)
              : queueScope;
          }
          return queueScope.ChildForEntry(key, entry.ParameterValues);
        }

        // Feature 196 (#409): a booked run uses the values that its template entry has in the run plan when the
        // booking fires, so an apply-template between the booking and the firing has an effect. The key comes
        // from the kept scope, and TryGetEntry follows a key rename of a template upgrade. When the entry is not in
        // the plan (the apply removed it), or the kept scope has no key, the booked run uses the kept scope.
        ParameterScope BookingScope(SelfRescheduleEntry firing) {
          if (firing.Scope?.EntryKey is { } key
              && handle.Schedule is { } current
              && current.TryGetEntry(key, out var entry, out var currentKey)) {
            return queueScope.ChildForEntry(currentKey, entry.ParameterValues);
          }
          return firing.Scope ?? queueScope;
        }

        // 1.5 Feature 074: when the queue is configured with an emulator instance identifier, bring that
        // instance up BEFORE binding the device session, so a queue can self-start from a backend-only
        // cold state (the emulator being closed would otherwise fail CreateSession below). A genuine
        // failure (recovery timeout / instance not found) fails the run here and skips session creation;
        // success or a neutral unsupported outcome proceeds exactly as today.
        var emulatorFailure = await EnsureEmulatorWithRetryAsync(queue, handle, mode, ct).ConfigureAwait(false);
        if (emulatorFailure is not null) {
          reason = QueueStopReason.Failure;
          failureReason = emulatorFailure;
        }
        else {
          // 2. Connect to the bound emulator (FR-003/FR-004).
          // Feature 201: the run keeps the recovery setting on the handle; the watch refreshes it at each check.
          handle.DeviceRecoveryReboots = queue.DeviceRecovery is { Reboots: true };
          try {
            sessionId = BindQueueSession(queue);
            handle.SessionId = sessionId;
            if (_liveness is not null) {
              watchCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
              watchTask = StartLivenessWatch(queue, handle, rootId, watchCts.Token);
            }
          }
          catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException) {
            reason = QueueStopReason.Failure;
            failureReason = $"emulator could not be reached ('{queue.EmulatorSerial}'): {ex.Message}";
          }
        }

        // 3. Run sequences in order, respecting schedule types, optionally cycling.
        if (sessionId is not null) {
          try {
            var index = 0;

            // Pre-firing session check (#217, FR-003/FR-004). The session is normally still there —
            // queue-owned sessions are exempt from the idle sweep — but if it has gone for any other
            // reason while the device is still attached, bind a fresh one on the same serial (once)
            // and carry on with it. Only a device that cannot be re-bound fails the run.
            // Feature 201: returns false when no session is bound and the queue has device recovery on. The site
            // then holds its firing, and the run stays Running. With recovery off, a failed bind ends the run.
            bool TryEnsureSessionBound() {
              // Feature 121 (R-009): a device recovery can rebind the session from the watch. The loop
              // follows the value of the handle, so the gate, the watch and the loop use one session.
              var current = handle.SessionId;
              if (current is not null && !string.Equals(current, sessionId, StringComparison.Ordinal)
                  && _sessions.GetSession(current) is not null) {
                sessionId = current;
                return true;
              }
              if (current is not null && sessionId is not null && _sessions.GetSession(sessionId) is not null) return true;
              var boundId = TryBindLostSession(queue, handle, out var bindError);
              if (boundId is not null) {
                sessionId = boundId;
                return true;
              }
              if (_liveness is not null && handle.DeviceRecoveryReboots) return false;
              throw bindError is null
                ? new QueueConnectionLostException("no session")
                : new QueueConnectionLostException(bindError.Message, bindError);
            }

            // Every-step pass: run each template EveryStep entry, then each self-reschedule EveryStep
            // injection, once. Called after EVERY firing the run performs (at-start, once-per-run,
            // time-of-day, relative, live and self-reschedule), which is what makes an EveryStep entry
            // usable as a recovery guard on a long-lived non-cycling queue: scoping it to the
            // once-per-run pass (feature 060, FR-005) left it dormant from the moment that pass ended.
            //
            // Never called from inside itself, so an EveryStep firing still cannot trigger another
            // round (FR-006 loop-safety is preserved), and these executions still do not count toward
            // `executed` (FR-015) — only toward `failed` when one fails, which stays non-fatal.
            var everyStepRanThisIteration = false;
            async Task RunEveryStepPassAsync() {
              // Feature 239: each call site marked its entry before this call, so the registers are up to date.
              handle.CompleteFiring();
              if (plan.EveryStep.Count == 0 && handle.EveryStepInjections.IsEmpty) return;
              everyStepRanThisIteration = true;

              foreach (var esEntry in plan.EveryStep) {
                ct.ThrowIfCancellationRequested();
                if (!TryEnsureSessionBound()) return;
                var esOk = await RunOneSequenceAsync(esEntry.SequenceId, rootId, ++index, sessionId!, queue.Id, EntryScope(esEntry), ct).ConfigureAwait(false);
                handle.Schedule?.MarkEntryRan(esEntry);
                if (!esOk) failed++;
                handle.Cycles.RecordEntry(esEntry.SequenceId, esOk);
              }

              // Self-reschedule EveryStep injections (feature 065, FR-008). Snapshot first so a
              // firing's own re-registration cannot grow the pass (loop-safe).
              foreach (var injection in handle.EveryStepInjections.Values.ToList()) {
                ct.ThrowIfCancellationRequested();
                if (!TryEnsureSessionBound()) return;
                var injOk = await RunOneSequenceAsync(injection.SequenceId, rootId, ++index, sessionId!, queue.Id, BookingScope(injection), ct, injection.Id).ConfigureAwait(false);
                if (!injOk) failed++;
                handle.Cycles.RecordEntry(injection.SequenceId, injOk);
              }
            }

            // Before-each-run pass (feature 095, #202): the mirror of the every-step pass. The pass runs
            // immediately before each timed, live, or self-rescheduled firing. It also runs before each
            // firing when several firings are due in one wake-up (feature 188, #393). Accounting matches
            // the every-step pass: not counted toward `executed`, a failure counts toward `failed` and is
            // non-fatal, and the triggering firing still runs.
            // It never runs the every-step pass or itself, so it cannot loop.
            async Task RunBeforeEachRunPassAsync() {
              if (plan.BeforeEachRun.Count == 0) return;

              foreach (var berEntry in plan.BeforeEachRun) {
                ct.ThrowIfCancellationRequested();
                if (!TryEnsureSessionBound()) return;
                var berOk = await RunOneSequenceAsync(berEntry.SequenceId, rootId, ++index, sessionId!, queue.Id, EntryScope(berEntry), ct).ConfigureAwait(false);
                handle.Schedule?.MarkEntryRan(berEntry);
                if (!berOk) failed++;
                handle.Cycles.RecordEntry(berEntry.SequenceId, berOk);
              }
            }

            // Feature 106 (FR-016, research R-011): the liveness gate acts one time for each firing
            // group. After the first hold of a loop iteration (`held`), each other due firing of the
            // iteration is held in hold-only mode with the same report: no new evaluation, no run.
            var held = false;
            DeviceLivenessReport? holdReport = null;
            // Feature 171: a live apply swapped the plan while the loop waited at the operator gate. The rest of the
            // iteration runs no firing group (each one returns null, as for a held firing, and marks nothing). The
            // end of the iteration then skips the cycle completion and the next iteration reads the new plan. The
            // once-per-run entries that ran in this cycle do not run again (research R-004).
            var replanRequested = false;

            bool PlanChangedSinceIterationStart() {
              var current = handle.Schedule?.Plan;
              if (current is null || current.Version == plan.Version) return false;
              replanRequested = true;
              return true;
            }
            // A held template once-per-run pass continues later with the first entry that did not run.
            var oncePerRunPassHeld = false;

            // True when the gate holds the firing group of `sequenceId`.
            async Task<bool> HoldIfNotLiveAsync(string sequenceId) {
              // Feature 240 (research R-005): each firing group passes here, so this is where the closed emulator starts.
              // A held firing stays due, and the run writes no execution log entry for it.
              if (handle.IsEmulatorIdleClosed) {
                if (!await TryReopenEmulatorAsync(queue, handle, ct).ConfigureAwait(false)) {
                  held = true;
                  holdReport = NoSessionReport;
                  return true;
                }
                sessionId = handle.SessionId;
              }
              if (_liveness is null) return false;
              // Feature 201: with no bound session (a recovery reboot removed it, and the bind fails), the gate
              // holds the firing with the hard reason transport_not_ready. The run stays Running and tries a
              // bind again before the next firing.
              if (!TryEnsureSessionBound()) {
                var now = _timeProvider.GetLocalNow();
                handle.Liveness.Observe(NoSessionReport, now);
                await TryGateOnLivenessAsync(queue, handle, rootId, null, sequenceId, NoSessionReport, () => ++index).ConfigureAwait(false);
                held = true;
                holdReport = NoSessionReport;
                return true;
              }
              var hold = await TryGateOnLivenessAsync(queue, handle, rootId, handle.SessionId ?? sessionId, sequenceId, held ? holdReport : null, () => ++index).ConfigureAwait(false);
              if (hold is null) return false;
              held = true;
              holdReport = hold;
              return true;
            }

            // Operator pause gate (feature 171). Called between two firing groups and at the top of each loop
            // iteration, never inside a group: the main sequence and its helper sequences always finish together.
            // With no pause requested it returns at once. With a request, the state becomes "paused" and the loop
            // waits here until a resume. A stop request ends the wait with a cancel. After a resume, a game that an
            // idle hold left backed out is brought to the front before the loop goes on (FR-036).
            async Task WaitAtOperatorGateAsync() {
              // Feature 217: a waiting template change applies here, before the pause wait, so that a pause that the
              // operator asked for finds the run already up to date. No firing group is in flight at this point.
              if (_autoApply is not null) await _autoApply.TryApplyAtGateAsync(handle, ct).ConfigureAwait(false);
              var wait = handle.WaitAtOperatorGateAsync(_timeProvider.GetLocalNow(), ct);
              if (wait.IsCompleted) {
                await wait.ConfigureAwait(false);
                return;
              }
              QueueExecutionLog.OperatorPaused(_logger, queue.Id);
              await wait.ConfigureAwait(false);
              QueueExecutionLog.OperatorResumed(_logger, queue.Id);
              if (handle.TakeGameBackedOut() && sessionId is not null) {
                await ForegroundGameAsync(sessionId, handle, ct).ConfigureAwait(false);
              }
            }

            // One firing group without its every-step pass: the gate, the before-each-run pass (for
            // the kinds that have one) and the main sequence. Returns null when the gate held it; the
            // site then keeps the firing due and does not run its every-step pass.
            async Task<bool?> FireGroupAsync(QueueFiring firing, GameBot.Domain.Parameters.ParameterScope scope, bool beforeEachRun, string? originActionId = null) {
              // Feature 239: the marker tells the monitor which run the loop handles.
              handle.BeginFiring(firing);
              var sequenceId = firing.SequenceId;
              await WaitAtOperatorGateAsync().ConfigureAwait(false);
              if (PlanChangedSinceIterationStart()) {
                handle.CompleteFiring();
                return null;
              }
              if (await HoldIfNotLiveAsync(sequenceId).ConfigureAwait(false)) {
                handle.CompleteFiring();
                return null;
              }
              if (beforeEachRun) await RunBeforeEachRunPassAsync().ConfigureAwait(false);
              ct.ThrowIfCancellationRequested();
              if (!TryEnsureSessionBound()) {
                held = true;
                holdReport ??= NoSessionReport;
                handle.CompleteFiring();
                return null;
              }
              handle.MarkFiringRunning();
              return await RunOneSequenceAsync(sequenceId, rootId, ++index, sessionId!, queue.Id, scope, ct, originActionId).ConfigureAwait(false);
            }

            // Run-next drain (feature 184). It fires the requests of the register in order. The loop calls it at the
            // live-schedule step and after each firing group of the once-per-run pass, so an entry runs right after the
            // running sequence (FR-004). The pause gate comes first, so a request stays queued while the queue is paused.
            // A held request goes back to the front and the drain stops (feature 106 rule).
            async Task DrainRunNextAsync(QueueLoopStep step) {
              while (true) {
                await WaitAtOperatorGateAsync().ConfigureAwait(false);
                if (!handle.TryTakeRunNext(out var request)) return;
                QueueExecutionLog.RunNextFiring(_logger, queue.Id, request.EntryId, request.SequenceId);
                var runNextFlight = new InFlightBooking(InFlightKind.RunNext, RunNext: request);
                handle.AddInFlight(runNextFlight);
                var runNextResult = await FireGroupAsync(new QueueFiring(step, request.SequenceId, Booking: runNextFlight), request.Scope, beforeEachRun: true).ConfigureAwait(false);
                handle.RemoveInFlight(runNextFlight);
                if (runNextResult is not { } runNextOk) {
                  handle.PutBackRunNext(request);
                  return;
                }
                executed++;
                if (!runNextOk) failed++;
                handle.Cycles.RecordEntry(request.SequenceId, runNextOk);
                await RunEveryStepPassAsync().ConfigureAwait(false);
              }
            }

            // Feature 226 (FR-007b): a manual start does not read the saved state. It deletes the old file first, so a crash
            // before the first save of this run cannot restore the state of an older run. A watchdog restart reads the saved
            // state as a resume does (feature 237), so it keeps the file.
            if (!ReadsSavedState(mode) && _resumeState is not null) {
              await DeleteResumeStateAsync(queue.Id).ConfigureAwait(false);
            }

            // (0) At-queue-start pre-pass (feature 060, FR-003/FR-004/FR-007/FR-014/FR-015).
            // Run every at-queue-start entry once, in template order, BEFORE any timer evaluation
            // and before the first OncePerRun step. Runs once per run (outside the do/while, so it
            // never repeats on a cycling queue). Each firing COUNTS toward `executed`; a failure is
            // non-fatal (recorded in `failed`, run continues), consistent with OncePerRun handling.
            // The schedule of the run does not exist yet, so the entries that ran are marked after it is made (feature 184).
            var atStartRan = new List<QueueTemplateEntry>();
            for (var startPos = 0; startPos < plan.AtQueueStart.Count; startPos++) {
              var startEntry = plan.AtQueueStart[startPos];
              ct.ThrowIfCancellationRequested();
              var startOk = await FireGroupAsync(new QueueFiring(QueueLoopStep.AtQueueStart, startEntry.SequenceId, plan.KeyFor(startEntry)), EntryScope(startEntry), beforeEachRun: false).ConfigureAwait(false);
              if (startOk is null) {
                // Feature 106: this pass runs one time and has no register. The held entry and the
                // at-start entries after it move to the next-cycle-start register, in template order,
                // so the run enters the loop (also for an AtQueueStart-only template) and runs them
                // after a recovery.
                await MoveHeldAtStartEntriesAsync(startPos).ConfigureAwait(false);
                break;
              }
              executed++;
              if (startOk == false) failed++;
              atStartRan.Add(startEntry);
              await RunEveryStepPassAsync().ConfigureAwait(false);
            }

            handle.ClearFiring();

            async Task MoveHeldAtStartEntriesAsync(int fromPos) {
              for (var pos = fromPos; pos < plan.AtQueueStart.Count; pos++) {
                var entry = plan.AtQueueStart[pos];
                if (pos > fromPos) await HoldIfNotLiveAsync(entry.SequenceId).ConfigureAwait(false);
                handle.PendingNextCycleStart.Enqueue(new SelfRescheduleEntry(
                  AtQueueStartHoldIdPrefix + plan.IndexOf(entry).ToString(System.Globalization.CultureInfo.InvariantCulture),
                  entry.SequenceId,
                  GameBot.Domain.Commands.SelfReschedule.SelfRescheduleOption.AtQueueStart,
                  null,
                  EntryScope(entry)));
              }
            }

            // Per-run scheduling state (FR-003/FR-012, feature 059 FR-005): the relative-offset anchor
            // plus every "already consumed" register — time-of-day timers fired today, relative timers
            // fired this run, once-per-run steps completed this cycle, and whether the once-per-run
            // pass has run at all (a non-cyclic run does it once; later loop iterations exist only to
            // wait for pending relative/live timers and must not re-run those steps). Lives outside the
            // do-while so it survives cycles, and is published on the handle so the monitor projects the
            // run's real remaining plan rather than an idealized one (feature 072/073 fix).
            // Feature 226: a resume reads the saved state first. The run anchor of the relative-offset timers is the saved
            // value, so a timer that fired before the restart does not fire again (FR-007c).
            var (savedState, resumeProblem) = ReadsSavedState(mode) && _resumeState is not null
              ? await LoadResumeStateAsync(queue.Id, template.Id).ConfigureAwait(false)
              : (null, null);
            var runStartedAt = savedState?.RunStartedAt ?? _timeProvider.GetLocalNow();
            handle.RunStartedAt = runStartedAt;
            var schedule = new QueueRunSchedule(plan, runStartedAt, queue.CycleExecution);
            handle.Schedule = schedule;
            foreach (var ranAtStart in atStartRan) schedule.MarkEntryRan(ranAtStart);
            if (_resumeState is not null) {
              if (ReadsSavedState(mode)) {
                if (savedState is not null) RestoreFromSavedState(queue, savedState, schedule, handle, EntryScope, queueScope, mode);
                else await ApplyResumeFallbackAsync(queue, resumeProblem ?? "missing", schedule, mode).ConfigureAwait(false);
                // A pass that was in progress goes on with the entries that are not done (research of feature 226, plan step 6).
                oncePerRunPassHeld = schedule.IsPartialOncePerRunPass();
              }
#pragma warning disable CA2000 // FinishResumeStateAsync disposes the writer in the finally block of this method.
              resumeWriter = CreateResumeWriter(queue, template.Id, schedule, handle);
#pragma warning restore CA2000
            }

            // True while a relative-offset timer (template) or a live schedule is still pending and
            // could yet fire — keeps a non-cyclic run alive until its scheduled firings land.
            bool HasPendingRelativeOrLive() {
              if (schedule.HasUnfiredRelativeTimers) return true;
              if (!handle.PendingLiveSchedules.IsEmpty) return true;
              // A waiting run-next request (feature 184) keeps the run alive until it fires.
              if (handle.HasPendingRunNext) return true;
              // An armed daily retry is pending work too: without this the run could break out of the
              // loop between a failed firing and its retry, silently losing the retry it just armed.
              if (schedule.HasPendingDailyRetries) return true;
              // feature 065: a self-reschedule Timer firing not yet due keeps a non-cyclic run alive
              // until it lands (or the run is stopped), exactly like a relative/live schedule.
              return handle.HasPendingTimerFirings;
            }

            // The loop also runs when the at-queue-start pass booked work only the loop drains
            // (self-reschedule / live schedules): otherwise an AtQueueStart-only template would take the
            // empty-template branch and silently drop those bookings (feature 092, #198).
            if (plan.HasLoopWork || handle.HasPendingSelfRescheduleWork) {
              do {
                ct.ThrowIfCancellationRequested();
                // Failure-policy pause gate (feature 087): hold here while the run is parked. This
                // sits BEFORE every due-ness evaluation below, which is what makes resume free —
                // a firing that came due during the pause is simply still due (FR-018a).
                await handle.WaitIfPausedAsync(ct).ConfigureAwait(false);
                // Operator pause gate (feature 171): also here, so that an iteration with no firing waits too.
                await WaitAtOperatorGateAsync().ConfigureAwait(false);
                // Feature 171: each iteration works on the newest plan. A swap only happens while the loop waits at
                // the gate, so this read is the one point where the loop takes it.
                plan = schedule.Plan;
                replanRequested = false;
                everyStepRanThisIteration = false;
                held = false;
                holdReport = null;

                // Cycle ledger (feature 086): open the cycle this iteration will fill. Idempotent, so
                // a non-cyclic run's trailing timer-poll iterations reuse the cycle they never
                // complete — and it is therefore never published.
                handle.Cycles.EnsureOpen(_timeProvider.GetLocalNow());
                // Feature 226: write the resume state when a change is not written yet.
                if (resumeWriter is not null) await resumeWriter.SaveNowAsync().ConfigureAwait(false);
                // Every sequence firing advances `index`, so an unchanged value at the end of the
                // iteration means nothing ran (feature 093, #200).
                var indexAtIterationStart = index;

                // (a0) Self-reschedule AtQueueStart firings (feature 065, FR-009): entries queued
                // during the previous cycle fire at the top of the next cycle, before timers and the
                // once-per-run pass. Count toward executed; a failed firing is non-fatal.
                while (handle.PendingNextCycleStart.TryDequeue(out var nextCycleEntry)) {
                  // An at-start entry that a liveness hold moved here came from no self-reschedule action.
                  var originActionId = nextCycleEntry.Id.StartsWith(AtQueueStartHoldIdPrefix, StringComparison.Ordinal) ? null : nextCycleEntry.Id;
                  var nextFlight = new InFlightBooking(InFlightKind.NextCycleStart, nextCycleEntry);
                  handle.AddInFlight(nextFlight);
                  var nextOk = await FireGroupAsync(new QueueFiring(QueueLoopStep.NextCycleStart, nextCycleEntry.SequenceId, Booking: nextFlight), BookingScope(nextCycleEntry), beforeEachRun: true, originActionId).ConfigureAwait(false);
                  handle.RemoveInFlight(nextFlight);
                  if (nextOk is null) {
                    // Feature 106: hold the rest of the register too, then put all back in order and
                    // stop the drain, so that no entry fires again in the same drain.
                    var rest = new List<SelfRescheduleEntry>();
                    while (handle.PendingNextCycleStart.TryDequeue(out var more)) rest.Add(more);
                    foreach (var more in rest) await HoldIfNotLiveAsync(more.SequenceId).ConfigureAwait(false);
                    handle.PendingNextCycleStart.Enqueue(nextCycleEntry);
                    foreach (var more in rest) handle.PendingNextCycleStart.Enqueue(more);
                    handle.NotifyChanged();
                    break;
                  }
                  executed++;
                  if (nextOk == false) failed++;
                  // An at-start entry that a hold moved here has now run (feature 184).
                  if (originActionId is null
                      && int.TryParse(nextCycleEntry.Id.AsSpan(AtQueueStartHoldIdPrefix.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var heldAtStartIndex)
                      && heldAtStartIndex >= 0 && heldAtStartIndex < plan.Entries.Count) {
                    schedule.MarkEntryRan(plan.Entries[heldAtStartIndex]);
                  }
                  handle.Cycles.RecordEntry(nextCycleEntry.SequenceId, nextOk.Value);
                  await RunEveryStepPassAsync().ConfigureAwait(false);
                }

                // (a) Evaluate timer entries at iteration boundary (FR-011/FR-012/FR-016).
                foreach (var (timerEntry, timerIndex) in plan.Timers) {
                  if (timerEntry.TimerTimeOfDay is null) continue;

                  var localNow = _timeProvider.GetLocalNow();
                  var today = DateOnly.FromDateTime(localNow.DateTime);
                  var now = TimeOnly.FromDateTime(localNow.DateTime);
                  if (now >= timerEntry.TimerTimeOfDay.Value && !schedule.TimeOfDayFiredOn(timerIndex, today)) {
                    var timerResult = await FireGroupAsync(new QueueFiring(QueueLoopStep.TimeOfDay, timerEntry.SequenceId, plan.Keys[timerIndex]), EntryScope(timerEntry), beforeEachRun: true).ConfigureAwait(false);
                    // Feature 106: a held timer is not marked fired and arms no retry, so it stays due.
                    if (timerResult is not { } timerOk) continue;
                    if (!timerOk) failed++;
                    // Timer executions do not count toward `executed` (SC-002 analogue for timers)
                    schedule.MarkTimeOfDayFired(timerIndex, today);
                    ArmOrClearDailyRetry(schedule, timerIndex, timerEntry.SequenceId, timerOk, attempt: 0, localNow);
                    await RunEveryStepPassAsync().ConfigureAwait(false);
                  }
                }

                // (a1b) Re-fire time-of-day entries whose sequence failed (bounded by
                // QueueDailyRetryMaxAttempts). A daily slot fires once per calendar day, so without
                // this one flaky firing silently costs the whole day's task.
                foreach (var (retryIndex, attempt) in schedule.DueDailyRetries(_timeProvider.GetLocalNow())) {
                  var retryEntry = schedule.Entries[retryIndex];
                  handle.BeginFiring(new QueueFiring(QueueLoopStep.DailyRetry, retryEntry.SequenceId, plan.Keys[retryIndex]));
                  await WaitAtOperatorGateAsync().ConfigureAwait(false);
                  if (PlanChangedSinceIterationStart()) {
                    handle.CompleteFiring();
                    continue;
                  }
                  // Feature 106: a held retry stays armed with the same attempt number.
                  if (await HoldIfNotLiveAsync(retryEntry.SequenceId).ConfigureAwait(false)) {
                    handle.CompleteFiring();
                    continue;
                  }
                  await RunBeforeEachRunPassAsync().ConfigureAwait(false);
                  ct.ThrowIfCancellationRequested();
                  if (!TryEnsureSessionBound()) {
                    handle.CompleteFiring();
                    continue;
                  }
                  handle.MarkFiringRunning();
                  QueueExecutionLog.DailyRetryFiring(_logger, retryEntry.SequenceId, attempt);
                  var retryOk = await RunOneSequenceAsync(retryEntry.SequenceId, rootId, ++index, sessionId!, queue.Id, EntryScope(retryEntry), ct).ConfigureAwait(false);
                  if (!retryOk) failed++;
                  ArmOrClearDailyRetry(schedule, retryIndex, retryEntry.SequenceId, retryOk, attempt, _timeProvider.GetLocalNow());
                  await RunEveryStepPassAsync().ConfigureAwait(false);
                }

                // (a2) Evaluate relative-offset timers at the iteration boundary (feature 059).
                // Fire once per run when elapsed-since-run-start >= offset (FR-005). Relative firings
                // COUNT toward `executed` (FR-016a), unlike time-of-day timers. A failed firing is
                // non-fatal: recorded in `failed`, run continues (FR-016).
                var elapsedSinceStart = _timeProvider.GetLocalNow() - runStartedAt;
                foreach (var (relEntry, relIndex) in plan.Timers) {
                  if (relEntry.TimerRelativeOffset is not { } relOffset) continue;
                  if (schedule.RelativeFired(relIndex)) continue;
                  if (elapsedSinceStart < relOffset) continue;

                  var relResult = await FireGroupAsync(new QueueFiring(QueueLoopStep.Relative, relEntry.SequenceId, plan.Keys[relIndex]), EntryScope(relEntry), beforeEachRun: true).ConfigureAwait(false);
                  // Feature 106: a held relative timer is not marked fired, so it stays due.
                  if (relResult is not { } relOk) continue;
                  executed++;
                  if (!relOk) failed++;
                  schedule.MarkRelativeFired(relIndex);
                  await RunEveryStepPassAsync().ConfigureAwait(false);
                }

                // (a3) Evaluate live relative schedules at the iteration boundary (feature 059).
                // Snapshot the entries that are now due (fireAt <= now), fire each once, then remove
                // it (fires once, FR-009). Live firings COUNT toward `executed` (FR-016a); a failed
                // firing is non-fatal (FR-016). May target any library sequence (FR-013).
                var liveNow = _timeProvider.GetLocalNow();
                foreach (var due in handle.PendingLiveSchedules
                           .Where(kv => kv.Value <= liveNow)
                           .Select(kv => kv.Key)
                           .ToList()) {
                  if (!handle.PendingLiveSchedules.TryRemove(due, out var liveDueAt)) continue;
                  var liveFlight = new InFlightBooking(InFlightKind.LiveSchedule, LiveSequenceId: due, LiveFireAt: liveDueAt);
                  handle.AddInFlight(liveFlight);
                  var liveResult = await FireGroupAsync(new QueueFiring(QueueLoopStep.LiveSchedule, due, Booking: liveFlight), queueScope, beforeEachRun: true).ConfigureAwait(false);
                  handle.RemoveInFlight(liveFlight);
                  if (liveResult is not { } liveOk) {
                    // Feature 106: put the held schedule back with its original due time. A newer
                    // schedule that the API wrote during the hold wins (TryAdd does nothing).
                    handle.PendingLiveSchedules.TryAdd(due, liveDueAt);
                    handle.NotifyChanged();
                    continue;
                  }
                  executed++;
                  if (!liveOk) failed++;
                  handle.Cycles.RecordEntry(due, liveOk);
                  await RunEveryStepPassAsync().ConfigureAwait(false);
                }

                // (a3b) Run-next requests (feature 184): fire each once, right after the sequence that ran last.
                await DrainRunNextAsync(QueueLoopStep.RunNext).ConfigureAwait(false);

                // (a4) Self-reschedule Timer firings (feature 065, FR-005/FR-006): fire those whose
                // resolved instant is at/before now, once each, then remove. Count toward executed; a
                // failed firing is non-fatal. Entries never due before the run ends are discarded with
                // the handle and never fail the run (FR-015).
                var dueTimerFirings = handle.DrainDueTimerFirings(_timeProvider.GetLocalNow());
                var dueTimerFlights = dueTimerFirings.Select(f => new InFlightBooking(InFlightKind.Timer, f)).ToList();
                foreach (var flight in dueTimerFlights) handle.AddInFlight(flight);
                for (var timerPos = 0; timerPos < dueTimerFirings.Count; timerPos++) {
                  var timerFiring = dueTimerFirings[timerPos];
                  var srTimerResult = await FireGroupAsync(new QueueFiring(QueueLoopStep.SelfTimer, timerFiring.SequenceId, Booking: dueTimerFlights[timerPos]), BookingScope(timerFiring), beforeEachRun: true, timerFiring.Id).ConfigureAwait(false);
                  handle.RemoveInFlight(dueTimerFlights[timerPos]);
                  if (srTimerResult is not { } srTimerOk) {
                    // Feature 106: put the held firing back with its original FireAt, so the chain
                    // keeps its cadence after a recovery.
                    handle.RearmTimerFiring(timerFiring);
                    continue;
                  }
                  executed++;
                  if (!srTimerOk) failed++;
                  handle.Cycles.RecordEntry(timerFiring.SequenceId, srTimerOk);
                  await RunEveryStepPassAsync().ConfigureAwait(false);
                }

                // (b) OncePerRun steps, each followed by all EveryStep sequences (FR-006/FR-007/FR-016).
                // A cycling run executes these every cycle; a non-cyclic run executes them once, so the
                // relative/live timer-wait passes below never re-run the once-per-run steps. A cycling
                // iteration where neither this pass nor any firing above runs a sequence is not a cycle
                // and is not counted (feature 093, #200) — it waits below instead.
                var cycleHasWork = plan.OncePerRun.Count > 0 || plan.EveryStep.Count > 0
                  || !handle.PendingOncePerRun.IsEmpty || index != indexAtIterationStart;
                if (queue.CycleExecution ? cycleHasWork : !schedule.OncePerRunPassDone) {
                  // Feature 106: a pass after a held pass continues the same cycle, so the entries
                  // that ran do not run again.
                  if (!oncePerRunPassHeld) schedule.BeginCycle();
                  if (plan.OncePerRun.Count > 0) {
                    foreach (var (entry, entryIndex) in plan.OncePerRun) {
                      if (oncePerRunPassHeld && schedule.OncePerRunCompletedThisCycle(entryIndex)) continue;
                      ct.ThrowIfCancellationRequested();
                      handle.Cycles.SetCurrentEntryIndex(entryIndex);
                      var result = await FireGroupAsync(new QueueFiring(QueueLoopStep.OncePerRun, entry.SequenceId, plan.Keys[entryIndex]), EntryScope(entry), beforeEachRun: false).ConfigureAwait(false);
                      if (result is not { } ok) {
                        // Held: no mark, so the entry runs after a recovery.
                        handle.Cycles.ClearCurrentEntryIndex();
                        continue;
                      }
                      executed++;
                      if (!ok) failed++;
                      handle.Cycles.RecordEntry(entry.SequenceId, ok);
                      schedule.MarkOncePerRunCompleted(entryIndex);

                      // Run every-step sequences after each OncePerRun step (FR-006).
                      await RunEveryStepPassAsync().ConfigureAwait(false);
                      handle.Cycles.ClearCurrentEntryIndex();
                      // Feature 184: a run-next request fires right after this sequence, not after the whole pass.
                      await DrainRunNextAsync(QueueLoopStep.RunNextInPass).ConfigureAwait(false);
                    }
                  }
                  else if (plan.EveryStep.Count > 0 && !everyStepRanThisIteration && !held) {
                    // FR-009: no OncePerRun entries — EveryStep still runs at least once per cycle,
                    // unless a firing earlier in this iteration already triggered a pass.
                    // Feature 106: this standalone pass is a firing group too; its main sequence is
                    // the first every-step sequence. After a hold earlier in the iteration, the held
                    // firing owns this pass, so the pass gets no gate entry of its own.
                    if (!await HoldIfNotLiveAsync(plan.EveryStep[0].SequenceId).ConfigureAwait(false)) {
                      await RunEveryStepPassAsync().ConfigureAwait(false);
                    }
                  }

                  // OncePerRun self-reschedule firings (feature 065, FR-007), and the non-cycling
                  // AtQueueStart fallback: drain a snapshot of those queued this cycle and fire each
                  // before the cycle ends. Count toward executed; failures are non-fatal. Snapshotting
                  // bounds a single drain so an always-true self-reschedule cannot spin within one cycle
                  // (further generations fire next cycle / are abandoned at run end — FR-015).
                  var oncePerRunReschedules = new List<SelfRescheduleEntry>();
                  while (handle.PendingOncePerRun.TryDequeue(out var oprEntry)) oncePerRunReschedules.Add(oprEntry);
                  var heldReschedules = new List<SelfRescheduleEntry>();
                  var oprFlights = oncePerRunReschedules.Select(f => new InFlightBooking(InFlightKind.OncePerRun, f)).ToList();
                  foreach (var flight in oprFlights) handle.AddInFlight(flight);
                  // Feature 123: a Cancel step can remove a booking that is in this copy. The handle
                  // marks it, and the loop skips it (no firing, no count, no hold).
                  handle.BeginOncePerRunDrain(oncePerRunReschedules);
                  try {
                    for (var oprPos = 0; oprPos < oncePerRunReschedules.Count; oprPos++) {
                      var oprFiring = oncePerRunReschedules[oprPos];
                      if (handle.TryConsumeCancelled(oprFiring.Id)) {
                        handle.RemoveInFlight(oprFlights[oprPos]);
                        continue;
                      }
                      var oprResult = await FireGroupAsync(new QueueFiring(QueueLoopStep.OncePerRunBooking, oprFiring.SequenceId, Booking: oprFlights[oprPos]), BookingScope(oprFiring), beforeEachRun: true, oprFiring.Id).ConfigureAwait(false);
                      handle.RemoveInFlight(oprFlights[oprPos]);
                      if (oprResult is not { } oprOk) {
                        heldReschedules.Add(oprFiring);
                        continue;
                      }
                      executed++;
                      if (!oprOk) failed++;
                      handle.Cycles.RecordEntry(oprFiring.SequenceId, oprOk);
                      await RunEveryStepPassAsync().ConfigureAwait(false);
                    }
                  }
                  finally {
                    handle.EndOncePerRunDrain();
                  }
                  // Feature 106: held once-per-run firings stay queued.
                  foreach (var heldFiring in heldReschedules) handle.PendingOncePerRun.Enqueue(heldFiring);
                  if (heldReschedules.Count > 0) handle.NotifyChanged();

                  // Feature 106: a held iteration does not complete the cycle.
                  oncePerRunPassHeld = held || replanRequested;
                  if (!held && !replanRequested) {
                    schedule.MarkOncePerRunPassDone();
                    cycles++;
                    // Publish the cycle exactly when the engine counts one (feature 086).
                    handle.Cycles.CompleteOpen(_timeProvider.GetLocalNow());
                    // Act on the queue's failure policy, if it has one (feature 087). Never throws,
                    // never awaits delivery, and returns immediately when no policy is configured.
                    _failurePolicy?.OnCycleCompleted(queue, handle);
                  }
                }

                // Feature 239: the iteration ended, so no firing group is in progress.
                handle.ClearFiring();

                // Feature 171: the plan changed during this iteration. Read it at once, with no wait. The cycle is not
                // complete, and the entries that ran stay marked as done.
                if (replanRequested && !held) continue;

                // Feature 106 (research R-011): a held iteration does not end the run (also with
                // cycleExecution: false) and does no idle pause. It waits QueueCheckIntervalMs and then
                // checks the device again. The held firings stay due.
                if (held) {
                  await Task.Delay(HeldIterationWait(), _timeProvider, ct).ConfigureAwait(false);
                  continue;
                }

                // A cycling run that ran something loops immediately (existing behavior). One that ran
                // nothing falls through to the wait below instead of spinning empty cycles as fast as
                // the host allows, and never ends on its own (feature 093, #200). A non-cyclic run
                // breaks once its once-per-run steps are done UNLESS a relative-offset timer or live
                // schedule is still pending — in which case it stays alive, polling, until those fire or
                // it is stopped. Without this a non-cyclic run would finish instantly and a "+10s"
                // relative timer (or live schedule) would never become due (feature 059 fix).
                if (queue.CycleExecution) {
                  if (index != indexAtIterationStart) continue;
                  handle.Cycles.DiscardOpenIfEmpty();
                }
                else if (!HasPendingRelativeOrLive()) {
                  break;
                }

                // Feature 226: the state is written before the long wait.
                if (resumeWriter is not null) await resumeWriter.SaveNowAsync().ConfigureAwait(false);

                // Idle-pause (feature 073): when the queue opts in and the gap to the next firing
                // exceeds the configured idle-detection threshold, back the game out to the home
                // screen for the gap and foreground it when the firing is due — instead of a bare
                // poll delay. Watchdog-exempt and log-silent because it runs inline here, never via
                // RunOneSequenceAsync. Otherwise fall back to the existing one-tick poll delay.
                var pollNow = _timeProvider.GetLocalNow();
                var nextDue = schedule.ComputeNextDue(handle, pollNow);
                var thresholdSeconds = Math.Max(1, queue.IdleThresholdSeconds);
                // Feature 240: while GameBot keeps the emulator closed, the run waits with no new close. There is no
                // session, so the idle threshold and the session checks of the usual pause do not apply.
                if (handle.IsEmulatorIdleClosed
                    && !handle.OperatorPauseRequested
                    && !handle.AutoApplyRequested
                    && nextDue is { } closedDueAt
                    && closedDueAt > pollNow) {
                  await IdleCloseHoldAsync(closedDueAt, handle, now => schedule.ComputeNextDue(handle, now), ct).ConfigureAwait(false);
                }
                // A pause request skips the idle hold (feature 171): the loop goes to the gate at once.
                else if (queue.PauseWhenIdle
                    && !handle.OperatorPauseRequested
                    && !handle.AutoApplyRequested
                    && nextDue is { } dueAt
                    && dueAt - pollNow > TimeSpan.FromSeconds(thresholdSeconds)) {
                  // Feature 201: with no bound session there is no game to back out. Wait one check interval.
                  if (!TryEnsureSessionBound()) {
                    await Task.Delay(HeldIterationWait(), _timeProvider, ct).ConfigureAwait(false);
                    continue;
                  }
                  // Feature 240: a long gap closes the emulator. Else, or when the close fails, the usual idle pause.
                  if (await TryCloseForIdleAsync(queue, handle, handle.SessionId ?? sessionId, dueAt, dueAt - pollNow, ct).ConfigureAwait(false)) {
                    sessionId = null;
                    await IdleCloseHoldAsync(dueAt, handle, now => schedule.ComputeNextDue(handle, now), ct).ConfigureAwait(false);
                  }
                  else {
                    await IdlePauseHoldAsync(dueAt, handle.SessionId ?? sessionId!, handle, now => schedule.ComputeNextDue(handle, now), ct).ConfigureAwait(false);
                  }
                }
                else {
                  await Task.Delay(RelativeTimerPollInterval, ct).ConfigureAwait(false);
                }
              } while (true);
            }
            else {
              // Empty template: a full pass with no work; never busy-loop when cycling (FR-017).
              cycles = 1;
              // Still a completed cycle (feature 086), so an idle-but-alive queue stays
              // distinguishable from a stalled one.
              handle.Cycles.RecordEmptyCycle(_timeProvider.GetLocalNow());
            }
            reason = QueueStopReason.CompletedFullRun;
          }
          catch (QueueConnectionLostException) {
            reason = QueueStopReason.Failure;
            failureReason = $"emulator connection lost mid-run ('{queue.EmulatorSerial}')";
          }
          catch (OperationCanceledException) {
            // An operator stop and a failure-policy stop cancel the same token, so the marker on
            // the handle is the only thing that tells them apart (feature 087, FR-017).
            reason = AttributeCancellation(handle);
          }
        }
      }
    }
    catch (OperationCanceledException) {
      reason = AttributeCancellation(handle);
    }
    catch (Exception ex) {
      reason = QueueStopReason.Failure;
      failureReason = ex.Message;
      QueueExecutionLog.RunFaulted(_logger, queue.Id, ex);
    }
    finally {
      // Feature 171 (FR-007): the pause belongs to the run. It clears when the run ends for any reason, so no
      // waiter stays blocked and no queue stays "paused" for a run that is not active.
      handle.ClearOperatorPause();
      // Feature 184 (FR-007): a run-next request belongs to the run. It ends with the run.
      handle.ClearRunNext();
      // Feature 106: stop the liveness watch before the session stops.
      await StopLivenessWatchAsync(watchCts, watchTask).ConfigureAwait(false);
      watchCts?.Dispose();
      // Always disconnect the session (FR-020/FR-023). A device recovery can have rebound the session.
      // Feature 240: the start after an idle close binds a session that the local value does not have yet when a stop
      // comes just after the bind. Thus the session of the handle comes first.
      var openSessionId = handle.SessionId ?? sessionId;
      if (openSessionId is not null) StopQueueSession(queue, openSessionId);
      // Feature 240: the idle close belongs to the run.
      handle.ClearIdleClose();
      handle.ClearIdlePause();

      var result = new QueueRunResult(reason, executed, failed, cycles, failureReason);
      var finalStatus = reason == QueueStopReason.Failure ? "failure" : "success";
      try {
        // The newest segment, not the one this run opened: a long run may have rotated since, and the
        // earlier segments were already closed out by the rotation itself.
        var finalizeRootId = handle.RootExecutionId ?? rootId;
        await _log.LogQueueFinalizeAsync(finalizeRootId, queue.Id, queue.Name, finalStatus, BuildSummary(queue.Name, result), ct: CancellationToken.None, runId: rootId).ConfigureAwait(false);
      }
      catch (Exception ex) { QueueExecutionLog.FinalizeFailed(_logger, queue.Id, ex); }

      _runtime.SetStatus(queue.Id, QueueExecutionStatus.Stopped);
      await FinishResumeStateAsync(queue.Id, resumeWriter, reason).ConfigureAwait(false);
      await ForgetRunningUnlessShuttingDownAsync(queue.Id).ConfigureAwait(false);
      _registry.Remove(queue.Id, out _);
      // Feature 079 (FR-011): the device becomes claimable again however this run ended — completed,
      // stopped, failed, cancelled, or torn down by host shutdown.
      _deviceClaims.Release(queue.EmulatorSerial, queue.Id);
      handle.Cts.Dispose();
    }
  }

  /// <summary>
  /// The liveness gate of one firing group (feature 106, FR-016, research R-011). It evaluates the
  /// data-only liveness report of the run session and gives it to the fault episode. It holds the firing
  /// only for the state <c>not_live</c> with a hard reason (<see cref="DeviceLivenessReasons.Hard"/>).
  /// <para>
  /// In hold-only mode (<paramref name="holdOnlyReport"/> is set) it does not evaluate again: it uses the
  /// report of the first hold of the loop iteration.
  /// </para>
  /// <para>
  /// On a hold, it adds one held firing to the episode. Only the first held firing of each sequence in
  /// the episode writes one failed sequence entry and one failure run in the statistics. The gate does
  /// not wait; the run loop does.
  /// </para>
  /// </summary>
  /// <returns>The report of the hold, or null when the firing group must run.</returns>
  private async Task<DeviceLivenessReport?> TryGateOnLivenessAsync(
      ExecutionQueue queue,
      QueueRunHandle handle,
      string rootId,
      string? sessionId,
      string sequenceId,
      DeviceLivenessReport? holdOnlyReport,
      Func<int> nextIndex) {
    if (_liveness is null) return null;
    var report = holdOnlyReport;
    if (report is null) {
      var session = sessionId is null ? null : _sessions.GetSession(sessionId);
      if (session is null) return null;
      report = _liveness.Evaluate(session);
      handle.Liveness.Observe(report, _timeProvider.GetLocalNow());
      // no_change_after_input, live and unknown: the firing runs. Its inputs can clear the fault.
      if (!report.IsHardNotLive) return null;
    }

    if (handle.Liveness.RecordGatedFiring(sequenceId)) {
      await RecordHeldFiringAsync(queue, handle, rootId, sequenceId, report, nextIndex()).ConfigureAwait(false);
    }
    return report;
  }

  /// <summary>
  /// Writes the one failed sequence entry and the one statistics failure of a held firing (feature 106).
  /// The entry goes under the current root segment. Never throws.
  /// </summary>
  private async Task RecordHeldFiringAsync(ExecutionQueue queue, QueueRunHandle handle, string rootId, string sequenceId, DeviceLivenessReport report, int sequenceIndex) {
    var reason = report.Reason ?? DeviceLivenessStates.NotLive;
    var now = _timeProvider.GetLocalNow();
    QueueLivenessLog.FiringHeld(_logger, queue.Id, sequenceId, reason);
    try {
      var root = handle.RootExecutionId ?? rootId;
      var context = new ExecutionLogContext {
        ParentExecutionId = root,
        RootExecutionId = root,
        Depth = 1,
        SequenceIndex = sequenceIndex,
        OriginatingQueueId = queue.Id,
        OriginatingQueueName = queue.Name
      };
      var name = await ResolveSequenceNameAsync(sequenceId).ConfigureAwait(false);
      await _log.LogSequenceExecutionAsync(sequenceId, name, "failure", $"device_not_live: {reason}", context, ct: CancellationToken.None).ConfigureAwait(false);
    }
    catch (Exception ex) {
      QueueLivenessLog.GateRecordFailed(_logger, queue.Id, sequenceId, ex);
    }
    await RecordRunAsync(queue.Id, sequenceId, now, SequenceRunStatus.Failure).ConfigureAwait(false);
  }

  /// <summary>The display name of a sequence, or its ID when the name cannot be read.</summary>
  private async Task<string> ResolveSequenceNameAsync(string sequenceId) {
    if (_sequences is null) return sequenceId;
    try {
      var sequence = await _sequences.GetAsync(sequenceId).ConfigureAwait(false);
      return sequence?.Name ?? sequenceId;
    }
    catch (Exception) {
      return sequenceId;
    }
  }

  /// <summary>The wait of the run loop after a held iteration: <c>QueueCheckIntervalMs</c> (feature 106).</summary>
  private TimeSpan HeldIterationWait() =>
    TimeSpan.FromMilliseconds(Math.Max(1, _liveness?.Options.QueueCheckIntervalMs ?? 1000));

  /// <summary>
  /// Starts the liveness watch of the run (feature 106), or returns null when the service has no
  /// liveness service.
  /// </summary>
  private Task? StartLivenessWatch(ExecutionQueue queue, QueueRunHandle handle, string rootId, CancellationToken ct) {
    if (_liveness is null) return null;
    var watch = new QueueLivenessWatch(queue, handle, rootId, _sessions, _liveness, _log, _failurePolicy, _timeProvider, _logger,
      _notifications, _recoveryRunner, RebindSessionAsync, _ => _queues.GetAsync(queue.Id)!,
      (q, h) => TryBindForWatch(q, h));
    return Task.Run(() => watch.RunAsync(ct), CancellationToken.None);
  }

  /// <summary>
  /// Makes a new session for the queue after a device recovery (feature 121, research R-009). It stops
  /// the capture loop and the old session, binds a new session on the same serial, and sets
  /// <c>handle.SessionId</c>. The run loop follows <c>handle.SessionId</c> before its next firing. The held
  /// firings stay in the state of the run loop. Throws when the device cannot be bound.
  /// <para>
  /// Feature 201: it sets <c>handle.SessionId</c> to null before the bind. Thus a bind that throws leaves
  /// "no session", not the ID of a removed session. It holds <see cref="QueueRunHandle.SessionBindLock"/>.
  /// </para>
  /// </summary>
  internal Task RebindSessionAsync(ExecutionQueue queue, QueueRunHandle handle) {
    ArgumentNullException.ThrowIfNull(queue);
    ArgumentNullException.ThrowIfNull(handle);
    lock (handle.SessionBindLock) {
      var oldId = handle.SessionId;
      if (oldId is not null) {
        try { _captureService?.StopCapture(oldId); }
        catch (Exception ex) { QueueExecutionLog.DisconnectFailed(_logger, queue.Id, ex); }
        try { _sessions.StopSession(oldId); }
        catch (Exception ex) { QueueExecutionLog.DisconnectFailed(_logger, queue.Id, ex); }
      }
      handle.SessionId = null;
      var newId = BindQueueSession(queue);
      handle.SessionId = newId;
      handle.LostSessionWarned = false;
      QueueExecutionLog.SessionRebound(_logger, queue.Id, queue.EmulatorSerial, oldId ?? string.Empty, newId);
    }
    return Task.CompletedTask;
  }

  /// <summary>
  /// The liveness report of a run with no bound session (feature 201, research R-004): <c>not_live</c> with
  /// the hard reason <c>transport_not_ready</c>. The gate holds the firings with it, and the watch observes it.
  /// </summary>
  internal static readonly DeviceLivenessReport NoSessionReport = new(
    DeviceLivenessStates.NotLive, DeviceLivenessReasons.TransportNotReady, null, null, true, null, null, false);

  /// <summary>
  /// The one place that binds a session again for a lost session (feature 201, research R-003). The run loop
  /// and the liveness watch call it. It holds <see cref="QueueRunHandle.SessionBindLock"/>, so two callers
  /// never bind two sessions (FR-011).
  /// </summary>
  /// <returns>
  /// The ID of the bound session. That is the current session when it exists, or a new session. Null when a
  /// recovery attempt runs (the runner owns the rebind then) or when the bind fails. A failed bind sets
  /// <c>handle.SessionId</c> to null.
  /// </returns>
  /// <param name="error">The exception of a failed bind, else null.</param>
  internal string? TryBindLostSession(ExecutionQueue queue, QueueRunHandle handle, out Exception? error) {
    ArgumentNullException.ThrowIfNull(queue);
    ArgumentNullException.ThrowIfNull(handle);
    error = null;
    lock (handle.SessionBindLock) {
      var current = handle.SessionId;
      if (current is not null && _sessions.GetSession(current) is not null) return current;
      if (handle.Liveness.Snapshot().RecoveryRunning) return null;
      if (current is not null) {
        try { _captureService?.StopCapture(current); }
        catch (Exception ex) { QueueExecutionLog.DisconnectFailed(_logger, queue.Id, ex); }
      }
      try {
        var newId = BindQueueSession(queue);
        handle.SessionId = newId;
        handle.LostSessionWarned = false;
        QueueExecutionLog.SessionRebound(_logger, queue.Id, queue.EmulatorSerial, current ?? string.Empty, newId);
        return newId;
      }
      catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException) {
        error = ex;
        handle.SessionId = null;
        if (!handle.LostSessionWarned) {
          handle.LostSessionWarned = true;
          QueueExecutionLog.LostSessionBindFailed(_logger, queue.Id, queue.EmulatorSerial, ex.Message);
        }
        else {
          QueueExecutionLog.LostSessionBindFailedAgain(_logger, queue.Id, queue.EmulatorSerial, ex.Message);
        }
        return null;
      }
    }
  }

  // Feature 240: the watch must not bind a session for an emulator that GameBot closed. The check and the bind are
  // one step under the lock, because the close removes the session under the same lock.
  private string? TryBindForWatch(ExecutionQueue queue, QueueRunHandle handle) {
    lock (handle.SessionBindLock) {
      return handle.IsEmulatorIdleClosed ? null : TryBindLostSession(queue, handle, out _);
    }
  }

  /// <summary>Stops the capture and the session with <paramref name="sessionId"/>. Never throws.</summary>
  private void StopQueueSession(ExecutionQueue queue, string sessionId) {
    try { _captureService?.StopCapture(sessionId); }
    catch (Exception ex) { QueueExecutionLog.DisconnectFailed(_logger, queue.Id, ex); }
    try { _sessions.StopSession(sessionId); }
    catch (Exception ex) { QueueExecutionLog.DisconnectFailed(_logger, queue.Id, ex); }
  }

  /// <summary>Stops the liveness watch and waits for it. Never throws.</summary>
  private static async Task StopLivenessWatchAsync(CancellationTokenSource? watchCts, Task? watchTask) {
    if (watchCts is null) return;
    try {
      await watchCts.CancelAsync().ConfigureAwait(false);
      if (watchTask is not null) await watchTask.ConfigureAwait(false);
    }
    catch (Exception) {
      // The watch logs its own faults; its end must never change the end of the run.
    }
  }

  /// <summary>
  /// Binds a new emulator session for <paramref name="queue"/> on its serial, marks it as owned by the
  /// queue so the idle-timeout sweep never retires it (#217), and starts background capture for it.
  /// Used at run start and for a re-bind before a firing.
  /// </summary>
  /// <returns>The new session's id.</returns>
  /// <exception cref="InvalidOperationException">No ADB devices, or session capacity reached.</exception>
  /// <exception cref="KeyNotFoundException">The queue's serial is not listed by ADB.</exception>
  private string BindQueueSession(ExecutionQueue queue) {
    var session = _sessions.CreateSession($"queue:{queue.Id}", queue.EmulatorSerial);
    session.OwnerQueueId = queue.Id;
    if (_captureService is not null && !string.IsNullOrWhiteSpace(session.DeviceSerial)) {
      _captureService.StartCapture(session.Id, session.DeviceSerial);
    }
    return session.Id;
  }

  /// <summary>
  /// Records the queue as Running for the resume pass of the next service start (feature 098). A store
  /// failure is logged and swallowed: resume is a convenience on top of the start, never a reason for
  /// the start itself to fail.
  /// </summary>
  private async Task RecordRunningAsync(string queueId) {
    if (_runState is null) return;
    try {
      await _runState.MarkRunningAsync(queueId).ConfigureAwait(false);
    }
    catch (Exception ex) {
      QueueExecutionLog.RunStateRecordFailed(_logger, queueId, ex);
    }
  }

  /// <summary>
  /// Reads the saved resume state (feature 226). Gives the state when the file is usable and has the template of the
  /// run. Otherwise gives the problem and logs event 7312. Never throws.
  /// </summary>
  private async Task<(QueueResumeState? State, string? Problem)> LoadResumeStateAsync(string queueId, string templateId) {
    try {
      var loaded = await _resumeState!.LoadAsync(queueId, CancellationToken.None).ConfigureAwait(false);
      if (loaded.State is { } state && !string.Equals(state.TemplateId, templateId, StringComparison.Ordinal)) {
        return (null, "template");
      }
      return (loaded.State, loaded.Problem);
    }
    catch (Exception) {
      return (null, "damaged");
    }
  }

  /// <summary>Puts the saved state into the schedule and the handle, and logs what happened (events 7310, 7311, 7316).</summary>
  private void RestoreFromSavedState(
      ExecutionQueue queue,
      QueueResumeState state,
      QueueRunSchedule schedule,
      QueueRunHandle handle,
      Func<QueueTemplateEntry, ParameterScope> entryScope,
      ParameterScope queueScope,
      QueueStartMode mode) {
    var result = QueueResumeStateMapper.Restore(state, schedule, handle, entryScope, queueScope);
    var modeText = mode.ToString();
    var restoredCount = result.RestoredEntryKeys.Count;
    QueueExecutionLog.ResumeFromState(_logger, queue.Id, modeText, state.SavedAt, restoredCount, result.RestoredBookings);
    foreach (var item in result.Dropped) QueueExecutionLog.ResumeItemDropped(_logger, queue.Id, modeText, item.Item, item.Id, item.Reason);
    LogSkippedEntries(queue.Id, schedule, result.RestoredEntryKeys, "saved state", mode);
  }

  /// <summary>
  /// The fallback of a resume (feature 226): the saved state is not usable, so the run records decide which work is
  /// done. When the run records cannot be read, the run does the full catch-up.
  /// </summary>
  private async Task ApplyResumeFallbackAsync(ExecutionQueue queue, string problem, QueueRunSchedule schedule, QueueStartMode mode) {
    var modeText = mode.ToString();
    QueueExecutionLog.ResumeStateNotUsable(_logger, queue.Id, modeText, problem);
    if (_runStatistics is null) return;
    IReadOnlyDictionary<string, SequenceRunStatistics> stats;
    try {
      stats = await _runStatistics.GetForQueueAsync(queue.Id, CancellationToken.None).ConfigureAwait(false);
    }
    catch (Exception ex) {
      QueueExecutionLog.ResumeRunRecordsUnreadable(_logger, queue.Id, modeText, ex);
      return;
    }
    var window = TimeSpan.FromMinutes(Math.Clamp(_config.QueueResumeFallbackWindowMinutes, 0, GameBot.Domain.Config.AppConfig.MaxQueueResumeFallbackWindowMinutes));
    var result = ResumeFallbackPlanner.Apply(schedule, stats, _timeProvider.GetLocalNow(), window, queue.CycleExecution);
    QueueExecutionLog.ResumeFallbackMarked(_logger, queue.Id, modeText, result.Marked.Count);
    LogSkippedEntries(queue.Id, schedule, result.Marked.Select(m => m.Key).ToList(), "run record", mode);
  }

  /// <summary>
  /// Logs one line (event 7311) for each entry that a resume skips, with its next due time (feature 226, FR-008). A
  /// time-of-day entry that fired today, a relative-offset entry that fired, and a once-per-run entry that is done
  /// are skipped entries.
  /// </summary>
  private void LogSkippedEntries(string queueId, QueueRunSchedule schedule, IReadOnlyList<string> keys, string reason, QueueStartMode mode) {
    var plan = schedule.Plan;
    var now = _timeProvider.GetLocalNow();
    var modeText = mode.ToString();
    foreach (var key in keys) {
      var index = plan.IndexOfKey(key);
      if (index < 0) continue;
      var entry = plan.Entries[index];
      var today = DateOnly.FromDateTime(now.DateTime);
      var nextDue = "none";
      if (entry.ScheduleType == ScheduleType.Timer && entry.TimerTimeOfDay is { } tod && schedule.TimeOfDayFiredOn(index, today)) {
        nextDue = schedule.NextTimeOfDayDue(index, tod, now).ToString("u", System.Globalization.CultureInfo.InvariantCulture);
      }
      else if (!IsDoneRelativeOrOncePerRun(schedule, entry, index)) {
        continue;
      }
      QueueExecutionLog.ResumeEntryDone(_logger, queueId, modeText, key, entry.SequenceId, reason, nextDue);
    }
  }

  /// <summary>Makes the writer of the run, connects it to the change signals, and asks for the first save (feature 226).</summary>
  private QueueResumeStateWriter CreateResumeWriter(ExecutionQueue queue, string templateId, QueueRunSchedule schedule, QueueRunHandle handle) {
    var writer = new QueueResumeStateWriter(
      _resumeState!,
      () => QueueResumeStateMapper.Capture(queue.Id, templateId, schedule, handle, _timeProvider.GetLocalNow()),
      ex => QueueExecutionLog.ResumeStateSaveFailed(_logger, queue.Id, ex));
    schedule.Changed += writer.RequestSave;
    handle.Changed += writer.RequestSave;
    writer.RequestSave();
    return writer;
  }

  // A relative-offset entry that fired, and a once-per-run entry that is done, have no next due time in this run.
  private static bool IsDoneRelativeOrOncePerRun(QueueRunSchedule schedule, QueueTemplateEntry entry, int index) =>
    (entry.ScheduleType == ScheduleType.Timer && entry.TimerRelativeOffset is not null && schedule.RelativeFired(index))
    || (entry.ScheduleType == ScheduleType.OncePerRun && schedule.OncePerRunCompletedThisCycle(index));

  /// <summary>Deletes the resume state file. A store failure is logged and swallowed (event 7315).</summary>
  private async Task DeleteResumeStateAsync(string queueId) {
    try {
      await _resumeState!.DeleteAsync(queueId, CancellationToken.None).ConfigureAwait(false);
    }
    catch (Exception ex) {
      QueueExecutionLog.ResumeStateSaveFailed(_logger, queueId, ex);
    }
  }

  /// <summary>Tells if a start mode reads the saved resume state (feature 237): a resume and a watchdog restart do.</summary>
  private static bool ReadsSavedState(QueueStartMode mode) => mode is QueueStartMode.Resume or QueueStartMode.WatchdogRestart;

  /// <summary>
  /// The end of the resume state of a run (feature 226). When the host stops or the watchdog stops the run, the writer saves one last time and the
  /// file stays for the next start. When the host does not stop, the run is over for good, so the file is deleted.
  /// Never throws.
  /// </summary>
  private async Task FinishResumeStateAsync(string queueId, QueueResumeStateWriter? writer, QueueStopReason reason) {
    if (_resumeState is null) return;
    // Feature 237: a watchdog stop keeps the file too, because the restart reads it.
    var stopping = _appStopping.IsCancellationRequested || reason == QueueStopReason.StoppedByWatchdog;
    try {
      if (writer is not null) {
        await writer.FinishAsync(saveLast: stopping).ConfigureAwait(false);
        writer.Dispose();
      }
      if (!stopping) await _resumeState.DeleteAsync(queueId, CancellationToken.None).ConfigureAwait(false);
    }
    catch (Exception ex) {
      QueueExecutionLog.ResumeStateSaveFailed(_logger, queueId, ex);
    }
  }

  /// <summary>
  /// Forgets the queue's Running record when its run ends (feature 098) — unless the host is shutting
  /// down, which is the one ending a restart should undo. An operator stop, a completed run, a run-level
  /// failure and a failure-policy stop all end while the host keeps running, so none of them is resumed.
  /// Host shutdown cancels the run through the same linked token, which is why the host's own stopping
  /// token, not the stop reason, makes the call. Never throws, like the rest of the run's teardown.
  /// </summary>
  private async Task ForgetRunningUnlessShuttingDownAsync(string queueId) {
    if (_runState is null || _appStopping.IsCancellationRequested) return;
    try {
      await _runState.ClearAsync(queueId).ConfigureAwait(false);
    }
    catch (Exception ex) {
      QueueExecutionLog.RunStateClearFailed(_logger, queueId, ex);
    }
  }

  /// <summary>
  /// Feature 074: pre-session emulator cold-start. Returns <c>null</c> when no emulator work is needed
  /// (no instance identifier configured, or no handler injected) or when the instance ends up healthy
  /// (already-healthy / started / restarted) or the host cannot drive the emulator (neutral
  /// unsupported). Returns an actionable failure reason string ONLY when the instance genuinely could
  /// not be brought up (recovery timeout / instance not found) — in which case the caller must not
  /// create the session and fails the run. Runs before <see cref="ISessionManager.CreateSession"/> so a
  /// closed emulator no longer fails session creation.
  /// </summary>
  private async Task<EmulatorStartResult> EnsureEmulatorBeforeSessionAsync(ExecutionQueue queue, CancellationToken ct) {
    if (_ensureEmulatorRunning is null) return default;
    if (string.IsNullOrWhiteSpace(queue.EmulatorInstanceName) && queue.EmulatorInstanceIndex is null) return default;

    var args = new GameBot.Domain.Actions.EnsureEmulatorRunningArgs {
      InstanceName = string.IsNullOrWhiteSpace(queue.EmulatorInstanceName) ? null : queue.EmulatorInstanceName,
      InstanceIndex = queue.EmulatorInstanceIndex,
      AdbSerial = queue.EmulatorSerial
    };
    var target = queue.EmulatorInstanceName ?? $"#{queue.EmulatorInstanceIndex}";
    var result = await _ensureEmulatorRunning.ExecuteAsync(args, ct).ConfigureAwait(false);
    if (result.IsSuccess || result.IsUnsupported) {
      QueueExecutionLog.PreSessionEmulatorEnsured(_logger, queue.Id, target, result.ReasonCode);
      return default;
    }
    QueueExecutionLog.PreSessionEmulatorFailed(_logger, queue.Id, target, result.ReasonCode);
    return new EmulatorStartResult($"emulator instance ('{target}') could not be started: {result.ReasonCode}", result.ReasonCode);
  }

  /// <summary>
  /// The result of one emulator start step. <c>Failure</c> is null on success or on a neutral result.
  /// <c>ReasonCode</c> is the code of the step when it failed.
  /// </summary>
  private readonly record struct EmulatorStartResult(string? Failure, string? ReasonCode);

  private const string InstanceNotFoundReasonCode = "instance_not_found";

  /// <summary>
  /// Runs the emulator start step of the run (issue #474). It marks the handle while the step runs, so the device
  /// watchdog does not restart a run that does the recovery already. A run in a mode other than
  /// <see cref="QueueStartMode.WatchdogRestart"/> makes one attempt. A watchdog restart tries again after a failure,
  /// up to the configured maximum, and sends the "recovery failed" alert when all attempts fail.
  /// Returns the failure text, or null on success.
  /// </summary>
  private async Task<string?> EnsureEmulatorWithRetryAsync(ExecutionQueue queue, QueueRunHandle handle, QueueStartMode mode, CancellationToken ct) {
    handle.IsStartingEmulator = true;
    try {
      if (mode != QueueStartMode.WatchdogRestart) {
        return (await EnsureEmulatorBeforeSessionAsync(queue, ct).ConfigureAwait(false)).Failure;
      }
      return await EnsureEmulatorForWatchdogAsync(queue, handle, ct).ConfigureAwait(false);
    }
    finally {
      handle.IsStartingEmulator = false;
    }
  }

  private async Task<string?> EnsureEmulatorForWatchdogAsync(ExecutionQueue queue, QueueRunHandle handle, CancellationToken ct) {
    var target = InstanceLabel(queue);
    var (failure, attempts) = await RunEmulatorStartGroupAsync(
      () => TryEmulatorStartAsync(target, queue, ct),
      (attempt, max, text) => QueueExecutionLog.WatchdogStartAttemptFailed(_logger, queue.Id, attempt, max, text),
      (delayMs, next, max) => QueueExecutionLog.WatchdogStartRetryWait(_logger, queue.Id, delayMs, next, max),
      ct).ConfigureAwait(false);
    if (failure is null) return null;

    QueueExecutionLog.WatchdogStartGaveUp(_logger, queue.Id, attempts);
    SendRecoveryFailedAlert(queue.Id, handle, attempts);
    return failure;
  }

  private static string InstanceLabel(ExecutionQueue queue) =>
    string.IsNullOrWhiteSpace(queue.EmulatorInstanceName) ? $"#{queue.EmulatorInstanceIndex}" : queue.EmulatorInstanceName;

  private void SendRecoveryFailedAlert(string queueId, QueueRunHandle handle, int attempts) =>
    _notifications?.SendAlert(new QueueAlert(
      queueId,
      QueueAlertKind.RecoveryFailed,
      null,
      _timeProvider.GetLocalNow(),
      attempts,
      (at, ok, error) => handle.RecordNotification(at, ok, error)));

  /// <summary>
  /// One group of emulator start tries, with the count and the wait of the device watchdog settings. It checks the
  /// stop request after each try, because the start handler returns "timed out" when a stop cancels its wait. It
  /// sends no alert; each caller does that and writes its own log messages.
  /// </summary>
  /// <returns>The failure of the last try (null on success) and the number of tries.</returns>
  private async Task<(string? Failure, int Attempts)> RunEmulatorStartGroupAsync(
      Func<Task<EmulatorStartResult>> tryOnce,
      Action<int, int, string>? onFailedTry,
      Action<int, int, int>? onRetryWait,
      CancellationToken ct) {
    var maxAttempts = GameBot.Domain.Config.AppConfig.NormalizeQueueDeviceWatchdogStartAttempts(_config.QueueDeviceWatchdogStartAttempts);
    var delayMs = GameBot.Domain.Config.AppConfig.NormalizeQueueDeviceWatchdogStartRetryDelayMs(_config.QueueDeviceWatchdogStartRetryDelayMs);
    var attempt = 0;
    while (true) {
      attempt++;
      var result = await tryOnce().ConfigureAwait(false);
      ct.ThrowIfCancellationRequested();
      if (result.Failure is null) return (null, attempt);
      onFailedTry?.Invoke(attempt, maxAttempts, result.Failure);
      if (result.ReasonCode == InstanceNotFoundReasonCode || attempt >= maxAttempts) return (result.Failure, attempt);
      onRetryWait?.Invoke(delayMs, attempt + 1, maxAttempts);
      await Task.Delay(TimeSpan.FromMilliseconds(delayMs), _timeProvider, ct).ConfigureAwait(false);
    }
  }

  /// <summary>
  /// Closes the emulator of the queue when the gap permits it (feature 240, plan D4). It shows the idle pause and sets
  /// the mark before the stop, so that no other part sees a fault. After the stop, it removes the session.
  /// </summary>
  /// <returns>True when the emulator is closed. False gives the usual idle pause.</returns>
  private async Task<bool> TryCloseForIdleAsync(
      ExecutionQueue queue, QueueRunHandle handle, string? sessionId, DateTimeOffset dueAt, TimeSpan gap, CancellationToken ct) {
    if (_idleCloser is null || _idleCloser.CanClose(queue, handle, gap) is not { } target) return false;
    var now = _timeProvider.GetLocalNow();
    handle.EnterIdlePause(dueAt, now);
    handle.EnterIdleClose(now, gap);
    var gapMinutes = GapMinutes(gap);
    var instance = InstanceLabel(queue);
    if (!await _idleCloser.CloseAsync(target, ct).ConfigureAwait(false)) {
      handle.ClearIdleClose();
      QueueExecutionLog.IdleCloseFailed(_logger, queue.Id, instance, gapMinutes);
      return false;
    }
    lock (handle.SessionBindLock) {
      var openId = handle.SessionId ?? sessionId;
      if (openId is not null) StopQueueSession(queue, openId);
      handle.SessionId = null;
    }
    handle.Liveness.Observe(ClosedEmulatorReport, _timeProvider.GetLocalNow());
    QueueExecutionLog.IdleClosed(_logger, queue.Id, gapMinutes, instance);
    return true;
  }

  private static int GapMinutes(TimeSpan gap) => (int)Math.Round(gap.TotalMinutes);

  /// <summary>
  /// The wait of a run while GameBot keeps the emulator closed (feature 240). It sends no HOME key and does not bring
  /// the game to the front. It ends when a task is due, on a pause request, on a waiting template change, or on a stop.
  /// The mark stays set in all these cases.
  /// </summary>
  private async Task IdleCloseHoldAsync(
      DateTimeOffset resumeAt, QueueRunHandle handle, Func<DateTimeOffset, DateTimeOffset?> computeNextDue, CancellationToken ct) {
    var start = _timeProvider.GetLocalNow();
    handle.EnterIdlePause(resumeAt, start);
    handle.Liveness.Observe(ClosedEmulatorReport, start);
    try {
      while (true) {
        ct.ThrowIfCancellationRequested();
        if (handle.OperatorPauseRequested || handle.AutoApplyRequested) return;
        var now = _timeProvider.GetLocalNow();
        if (computeNextDue(now) is not { } due || due <= now) return;
        handle.EnterIdlePause(due, now);
        await Task.Delay(RelativeTimerPollInterval, ct).ConfigureAwait(false);
      }
    }
    finally {
      handle.ClearIdlePause();
    }
  }

  /// <summary>
  /// Starts the closed emulator for a due task (feature 240, plan D5). One group of tries starts the emulator and
  /// binds a new session. A failed group keeps the mark, and the next group is permitted after
  /// <see cref="IdleStartRetryInterval"/>.
  /// </summary>
  /// <returns>True when the emulator is ready. False holds the due firing.</returns>
  private async Task<bool> TryReopenEmulatorAsync(ExecutionQueue queue, QueueRunHandle handle, CancellationToken ct) {
    var now = _timeProvider.GetLocalNow();
    if (handle.NextIdleStartAt is { } next && now < next) {
      // The due task waits for the next group. A hold after a failed group can have recorded the unknown state, so
      // the missing device must show again (FR-012c).
      handle.Liveness.Observe(NoSessionReport, now);
      return false;
    }
    var gapMinutes = GapMinutes(handle.IdleCloseGap ?? TimeSpan.Zero);
    var instance = InstanceLabel(queue);
    string? failure;
    int attempts;
    handle.IsStartingEmulator = true;
    try {
      (failure, attempts) = await RunEmulatorStartGroupAsync(
        () => TryStartAndBindAsync(queue, handle, ct), null, null, ct).ConfigureAwait(false);
    }
    finally {
      handle.IsStartingEmulator = false;
    }
    if (failure is not null) {
      RecordFailedIdleStart(queue, handle, failure, attempts, gapMinutes);
      return false;
    }
    // End the fault episode of a failed group, so that the watch does not act on its old start time.
    handle.Liveness.Observe(ClosedEmulatorReport, _timeProvider.GetLocalNow());
    handle.ClearIdleClose();
    QueueExecutionLog.IdleStartDone(_logger, queue.Id, instance, gapMinutes);
    if (handle.SessionId is { } sessionId) await StartGameAndWaitAsync(sessionId, handle, ct).ConfigureAwait(false);
    return true;
  }

  // One try of the start after an idle close: the emulator start step plus the bind of a new session. A start that
  // ADB does not list yet for a session is a failed try (research R-006).
  private async Task<EmulatorStartResult> TryStartAndBindAsync(ExecutionQueue queue, QueueRunHandle handle, CancellationToken ct) {
    var started = await TryEmulatorStartAsync(InstanceLabel(queue), queue, ct).ConfigureAwait(false);
    if (started.Failure is not null) return started;
    ct.ThrowIfCancellationRequested();
    if (TryBindLostSession(queue, handle, out var error) is not null) return default;
    var reason = error?.Message ?? "a device recovery runs";
    return new EmulatorStartResult($"no session could be bound: {reason}", null);
  }

  private void RecordFailedIdleStart(ExecutionQueue queue, QueueRunHandle handle, string failure, int attempts, int gapMinutes) {
    var now = _timeProvider.GetLocalNow();
    handle.Liveness.Observe(NoSessionReport, now);
    if (handle.TryClaimIdleStartAlert()) SendRecoveryFailedAlert(queue.Id, handle, attempts);
    var next = now + IdleStartRetryInterval;
    var instance = InstanceLabel(queue);
    handle.ScheduleNextIdleStart(next);
    QueueExecutionLog.IdleStartFailed(_logger, queue.Id, instance, attempts, failure, gapMinutes, next);
  }

  // Feature 240 (research R-013): each call sends the launch command when the game is not in front. Only the result
  // GameNotRunning, or an error, continues the wait. The task runs in all cases.
  private async Task StartGameAndWaitAsync(string sessionId, QueueRunHandle handle, CancellationToken ct) {
    if (_ensureGameRunning is null) return;
    var deadline = _timeProvider.GetUtcNow() + GameFrontMaxWait;
    while (true) {
      try {
        var result = await _ensureGameRunning.ExecuteAsync(sessionId, ct).ConfigureAwait(false);
        if (result.Outcome != EnsureGameRunningOutcome.GameNotRunning) return;
      }
      catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
      catch (Exception ex) { QueueExecutionLog.IdlePauseForegroundFailed(_logger, handle.QueueId, ex); }
      if (_timeProvider.GetUtcNow() >= deadline) return;
      await Task.Delay(GameFrontPollInterval, _timeProvider, ct).ConfigureAwait(false);
    }
  }

  private async Task<EmulatorStartResult> TryEmulatorStartAsync(string target, ExecutionQueue queue, CancellationToken ct) {
    try {
      return await EnsureEmulatorBeforeSessionAsync(queue, ct).ConfigureAwait(false);
    }
    catch (OperationCanceledException) { throw; }
    catch (Exception ex) {
      return new EmulatorStartResult($"emulator instance ('{target}') could not be started: {ex.Message}", null);
    }
  }

  /// <summary>
  /// How long one execution-log run segment may stay open. A run still going after this is closed
  /// and continued in a fresh segment, so a queue left running for weeks cannot accumulate one
  /// unbounded run in the log.
  /// </summary>
  private static readonly TimeSpan RunSegmentMaxAge = TimeSpan.FromHours(24);

  /// <summary>
  /// Closes the current execution-log run segment and opens a continuation when the segment has been
  /// open longer than <see cref="RunSegmentMaxAge"/>, returning the root id later firings must use.
  /// Called only at a firing boundary (see <see cref="RunOneSequenceAsync"/>), so a rotation can never
  /// split one sequence's execution across two segments.
  /// </summary>
  private async Task<string> RotateRootIfDueAsync(string rootId, string queueId, CancellationToken ct) {
    // A stop request aborts the upcoming firing anyway; rotating now would only strand a fresh,
    // empty segment as the run's last word.
    if (ct.IsCancellationRequested) return rootId;

    try {
      // The segment's own start time is its age — no separate clock to keep in sync, and it survives
      // a service restart mid-run because it is read back from the persisted entry.
      var current = await _log.GetAsync(rootId, CancellationToken.None).ConfigureAwait(false);
      if (current is null) return rootId;
      if (_timeProvider.GetUtcNow() - current.TimestampUtc <= RunSegmentMaxAge) return rootId;

      // Written with CancellationToken.None so a stop landing mid-rotation cannot leave the old
      // segment closed with no continuation to point at.
      var continuationId = await _log
        .LogQueueRotateAsync(rootId, queueId, current.ObjectRef.DisplayNameSnapshot, CancellationToken.None)
        .ConfigureAwait(false);
      if (_registry.TryGet(queueId, out var rotatedHandle)) {
        rotatedHandle.RootExecutionId = continuationId;
      }
      QueueExecutionLog.ExecutionLogRotated(_logger, queueId, rootId, continuationId);
      return continuationId;
    }
    catch (Exception ex) {
      // Tidier logs are never worth losing a run over: keep firing into the current segment and let
      // the next boundary try again.
      QueueExecutionLog.ExecutionLogRotationFailed(_logger, queueId, ex);
      return rootId;
    }
  }

  /// <summary>
  /// Runs one sequence as a child of the queue run. Per-sequence failures are non-fatal (FR-008):
  /// returns false on a failed/unresolved sequence so the run can continue.
  /// </summary>
  private async Task<bool> RunOneSequenceAsync(string sequenceId, string rootId, int index, string sessionId, string queueId, ParameterScope scope, CancellationToken ct, string? selfRescheduleOriginActionId = null) {
    // Watchdog: cancel a firing that overruns its bound so one stuck sequence cannot freeze the whole
    // queue. Linked to ct so a real stop request still cancels immediately.
    // A sequence may raise its own bound (CommandSequence.WatchdogTimeoutMs). Some legitimately need
    // longer than the default — one that waits out a scripted in-game animation such as an auto-battle
    // can exceed it on every single run, so the default would not protect that sequence but abort it
    // every time. Anything without an override keeps the default exactly as before.
    var (watchdogTimeout, endsAtLimit) = await ResolveWatchdogTimeoutAsync(sequenceId).ConfigureAwait(false);
    // The bound gets its own timer token (feature 094) so the sequence's log entry can tell "ran out of
    // time" from "the run was stopped" — a single linked source carrying both would erase that.
    using var watchdogTimer = new CancellationTokenSource(watchdogTimeout);
    using var watchdog = CancellationTokenSource.CreateLinkedTokenSource(ct, watchdogTimer.Token);
    using var timeLimitScope = SequenceTimeLimitScope.Push((int)watchdogTimeout.TotalMilliseconds, watchdogTimer.Token, ct, endsAtLimit);
    // Sequence-level "now" tracking for the live monitor (feature 072): every firing — at-start,
    // once-per-run, every-step, timer, relative, live, self-reschedule — flows through here, so
    // set the current sequence at the top and clear it in the finally. This is purely observational
    // and does not change scheduling behavior.
    // Feature 079: the ambient device context for this firing is established by
    // SequenceExecutionService.ExecuteAsync from the sessionId passed below, and covers everything the
    // firing starts (nested sequences, commands, loops, image/text conditions). Pushing it again here
    // would be redundant, so the run loop deliberately does not.
    var trackedHandle = _registry.TryGet(queueId, out var handle) ? handle : null;
    // Rotation decision, made before any of this firing's work starts — the run loop's callers hold a
    // root id captured at run start, so the handle (updated in place on rotation) is the live source.
    var activeRootId = await RotateRootIfDueAsync(trackedHandle?.RootExecutionId ?? rootId, queueId, ct)
      .ConfigureAwait(false);
    trackedHandle?.SetCurrentSequence(sequenceId, _timeProvider.GetLocalNow());
    // Feature 105: set just before the sequence starts. Null means "no sequence run", so a fault
    // before that point records nothing.
    DateTimeOffset? startedAt = null;
    try {
      // Foreground guard: a queue run holds one emulator for hours, and anything that pushes the
      // game out of the foreground in that window (a recovery loop pressing BACK off the game's top
      // screen, a crash, someone touching the emulator) makes every later image detection read the
      // device launcher instead of the game. Without this, the run keeps firing sequences that can
      // only fail — the game's launch step runs at queue start and never again — so the queue reports
      // "Running" indefinitely while achieving nothing. Confirming the foreground here means a
      // dropped-out game costs at most one firing instead of the rest of the run.
      // Best-effort by design: a guard failure never fails the firing, exactly like the idle-pause
      // foreground (FR-011). Runs under the watchdog token so a stop request cancels it promptly.
      if (_foregroundGuard is not null) {
        try {
          var guard = await _foregroundGuard.EnsureForegroundAsync(sessionId, watchdog.Token).ConfigureAwait(false);
          if (guard.Recovered) {
            QueueExecutionLog.ForegroundGuardRecovered(_logger, queueId, sequenceId);
          }
          else if (guard.Failed) {
            QueueExecutionLog.ForegroundGuardFailed(_logger, queueId, sequenceId, guard.ReasonCode);
          }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { /* watchdog — fall through and let the firing try anyway */ }
        catch (Exception ex) { QueueExecutionLog.ForegroundGuardFaulted(_logger, queueId, ex); }
      }

      var parentContext = new ExecutionLogContext {
        ParentExecutionId = activeRootId,
        RootExecutionId = activeRootId,
        Depth = 1,
        SequenceIndex = index,
        // Mark this firing as queue-originated so a self-reschedule action can target this run
        // (FR-018); also carry the originating action id for attribution of self-reschedule firings.
        OriginatingQueueId = queueId,
        OriginatingQueueName = trackedHandle?.QueueName,
        SelfRescheduleOriginActionId = selfRescheduleOriginActionId
      };
      startedAt = _timeProvider.GetLocalNow();
      var res = await _sequenceExecution.ExecuteAsync(sequenceId, sessionId, parentContext, scope, ct: watchdog.Token).ConfigureAwait(false);
      // Feature 214: a goal-reached step ended the run. It is not a failure and not a success. The check
      // comes first, so a time limit that fires after the goal step does not change the goal.
      if (res.IsGoalReached) {
        await RecordRunAsync(queueId, sequenceId, startedAt, SequenceRunStatus.GoalReached, message: res.GoalMessage).ConfigureAwait(false);
        trackedHandle?.Cycles.NoteGoalReached(sequenceId);
        return true;
      }

      var succeeded = string.Equals(res.Status, "Succeeded", StringComparison.OrdinalIgnoreCase);
      // Feature 170: a stop at the time limit with onTimeLimit = end is a planned stop. The queue counts
      // it as a success: no failure message and no daily retry.
      if (!succeeded && endsAtLimit && !ct.IsCancellationRequested && watchdogTimer.IsCancellationRequested
          && SequenceExecutionService.EndsAtLimitByChoice(res)) {
        await RecordRunAsync(queueId, sequenceId, startedAt, SequenceRunStatus.Success).ConfigureAwait(false);
        return true;
      }
      var status = ClassifyResult(succeeded, ct, watchdogTimer.Token);
      // Feature 120: a run that the time limit ended is a failure for the notification. The stop
      // request has priority: a stop by the queue is a cancel.
      var watchdogEnded = status == SequenceRunStatus.Cancelled && !ct.IsCancellationRequested && watchdogTimer.IsCancellationRequested;
      await RecordRunAsync(queueId, sequenceId, startedAt, status, watchdogEnded).ConfigureAwait(false);
      return succeeded;
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested) {
      await RecordRunAsync(queueId, sequenceId, startedAt, SequenceRunStatus.Cancelled).ConfigureAwait(false);
      throw; // a stop request must propagate to abort the run
    }
    catch (OperationCanceledException) {
      // Watchdog fired: the sequence overran its bound. Non-fatal — record it and let the run continue
      // so the timeout releases the queue instead of hanging it (FR-008/008b analogue).
      QueueExecutionLog.SequenceWatchdogTimedOut(_logger, sequenceId, (int)watchdogTimeout.TotalSeconds);
      if (endsAtLimit && watchdogTimer.IsCancellationRequested) {
        // Feature 170: onTimeLimit = end. The stop is planned, so the firing is a success.
        await RecordRunAsync(queueId, sequenceId, startedAt, SequenceRunStatus.Success).ConfigureAwait(false);
        return true;
      }
      await RecordRunAsync(queueId, sequenceId, startedAt, SequenceRunStatus.Cancelled, watchdogEnded: true).ConfigureAwait(false);
      return false;
    }
    catch (Exception ex) {
      // Unexpected per-sequence error (e.g. a stale/unresolved reference): non-fatal (FR-008/008b).
      QueueExecutionLog.SequenceFaulted(_logger, sequenceId, ex);
      await RecordRunAsync(queueId, sequenceId, startedAt, SequenceRunStatus.Failure).ConfigureAwait(false);
      return false;
    }
    finally {
      trackedHandle?.ClearCurrentSequence();
    }
  }

  /// <summary>
  /// The status of a sequence run that returned a result (feature 105, research R-002). A Break step
  /// ends a run with <c>Succeeded</c>, so it is a success. A failed result after a stop or after the
  /// time limit fired is <c>cancelled</c>: the queue stopped the run, the run did not fail by itself.
  /// </summary>
  private static SequenceRunStatus ClassifyResult(bool succeeded, CancellationToken stop, CancellationToken watchdogTimer) {
    if (succeeded) return SequenceRunStatus.Success;
    return stop.IsCancellationRequested || watchdogTimer.IsCancellationRequested
      ? SequenceRunStatus.Cancelled
      : SequenceRunStatus.Failure;
  }

  /// <summary>
  /// Records one completed sequence run in the run statistics (feature 105). Records nothing when no
  /// store is set, when the sequence did not start (<paramref name="startedAt"/> is null), or when
  /// the host is in shutdown: a run that the service stop interrupts has no end. Never throws: a
  /// statistics failure must not change the result of the run.
  /// </summary>
  private async Task RecordRunAsync(string queueId, string sequenceId, DateTimeOffset? startedAt, SequenceRunStatus status, bool watchdogEnded = false, string? message = null) {
    if (startedAt is not { } started || _appStopping.IsCancellationRequested) return;
    var ended = _timeProvider.GetLocalNow();
    if (_runStatistics is not null) {
      try {
        var record = new SequenceRunRecord { StartedAt = started, EndedAt = ended, Status = status, Message = message };
        await _runStatistics.RecordAsync(queueId, sequenceId, record, CancellationToken.None).ConfigureAwait(false);
      }
      catch (Exception ex) {
        QueueExecutionLog.RunStatisticsRecordFailed(_logger, queueId, sequenceId, ex);
      }
    }

    // Feature 120: one job for each finished queue entry. The host stop returned above, so a queue
    // stop while the host runs reaches here as a cancel. The hand-off never blocks and never throws.
    try {
      _notifications?.Enqueue(new QueueNotificationJob(queueId, sequenceId, NotificationStatusFor(status, watchdogEnded), ended, message));
    }
    catch (Exception ex) {
      QueueExecutionLog.NotificationHandOffFailed(_logger, queueId, sequenceId, ex);
    }
  }

  /// <summary>
  /// The status that a notification reports (feature 120, research R-008). The statistics keep
  /// <c>Cancelled</c> for a time-limit stop, but a message reports it as a failure.
  /// </summary>
  internal static NotificationRunStatus NotificationStatusFor(SequenceRunStatus status, bool watchdogEnded) => status switch {
    SequenceRunStatus.Success => NotificationRunStatus.Success,
    SequenceRunStatus.Failure => NotificationRunStatus.Failure,
    SequenceRunStatus.GoalReached => NotificationRunStatus.GoalReached,
    _ => watchdogEnded ? NotificationRunStatus.Failure : NotificationRunStatus.Cancelled
  };

  /// <summary>
  /// Resolves the watchdog bound for one firing: the sequence's own <c>WatchdogTimeoutMs</c> when it
  /// sets one, otherwise <see cref="SequenceWatchdogTimeout"/>. A missing repository, a missing
  /// sequence, a non-positive override, or a lookup failure all fall back to the default — the bound
  /// is a safety net, so it must never be the thing that breaks a run.
  /// </summary>
  /// <summary>
  /// Settles the retry state of one time-of-day firing: a success (or a run with retries disabled)
  /// clears it, a failure with attempts left arms the next one, and a failure that exhausts them gives
  /// up until the entry's next daily slot.
  /// </summary>
  private void ArmOrClearDailyRetry(QueueRunSchedule schedule, int entryIndex, string sequenceId, bool succeeded, int attempt, DateTimeOffset now) {
    var maxAttempts = Math.Max(0, _config.QueueDailyRetryMaxAttempts);
    if (succeeded || maxAttempts == 0) {
      schedule.ClearDailyRetry(entryIndex);
      return;
    }

    var nextAttempt = attempt + 1;
    if (nextAttempt > maxAttempts) {
      schedule.ClearDailyRetry(entryIndex);
      QueueExecutionLog.DailyRetryExhausted(_logger, sequenceId, maxAttempts);
      return;
    }

    var delay = TimeSpan.FromMilliseconds(Math.Max(1, _config.QueueDailyRetryDelayMs));
    schedule.ArmDailyRetry(entryIndex, now + delay, nextAttempt);
    QueueExecutionLog.DailyRetryArmed(_logger, sequenceId, nextAttempt, maxAttempts, (int)delay.TotalMinutes);
  }

  /// <summary>
  /// Feature 170: the same lookup also returns the option <c>onTimeLimit</c>. A lookup failure gives
  /// the default limit and the option <c>fail</c>.
  /// </summary>
  private async Task<(TimeSpan Timeout, bool EndsAtLimit)> ResolveWatchdogTimeoutAsync(string sequenceId) {
    if (_sequences is null) return (SequenceWatchdogTimeout, false);
    try {
      var sequence = await _sequences.GetAsync(sequenceId).ConfigureAwait(false);
      return (
        TimeSpan.FromMilliseconds(GameBot.Domain.Commands.SequenceTimeLimits.Resolve(sequence?.WatchdogTimeoutMs)),
        sequence?.OnTimeLimit == GameBot.Domain.Commands.SequenceTimeLimits.OnTimeLimitEnd);
    }
    catch (Exception ex) {
      QueueExecutionLog.WatchdogTimeoutLookupFailed(_logger, sequenceId, ex);
    }
    return (SequenceWatchdogTimeout, false);
  }

  /// <summary>
  /// Holds an idle pause (feature 073): backs the game out to the device home screen, marks the run
  /// idle-paused until <paramref name="resumeAt"/> (surfaced by the monitor), and waits — recomputing
  /// the next-due firing each poll tick so an earlier-arriving firing shortens the pause — then brings
  /// the game back to the foreground. Runs inline (NOT via <see cref="RunOneSequenceAsync"/>), so it is
  /// exempt from the per-sequence watchdog (FR-006) and writes no execution-log entries (FR-007a). Both
  /// the background and foreground are best-effort/non-fatal (FR-011); a stop request cancels the hold
  /// within one poll interval (FR-012) and never foregrounds. The idle-pause state is always cleared in
  /// the finally so a cancellation cannot leave the run marked paused (T010).
  /// </summary>
  private async Task IdlePauseHoldAsync(
      DateTimeOffset resumeAt,
      string sessionId,
      QueueRunHandle handle,
      Func<DateTimeOffset, DateTimeOffset?> computeNextDue,
      CancellationToken ct) {
    handle.EnterIdlePause(resumeAt, _timeProvider.GetLocalNow());
    try {
      // Background the game (best-effort): send HOME once. A failure is non-fatal — the run keeps
      // going and scheduled tasks still fire.
      try {
        var home = new InputAction("key", new Dictionary<string, object> { ["keyCode"] = AndroidKeyCodeHome });
        await _sessions.SendInputsAsync(sessionId, new[] { home }, ct).ConfigureAwait(false);
      }
      catch (OperationCanceledException) { throw; }
      catch (Exception ex) { QueueExecutionLog.IdlePauseBackgroundFailed(_logger, handle.QueueId, ex); }

      // Hold until the next firing is due (or an earlier one arrives), or the run is stopped.
      while (true) {
        ct.ThrowIfCancellationRequested();
        // Feature 171 (FR-036): an operator pause request ends the hold early. The game stays backed out, and the
        // run loop brings it to the front when the operator resumes.
        if (handle.OperatorPauseRequested) {
          handle.MarkGameBackedOut();
          return;
        }
        // Feature 217: a waiting template change also ends the hold. The run loop then applies it at the gate and
        // computes the next due firing again. The game goes to the front first, as at the end of any hold.
        if (handle.AutoApplyRequested) break;
        var now = _timeProvider.GetLocalNow();
        var nextDue = computeNextDue(now);
        if (nextDue is not { } due || due <= now) break;
        // Reflect an earlier-arriving firing in the monitor's resume time.
        handle.EnterIdlePause(due, now);
        await Task.Delay(RelativeTimerPollInterval, ct).ConfigureAwait(false);
      }

      // Resume: foreground the game (best-effort).
      await ForegroundGameAsync(sessionId, handle, ct).ConfigureAwait(false);
    }
    finally {
      handle.ClearIdlePause();
    }
  }

  /// <summary>
  /// Brings the game to the front (best-effort). A failure is non-fatal — the due sequence's own
  /// connect/recovery steps handle a game that is not in front (feature 073, FR-011). Used at the end of an idle hold
  /// and after a resume that follows a hold that a pause request ended early (feature 171).
  /// </summary>
  private async Task ForegroundGameAsync(string sessionId, QueueRunHandle handle, CancellationToken ct) {
    try {
      if (_ensureGameRunning is not null) {
        await _ensureGameRunning.ExecuteAsync(sessionId, ct).ConfigureAwait(false);
      }
    }
    catch (OperationCanceledException) { throw; }
    catch (Exception ex) { QueueExecutionLog.IdlePauseForegroundFailed(_logger, handle.QueueId, ex); }
  }

  private static string BuildSummary(string queueName, QueueRunResult r) {
    var failedNote = r.SequencesFailed > 0 ? $", {r.SequencesFailed} failed" : string.Empty;
    var cycleNote = r.Cycles > 1 ? $" across {r.Cycles} cycles" : string.Empty;
    return r.StopReason switch {
      QueueStopReason.CompletedFullRun =>
        $"Queue '{queueName}' completed full run: {r.SequencesExecuted} sequence(s) executed{failedNote}{cycleNote}.",
      QueueStopReason.StoppedManually =>
        $"Queue '{queueName}' stopped manually after {r.SequencesExecuted} sequence(s) executed{failedNote}.",
      QueueStopReason.StoppedByWatchdog =>
        $"Queue '{queueName}' stopped by the device watchdog after {r.SequencesExecuted} sequence(s) executed{failedNote}.",
      _ =>
        $"Queue '{queueName}' failed: {r.FailureReason ?? "unknown error"}."
    };
  }

  /// <summary>Signals that the bound emulator session disappeared while the run was in progress.</summary>
  private sealed class QueueConnectionLostException : Exception {
    public QueueConnectionLostException() { }
    public QueueConnectionLostException(string message) : base(message) { }
    public QueueConnectionLostException(string message, Exception innerException) : base(message, innerException) { }
  }
}

internal static partial class QueueExecutionLog {
  [LoggerMessage(EventId = 1110, Level = LogLevel.Error, Message = "Queue {QueueId} run faulted")]
  public static partial void RunFaulted(ILogger logger, string QueueId, Exception ex);

  [LoggerMessage(EventId = 1111, Level = LogLevel.Warning, Message = "Queue {QueueId} failed to disconnect emulator session during teardown")]
  public static partial void DisconnectFailed(ILogger logger, string QueueId, Exception ex);

  [LoggerMessage(EventId = 1112, Level = LogLevel.Warning, Message = "Queue {QueueId} failed to finalize run log entry")]
  public static partial void FinalizeFailed(ILogger logger, string QueueId, Exception ex);

  [LoggerMessage(EventId = 1113, Level = LogLevel.Warning, Message = "Sequence {SequenceId} faulted during queue run; treated as a non-fatal failure")]
  public static partial void SequenceFaulted(ILogger logger, string SequenceId, Exception ex);

  [LoggerMessage(EventId = 1114, Level = LogLevel.Warning, Message = "Sequence {SequenceId} exceeded the {TimeoutSeconds}s per-sequence watchdog and was cancelled; treated as a non-fatal failure so the queue continues")]
  public static partial void SequenceWatchdogTimedOut(ILogger logger, string SequenceId, int TimeoutSeconds);

  [LoggerMessage(EventId = 1115, Level = LogLevel.Warning, Message = "Queue {QueueId} idle-pause could not background the game (HOME); continuing without pausing the game")]
  public static partial void IdlePauseBackgroundFailed(ILogger logger, string QueueId, Exception ex);

  [LoggerMessage(EventId = 1116, Level = LogLevel.Warning, Message = "Queue {QueueId} idle-pause could not foreground the game on resume; the due sequence will still run")]
  public static partial void IdlePauseForegroundFailed(ILogger logger, string QueueId, Exception ex);

  [LoggerMessage(EventId = 1117, Level = LogLevel.Information, Message = "Queue {QueueId} pre-session emulator ensure for instance {Instance}: {ReasonCode}")]
  public static partial void PreSessionEmulatorEnsured(ILogger logger, string QueueId, string Instance, string ReasonCode);

  [LoggerMessage(EventId = 1118, Level = LogLevel.Warning, Message = "Queue {QueueId} pre-session emulator ensure for instance {Instance} failed ({ReasonCode}); the run will not create a session")]
  public static partial void PreSessionEmulatorFailed(ILogger logger, string QueueId, string Instance, string ReasonCode);

  [LoggerMessage(EventId = 1119, Level = LogLevel.Warning, Message = "Queue {QueueId} found the game out of the foreground before sequence {SequenceId} and brought it back")]
  public static partial void ForegroundGuardRecovered(ILogger logger, string QueueId, string SequenceId);

  [LoggerMessage(EventId = 1120, Level = LogLevel.Warning, Message = "Queue {QueueId} could not bring the game back to the foreground before sequence {SequenceId} ({ReasonCode}); the firing will run anyway and the next one retries")]
  public static partial void ForegroundGuardFailed(ILogger logger, string QueueId, string SequenceId, string ReasonCode);

  [LoggerMessage(EventId = 1121, Level = LogLevel.Warning, Message = "Queue {QueueId} foreground guard faulted; treated as non-fatal and the firing proceeds")]
  public static partial void ForegroundGuardFaulted(ILogger logger, string QueueId, Exception ex);

  [LoggerMessage(EventId = 1122, Level = LogLevel.Warning, Message = "Could not read the watchdog bound for sequence {SequenceId}; falling back to the queue default")]
  public static partial void WatchdogTimeoutLookupFailed(ILogger logger, string SequenceId, Exception ex);

  [LoggerMessage(EventId = 1123, Level = LogLevel.Warning, Message = "Daily sequence {SequenceId} failed; retry {Attempt} of {MaxAttempts} armed for {DelayMinutes} minutes from now")]
  public static partial void DailyRetryArmed(ILogger logger, string SequenceId, int Attempt, int MaxAttempts, int DelayMinutes);

  [LoggerMessage(EventId = 1124, Level = LogLevel.Information, Message = "Retrying daily sequence {SequenceId} (attempt {Attempt})")]
  public static partial void DailyRetryFiring(ILogger logger, string SequenceId, int Attempt);

  [LoggerMessage(EventId = 1125, Level = LogLevel.Warning, Message = "Daily sequence {SequenceId} still failing after {MaxAttempts} retries; giving up until its next daily slot")]
  public static partial void DailyRetryExhausted(ILogger logger, string SequenceId, int MaxAttempts);

  [LoggerMessage(EventId = 1126, Level = LogLevel.Information, Message = "Queue {QueueId} execution log rotated after 24h: segment {PreviousRootId} closed, run continues in {ContinuationRootId}")]
  public static partial void ExecutionLogRotated(ILogger logger, string QueueId, string PreviousRootId, string ContinuationRootId);

  [LoggerMessage(EventId = 1127, Level = LogLevel.Warning, Message = "Queue {QueueId} could not rotate its execution log; the run continues in the current segment and retries at the next firing")]
  public static partial void ExecutionLogRotationFailed(ILogger logger, string QueueId, Exception ex);

  [LoggerMessage(EventId = 1128, Level = LogLevel.Warning, Message = "Queue {QueueId} started, but could not be recorded as running; it will not be resumed if the service restarts during this run")]
  public static partial void RunStateRecordFailed(ILogger logger, string QueueId, Exception ex);

  [LoggerMessage(EventId = 1129, Level = LogLevel.Warning, Message = "Queue {QueueId} run ended, but its running record could not be cleared; the next service start may resume it")]
  public static partial void RunStateClearFailed(ILogger logger, string QueueId, Exception ex);

  [LoggerMessage(EventId = 1131, Level = LogLevel.Warning, Message = "Queue {QueueId} found its emulator session {OldSessionId} gone before a firing and re-bound device {Serial} as session {NewSessionId}; the run continues")]
  public static partial void SessionRebound(ILogger logger, string QueueId, string Serial, string OldSessionId, string NewSessionId);

  [LoggerMessage(EventId = 1132, Level = LogLevel.Warning, Message = "Queue {QueueId} could not record the run statistics of sequence {SequenceId}. The run continues.")]
  public static partial void RunStatisticsRecordFailed(ILogger logger, string QueueId, string SequenceId, Exception ex);

  [LoggerMessage(EventId = 1133, Level = LogLevel.Warning, Message = "Queue {QueueId} could not hand the notification of sequence {SequenceId} to the dispatcher. The run continues.")]
  public static partial void NotificationHandOffFailed(ILogger logger, string QueueId, string SequenceId, Exception ex);

  [LoggerMessage(EventId = 1134, Level = LogLevel.Information, Message = "Queue {QueueId} is paused between sequences (operator pause). It starts no new sequence until a resume.")]
  public static partial void OperatorPaused(ILogger logger, string QueueId);

  [LoggerMessage(EventId = 1135, Level = LogLevel.Information, Message = "Queue {QueueId} left the operator pause and goes on with the same run.")]
  public static partial void OperatorResumed(ILogger logger, string QueueId);

  [LoggerMessage(EventId = 1138, Level = LogLevel.Information, Message = "Queue {QueueId} accepted a run-next request for entry {EntryId} (sequence {SequenceId}) at {RequestedAt:u}. The entry runs after the running sequence.")]
  public static partial void RunNextQueued(ILogger logger, string QueueId, string EntryId, string SequenceId, DateTimeOffset RequestedAt);

  [LoggerMessage(EventId = 1139, Level = LogLevel.Information, Message = "Queue {QueueId} fires the run-next request for entry {EntryId} (sequence {SequenceId}).")]
  public static partial void RunNextFiring(ILogger logger, string QueueId, string EntryId, string SequenceId);

  [LoggerMessage(EventId = 1145, Level = LogLevel.Warning, Message = "Queue {QueueId}: the queue has no session, and device {Serial} could not be bound ({Error}). The queue holds its firings and tries again at each check.")]
  public static partial void LostSessionBindFailed(ILogger logger, string QueueId, string Serial, string Error);

  [LoggerMessage(EventId = 1146, Level = LogLevel.Debug, Message = "Queue {QueueId}: device {Serial} could not be bound again ({Error}).")]
  public static partial void LostSessionBindFailedAgain(ILogger logger, string QueueId, string Serial, string Error);

  [LoggerMessage(EventId = 1147, Level = LogLevel.Warning, Message = "Queue {QueueId}: the emulator start of a watchdog restart failed (attempt {Attempt}/{MaxAttempts}): {Failure}.")]
  public static partial void WatchdogStartAttemptFailed(ILogger logger, string QueueId, int Attempt, int MaxAttempts, string Failure);

  [LoggerMessage(EventId = 1148, Level = LogLevel.Information, Message = "Queue {QueueId}: the watchdog restart tries the emulator start again in {DelayMs} ms (attempt {NextAttempt}/{MaxAttempts}).")]
  public static partial void WatchdogStartRetryWait(ILogger logger, string QueueId, int DelayMs, int NextAttempt, int MaxAttempts);

  [LoggerMessage(EventId = 1149, Level = LogLevel.Error, Message = "Queue {QueueId}: the watchdog restart could not start the emulator after {Attempts} attempt(s). The queue stops. The service sends the \"recovery failed\" alert.")]
  public static partial void WatchdogStartGaveUp(ILogger logger, string QueueId, int Attempts);

  [LoggerMessage(EventId = 1180, Level = LogLevel.Information, Message = "Queue {QueueId} is idle. The next task is in {GapMinutes} minutes. GameBot closed emulator {Instance}.")]
  public static partial void IdleClosed(ILogger logger, string QueueId, int GapMinutes, string Instance);

  [LoggerMessage(EventId = 1181, Level = LogLevel.Warning, Message = "Queue {QueueId}: GameBot could not close emulator {Instance} for a gap of {GapMinutes} minutes. The queue does the usual idle pause.")]
  public static partial void IdleCloseFailed(ILogger logger, string QueueId, string Instance, int GapMinutes);

  [LoggerMessage(EventId = 1182, Level = LogLevel.Information, Message = "Queue {QueueId}: a task is due. GameBot started emulator {Instance}. The gap was {GapMinutes} minutes.")]
  public static partial void IdleStartDone(ILogger logger, string QueueId, string Instance, int GapMinutes);

  [LoggerMessage(EventId = 1183, Level = LogLevel.Warning, Message = "Queue {QueueId}: emulator {Instance} did not start after {Attempts} tries: {Reason}. The gap was {GapMinutes} minutes. The due tasks wait. The next try is at {NextTryAt}.")]
  public static partial void IdleStartFailed(ILogger logger, string QueueId, string Instance, int Attempts, string Reason, int GapMinutes, DateTimeOffset NextTryAt);

  // Feature 226: the resume of done work after a service restart.
  [LoggerMessage(EventId = 7310, Level = LogLevel.Information, Message = "Queue {QueueId} resume ({Mode}): the saved state of {SavedAt:u} is used: {Restored} entry states and {Bookings} bookings restored.")]
  public static partial void ResumeFromState(ILogger logger, string QueueId, string Mode, DateTimeOffset SavedAt, int Restored, int Bookings);

  [LoggerMessage(EventId = 7311, Level = LogLevel.Information, Message = "Queue {QueueId} resume ({Mode}): entry {EntryKey} (sequence {SequenceId}) is done ({Reason}); next due {NextDue}.")]
  public static partial void ResumeEntryDone(ILogger logger, string QueueId, string Mode, string EntryKey, string SequenceId, string Reason, string NextDue);

  [LoggerMessage(EventId = 7312, Level = LogLevel.Warning, Message = "Queue {QueueId} resume ({Mode}): the saved state is missing, damaged, or not compatible ({Detail}); the run uses the run records.")]
  public static partial void ResumeStateNotUsable(ILogger logger, string QueueId, string Mode, string Detail);

  [LoggerMessage(EventId = 7313, Level = LogLevel.Information, Message = "Queue {QueueId} resume ({Mode}): the run records mark {Count} entries as done.")]
  public static partial void ResumeFallbackMarked(ILogger logger, string QueueId, string Mode, int Count);

  [LoggerMessage(EventId = 7314, Level = LogLevel.Warning, Message = "Queue {QueueId} resume ({Mode}): the run records could not be read; the run does the full catch-up.")]
  public static partial void ResumeRunRecordsUnreadable(ILogger logger, string QueueId, string Mode, Exception ex);

  [LoggerMessage(EventId = 7315, Level = LogLevel.Warning, Message = "Queue {QueueId}: the resume state could not be saved.")]
  public static partial void ResumeStateSaveFailed(ILogger logger, string QueueId, Exception ex);

  [LoggerMessage(EventId = 7316, Level = LogLevel.Debug, Message = "Queue {QueueId} resume ({Mode}): dropped {Item} {Id}, because {Reason}.")]
  public static partial void ResumeItemDropped(ILogger logger, string QueueId, string Mode, string Item, string Id, string Reason);
}
