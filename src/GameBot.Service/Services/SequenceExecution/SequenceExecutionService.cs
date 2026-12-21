using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameBot.Domain.Actions;
using GameBot.Domain.Commands;
using GameBot.Domain.Commands.EnsureGameRunning;
using GameBot.Domain.Commands.SelfReschedule;
using GameBot.Domain.Commands.Notify;
using GameBot.Domain.Images;
using GameBot.Domain.Logging;
using GameBot.Domain.Services;
using GameBot.Emulator.Session;
using GameBot.Service.Services.Conditions;
using GameBot.Service.Services.EnsureGameRunning;
using GameBot.Service.Services.EnsureEmulatorRunning;
using GameBot.Service.Services.ExecutionLog;
using GameBot.Service.Services.QueueExecution;
using Microsoft.Extensions.Logging;
using EmulatorInputAction = GameBot.Emulator.Session.InputAction;

namespace GameBot.Service.Services.SequenceExecution;

/// <summary>
/// Reusable sequence-execution orchestration extracted from the <c>sequences/{id}/execute</c>
/// endpoint so the queue execution engine can run sequences with identical logging/wiring.
/// </summary>
internal sealed partial class SequenceExecutionService : ISequenceExecutionService, IStepThroughWiring {
  private readonly SequenceRunner _runner;
  private readonly TriggerEvaluationService _evalSvc;
  private readonly IImageVisibleConditionAdapter _imageVisibleConditionAdapter;
  private readonly IImageRepository _imageRepository;
  private readonly IExecutionLogService _executionLogService;
  private readonly ICommandRepository _commandRepository;
  private readonly ISequenceRepository _sequenceRepository;
  private readonly ICommandExecutor _commandExecutor;
  private readonly ISelfRescheduleCoordinator _selfRescheduleCoordinator;
  private readonly ISessionManager _sessionManager;
  private readonly IEnsureGameRunningActionHandler _ensureGameRunning;
  private readonly IEnsureEmulatorRunningActionHandler _ensureEmulatorRunning;
  private readonly ISessionService _sessionService;
  private readonly IOcrOffsetResolver _ocrOffsetResolver;
  // Feature 079: pushed for the duration of a sequence run so everything the sequence starts —
  // nested sequences, commands, loops, trigger-based image/text conditions — observes this run's own
  // device instead of "the first running session". Null only in tests that omit it.
  private readonly GameBot.Domain.Sessions.IDeviceContextAccessor? _deviceContext;
  // Only used to report a failure to close an abandoned log entry. Null in tests that omit it.
  private readonly ILogger<SequenceExecutionService>? _logger;
  // Feature 087: the `notify` action step. All three are optional so the many hand-built test
  // instances of this service keep compiling; without a notifier a notify step is a silent no-op
  // success, which is the same outcome as a delivery failure and therefore never surprising.
  private readonly GameBot.Service.Services.Notifications.IFailureNotifier? _notifier;
  private readonly GameBot.Domain.Queues.IQueueRepository? _queueRepository;
  private readonly GameBot.Service.Services.QueueExecution.IQueueRunRegistry? _runRegistry;
  // Feature 105: answers a lastRun condition in a queue run. Optional, so the hand-built test instances
  // keep compiling; without it a lastRun condition is false.
  private readonly LastRunConditionEvaluator? _lastRunEvaluator;
  private readonly GameBot.Domain.Queues.ISentAlertStore? _sentAlertStore;
  private readonly TimeProvider _timeProvider;
  // Feature 142: the quiz steps. Optional, so the hand-built test instances keep compiling; without a
  // handler a quiz step gives the outcome service_unavailable.
  private readonly GameBot.Service.Services.Quiz.QuizLookupHandler? _quizLookup;
  private readonly GameBot.Service.Services.Quiz.QuizLearnHandler? _quizLearn;
  private readonly GameBot.Service.Services.Quiz.QuizLookupResultKeeper? _quizKeeper;
  // Issue #338: reads the region of an ocrText condition. Optional, so the hand-built test instances keep
  // compiling; without it an ocrText condition is false with the reason no-session.
  private readonly GameBot.Service.Services.Ocr.IOcrTextConditionReader? _ocrTextReader;
  // Issue #335: a notify step without url sends to the enabled notification targets through this. Optional,
  // so the hand-built test instances keep compiling. _textSendGuard is the guard time limit of the wait.
  private readonly GameBot.Service.Services.Notifications.INotificationDispatcher? _notificationDispatcher;
  private readonly TimeSpan _textSendGuard;
  // Feature 174: the WaitForStill step. Optional, so the hand-built test instances keep compiling; without a
  // handler the step waits for nothing and gives the outcome timeout_elapsed.
  private readonly GameBot.Service.Services.WaitForStill.WaitForStillHandler? _waitForStill;
  // Feature 197: the frame freshness gate of a run. All three are optional, so the hand-built test
  // instances keep compiling; without the capture service a run has no gate.
  private readonly Microsoft.Extensions.Options.IOptions<GameBot.Domain.Sessions.DeviceLivenessOptions>? _livenessOptions;
  private readonly GameBot.Domain.Config.AppConfig? _appConfig;
  private readonly BackgroundScreenCaptureService? _captureService;
  // Feature 238: records a transparent fault when a step fails with capture_transparent. Optional, so the
  // hand-built test instances keep compiling.
  private readonly GameBot.Domain.Sessions.IDeviceLivenessTracker? _livenessTracker;

  /// <summary>The capture interval when the service has no <see cref="GameBot.Domain.Config.AppConfig"/>.</summary>
  private const int DefaultCaptureIntervalMs = 500;

  public SequenceExecutionService(
    SequenceRunner runner,
    TriggerEvaluationService evalSvc,
    IImageVisibleConditionAdapter imageVisibleConditionAdapter,
    IImageRepository imageRepository,
    IExecutionLogService executionLogService,
    ICommandRepository commandRepository,
    ISequenceRepository sequenceRepository,
    ICommandExecutor commandExecutor,
    ISelfRescheduleCoordinator selfRescheduleCoordinator,
    ISessionManager sessionManager,
    IEnsureGameRunningActionHandler ensureGameRunning,
    IEnsureEmulatorRunningActionHandler ensureEmulatorRunning,
    ISessionService sessionService,
    IOcrOffsetResolver ocrOffsetResolver,
    GameBot.Domain.Sessions.IDeviceContextAccessor? deviceContext = null,
    ILogger<SequenceExecutionService>? logger = null,
    GameBot.Service.Services.Notifications.IFailureNotifier? notifier = null,
    GameBot.Domain.Queues.IQueueRepository? queueRepository = null,
    GameBot.Service.Services.QueueExecution.IQueueRunRegistry? runRegistry = null,
    LastRunConditionEvaluator? lastRunEvaluator = null,
    GameBot.Domain.Queues.ISentAlertStore? sentAlertStore = null,
    TimeProvider? timeProvider = null,
    GameBot.Service.Services.Quiz.QuizLookupHandler? quizLookup = null,
    GameBot.Service.Services.Quiz.QuizLearnHandler? quizLearn = null,
    GameBot.Service.Services.Quiz.QuizLookupResultKeeper? quizKeeper = null,
    GameBot.Service.Services.Ocr.IOcrTextConditionReader? ocrTextReader = null,
    GameBot.Service.Services.Notifications.INotificationDispatcher? notificationDispatcher = null,
    TimeSpan? textSendGuard = null,
    GameBot.Service.Services.WaitForStill.WaitForStillHandler? waitForStill = null,
    Microsoft.Extensions.Options.IOptions<GameBot.Domain.Sessions.DeviceLivenessOptions>? livenessOptions = null,
    GameBot.Domain.Config.AppConfig? appConfig = null,
    BackgroundScreenCaptureService? captureService = null,
    GameBot.Domain.Sessions.IDeviceLivenessTracker? livenessTracker = null) {
    _livenessTracker = livenessTracker;
    _livenessOptions = livenessOptions;
    _appConfig = appConfig;
    _captureService = captureService;
    _waitForStill = waitForStill;
    _notificationDispatcher = notificationDispatcher;
    _textSendGuard = textSendGuard
      ?? new GameBot.Service.Services.Notifications.NotificationDispatchLimits().SendTimeout
        + GameBot.Service.Services.Notifications.QueueNotificationDispatcher.TextSendGuardMargin;
    _ocrTextReader = ocrTextReader;
    _quizLookup = quizLookup;
    _quizLearn = quizLearn;
    _quizKeeper = quizKeeper;
    _sentAlertStore = sentAlertStore;
    _timeProvider = timeProvider ?? TimeProvider.System;
    _runner = runner;
    _evalSvc = evalSvc;
    _imageVisibleConditionAdapter = imageVisibleConditionAdapter;
    _imageRepository = imageRepository;
    _executionLogService = executionLogService;
    _commandRepository = commandRepository;
    _sequenceRepository = sequenceRepository;
    _commandExecutor = commandExecutor;
    _selfRescheduleCoordinator = selfRescheduleCoordinator;
    _sessionManager = sessionManager;
    _ensureGameRunning = ensureGameRunning;
    _ensureEmulatorRunning = ensureEmulatorRunning;
    _sessionService = sessionService;
    _ocrOffsetResolver = ocrOffsetResolver;
    _deviceContext = deviceContext;
    _logger = logger;
    _notifier = notifier;
    _queueRepository = queueRepository;
    _runRegistry = runRegistry;
    _lastRunEvaluator = lastRunEvaluator;
  }

  public Task<SequenceExecutionResult> ExecuteAsync(
      string sequenceId,
      string? sessionId,
      ExecutionLogContext? parentContext,
      CancellationToken ct = default)
    => ExecuteAsync(sequenceId, sessionId, parentContext, GameBot.Domain.Parameters.ParameterScope.Empty, ct: ct);

  /// <summary>
  /// Executes a sequence with a parameter scope (feature 078).
  /// </summary>
  /// <param name="sequenceId">Sequence to run.</param>
  /// <param name="sessionId">Session to run against.</param>
  /// <param name="parentContext">Execution-log context linking this firing to its parent.</param>
  /// <param name="scope">
  /// Scope supplied by the caller — for a queue run, the queue built-ins layered with the firing
  /// entry's parameter values. <see cref="GameBot.Domain.Parameters.ParameterScope.Empty"/> reproduces
  /// pre-feature behaviour.
  /// </param>
  /// <param name="dryRun">
  /// Feature 082 (FR-002/FR-005): when <c>true</c>, walks the sequence's real step tree but skips
  /// every step that would dispatch to the emulator, start/use a session, or read live capture
  /// state, reporting <c>skipped_dry_run</c> for each. Defaults to <c>false</c>.
  /// </param>
  /// <param name="ct">Cancellation token.</param>
  public async Task<SequenceExecutionResult> ExecuteAsync(
      string sequenceId,
      string? sessionId,
      ExecutionLogContext? parentContext,
      GameBot.Domain.Parameters.ParameterScope scope,
      bool dryRun = false,
      CancellationToken ct = default) {
    // The in-progress entry is opened before the first step and closed after the last one. Anything
    // that unwinds in between — most often the queue's per-sequence watchdog cancelling a firing that
    // overran, but any fault does it — used to skip that close, leaving an entry that reads "running"
    // for the rest of time. Those orphans are indistinguishable from a sequence still going, so a
    // queue could look busy while nothing was happening. Close the entry on the way out instead.
    var opened = new OpenSequenceEntry();
    // Feature 229 (FR-008): the capture loop of the session stays active for the full run, also during a step
    // that reads no frame, such as a long delay. A dry run uses no session, so it opens no lease.
    using var captureLease = AcquireCaptureLease(sessionId, dryRun);
    try {
      return await ExecuteCoreAsync(sequenceId, sessionId, parentContext, scope, opened, dryRun, ct).ConfigureAwait(false);
    }
    catch (Exception ex) when (opened.ExecutionId is not null) {
      await FinalizeAbandonedAsync(opened, ex).ConfigureAwait(false);
      throw;
    }
  }

  /// <summary>
  /// Opens the capture activity lease of a sequence run (feature 229). Returns null for a dry run, when the service
  /// has no capture service, or when no session is known.
  /// </summary>
  internal IDisposable? AcquireCaptureLease(string? sessionId, bool dryRun) {
    if (dryRun || _captureService is null) return null;
    if (!SessionResolver.TryResolve(_sessionManager, sessionId, "sequence", out var resolved, out _) || string.IsNullOrWhiteSpace(resolved)) {
      return null;
    }

    return _captureService.AcquireActivity(resolved);
  }

  /// <summary>Carries the in-progress log entry out of the core run so an abort can still close it.</summary>
  private sealed class OpenSequenceEntry {
    public string? ExecutionId { get; set; }
    public string? SequenceId { get; set; }
    public string? SequenceName { get; set; }

    /// <summary>The result of the run. It has the records of the steps that ended before an early end (feature 218).</summary>
    public SequenceExecutionResult? PartialResult { get; set; }
  }

  /// <summary>
  /// Closes a sequence entry whose run unwound before it could finalize itself, recording why. The log
  /// has exactly three statuses — success, running, failure — so an aborted run is a failure, and the
  /// distinction between "cancelled" and "faulted" lives in the summary; a run cut off by its queue
  /// firing's time bound also carries a structured cancellation reason and the bound (feature 094). Uses
  /// <see cref="CancellationToken.None"/> deliberately: the common cause IS a cancelled token, and the
  /// write must still land. Best-effort — a logging failure here must not replace the original
  /// exception on its way up.
  /// </summary>
  private async Task FinalizeAbandonedAsync(OpenSequenceEntry opened, Exception ex) {
    var cancelled = ex is OperationCanceledException;
    var name = opened.SequenceName ?? opened.SequenceId ?? "sequence";
    var timeLimitMs = ElapsedTimeLimitMs("failure");
    // Feature 170: a cancel by the time limit ends the run with success when the sequence has "end".
    // Any other exception is a fault, so the status stays failure.
    var endedByChoice = cancelled && timeLimitMs is not null && SequenceTimeLimitScope.Current is { EndsRunAtLimit: true };
    var summary = endedByChoice
      ? $"Sequence '{name}' ended at its time limit of {timeLimitMs} ms by choice (onTimeLimit is end)."
      : timeLimitMs is { } limit
      ? $"Sequence '{name}' exceeded its time limit of {limit} ms and was cancelled before it finished."
      : cancelled
        ? $"Sequence '{name}' was cancelled before it finished."
        : $"Sequence '{name}' ended early: {ex.GetType().Name}: {ex.Message}";
    var details = new List<ExecutionDetailItem> {
      new("sequence", summary, null, "normal")
    };
    // Feature 218: the steps that ended before the early end keep their records. A failure here must
    // not hide the root entry, so the entry keeps its summary only.
    if (opened.PartialResult is not null) {
      try {
        var built = await BuildStepDetailItemsAsync(
          opened.SequenceId ?? string.Empty, opened.PartialResult, CancellationToken.None).ConfigureAwait(false);
        details.AddRange(built.StepItems);
      }
      catch (Exception buildEx) {
        if (_logger is not null) SequenceExecutionLog.PartialStepLogFailed(_logger, opened.ExecutionId!, buildEx);
      }
    }
    try {
      await _executionLogService.LogSequenceFinalizeAsync(
        opened.ExecutionId!,
        opened.SequenceId ?? string.Empty,
        name,
        endedByChoice ? "success" : "failure",
        summary,
        new ExecutionLogContext {
          Depth = 0,
          SequenceId = opened.SequenceId,
          SequenceLabel = name,
          CancellationReason = timeLimitMs is null ? null : ExecutionCancellationReasons.SequenceTimeLimit,
          TimeLimitMs = timeLimitMs,
          // Feature 228: a stop with no time limit shows as "cancelled" in the standard log.
          Stopped = cancelled && timeLimitMs is null && !endedByChoice
        },
        details: details,
        CancellationToken.None).ConfigureAwait(false);
    }
    catch (Exception logEx) {
      if (_logger is not null) SequenceExecutionLog.AbandonedFinalizeFailed(_logger, opened.ExecutionId!, logEx);
    }
  }

  /// <summary>
  /// The time bound that ended this run, if one did (feature 094): the queue firing's bound when it has
  /// elapsed without a stop request and the run did not succeed; otherwise null. A run that finished
  /// with a failure after its bound fired — a step that swallowed the cancellation — still counts, since
  /// its verdict was reached on a budget that had already run out.
  /// </summary>
  /// <param name="status">The normalized final status about to be logged.</param>
  /// <summary>
  /// Feature 170: true when the run reached its time limit, the sequence has <c>onTimeLimit</c> = <c>end</c>,
  /// and no step or block failed. A step fault keeps the status failure. The queue uses the same rule.
  /// </summary>
  internal static bool EndsAtLimitByChoice(SequenceExecutionResult res) =>
    SequenceTimeLimitScope.Current is { HasElapsed: true, EndsRunAtLimit: true }
    && !res.Steps.Any(s => string.Equals(s.Status, "Failed", StringComparison.OrdinalIgnoreCase))
    && !res.Blocks.Any(b => string.Equals(b.Status, "Failed", StringComparison.OrdinalIgnoreCase));

  /// <summary>
  /// Feature 214: the status text of a run for the execution log: <c>success</c>, <c>goalReached</c> or <c>failure</c>.
  /// </summary>
  internal static string RunStatusText(SequenceExecutionResult res) {
    if (res.IsGoalReached) return "goalReached";
    return string.Equals(res.Status, "Succeeded", StringComparison.OrdinalIgnoreCase) ? "success" : "failure";
  }

  private static int? ElapsedTimeLimitMs(string status) {
    if (string.Equals(status, "success", StringComparison.OrdinalIgnoreCase)
        || string.Equals(status, "goalReached", StringComparison.OrdinalIgnoreCase)) return null;
    return SequenceTimeLimitScope.Current is { HasElapsed: true } scope ? scope.TimeLimitMs : null;
  }

  /// <summary>
  /// Feature 105: makes the queue and the sequence of this run ambient, so a <c>lastRun</c> condition
  /// can read the run statistics of the queue. Only a queue run gets a context. An ad-hoc run, a
  /// dry-run, or a service with no evaluator gets none, and a <c>lastRun</c> condition is then false.
  /// This method records no statistics: only the queue records runs.
  /// </summary>
  internal static IDisposable? PushRunContext(LastRunConditionEvaluator? evaluator, string sequenceId, string? originatingQueueId, bool dryRun) {
    if (dryRun || string.IsNullOrWhiteSpace(originatingQueueId) || evaluator is null) return null;
    var queueId = originatingQueueId;
    return SequenceRunContext.Push(new SequenceRunContext(
      queueId, sequenceId, (condition, ct) => evaluator.EvaluateAsync(queueId, sequenceId, condition, ct)));
  }

  /// <summary>
  /// Issue #338: makes the screen reader of this run ambient, so an <c>ocrText</c> condition can read the
  /// screen of the session. A run with no session (a dry-run, or no capture) gets no scope, and the
  /// condition is then false with the reason <c>no-session</c>. A nested sequence pushes its own scope.
  /// </summary>
  internal static IDisposable? PushOcrScope(
      GameBot.Service.Services.Ocr.IOcrTextConditionReader? reader, string? sessionId, bool dryRun) {
    if (dryRun || reader is null || string.IsNullOrWhiteSpace(sessionId)) return null;
    var session = sessionId;
    return OcrTextEvaluationScope.Push(new OcrTextEvaluationScope(
      (condition, token) => reader.ReadAsync(condition, session, token)));
  }

  /// <summary>The value of the step attribute <c>captureEvent</c> when transparent captures occurred (feature 232).</summary>
  internal const string TransparentCaptureEvent = "capture_transparent";

  /// <summary>
  /// Feature 238: the callback of the frame gate for a step failure with <c>capture_transparent</c>. It records the
  /// transparent fault of the session in the liveness tracker and writes log event 1178. Null when the service has
  /// no tracker.
  /// </summary>
  internal System.Action? BuildTransparentFaultCallback(string sessionId) {
    var tracker = _livenessTracker;
    if (tracker is null) return null;
    return () => {
      tracker.RecordTransparentFault(sessionId);
      if (_logger is not null) SequenceExecutionLog.TransparentFaultRecorded(_logger, sessionId);
    };
  }

  /// <summary>
  /// Feature 197: makes the frame freshness gate of this run ambient. A run gets a gate when it is not a
  /// dry-run, a session is known, and the capture service is available. The limit is
  /// <c>max(FrameMaxAgeMs, 2 × capture interval)</c>; the service reads the capture interval at each run.
  /// </summary>
  [System.Runtime.Versioning.SupportedOSPlatform("windows")]
  private IDisposable? PushFrameReadScope(string? sessionId, bool dryRun) {
    if (dryRun || _captureService is null) return null;
    if (!TryResolveSessionId(sessionId, "frame", out var resolved, out _) || string.IsNullOrWhiteSpace(resolved)) return null;
    var options = (_livenessOptions?.Value ?? new GameBot.Domain.Sessions.DeviceLivenessOptions()).Normalized();
    var intervalMs = Math.Max(1, _appConfig?.CaptureIntervalMs ?? DefaultCaptureIntervalMs);
    var maxAgeMs = GameBot.Domain.Sessions.FrameFreshness.EffectiveLimitMs(options.FrameMaxAgeMs, intervalMs);
    var captureService = _captureService;
    GameBot.Domain.Sessions.FrameReadScope? scope = null;
    // The capture loop stamps each frame with the system clock, so the gate uses the system clock too.
    scope = new GameBot.Domain.Sessions.FrameReadScope(maxAgeMs, TimeProvider.System,
      token => WaitForFreshFrameAsync(() => captureService.GetCachedFrame(resolved), scope!, intervalMs, token),
      () => captureService.GetTransparentState(resolved),
      options.TransparentWaitMs,
      () => captureService.RequestCapture(resolved),
      options.StaleFrameWaitMs,
      BuildTransparentFaultCallback(resolved));
    // Feature 223: the start of the run is the first not-before time.
    scope.MarkStepEnded();
    return GameBot.Domain.Sessions.FrameReadScope.Push(scope);
  }

  /// <summary>
  /// Feature 197 (research R-006): reads the frame in memory at each capture interval until it is fresh,
  /// no frame exists, or <see cref="GameBot.Domain.Sessions.FrameReadScope.MaxAgeMs"/> passed. Returns
  /// false only when the frame is still stale at the end. A stale frame is recorded in the scope.
  /// Feature 223: a frame that was captured before <see cref="GameBot.Domain.Sessions.FrameReadScope.NotBefore"/>
  /// is also not ready. The wait delay and the limit use the clock of the scope.
  /// Feature 234: the wait starts at <see cref="GameBot.Domain.Sessions.FrameReadScope.CheckStartedAt"/> when it is
  /// set, and the limit is <c>max(MaxAgeMs, StaleFrameWaitMs)</c>. At the first refused poll, the wait asks for a
  /// new capture one time. With no frame and no capture loop, the wait ends at once. The time between refused polls
  /// adds to the wait sum of the scope.
  /// </summary>
  /// <param name="frameSource">Gives the frame in memory, or null when none exists. It is a test seam.</param>
  /// <param name="scope">The frame gate of the run.</param>
  /// <param name="intervalMs">The capture interval, in milliseconds.</param>
  /// <param name="ct">Cancellation token.</param>
  /// <param name="transparentState">
  /// Feature 232: gives the transparent capture data of the session. It is a test seam. When it is null, the
  /// function of the scope is used. A transparent capture after the frame (or with no frame) extends the wait to
  /// <c>max(MaxAgeMs, TransparentWaitMs)</c>. At the end, the scope has <c>TransparentBlocked = true</c> and the
  /// result is false. <c>TransparentWaitMs = 0</c> ends the wait at once.
  /// </param>
  [System.Runtime.Versioning.SupportedOSPlatform("windows")]
  internal static async Task<bool> WaitForFreshFrameAsync(
      Func<GameBot.Domain.Sessions.CachedFrame?> frameSource,
      GameBot.Domain.Sessions.FrameReadScope scope,
      int intervalMs,
      CancellationToken ct,
      Func<GameBot.Domain.Sessions.TransparentCaptureState?>? transparentState = null) {
    scope.TransparentBlocked = false;
    var stateSource = transparentState ?? scope.CurrentTransparentState;
    // Feature 234: the wait counts from the start of the check, so a second wait has only the rest of the limit.
    var start = scope.CheckStartedAt ?? scope.Clock.GetUtcNow();
    DateTimeOffset? previousNow = null;
    DateTimeOffset? previousRefusedAt = null;
    var previousTransparent = false;
    var captureRequested = false;
    while (true) {
      var frame = frameSource();
      var now = scope.Clock.GetUtcNow();
      // The time between two checks counts as transparent wait when the earlier check saw a transparent capture.
      if (previousTransparent && previousNow is { } before) scope.AddTransparentWait((long)(now - before).TotalMilliseconds);
      // Feature 234: the time between two refused polls is the wait of the check.
      if (previousRefusedAt is { } refusedBefore) scope.AddFrameWait((long)(now - refusedBefore).TotalMilliseconds);
      var transparentNewer = stateSource()?.IsNewerThan(frame) == true;
      previousNow = now;
      previousTransparent = transparentNewer;
      var refused = false;
      if (frame is null) {
        // Feature 234: ask for a new capture one time for each wait. A session with no capture loop has no frame
        // to wait for, so the wait ends (the behavior before feature 234).
        if (!captureRequested) {
          captureRequested = true;
          var requested = scope.RequestCapture();
          if (!requested && !transparentNewer) return true;
        }

        refused = true;
      }
      else {
        var info = GameBot.Domain.Sessions.FrameFreshness.Describe(frame, now, scope.MaxAgeMs);
        if (!info.Stale && !scope.IsBeforeNotBefore(info)) return true;
        scope.LastRead = info;
        refused = true;
        if (!captureRequested) {
          captureRequested = true;
          scope.RequestCapture();
        }
      }

      if (refused) previousRefusedAt = now;
      double limitMs = scope.WaitLimitMs(transparentNewer);
      scope.FrameWaitLimitMs = (long)limitMs;

      if ((now - start).TotalMilliseconds >= limitMs) {
        if (transparentNewer) {
          // Feature 232: no normal frame came in the limit. With no frame, the message has no frame data.
          if (frame is null) scope.LastRead = null;
          scope.TransparentBlocked = true;
        }
        else if (frame is null) {
          // Feature 234: no frame came in the limit.
          scope.LastRead = null;
        }

        return false;
      }

      await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(50, intervalMs)), scope.Clock, ct).ConfigureAwait(false);
    }
  }

  /// <summary>
  /// Builds the step detail items of a run from its result: one item for each step record, then one for each
  /// condition trace. The normal finalize and the finalize of a run that ends early both use it, so the step
  /// records have the same form in both cases (feature 218).
  /// </summary>
  private async Task<(string SequenceName, List<ExecutionDetailItem> StepItems, int CommandStepCount)> BuildStepDetailItemsAsync(
      string sequenceId,
      SequenceExecutionResult res,
      CancellationToken ct) {
    var sequence = await _sequenceRepository.GetAsync(sequenceId).ConfigureAwait(false);
    var sequenceName = sequence?.Name ?? sequenceId;
    var flattenedSequenceSteps = FlattenSequenceSteps(sequence?.Steps ?? Array.Empty<SequenceStep>()).ToArray();
    var sequenceStepsByCommandId = flattenedSequenceSteps
      .Where(step => !string.IsNullOrWhiteSpace(step.CommandId))
      .GroupBy(step => step.CommandId, StringComparer.Ordinal)
      .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
    // feature 065: reschedule-self steps have no commandId; index them by stepId for log enrichment.
    var sequenceStepsByStepId = flattenedSequenceSteps
      .Where(step => !string.IsNullOrWhiteSpace(step.StepId))
      .GroupBy(step => step.StepId, StringComparer.Ordinal)
      .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
    var flowStepsByCommandRef = (sequence?.FlowSteps ?? Array.Empty<FlowStep>())
      .GroupBy(step => string.IsNullOrWhiteSpace(step.PayloadRef) ? step.StepId : step.PayloadRef!, StringComparer.Ordinal)
      .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
    var commandNamesById = new Dictionary<string, string>(StringComparer.Ordinal);
    foreach (var commandId in res.Steps
      .Where(step => step.LoopIterations is null && !string.IsNullOrWhiteSpace(step.CommandId))
      .Select(step => step.CommandId)
      .Distinct(StringComparer.Ordinal)) {
      var command = await _commandRepository.GetAsync(commandId, ct).ConfigureAwait(false);
      if (command is not null && !string.IsNullOrWhiteSpace(command.Name)) {
        commandNamesById[commandId] = command.Name;
      }
    }
    var detailItems = new List<ExecutionDetailItem>();
    var commandStepCount = res.Steps.Count(s => s.LoopIterations is null);

    var stepOrder = 1;
    foreach (var step in res.Steps) {
      // Issue #221: two or more steps can use the same command. A lookup by command ID finds only the
      // first of these steps, so find the step that ran by its StepId first. Use the lookup by command
      // ID only when the result has no StepId, or when no step has that StepId.
      FlowStep? flowStep = null;
      SequenceStep? sequenceStep = null;
      if (string.IsNullOrWhiteSpace(step.StepId)
          || !sequenceStepsByStepId.TryGetValue(step.StepId, out sequenceStep)) {
        flowStepsByCommandRef.TryGetValue(step.CommandId, out flowStep);
        sequenceStepsByCommandId.TryGetValue(step.CommandId, out sequenceStep);
      }
      var stepId = flowStep?.StepId ?? sequenceStep?.StepId ?? step.CommandId;
      var stepLabel = flowStep?.Label ?? sequenceStep?.Label ?? sequenceStep?.StepId ?? step.CommandId;

      if (step.LoopIterations is not null) {
        var iterCount = step.LoopIterations.Count;
        // A loop that carries its own message (it hit its iteration ceiling) says something the
        // generated "<status> after N iterations" line cannot, so let it speak for itself.
        detailItems.Add(new ExecutionDetailItem(
          "step",
          !string.IsNullOrWhiteSpace(step.Message)
            ? step.Message!
            : $"Loop '{stepLabel}' {step.Status.ToLowerInvariant()} after {iterCount} iteration{(iterCount == 1 ? "" : "s")}.",
          new Dictionary<string, object?> {
            ["stepOrder"] = stepOrder++,
            ["stepType"] = "loop",
            ["status"] = step.Status,
            ["actionOutcome"] = step.Status.ToLowerInvariant(),
            ["appliedDelayMs"] = step.InterStepDelayMs ?? step.AppliedDelayMs,
            ["stepDelayMs"] = step.AppliedDelayMs,
            ["interStepDelayMs"] = step.InterStepDelayMs,
            ["iterations"] = iterCount,
            // Feature 103 (issue #193, FR-011): why the loop stopped, beside how many times it ran.
            // The exit reason was already on the response to a directly-invoked run, but a
            // queue-driven firing has no caller to answer — its log is the only record it leaves, and
            // it dropped this entirely. For the runs that matter the exit reason was therefore
            // readable only as prose in "message", which is the standard the issue asked us to beat.
            ["brokeVia"] = step.ExitReason?.BrokeVia,
            ["exhaustedMaxIterations"] = step.ExitReason?.ExhaustedMaxIterations,
            // Issue #232: the guard of the Loop step, as for If entries and guarded Action entries.
            // Both are null when the Loop step has no guard.
            ["conditionType"] = step.ConditionType,
            ["conditionResult"] = step.ConditionResult,
            ["conditionTrace"] = step.ConditionTrace,
            ["message"] = step.Message,
            ["sequenceId"] = sequenceId,
            ["sequenceLabel"] = sequenceName,
            ["stepId"] = stepId,
            ["stepLabel"] = stepLabel
          },
          "normal"));
        continue;
      }

      var actionOutcome = string.IsNullOrWhiteSpace(step.ActionOutcome)
        ? (string.Equals(step.Status, "Skipped", StringComparison.OrdinalIgnoreCase) ? "skipped" : "executed")
        : step.ActionOutcome;

      // feature 065: render a self-reschedule decision as its own log entry (option, resolved timing,
      // current-run-only, outcome + reason). Outcomes "scheduled"/"noop" are unique to this action.
      sequenceStepsByStepId.TryGetValue(step.CommandId, out var stepById);
      var isRescheduleStep =
        string.Equals(stepById?.Action?.Type, ActionTypes.RescheduleSelf, StringComparison.OrdinalIgnoreCase)
        || string.Equals(actionOutcome, "scheduled", StringComparison.OrdinalIgnoreCase)
        || string.Equals(actionOutcome, "noop", StringComparison.OrdinalIgnoreCase)
        || string.Equals(actionOutcome, "cancelled", StringComparison.OrdinalIgnoreCase);
      if (isRescheduleStep) {
        string? option = null;
        if (stepById?.Action is not null
            && SelfReschedulePayload.TryRead(stepById.Action, out var reschedulePayload, out _)
            && reschedulePayload is not null) {
          option = reschedulePayload.Option.ToString();
        }
        var rescheduleDetail = new Dictionary<string, object?> {
            ["stepOrder"] = stepOrder++,
            ["stepType"] = "reschedule-self",
            ["status"] = step.Status,
            ["actionOutcome"] = actionOutcome,
            ["reasonCode"] = actionOutcome,
            ["option"] = option,
            ["resolvedTiming"] = step.Message,
            ["currentRunOnly"] = true,
            ["message"] = step.Message,
            ["sequenceId"] = sequenceId,
            ["sequenceLabel"] = sequenceName,
            ["stepId"] = stepId,
            ["stepLabel"] = stepLabel
        };
        // Feature 123: only the Cancel option reports whether it removed a booking.
        if (step.Removed is { } removedFlag) {
          rescheduleDetail["removed"] = removedFlag;
        }
        // Feature 189: only a postponed Timer booking reports what smart scheduling did.
        if (step.SmartScheduling is { } smart) {
          rescheduleDetail["requestedFireAt"] = smart.RequestedAt;
          rescheduleDetail["bookedFireAt"] = smart.BookedAt;
          rescheduleDetail["smartSchedulingTarget"] = smart.TargetLabel;
          rescheduleDetail["smartSchedulingTargetKind"] = smart.TargetKind;
          rescheduleDetail["smartSchedulingWindowMinutes"] = smart.WindowMinutes;
        }
        detailItems.Add(new ExecutionDetailItem(
          "step",
          !string.IsNullOrWhiteSpace(step.Message)
            ? $"Self-reschedule '{stepLabel}' {actionOutcome}: {step.Message}"
            : $"Self-reschedule '{stepLabel}' {actionOutcome}.",
          rescheduleDetail,
          "normal"));
        continue;
      }

      // feature 067: render an if-step branch decision as its own log entry. The runner records
      // the decision (conditionType/result, actionOutcome then|else|none) before the branch steps.
      var isIfStep = stepById?.StepType == SequenceStepType.If
        || string.Equals(actionOutcome, "then", StringComparison.OrdinalIgnoreCase)
        || string.Equals(actionOutcome, "else", StringComparison.OrdinalIgnoreCase)
        || (string.Equals(actionOutcome, "none", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(step.ConditionResult));
      if (isIfStep) {
        detailItems.Add(new ExecutionDetailItem(
          "step",
          !string.IsNullOrWhiteSpace(step.Message)
            ? step.Message
            : $"If '{stepLabel}' {actionOutcome}.",
          new Dictionary<string, object?> {
            ["stepOrder"] = stepOrder++,
            ["stepType"] = "if",
            ["status"] = step.Status,
            ["actionOutcome"] = actionOutcome,
            ["reasonCode"] = actionOutcome,
            ["conditionType"] = step.ConditionType,
            ["conditionResult"] = step.ConditionResult,
            ["conditionTrace"] = step.ConditionTrace,
            ["message"] = step.Message,
            ["sequenceId"] = sequenceId,
            ["sequenceLabel"] = sequenceName,
            ["stepId"] = stepId,
            ["stepLabel"] = stepLabel
          },
          "normal"));
        continue;
      }

      // Feature 142: a quiz step shows its outcome (pick_N, unreadable, stored, ...), known or guess, the
      // normalized question, and the position in its own entry. The message of the step holds them.
      if (SequenceRunner.IsQuizAction(stepById?.Action)) {
        detailItems.Add(new ExecutionDetailItem(
          "step",
          !string.IsNullOrWhiteSpace(step.Message)
            ? $"Quiz step '{stepLabel}' {actionOutcome}: {step.Message}"
            : $"Quiz step '{stepLabel}' {actionOutcome}.",
          new Dictionary<string, object?> {
            ["stepOrder"] = stepOrder++,
            ["stepType"] = stepById!.Action!.Type,
            ["status"] = step.Status,
            ["actionOutcome"] = actionOutcome,
            ["reasonCode"] = actionOutcome,
            ["message"] = step.Message,
            ["sequenceId"] = sequenceId,
            ["sequenceLabel"] = sequenceName,
            ["stepId"] = stepId,
            ["stepLabel"] = stepLabel
          },
          "normal"));
        continue;
      }

      // Feature 174: a WaitForStill step shows its outcome (still, timeout_elapsed, failed), the time, and the
      // last difference in its own entry. The message of the step holds them.
      if (SequenceRunner.IsWaitForStillAction(stepById?.Action)) {
        detailItems.Add(new ExecutionDetailItem(
          "step",
          !string.IsNullOrWhiteSpace(step.Message)
            ? $"WaitForStill step '{stepLabel}' {actionOutcome}: {step.Message}"
            : $"WaitForStill step '{stepLabel}' {actionOutcome}.",
          new Dictionary<string, object?> {
            ["stepOrder"] = stepOrder++,
            ["stepType"] = stepById!.Action!.Type,
            ["status"] = step.Status,
            ["actionOutcome"] = actionOutcome,
            ["reasonCode"] = actionOutcome,
            ["message"] = step.Message,
            ["sequenceId"] = sequenceId,
            ["sequenceLabel"] = sequenceName,
            ["stepId"] = stepId,
            ["stepLabel"] = stepLabel
          },
          "normal"));
        continue;
      }

      var waitDetails = step.WaitForImageDetails;
      var waitConfig = sequenceStep?.WaitForImage;
      var isWaitForImageStep = waitDetails is not null
        || waitConfig is not null
        || string.Equals(sequenceStep?.Action?.Type, "WaitForImage", StringComparison.OrdinalIgnoreCase);
      commandNamesById.TryGetValue(step.CommandId, out var commandName);
      var stepType = isWaitForImageStep ? "waitForImage" : "command";
      var imageLoadStatus = waitDetails?.ImageLoadStatus
        ?? (waitConfig?.DetectionTarget is null
          ? null
          : string.Equals(actionOutcome, "image_unavailable", StringComparison.OrdinalIgnoreCase)
            ? "unavailable"
            : "loaded");
      var stepDisplayMessage = isWaitForImageStep || string.IsNullOrWhiteSpace(commandName)
        ? (!string.IsNullOrWhiteSpace(step.Message)
          ? $"Step '{stepLabel}' {actionOutcome}: {step.Message}"
          : $"Step '{stepLabel}' {actionOutcome}.")
        : (!string.IsNullOrWhiteSpace(step.Message)
          ? $"Step '{stepLabel}' ran command '{commandName}' with outcome '{actionOutcome}': {step.Message}"
          : $"Step '{stepLabel}' ran command '{commandName}' with outcome '{actionOutcome}'.");
      detailItems.Add(new ExecutionDetailItem(
        "step",
        stepDisplayMessage,
        new Dictionary<string, object?> {
          ["stepOrder"] = stepOrder++,
          ["stepType"] = stepType,
          ["status"] = step.Status,
          ["actionOutcome"] = actionOutcome,
          ["reasonCode"] = actionOutcome,
          ["appliedDelayMs"] = step.InterStepDelayMs ?? step.AppliedDelayMs,
          ["stepDelayMs"] = step.AppliedDelayMs,
          ["interStepDelayMs"] = step.InterStepDelayMs,
          ["conditionType"] = step.ConditionType,
          ["conditionResult"] = step.ConditionResult,
          ["conditionTrace"] = step.ConditionTrace,
          ["message"] = step.Message,
          ["timeoutMs"] = waitDetails?.TimeoutMs ?? waitConfig?.TimeoutMs,
          ["effectiveTimeoutMs"] = waitDetails?.EffectiveTimeoutMs ?? waitConfig?.TimeoutMs,
          ["referenceImageId"] = waitDetails?.ReferenceImageId ?? waitConfig?.DetectionTarget?.ReferenceImageId,
          ["confidence"] = waitDetails?.Confidence ?? waitConfig?.DetectionTarget?.Confidence,
          ["exitCondition"] = isWaitForImageStep ? (waitDetails?.ExitCondition ?? actionOutcome) : null,
          ["imageLoadStatus"] = imageLoadStatus,
          // Feature 197 (FR-007): the frame data of the last pass and the pass counts of a WaitForImage step.
          ["captureId"] = waitDetails?.CaptureId,
          ["frameAgeMs"] = waitDetails?.FrameAgeMs,
          ["bestScore"] = waitDetails?.BestScore,
          ["passCount"] = waitDetails?.PassCount,
          ["stalePassCount"] = waitDetails?.StalePassCount,
          ["staleReason"] = waitDetails?.StaleReason,
          // Feature 232: the transparent captures of the step. Each is null when no transparent capture occurred.
          ["captureEvent"] = step.TransparentCaptureCount is > 0 ? TransparentCaptureEvent : null,
          ["transparentCaptureCount"] = step.TransparentCaptureCount,
          ["transparentWaitMs"] = step.TransparentWaitMs,
          // Feature 181: the matched image of an image check. Both are null when no image matched.
          ["matchedImageId"] = waitDetails?.MatchedImageId ?? step.MatchedImageId,
          ["matchedImageConfidence"] = waitDetails?.MatchedImageId is not null
            ? waitDetails.Confidence
            : step.MatchedImageConfidence,
          ["sequenceId"] = sequenceId,
          ["sequenceLabel"] = sequenceName,
          ["stepId"] = stepId,
          ["stepLabel"] = stepLabel,
          ["commandName"] = isWaitForImageStep ? null : commandName,
          ["commandId"] = isWaitForImageStep ? null : step.CommandId
        },
        "normal"));
    }

    foreach (var trace in res.ConditionTraces) {
      detailItems.Add(new ExecutionDetailItem(
        "step",
        $"Condition step '{trace.StepLabel ?? trace.StepId}' evaluated to {trace.Trace.FinalResult}.",
        new Dictionary<string, object?> {
          ["stepOrder"] = stepOrder++,
          ["stepType"] = "condition",
          ["status"] = "executed",
          ["conditionResult"] = trace.Trace.FinalResult,
          ["actionOutcome"] = trace.Trace.FinalResult ? "executed" : "skipped",
          ["sequenceId"] = sequenceId,
          ["sequenceLabel"] = sequenceName,
          ["stepId"] = trace.StepId,
          ["stepLabel"] = trace.StepLabel ?? trace.StepId,
          ["conditionTrace"] = trace.Trace,
          ["captureEvent"] = trace.TransparentCaptureCount is > 0 ? TransparentCaptureEvent : null,
          ["transparentCaptureCount"] = trace.TransparentCaptureCount,
          ["transparentWaitMs"] = trace.TransparentWaitMs
        },
        "normal"));
    }

    return (sequenceName, detailItems, commandStepCount);
  }

  private async Task<SequenceExecutionResult> ExecuteCoreAsync(
      string sequenceId,
      string? sessionId,
      ExecutionLogContext? parentContext,
      GameBot.Domain.Parameters.ParameterScope scope,
      OpenSequenceEntry opened,
      bool dryRun,
      CancellationToken ct) {
    // Feature 079: bind this whole execution flow to the caller's device, so every screen observation
    // made anywhere beneath it resolves against that device. No session (an unbound, ad-hoc run) means
    // no context, and consumers fall back to the single-running-session rule.
    using var deviceScope = string.IsNullOrWhiteSpace(sessionId) || _deviceContext is null
      ? null
      : _deviceContext.Push(GameBot.Domain.Sessions.DeviceContext.For(
          sessionId!, _sessionManager.GetSession(sessionId!)?.DeviceSerial));
    using var runContext = PushRunContext(_lastRunEvaluator, sequenceId, parentContext?.OriginatingQueueId, dryRun);
    // An ad-hoc run with no session id uses the only running session, the same rule as the action steps.
    string? ocrSessionId = null;
    if (!dryRun && _ocrTextReader is not null) {
      _ = TryResolveSessionId(sessionId, "ocrText", out ocrSessionId, out _);
    }
    using var ocrScope = PushOcrScope(_ocrTextReader, ocrSessionId, dryRun);
    // Feature 197: the steps of this run do not use a stale frame.
    using var frameScope = OperatingSystem.IsWindows() ? PushFrameReadScope(sessionId, dryRun) : null;

    // Create the in-progress root entry up front so invoked commands can be linked to it
    // (and the sequence shows as a single top-level entry while it runs). When a parent
    // context is supplied (e.g. a queue run), the sequence is nested under it instead.
    var startSequence = await _sequenceRepository.GetAsync(sequenceId).ConfigureAwait(false);
    var startSequenceName = startSequence?.Name ?? sequenceId;
    var rootExecutionId = parentContext is null
      ? await _executionLogService.LogSequenceStartAsync(sequenceId, startSequenceName, ct).ConfigureAwait(false)
      : await _executionLogService.LogSequenceStartAsync(sequenceId, startSequenceName, parentContext, ct).ConfigureAwait(false);
    // Publish the open entry so an abort further down can still close it.
    opened.ExecutionId = rootExecutionId;
    opened.SequenceId = sequenceId;
    opened.SequenceName = startSequenceName;
    // Feature 142: the lookup results of a quiz step live as long as this run. The slot is removed at the end.
    using var quizSlot = _quizKeeper?.Open(rootExecutionId);
    var childRootExecutionId = string.IsNullOrWhiteSpace(parentContext?.RootExecutionId) ? rootExecutionId : parentContext!.RootExecutionId!;
    var childDepth = (parentContext?.Depth ?? 0) + 1;
    var childInvocationIndex = 0;
    // Origin of this firing: the queue run that launched it, propagated through nesting (FR-018).
    // Non-empty ⇒ a self-reschedule action can schedule into that run; empty ⇒ no-op success (FR-011).
    var originatingQueueId = parentContext?.OriginatingQueueId;
    // When this firing was itself produced by a self-reschedule, carry the originating action id so
    // the extra firing is attributable in the execution log (feature 065, FR-014).
    var selfRescheduleOriginActionId = parentContext?.SelfRescheduleOriginActionId;

    // Invokes one command step and reports whether its input actually reached the device, so the
    // runner can record an honest outcome instead of assuming "executed" whenever nothing threw.
    async Task<GameBot.Domain.Services.CommandDispatchOutcome> DispatchCommandAsync(string commandId, GameBot.Domain.Parameters.ParameterScope stepScope) {
      // Feature 082 (FR-002/FR-006/FR-010): a dry-run still confirms the commandId resolves to a
      // real command — the same "stale reference" cost the referenced command's existence check
      // avoids in a real run — but never reaches ForceExecuteDetailedAsync/CommandExecutor, so no
      // real dispatch is attempted either way.
      if (dryRun) {
        var command = await _commandRepository.GetAsync(commandId, ct).ConfigureAwait(false);
        if (command is null) {
          throw new InvalidOperationException($"Command '{commandId}' was not found; the sequence step references a missing command.");
        }
        return new GameBot.Domain.Services.CommandDispatchOutcome(false, null, SkippedDryRun: true);
      }

      {
        var childContext = new ExecutionLogContext {
          ParentExecutionId = rootExecutionId,
          RootExecutionId = childRootExecutionId,
          Depth = childDepth,
          SequenceIndex = ++childInvocationIndex,
          SequenceId = sequenceId,
          SequenceLabel = startSequenceName,
          OriginatingQueueId = originatingQueueId,
          OriginatingQueueName = parentContext?.OriginatingQueueName
        };
        return await DispatchCommandCoreAsync(sessionId, commandId, stepScope, childContext, null, ct).ConfigureAwait(false);
      }
    }

    var res = await _runner.ExecuteAsync(
      sequenceId,
      // Never reached in production — the runner prefers the dispatcher below — but kept a real
      // call rather than a throwing stub so the legacy contract stays honest.
      async (commandId, stepScope) => await DispatchCommandAsync(commandId, stepScope).ConfigureAwait(false),
      commandDispatcher: DispatchCommandAsync,
      gateEvaluator: EvaluateGate,
      conditionEvaluator: (cond, token) => EvaluateConditionAsync(cond, dryRun, token),
      ct: ct,
      scope: scope,
      dryRun: dryRun,
      // Feature 218: keep the result, so a run that ends early still has its step records.
      resultObserver: r => opened.PartialResult = r,
      // Feature 116: send the scope that the caller gave this run (before the runner adds the
      // sequence layer), so that a run that reschedule-self books uses the same scope.
      // Feature 125: the id of this execution is the run key of the Timer bookings that it makes.
      actionDispatcher: (action, token) => DispatchActionAsync(action, sequenceId, originatingQueueId, sessionId, scope, rootExecutionId, token)
    ).ConfigureAwait(false);

    var (sequenceName, stepItems, _) = await BuildStepDetailItemsAsync(sequenceId, res, ct).ConfigureAwait(false);
    var status = RunStatusText(res);

    var commandSteps = res.Steps.Where(s => s.LoopIterations is null).ToList();
    var detailItems = new List<ExecutionDetailItem> {
      new(
        "sequence",
        $"Executed commands: {string.Join(",", commandSteps.Select(s => s.CommandId).Take(10))}",
        new Dictionary<string, object?> {
          ["executedCount"] = commandSteps.Count,
          // feature 065: mark firings produced by a self-reschedule so they are attributable (FR-014).
          ["selfRescheduleOrigin"] = string.IsNullOrWhiteSpace(selfRescheduleOriginActionId) ? null : true,
          ["selfRescheduleOriginActionId"] = selfRescheduleOriginActionId,
          // Feature 214: the resolved text of the goal-reached step.
          ["goalMessage"] = res.IsGoalReached ? res.GoalMessage : null
        },
        "normal")
    };
    if (!string.IsNullOrWhiteSpace(selfRescheduleOriginActionId)) {
      detailItems.Add(new ExecutionDetailItem(
        "note",
        $"Scheduled by self-reschedule (origin action {selfRescheduleOriginActionId}).",
        new Dictionary<string, object?> {
          ["selfRescheduleOrigin"] = true,
          ["selfRescheduleOriginActionId"] = selfRescheduleOriginActionId
        },
        "normal"));
    }

    detailItems.AddRange(stepItems);

    var elapsedTimeLimitMs = ElapsedTimeLimitMs(status);
    var summaryPrefix = res.IsGoalReached
      ? $"Sequence '{sequenceName}' reached its goal"
      : $"Sequence '{sequenceName}' {status}";
    // Feature 170: a run that reached its time limit with onTimeLimit = end gets the status success.
    // The reason and the limit value stay on the entry.
    if (status == "failure" && EndsAtLimitByChoice(res)) {
      status = "success";
      elapsedTimeLimitMs = SequenceTimeLimitScope.Current!.TimeLimitMs;
      summaryPrefix = $"Sequence '{sequenceName}' ended at its time limit by choice (onTimeLimit is end)";
    }
    await _executionLogService.LogSequenceFinalizeAsync(
      rootExecutionId,
      sequenceId,
      sequenceName,
      status,
      $"{summaryPrefix} with {commandSteps.Count} step{(commandSteps.Count == 1 ? "" : "s")} executed.",
      new ExecutionLogContext {
        Depth = 0,
        SequenceId = sequenceId,
        SequenceLabel = sequenceName,
        CancellationReason = elapsedTimeLimitMs is null ? null : ExecutionCancellationReasons.SequenceTimeLimit,
        TimeLimitMs = elapsedTimeLimitMs,
        GoalReached = res.IsGoalReached
      },
      details: detailItems,
      ct).ConfigureAwait(false);
    return res;
  }

  /// <summary>
  /// Dispatches a <c>reschedule-self</c> action (feature 065). When the sequence was not started
  /// from a queue (<paramref name="originatingQueueId"/> empty), it is a success no-op (FR-011).
  /// Otherwise it asks the coordinator to inject one ephemeral firing into the originating run and
  /// records the decision (option + resolved timing) for the execution log (FR-013).
  /// </summary>
  /// <summary>
  /// Handles a <c>notify</c> action step (feature 087, User Story 3): raises an outbound alert
  /// carrying the author's message, so escalation can live in a committed sequence rather than in
  /// service configuration.
  /// <para>
  /// <b>Always reports success.</b> A guard sequence that has detected an unusable screen must
  /// still finish its own recovery logic even when the alert cannot be delivered, so a delivery
  /// failure is reported in the step's message and recorded on the run's health — never as a failed
  /// step (FR-024).
  /// </para>
  /// <para>
  /// Unlike the queue policy's fire-and-forget delivery, this one is awaited: a sequence step has
  /// somewhere meaningful to put the outcome (its own message), and the delivery is already bounded
  /// by the notifier's timeout and attempt budget.
  /// </para>
  /// </summary>
  private async Task<ActionDispatchResult> DispatchNotifyAsync(
      SequenceActionPayload action,
      string sequenceId,
      string? originatingQueueId,
      CancellationToken ct) {
    if (!NotifyPayload.TryRead(action, out var payload, out var parseError) || payload is null) {
      return new ActionDispatchResult("noop", $"notify not sent: {parseError}");
    }

    if (_notifier is null && _notificationDispatcher is null) {
      return new ActionDispatchResult("noop", "notify not sent: no notifier configured");
    }

    // Feature 137: claim the slot of the (queue, key) scope before the send, so two runs cannot both send.
    GameBot.Domain.Queues.SentAlertReservation? reservation = null;
    var dedupe = payload.HasDedupe && _sentAlertStore is not null;
    if (dedupe) {
      var scope = string.IsNullOrWhiteSpace(originatingQueueId) ? NotifyPayload.AdhocScope : originatingQueueId!;
      var now = _timeProvider.GetLocalNow();
      var windowStart = payload.WindowStart(now, _timeProvider.LocalTimeZone);
      reservation = await _sentAlertStore!.TryReserveAsync(scope, payload.DedupeKey!, windowStart, now, ct).ConfigureAwait(false);
      if (reservation is null) {
        var sentAt = await _sentAlertStore.WasSentSinceAsync(scope, payload.DedupeKey!, windowStart, ct).ConfigureAwait(false);
        var detail = sentAt is { } at
          ? $"sent at {at.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} in this window"
          : "another run is sending it now";
        return new ActionDispatchResult("suppressed", $"notification suppressed: {detail}");
      }
    }

    GameBot.Service.Services.Notifications.FailureNotificationResult result;
    try {
      // Issue #335: without a url the message goes to the enabled notification targets. A url keeps
      // the old path. When no target is enabled, the old path (default url) is used.
      GameBot.Service.Services.Notifications.FailureNotificationResult? targetResult = null;
      if (string.IsNullOrWhiteSpace(payload.Url) && _notificationDispatcher is not null) {
        targetResult = await SendToTargetsAsync(payload.Message, originatingQueueId, sequenceId, ct).ConfigureAwait(false);
      }

      if (targetResult is not null) {
        result = targetResult.Value;
      }
      else if (_notifier is null) {
        if (reservation is not null) await _sentAlertStore!.ReleaseAsync(reservation, CancellationToken.None).ConfigureAwait(false);
        return new ActionDispatchResult("noop", "notify not sent: no notifier configured");
      }
      else {
        var evt = new GameBot.Service.Services.Notifications.FailureNotificationEvent {
          EventType = GameBot.Service.Services.Notifications.FailureNotificationEvent.SequenceNotifyEvent,
          RaisedAt = DateTimeOffset.Now,
          FailedSequenceId = sequenceId,
          FailedSequenceName = await ResolveSequenceNameAsync(sequenceId).ConfigureAwait(false),
          Message = payload.Message
        };
        await PopulateQueueContextAsync(evt, originatingQueueId).ConfigureAwait(false);

        result = await _notifier.NotifyAsync(evt, payload.Url, ct).ConfigureAwait(false);
      }
    }
    catch {
      // A failed send must free the slot, so a later run can try again.
      if (reservation is not null) await _sentAlertStore!.ReleaseAsync(reservation, CancellationToken.None).ConfigureAwait(false);
      throw;
    }

    if (originatingQueueId is not null
        && _runRegistry is not null
        && _runRegistry.TryGet(originatingQueueId, out var handle)) {
      handle.RecordNotification(result.CompletedAt, result.Succeeded, result.Error);
    }

    if (reservation is not null) {
      if (result.Succeeded) {
        await _sentAlertStore!.CommitAsync(reservation, _timeProvider.GetLocalNow(), CancellationToken.None).ConfigureAwait(false);
      }
      else {
        await _sentAlertStore!.ReleaseAsync(reservation, CancellationToken.None).ConfigureAwait(false);
      }
    }

    if (!result.Succeeded) return new ActionDispatchResult("success", $"notification not delivered: {result.Error}");
    return new ActionDispatchResult(reservation is null ? "success" : "sent", "notification delivered");
  }

  /// <summary>
  /// Sends the message of a <c>notify</c> step to the enabled notification targets (issue #335). Returns
  /// null when no target is enabled, so the caller uses the old path. The wait has a guard time limit
  /// (FR-016), so a send that never ends cannot hold the step. It never throws, except for a cancel.
  /// </summary>
  private async Task<GameBot.Service.Services.Notifications.FailureNotificationResult?> SendToTargetsAsync(
      string message,
      string? originatingQueueId,
      string sequenceId,
      CancellationToken ct) {
    var scopeKey = string.IsNullOrWhiteSpace(originatingQueueId) ? NotifyPayload.AdhocScope : originatingQueueId!;
    GameBot.Service.Services.Notifications.TextSendOutcome outcome;
    try {
      outcome = await _notificationDispatcher!.SendText(message, scopeKey, sequenceId, ct)
        .WaitAsync(_textSendGuard, ct).ConfigureAwait(false);
    }
    catch (TimeoutException) {
      outcome = GameBot.Service.Services.Notifications.TextSendOutcome.Failed("time limit");
    }
    catch (OperationCanceledException) {
      throw;
    }
    catch (Exception ex) {
      outcome = GameBot.Service.Services.Notifications.TextSendOutcome.Failed(ex.GetType().Name);
    }

    var now = DateTimeOffset.Now;
    return outcome.State switch {
      GameBot.Service.Services.Notifications.TextSendState.NoTarget => null,
      GameBot.Service.Services.Notifications.TextSendState.Delivered =>
        new GameBot.Service.Services.Notifications.FailureNotificationResult(true, now, null),
      _ => new GameBot.Service.Services.Notifications.FailureNotificationResult(false, now, outcome.Reason ?? "unknown")
    };
  }

  /// <summary>
  /// Fills in the queue fields of a sequence-raised event. They stay null for an ad-hoc run outside
  /// any queue, which is a legitimate state rather than an error.
  /// </summary>
  private async Task PopulateQueueContextAsync(
      GameBot.Service.Services.Notifications.FailureNotificationEvent evt,
      string? queueId) {
    if (string.IsNullOrWhiteSpace(queueId) || _queueRepository is null) return;
    var queue = await _queueRepository.GetAsync(queueId!).ConfigureAwait(false);
    if (queue is null) return;
    evt.QueueId = queue.Id;
    evt.QueueName = queue.Name;
    evt.EmulatorSerial = queue.EmulatorSerial;
    if (_runRegistry is not null && _runRegistry.TryGet(queueId!, out var handle)) {
      var health = handle.Cycles.SnapshotHealth();
      evt.CyclesCompleted = health.CyclesCompleted;
      evt.ConsecutiveFailedCycles = health.ConsecutiveFailedCycles;
    }
  }

  private async Task<string?> ResolveSequenceNameAsync(string sequenceId) {
    try {
      var sequence = await _sequenceRepository.GetAsync(sequenceId).ConfigureAwait(false);
      return sequence?.Name;
    }
    catch (Exception) {
      return null;
    }
  }

  private async Task<ActionDispatchResult> DispatchSelfRescheduleAsync(
      SequenceActionPayload action,
      string sequenceId,
      string? originatingQueueId,
      string? sessionId,
      GameBot.Domain.Parameters.ParameterScope scope,
      string? runId) {
    var isTimer = SelfReschedulePayload.TryRead(action, out var peek, out _)
      && peek is not null
      && peek.Option == SelfRescheduleOption.Timer;
    var smart = isTimer ? await ReadSmartSchedulingRequestAsync(originatingQueueId, sequenceId).ConfigureAwait(false) : null;
    var result = DispatchSelfReschedule(action, sequenceId, originatingQueueId, sessionId, scope, runId, smart);
    if (result.SmartScheduling is not { } info) return result;

    // Feature 189: the log shows the name of the target sequence. The message has the ID until the name is known.
    var targetName = await ResolveSequenceNameAsync(info.TargetSequenceId).ConfigureAwait(false);
    if (string.IsNullOrWhiteSpace(targetName)) return result;
    var named = info with { TargetName = targetName };
    return result with {
      Message = result.Message?.Replace(PostponedText(info), PostponedText(named), StringComparison.Ordinal),
      SmartScheduling = named
    };
  }

  /// <summary>
  /// The step message part of a postponed booking (feature 189):
  /// <c>postponed from &lt;requested&gt; to the firing of '&lt;target&gt;' (smart scheduling, window &lt;N&gt; min)</c>.
  /// </summary>
  internal static string PostponedText(SmartSchedulingLogInfo info) =>
    $"postponed from {info.RequestedAt.ToString("u", CultureInfo.InvariantCulture)} to the firing of '{info.TargetLabel}' "
    + $"(smart scheduling, window {info.WindowMinutes} min)";

  /// <summary>
  /// Makes the smart scheduling request of a Timer booking (feature 189). It reads the stored queue at each booking,
  /// so a saved change applies immediately (research R-004). It gives null when the queue ID is empty, the queue or
  /// the sequence is not found, the read fails, the queue has smart scheduling off, the window is not valid, or the
  /// sequence ignores smart scheduling. A setting problem never fails the step: the booking then keeps the requested time.
  /// </summary>
  private async Task<SmartSchedulingRequest?> ReadSmartSchedulingRequestAsync(string? queueId, string sequenceId) {
    if (string.IsNullOrWhiteSpace(queueId) || _queueRepository is null) return null;
    try {
      var queue = await _queueRepository.GetAsync(queueId!).ConfigureAwait(false);
      if (queue is null || !queue.SmartScheduling
          || !GameBot.Domain.Queues.SmartSchedulingLimits.IsValidWindow(queue.SmartSchedulingWindowMinutes)) {
        return null;
      }
      var sequence = await _sequenceRepository.GetAsync(sequenceId).ConfigureAwait(false);
      if (sequence is null || sequence.IgnoreSmartScheduling) return null;
      return new SmartSchedulingRequest(queue.SmartSchedulingWindowMinutes);
    }
    catch (Exception) {
      // A read problem must not fail the step. The booking keeps the requested time.
      return null;
    }
  }

  private ActionDispatchResult DispatchSelfReschedule(
      SequenceActionPayload action,
      string sequenceId,
      string? originatingQueueId,
      string? sessionId,
      GameBot.Domain.Parameters.ParameterScope scope,
      string? runId,
      SmartSchedulingRequest? smartScheduling = null) {
    var isCancel = SelfReschedulePayload.TryRead(action, out var peek, out _)
      && peek is not null
      && peek.Option == SelfRescheduleOption.Cancel;

    if (string.IsNullOrWhiteSpace(originatingQueueId)) {
      return new ActionDispatchResult(
        "noop",
        "no originating queue, no reschedule performed",
        isCancel ? false : null);
    }

    if (!SelfReschedulePayload.TryRead(action, out var payload, out var parseError) || payload is null) {
      return new ActionDispatchResult("noop", $"self-reschedule not performed: {parseError}");
    }

    // Feature 123: Cancel removes the pending bookings of the owner sequence.
    // Feature 200: an error during the cancel gives the outcome failed (status failure in the execution log),
    // removed false, and the run continues.
    if (payload.Option == SelfRescheduleOption.Cancel) {
      SelfRescheduleCancelResult cancel;
      try {
        cancel = _selfRescheduleCoordinator.CancelSelf(originatingQueueId!, sequenceId);
      }
      catch (Exception ex) {
        if (_logger is not null) SequenceExecutionLog.CancelSelfFailed(_logger, sequenceId, originatingQueueId!, ex);
        return new ActionDispatchResult("failed", $"cancel not performed: {ex.Message}", false);
      }
      return cancel.Outcome switch {
        SelfRescheduleCancelOutcome.Cancelled => new ActionDispatchResult(
          "cancelled",
          $"removed {cancel.RemovedCount} pending booking(s) of this sequence; applies to the current run only",
          true),
        SelfRescheduleCancelOutcome.NotRunning => new ActionDispatchResult(
          "noop",
          "originating queue run no longer active; nothing to cancel",
          false),
        _ => new ActionDispatchResult("noop", "no pending booking of this sequence; nothing to cancel", false)
      };
    }

    // feature 068: when an ocrOffset spec is present (Timer), derive the relative offset at runtime
    // by OCR-reading the on-screen countdown, falling back to the static offset on any failure.
    var timerTimeOfDay = payload.TimerTimeOfDay;
    var timerRelativeOffset = payload.TimerRelativeOffset;
    OcrOffsetResolution? ocrResolution = null;
    if (payload.HasOcrOffset && payload.Option == SelfRescheduleOption.Timer) {
      ocrResolution = _ocrOffsetResolver.Resolve(sessionId, payload.OcrOffset!);
      timerTimeOfDay = null;
      timerRelativeOffset = ocrResolution.EffectiveOffset;
    }

    var schedule = _selfRescheduleCoordinator.ScheduleSelf(
      originatingQueueId!,
      sequenceId,
      payload.Option,
      timerTimeOfDay,
      timerRelativeOffset,
      scope,
      payload.Keep,
      runId,
      payload.Option == SelfRescheduleOption.Timer ? smartScheduling : null);

    if (schedule.Outcome == SelfRescheduleOutcome.NotRunning) {
      return new ActionDispatchResult("noop", "originating queue run no longer active; no reschedule performed");
    }

    // Feature 189: a postponed booking adds its text before "applies to the current run only". The async caller puts
    // the name of the target in place of its ID. A booking that is not postponed keeps the message of before.
    SmartSchedulingLogInfo? smartInfo = null;
    if (schedule.SmartTarget is { } target && schedule.RequestedAt is { } requestedAt && schedule.FireAt is { } bookedAt
        && smartScheduling is not null) {
      smartInfo = new SmartSchedulingLogInfo(requestedAt, bookedAt, target.SequenceId, target.Kind.ToString(), smartScheduling.WindowMinutes);
    }
    var applies = (smartInfo is null ? string.Empty : $"; {PostponedText(smartInfo)}") + "; applies to the current run only";

    var message = ocrResolution is null
      ? $"rescheduled this sequence (option {schedule.Option}, {schedule.ResolvedTiming}){applies}"
      : $"rescheduled this sequence (option {schedule.Option}, {schedule.ResolvedTiming}); {DescribeOcrOffset(ocrResolution)}{applies}";
    if (schedule.KeptPending && schedule.PendingFireAt is { } pendingFireAt) {
      // Feature 125: the booking lost to an earlier pending booking. The step still succeeds.
      message = $"kept the pending booking for {pendingFireAt.ToString("u", CultureInfo.InvariantCulture)} "
        + $"(keep earliest); the new booking ({schedule.ResolvedTiming}) is dropped"
        + (ocrResolution is null ? string.Empty : $"; {DescribeOcrOffset(ocrResolution)}")
        + applies;
    }

    return new ActionDispatchResult("scheduled", message, SmartScheduling: smartInfo);
  }

  // feature 068: renders the offset-source detail for the execution log (FR-007).
  // internal for unit testing the log-message content (SC-004).
  internal static string DescribeOcrOffset(OcrOffsetResolution resolution) {
    if (string.Equals(resolution.Source, OcrOffsetSource.Ocr, StringComparison.Ordinal)) {
      return $"offset source ocr (read '{resolution.RecognizedText}' -> {FormatOffset(resolution.EffectiveOffset)})";
    }

    var readSuffix = string.IsNullOrEmpty(resolution.RecognizedText)
      ? string.Empty
      : $", read '{resolution.RecognizedText}'";
    return $"offset source fallback (reason {resolution.Reason}{readSuffix}, using {FormatOffset(resolution.EffectiveOffset)})";
  }

  private static string FormatOffset(TimeSpan offset) =>
    offset.ToString("c", CultureInfo.InvariantCulture);

  /// <summary>
  /// Routes a non-command sequence action to its handler: <c>reschedule-self</c> to the
  /// coordinator (feature 065), <c>connect-to-game</c> to the session service,
  /// <c>ensure-game-running</c> to its action handler, and primitive inputs (tap/swipe/key)
  /// to the session input pipeline.
  /// </summary>
  internal Task<ActionDispatchResult> DispatchActionAsync(
      SequenceActionPayload action,
      string sequenceId,
      string? originatingQueueId,
      string? sessionId,
      GameBot.Domain.Parameters.ParameterScope scope,
      string? runId,
      CancellationToken ct) {
    if (string.Equals(action.Type, ActionTypes.RescheduleSelf, StringComparison.OrdinalIgnoreCase)) {
      return DispatchSelfRescheduleAsync(action, sequenceId, originatingQueueId, sessionId, scope, runId);
    }

    if (string.Equals(action.Type, ActionTypes.Notify, StringComparison.OrdinalIgnoreCase)) {
      return DispatchNotifyAsync(action, sequenceId, originatingQueueId, ct);
    }

    if (SequenceRunner.IsQuizAction(action)) {
      return DispatchQuizAsync(action, sequenceId, sessionId, runId, ct);
    }

    if (SequenceRunner.IsWaitForStillAction(action)) {
      return DispatchWaitForStillAsync(action, sessionId, ct);
    }

    if (string.Equals(action.Type, ActionTypes.ConnectToGame, StringComparison.OrdinalIgnoreCase)) {
      return DispatchConnectToGameAsync(action, ct);
    }

    if (string.Equals(action.Type, ActionTypes.EnsureGameRunning, StringComparison.OrdinalIgnoreCase)) {
      return DispatchEnsureGameRunningAsync(action, sessionId, ct);
    }

    if (string.Equals(action.Type, ActionTypes.GoToHomeScreen, StringComparison.OrdinalIgnoreCase)) {
      return DispatchGoToHomeScreenAsync(sessionId, ct);
    }

    if (string.Equals(action.Type, ActionTypes.EnsureEmulatorRunning, StringComparison.OrdinalIgnoreCase)) {
      return DispatchEnsureEmulatorRunningAsync(action, ct);
    }

    return DispatchPrimitiveInputAsync(action, sessionId, ct);
  }

  /// <summary>
  /// Routes a <c>WaitForStill</c> step (feature 174) to its handler. A host with no handler, or a session that
  /// cannot be resolved, gives the outcome <c>timeout_elapsed</c> (no frame can be read). The handler waits for the
  /// time limit first when it has no session.
  /// </summary>
  private Task<ActionDispatchResult> DispatchWaitForStillAsync(SequenceActionPayload action, string? sessionId, CancellationToken ct) {
    if (_waitForStill is null) {
      return Task.FromResult(new ActionDispatchResult(
        GameBot.Domain.WaitForStill.WaitForStillOutcomes.TimeoutElapsed, "the screen could not be read"));
    }

    var resolvedSession = TryResolveSessionId(sessionId, action.Type, out var resolved, out _) ? resolved : null;
    return _waitForStill.ExecuteAsync(action, resolvedSession, ct);
  }

  /// <summary>
  /// Routes a <c>quiz-lookup</c> or <c>quiz-learn</c> step (feature 142) to its handler. The step id comes from
  /// <see cref="GameBot.Domain.Quiz.QuizStepScope"/>. A quiz step never fails the sequence: a host with no quiz
  /// handler gives the outcome <c>service_unavailable</c>.
  /// </summary>
  private Task<ActionDispatchResult> DispatchQuizAsync(
      SequenceActionPayload action,
      string sequenceId,
      string? sessionId,
      string? runId,
      CancellationToken ct) {
    var isLookup = string.Equals(action.Type, ActionTypes.QuizLookup, StringComparison.OrdinalIgnoreCase);
    if ((isLookup ? _quizLookup is null : _quizLearn is null)) {
      return Task.FromResult(new ActionDispatchResult(
        GameBot.Domain.Quiz.QuizOutcomes.ServiceUnavailable, "the quiz service is not available on this host"));
    }

    var stepId = GameBot.Domain.Quiz.QuizStepScope.Current ?? action.Type;
    var runKey = string.IsNullOrWhiteSpace(runId) ? "adhoc:" + sequenceId : runId;
    // A session that cannot be resolved gives no screen read, so a lookup gives the outcome unreadable.
    var resolvedSession = TryResolveSessionId(sessionId, action.Type, out var resolved, out _) ? resolved : null;
    return isLookup
      ? _quizLookup!.ExecuteAsync(action, stepId, resolvedSession, runKey, ct)
      : _quizLearn!.ExecuteAsync(action, stepId, resolvedSession, runKey, ct);
  }

  /// <summary>
  /// Handles a <c>connect-to-game</c> sequence step by starting (or restarting) a session for
  /// the game/device named in the step parameters — the same session operation as the
  /// <c>/api/sessions/start</c> endpoint — and then bringing the game to the foreground.
  /// Starting a session only attaches ADB/screen capture; it does not launch the app, so a
  /// connect against a device where the game process is not running would otherwise leave
  /// nothing on screen. After the session is up we reuse the <c>ensure-game-running</c> handler
  /// for its foreground check + best-effort launch. The launch is best-effort: whether the game
  /// was already running or had to be launched (and on non-Windows, where ADB is unavailable),
  /// the connect step still succeeds — the session is attached either way. Returns a
  /// <c>failed</c> outcome — which fails the step and the sequence — only when parameters are
  /// missing or the session itself cannot be started.
  /// </summary>
  private async Task<ActionDispatchResult> DispatchConnectToGameAsync(
      SequenceActionPayload action,
      CancellationToken ct) {
    if (!TryGetString(action.Parameters, "gameId", out var gameId)
        || !TryGetString(action.Parameters, "adbSerial", out var adbSerial)) {
      return new ActionDispatchResult(
        "failed",
        "connect-to-game step requires 'gameId' and 'adbSerial' parameters");
    }

    // Feature 071: when the connect action carries an LDPlayer instance identifier, ensure that
    // emulator instance is running/responsive first. A genuine emulator failure (recovery timeout /
    // instance not found) fails the step before any session is started; success or a neutral
    // unsupported outcome proceeds. Absent an instance identifier, no emulator work happens.
    var emu = await PreheatEmulatorAsync(action, ct).ConfigureAwait(false);
    var preheatFailure = ConnectEmulatorPreheat.FailFastReason(emu);
    if (preheatFailure is not null) {
      return new ActionDispatchResult("failed", preheatFailure);
    }

    string startedSessionId;
    try {
      var started = _sessionService.StartSession(gameId!, adbSerial!, ct);
      startedSessionId = started.SessionId;
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException or ArgumentException) {
      return new ActionDispatchResult(
        "failed",
        $"connect-to-game failed for game '{gameId}' on device '{adbSerial}': {ex.Message}");
    }

    // Launch the game after connecting so a connect on a device where the game is not running
    // actually brings it up. Best-effort: a launch (game_not_running) or unsupported platform
    // does not fail the connect step.
    var launch = await _ensureGameRunning.ExecuteAsync(startedSessionId, ct).ConfigureAwait(false);
    var emulatorNote = ConnectEmulatorPreheat.MessageClause(emu);
    return new ActionDispatchResult(
      "executed",
      $"connected to game '{gameId}' on device '{adbSerial}' (session {startedSessionId}); {emulatorNote}game launch: {launch.ReasonCode}");
  }

  /// <summary>
  /// Runs the feature-070 emulator health-and-recover handler when the connect action carries an
  /// LDPlayer instance identifier (name or index); returns <c>null</c> when none is supplied, so the
  /// connect proceeds unchanged.
  /// </summary>
  private async Task<EnsureEmulatorRunningActionResult?> PreheatEmulatorAsync(
      SequenceActionPayload action,
      CancellationToken ct) {
    if (!EnsureEmulatorRunningArgs.TryFrom(action.Parameters, out var emuArgs)) return null;
    return await _ensureEmulatorRunning.ExecuteAsync(emuArgs, ct).ConfigureAwait(false);
  }

  /// <summary>
  /// Handles an <c>ensure-game-running</c> sequence step through the same handler the command
  /// executor uses for its command-step equivalent. Success means the linked game is the
  /// foreground app; anything else (game not running — a launch is attempted, missing
  /// context/config, unsupported platform) is a <c>failed</c> outcome that fails the step
  /// and stops the sequence.
  /// </summary>
  private async Task<ActionDispatchResult> DispatchEnsureGameRunningAsync(
      SequenceActionPayload action,
      string? sessionId,
      CancellationToken ct) {
    // Feature 129: read the option first. A bad value fails the step and makes no device call.
    if (!EnsureGameRunningPayload.TryRead(action, out var forceRestart, out var readError)) {
      return new ActionDispatchResult("failed", readError ?? EnsureGameRunningPayload.ForceRestartError);
    }

    if (!TryResolveSessionId(sessionId, "ensure-game-running", out var resolvedSessionId, out var resolveError)) {
      return new ActionDispatchResult("failed", resolveError);
    }

    if (forceRestart) {
      var restart = await _ensureGameRunning.RestartAsync(resolvedSessionId!, ct).ConfigureAwait(false);
      return restart.Outcome == EnsureGameRunningOutcome.Restarted
        ? new ActionDispatchResult(StepOutcomeStates.Restarted,"game was stopped and started again; it is in the foreground (restarted)")
        : new ActionDispatchResult("failed", $"ensure-game-running failed: {restart.ReasonCode}");
    }

    var result = await _ensureGameRunning.ExecuteAsync(resolvedSessionId!, ct).ConfigureAwait(false);
    return result.IsSuccess
      ? new ActionDispatchResult("executed", "game is running in the foreground (game_running)")
      : new ActionDispatchResult("failed", $"ensure-game-running failed: {result.ReasonCode}");
  }

  /// <summary>
  /// Handles an <c>ensure-emulator-running</c> sequence step (feature 070) by verifying the target
  /// LDPlayer instance is running and responsive, starting/restarting it via the handler when it is
  /// not. Reads the instance identifier (name or index) and adbSerial from the step parameters.
  /// A healthy/started/restarted outcome — and the neutral unsupported outcomes on hosts that cannot
  /// drive the emulator — succeed the step; a recovery timeout or nonexistent instance fails it.
  /// </summary>
  private async Task<ActionDispatchResult> DispatchEnsureEmulatorRunningAsync(
      SequenceActionPayload action,
      CancellationToken ct) {
    if (!EnsureEmulatorRunningArgs.TryFrom(action.Parameters, out var args)) {
      return new ActionDispatchResult(
        "failed",
        "ensure-emulator-running step requires 'adbSerial' and an instance 'instanceName' or 'instanceIndex'");
    }

    var result = await _ensureEmulatorRunning.ExecuteAsync(args, ct).ConfigureAwait(false);
    return result.IsSuccess || result.IsUnsupported
      ? new ActionDispatchResult("executed", result.Message)
      : new ActionDispatchResult("failed", $"ensure-emulator-running failed: {result.Message}");
  }

  /// <summary>
  /// Resolves the device session a step must act on, delegating to the shared
  /// <see cref="SessionResolver"/> rule (feature 079, FR-006/FR-007).
  /// </summary>
  private bool TryResolveSessionId(string? sessionId, string stepType, out string? resolved, out string error) =>
    SessionResolver.TryResolve(_sessionManager, sessionId, stepType, out resolved, out error);

  // Android KEYCODE_HOME. Pressing it returns the device to the home/main screen without stopping
  // the foreground app, so the game keeps running in the background (feature 069).
  private const int AndroidKeyCodeHome = 3;

  /// <summary>
  /// Handles a <c>go-to-home-screen</c> sequence step by sending the Android HOME key to the session
  /// (feature 069). The game is left running in the background — HOME does not force-stop it. Reuses
  /// the session input pipeline, which retries on Windows/ADB and returns a stub success on
  /// non-Windows or non-ADB sessions (graceful degradation). Returns a <c>failed</c> outcome — which
  /// fails the step and the sequence — when no running session can be resolved or the device rejects
  /// the input.
  /// </summary>
  private async Task<ActionDispatchResult> DispatchGoToHomeScreenAsync(
      string? sessionId,
      CancellationToken ct) {
    if (!TryResolveSessionId(sessionId, "go-to-home-screen", out var resolvedSessionId, out var resolveError)) {
      return new ActionDispatchResult("failed", resolveError);
    }

    var input = new EmulatorInputAction("key", new Dictionary<string, object> { ["keyCode"] = AndroidKeyCodeHome });
    var accepted = await _sessionManager.SendInputsAsync(resolvedSessionId!, new[] { input }, ct).ConfigureAwait(false);
    return accepted > 0
      ? new ActionDispatchResult("executed", "pressed HOME; device returned to the home screen (game left running)")
      : new ActionDispatchResult("failed", $"'go-to-home-screen' input was not accepted by session '{resolvedSessionId}'");
  }

  /// <summary>
  /// Sends a primitive tap/swipe/key sequence step to the emulator session input pipeline.
  /// Returns a <c>failed</c> outcome — which fails the step and the sequence — when the payload
  /// is incomplete, no running session can be resolved, or the device rejects the input.
  /// </summary>
  private async Task<ActionDispatchResult> DispatchPrimitiveInputAsync(
      SequenceActionPayload action,
      string? sessionId,
      CancellationToken ct) {
    if (!TryBuildInputAction(action, out var input, out var error)) {
      return new ActionDispatchResult("failed", error);
    }

    if (!TryResolveSessionId(sessionId, action.Type, out var resolvedSessionId, out var resolveError)) {
      return new ActionDispatchResult("failed", resolveError);
    }

    var accepted = await _sessionManager.SendInputsAsync(resolvedSessionId!, new[] { input! }, ct).ConfigureAwait(false);
    if (accepted == 0) {
      return new ActionDispatchResult(
        "failed",
        $"'{action.Type}' input was not accepted by session '{resolvedSessionId}'");
    }

    // Describe after sending: the session manager applies tap-point jitter by mutating the
    // args in place, so the message reflects the coordinates actually sent to the device.
    return new ActionDispatchResult("executed", DescribeInput(input!));
  }

  private static bool TryBuildInputAction(SequenceActionPayload action, out EmulatorInputAction? input, out string? error) {
    input = null;
    error = null;

    if (string.Equals(action.Type, ActionTypes.Tap, StringComparison.OrdinalIgnoreCase)) {
      if (!TryGetInt(action.Parameters, "x", out var x) || !TryGetInt(action.Parameters, "y", out var y)) {
        error = "tap step requires numeric 'x' and 'y' parameters";
        return false;
      }
      input = new EmulatorInputAction("tap", new Dictionary<string, object> { ["x"] = x, ["y"] = y });
      return true;
    }

    if (string.Equals(action.Type, ActionTypes.Swipe, StringComparison.OrdinalIgnoreCase)) {
      if (!TryGetInt(action.Parameters, "x1", out var x1) || !TryGetInt(action.Parameters, "y1", out var y1)
          || !TryGetInt(action.Parameters, "x2", out var x2) || !TryGetInt(action.Parameters, "y2", out var y2)) {
        error = "swipe step requires numeric 'x1', 'y1', 'x2' and 'y2' parameters";
        return false;
      }
      var swipeArgs = new Dictionary<string, object> { ["x1"] = x1, ["y1"] = y1, ["x2"] = x2, ["y2"] = y2 };
      var durationMs = TryGetInt(action.Parameters, "durationMs", out var duration) ? duration : (int?)null;
      input = new EmulatorInputAction("swipe", swipeArgs, null, durationMs);
      return true;
    }

    if (string.Equals(action.Type, ActionTypes.Key, StringComparison.OrdinalIgnoreCase)) {
      if (TryGetInt(action.Parameters, "keyCode", out var keyCode)) {
        input = new EmulatorInputAction("key", new Dictionary<string, object> { ["keyCode"] = keyCode });
        return true;
      }
      if (TryGetString(action.Parameters, "key", out var key)) {
        input = new EmulatorInputAction("key", new Dictionary<string, object> { ["key"] = key! });
        return true;
      }
      error = "key step requires a 'key' or 'keyCode' parameter";
      return false;
    }

    error = $"action type '{action.Type}' has no input dispatch";
    return false;
  }

  // Parameters arrive as JsonElement from persisted sequences, as CLR primitives from in-process
  // callers, and as strings after {{iteration}} template substitution in loop bodies.
  private static bool TryGetInt(Dictionary<string, object?> parameters, string key, out int value) {
    value = 0;
    if (!parameters.TryGetValue(key, out var raw) || raw is null) return false;
    switch (raw) {
      case JsonElement je when je.ValueKind == JsonValueKind.Number:
        return je.TryGetInt32(out value);
      case JsonElement je when je.ValueKind == JsonValueKind.String:
        return int.TryParse(je.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
      case JsonElement:
        return false;
      case string s:
        return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
      default:
        try {
          value = Convert.ToInt32(raw, CultureInfo.InvariantCulture);
          return true;
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException) {
          return false;
        }
    }
  }

  private static bool TryGetString(Dictionary<string, object?> parameters, string key, out string? value) {
    value = null;
    if (!parameters.TryGetValue(key, out var raw) || raw is null) return false;
    value = raw is JsonElement je
      ? (je.ValueKind == JsonValueKind.String ? je.GetString() : je.ToString())
      : raw.ToString();
    return !string.IsNullOrWhiteSpace(value);
  }

  private static string DescribeInput(EmulatorInputAction input) {
    return input.Type switch {
      "tap" => $"tap({input.Args["x"]},{input.Args["y"]}) sent to emulator",
      "swipe" => $"swipe({input.Args["x1"]},{input.Args["y1"]} -> {input.Args["x2"]},{input.Args["y2"]}) sent to emulator",
      _ => "key input sent to emulator"
    };
  }

  private static async Task<bool> EvaluateImageConditionAsync(
    GameBot.Domain.Commands.Blocks.Condition cond,
    IImageRepository imageRepository,
    IImageVisibleConditionAdapter imageVisibleConditionAdapter,
    CancellationToken token) {
    if (!string.IsNullOrWhiteSpace(cond.TargetId)
        && !await imageRepository.ExistsAsync(cond.TargetId, token).ConfigureAwait(false)) {
      throw new InvalidOperationException("image_unavailable");
    }

    return await imageVisibleConditionAdapter.EvaluateAsync(cond, token).ConfigureAwait(false);
  }

  /// <summary>
  /// Command step types that put input on the device. Only these can make a command "dispatch
  /// nothing": waiting for an image is observational, and the ensure-emulator/ensure-game steps
  /// carry their own reason codes (a deliberately optional readiness gate among them), so neither
  /// says anything about whether a tap landed.
  /// </summary>
  private static bool IsInputBearing(PrimitiveTapStepOutcome outcome) =>
    outcome.StepType is null                       // primitive tap: the only kind that leaves StepType unset
    || string.Equals(outcome.StepType, "key", StringComparison.OrdinalIgnoreCase)
    || string.Equals(outcome.StepType, "swipe", StringComparison.OrdinalIgnoreCase)
    || string.Equals(outcome.StepType, "go-to-home-screen", StringComparison.OrdinalIgnoreCase);

  /// <summary>
  /// Decides whether a finished command actually put input on the device. A command with no
  /// input-bearing steps at all (a pure wait, say) counts as dispatched: it did everything it was
  /// asked to. Cancellation is deliberately NOT reported as a miss — a stopped queue or a tripped
  /// watchdog must keep surfacing as cancellation rather than as a sequence failure.
  /// </summary>
  internal static CommandDispatchOutcome ClassifyDispatch(CommandForceExecutionResult result, CancellationToken ct) {
    var outcome = ClassifyDispatchCore(result, ct);
    var states = ReadStepStates(result);
    return states is null ? outcome : outcome with { StepStates = states };
  }

  /// <summary>
  /// Feature 167: gives the readable state of each top-level step (depth 0) of the command, keyed by
  /// step order. A step of a nested command is not included. A step with another status is not included.
  /// Feature 225: a WaitForImage step that found its image gives image_detected (its status is executed
  /// and its reason is image_detected).
  /// Gives null when no step has a readable state.
  /// </summary>
  private static Dictionary<int, string>? ReadStepStates(CommandForceExecutionResult result) {
    Dictionary<int, string>? states = null;
    foreach (var step in result.StepOutcomes) {
      if (step.Depth != 0) continue;
      var state = StateOf(step);
      if (state is null) continue;
      states ??= new Dictionary<int, string>();
      states.TryAdd(step.StepOrder, state);
    }

    return states;
  }

  /// <summary>
  /// Gives the state of one step outcome. A found wait has the status executed and the reason
  /// image_detected, so it gives image_detected. Another outcome gives its status when the status is
  /// an allowed state. Else gives null.
  /// </summary>
  private static string? StateOf(PrimitiveTapStepOutcome outcome) {
    if (string.Equals(outcome.StepType, "waitForImage", StringComparison.OrdinalIgnoreCase)
        && string.Equals(outcome.Status, "executed", StringComparison.OrdinalIgnoreCase)
        && string.Equals(outcome.Reason, CommandStepOutcomeStates.ImageDetected, StringComparison.OrdinalIgnoreCase)) {
      return CommandStepOutcomeStates.ImageDetected;
    }

    return CommandStepOutcomeStates.IsAllowed(outcome.Status) ? outcome.Status.ToLowerInvariant() : null;
  }

  private static CommandDispatchOutcome ClassifyDispatchCore(CommandForceExecutionResult result, CancellationToken ct) {
    if (ct.IsCancellationRequested) return CommandDispatchOutcome.Executed;

    var inputSteps = result.StepOutcomes.Where(IsInputBearing).ToList();
    if (inputSteps.Count == 0) return CommandDispatchOutcome.Executed;
    if (inputSteps.Any(o => string.Equals(o.Status, "executed", StringComparison.OrdinalIgnoreCase)))
      return CommandDispatchOutcome.Executed;
    if (inputSteps.Any(o => string.Equals(o.Status, "cancelled", StringComparison.OrdinalIgnoreCase)))
      return CommandDispatchOutcome.Executed;

    var first = inputSteps[0];
    return new CommandDispatchOutcome(false, first.Reason ?? first.Status);
  }

  private static IEnumerable<SequenceStep> FlattenSequenceSteps(IEnumerable<SequenceStep> steps) {
    foreach (var step in steps) {
      yield return step;
      foreach (var child in FlattenSequenceSteps(step.Body)) {
        yield return child;
      }
      // Issue #221: also find the steps of an If else branch.
      if (step.ElseBody is not null) {
        foreach (var child in FlattenSequenceSteps(step.ElseBody)) {
          yield return child;
        }
      }
    }
  }
}

internal static partial class SequenceExecutionLog {
  [LoggerMessage(EventId = 1130, Level = LogLevel.Warning, Message = "Could not close abandoned sequence execution-log entry {ExecutionId}; it will keep reading as running")]
  public static partial void AbandonedFinalizeFailed(ILogger logger, string ExecutionId, Exception ex);

  [LoggerMessage(EventId = 1177, Level = LogLevel.Warning, Message = "Could not write the step log of the sequence entry {ExecutionId} that ended early; the entry keeps its summary only.")]
  public static partial void PartialStepLogFailed(ILogger logger, string ExecutionId, Exception ex);

  [LoggerMessage(EventId = 1178, Level = LogLevel.Warning, Message = "Session {SessionId}: a step failed with capture_transparent. The device is not live (capture_transparent) until the capture loop gives normal captures for longer than TransparentClearMs.")]
  public static partial void TransparentFaultRecorded(ILogger logger, string SessionId);

  [LoggerMessage(EventId = 1137,Level = LogLevel.Warning, Message = "Sequence {SequenceId} could not cancel its pending bookings in queue {QueueId}. The step has the outcome failed and the run continues.")]
  public static partial void CancelSelfFailed(ILogger logger, string SequenceId, string QueueId, Exception ex);
}
