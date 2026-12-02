using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GameBot.Domain.Commands;
using GameBot.Domain.Images;
using GameBot.Domain.Queues;
using GameBot.Domain.QueueSettings;
using GameBot.Domain.QueueTemplates;
using GameBot.Domain.Services;
using GameBot.Service.Endpoints;
using Microsoft.Extensions.Logging;

namespace GameBot.Service.Services.QueueExecution;

/// <summary>The result of a read of the differences, or of an apply (feature 171).</summary>
internal enum LiveApplyStatus {
  /// <summary>The differences were read.</summary>
  Ok,

  /// <summary>The selected differences are in the queue.</summary>
  Applied,

  /// <summary>No queue has this ID.</summary>
  QueueNotFound,

  /// <summary>The queue has no linked template, or the template does not exist.</summary>
  NoTemplate,

  /// <summary>The queue has no run that the apply can reach (not running, or the run is starting).</summary>
  NotRunning,

  /// <summary>The template or the run has entries with no ID. The operator upgrades the template first (FR-028).</summary>
  NeedsUpgrade,

  /// <summary>The queue is not in the state "paused" (FR-012).</summary>
  NotPaused,

  /// <summary>The template changed after the operator read the differences (FR-019).</summary>
  TemplateChanged,

  /// <summary>Another apply runs for this queue (FR-020).</summary>
  ApplyInProgress,

  /// <summary>A selected key is not a difference of this token.</summary>
  UnknownKey,

  /// <summary>The new entries are not valid. The queue is unchanged (FR-015, FR-016).</summary>
  Invalid
}

/// <summary>The result of the read of the differences of a queue.</summary>
internal sealed class LiveDiffOutcome {
  public LiveApplyStatus Status { get; init; }
  public string QueueId { get; init; } = string.Empty;
  public string TemplateId { get; init; } = string.Empty;
  public TemplateDiffResult? Diff { get; init; }

  /// <summary>The run handle, for the automatic apply state of the response (feature 217).</summary>
  public QueueRunHandle? Handle { get; init; }
}

/// <summary>The result of an apply.</summary>
internal sealed class LiveApplyOutcome {
  public LiveApplyStatus Status { get; init; }
  public IReadOnlyList<string> Applied { get; init; } = Array.Empty<string>();
  public int PlanVersion { get; init; }
  public IReadOnlyList<string> UnknownKeys { get; init; } = Array.Empty<string>();
  public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();
  public IReadOnlyList<ParameterValidationIssue> Issues { get; init; } = Array.Empty<ParameterValidationIssue>();
}

/// <summary>
/// Applies selected differences between the linked template and a paused queue (feature 171). The change is atomic:
/// the service builds the new entries off to the side, checks them, and only then swaps the run plan and the runtime
/// entries. If a check fails, the queue stays as it was (FR-015). A pause, an apply, and a resume never move a timer:
/// an entry with no selected difference keeps its consumed state (FR-008, FR-009).
/// </summary>
internal sealed partial class QueueLiveApplyService {
  private readonly IQueueRepository _queues;
  private readonly IQueueTemplateRepository _templates;
  private readonly ISequenceRepository _sequences;
  private readonly ICommandRepository _commands;
  private readonly IImageRepository _images;
  private readonly IQueueRunRegistry _runs;
  private readonly IQueueRuntimeStore _runtime;
  private readonly ILogger<QueueLiveApplyService> _logger;
  private readonly TimeProvider _time;

  public QueueLiveApplyService(
      IQueueRepository queues,
      IQueueTemplateRepository templates,
      ISequenceRepository sequences,
      ICommandRepository commands,
      IImageRepository images,
      IQueueRunRegistry runs,
      IQueueRuntimeStore runtime,
      ILogger<QueueLiveApplyService> logger,
      TimeProvider? timeProvider = null) {
    _queues = queues;
    _templates = templates;
    _sequences = sequences;
    _commands = commands;
    _images = images;
    _runs = runs;
    _runtime = runtime;
    _logger = logger;
    _time = timeProvider ?? TimeProvider.System;
  }

  /// <summary>Reads the differences between the run of a queue and its linked template. It changes nothing.</summary>
  public async Task<LiveDiffOutcome> GetDiffAsync(string queueId) {
    var context = await ResolveAsync(queueId).ConfigureAwait(false);
    if (context.Failure is { } failure) return new LiveDiffOutcome { Status = failure, QueueId = queueId };

    var names = await SequenceNamesAsync().ConfigureAwait(false);
    var diff = QueueTemplateDiff.Compute(context.Schedule!.Plan, context.Template!, names);
    return new LiveDiffOutcome { Status = LiveApplyStatus.Ok, QueueId = queueId, TemplateId = context.Template!.Id, Diff = diff, Handle = context.Handle };
  }

  /// <summary>Applies the selected differences to the paused queue.</summary>
  /// <param name="queueId">The queue.</param>
  /// <param name="baseToken">The token of the template that the operator reviewed.</param>
  /// <param name="selectedKeys">The keys of the selected differences.</param>
  public async Task<LiveApplyOutcome> ApplyAsync(string queueId, string? baseToken, IReadOnlyCollection<string> selectedKeys, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(selectedKeys);
    var context = await ResolveAsync(queueId).ConfigureAwait(false);
    if (context.Failure is { } failure) return new LiveApplyOutcome { Status = failure };

    var handle = context.Handle!;
    var schedule = context.Schedule!;
    var template = context.Template!;

    // The needs-upgrade refusal comes before the pause check: the operator must upgrade the template whatever the state is.
    if (template.NeedsUpgrade || schedule.Plan.HasIndexKeys) return new LiveApplyOutcome { Status = LiveApplyStatus.NeedsUpgrade };
    if (handle.OperatorPause != OperatorPauseState.Paused) return new LiveApplyOutcome { Status = LiveApplyStatus.NotPaused };
    if (!handle.TryEnterApply()) return new LiveApplyOutcome { Status = LiveApplyStatus.ApplyInProgress };
    try {
      var plan = schedule.Plan;
      var names = await SequenceNamesAsync().ConfigureAwait(false);
      var diff = QueueTemplateDiff.Compute(plan, template, names);
      if (!string.Equals(diff.BaseToken, baseToken, StringComparison.Ordinal)) {
        return new LiveApplyOutcome { Status = LiveApplyStatus.TemplateChanged };
      }

      var known = new HashSet<string>(diff.Differences.Select(d => d.Key), StringComparer.Ordinal);
      var unknown = selectedKeys.Where(k => !known.Contains(k)).Distinct(StringComparer.Ordinal).ToList();
      if (unknown.Count > 0) return new LiveApplyOutcome { Status = LiveApplyStatus.UnknownKey, UnknownKeys = unknown };

      var selected = new HashSet<string>(selectedKeys, StringComparer.Ordinal);
      // An empty selection applies nothing: the plan keeps its version, so the run loop has nothing to read again.
      if (selected.Count == 0) return new LiveApplyOutcome { Status = LiveApplyStatus.Applied, PlanVersion = plan.Version };
      return await BuildAndSwapAsync(queueId, schedule, plan, template, names, selected, ct).ConfigureAwait(false);
    }
    finally {
      handle.ExitApply();
    }
  }


  /// <summary>
  /// Applies all differences between the linked template and the run, with no operator pause and no token (feature 217).
  /// The caller makes sure that no firing group is in flight (a gate of the run loop, or a run that waits in a pause).
  /// It uses the same build, check, and swap as the manual apply, so a failed check leaves the queue as it was.
  /// Returns null when nothing was done: the queue has no live run or no template, or the apply lock was busy (the request
  /// then goes back, and the next gate tries again). Otherwise the result is also on <see cref="QueueRunHandle.LastAutoApply"/>.
  /// </summary>
  public async Task<AutoApplyResult?> AutoApplyAsync(string queueId, AutoApplyCaller caller, CancellationToken ct = default) {
    var context = await ResolveAsync(queueId).ConfigureAwait(false);
    if (context.Failure is not null) return null;

    var handle = context.Handle!;
    var schedule = context.Schedule!;
    var template = context.Template!;

    if (template.NeedsUpgrade || schedule.Plan.HasIndexKeys) {
      return Record(handle, AutoApplyState.NeedsUpgrade, 0, Array.Empty<string>());
    }
    if (!handle.TryEnterApply()) {
      handle.PutBackAutoApplyRequest(_time.GetLocalNow());
      return null;
    }
    try {
      var plan = schedule.Plan;
      var names = await SequenceNamesAsync().ConfigureAwait(false);
      var diff = QueueTemplateDiff.Compute(plan, template, names);
      if (diff.Differences.Count == 0) return Record(handle, AutoApplyState.NothingToApply, 0, Array.Empty<string>());

      var selected = new HashSet<string>(diff.Differences.Select(d => d.Key), StringComparer.Ordinal);
      var outcome = await BuildAndSwapAsync(queueId, schedule, plan, template, names, selected, ct).ConfigureAwait(false);
      if (outcome.Status == LiveApplyStatus.Applied) {
        LogAutoApplied(_logger, queueId, outcome.Applied.Count, caller, outcome.PlanVersion);
        return Record(handle, AutoApplyState.Applied, outcome.Applied.Count, Array.Empty<string>());
      }

      var errors = outcome.Errors.Concat(outcome.Issues.Select(i => i.Message)).ToList();
      if (errors.Count == 0) errors.Add("The template changes are not valid.");
      if (_logger.IsEnabled(LogLevel.Warning)) LogAutoApplyFailed(_logger, queueId, string.Join(" ", errors));
      return Record(handle, AutoApplyState.Failed, 0, errors);
    }
    finally {
      handle.ExitApply();
    }
  }

  private AutoApplyResult Record(QueueRunHandle handle, AutoApplyState state, int count, IReadOnlyList<string> errors) {
    var result = new AutoApplyResult(_time.GetLocalNow(), state, count, errors);
    handle.RecordAutoApply(result);
    return result;
  }

  // The build, the check, and the swap of a selection of differences. The manual and the automatic apply share it
  // (feature 217). The caller holds the apply lock.
  private async Task<LiveApplyOutcome> BuildAndSwapAsync(
      string queueId, QueueRunSchedule schedule, QueueRunPlan plan, QueueTemplate template,
      IReadOnlyDictionary<string, string> names, HashSet<string> selected, CancellationToken ct) {
    var built = QueueLiveApplyBuilder.Build(plan, template, selected);

    var (errors, issues) = await ValidateAsync(built.TouchedEntries, names, ct).ConfigureAwait(false);
    if (errors.Count > 0 || issues.Count > 0) {
      return new LiveApplyOutcome { Status = LiveApplyStatus.Invalid, Errors = errors, Issues = issues };
    }

    // Nothing after this point can fail: both swaps work on memory only.
    var newPlan = QueueRunPlan.FromAll(built.AllEntries, built.AllKeys, plan.Version + 1);
    schedule.SwapPlan(newPlan, built.DroppedKeys, built.ClearedKeys);
    _runtime.ReplaceEntries(queueId, built.AllEntries.Select(e => new QueueEntry { EntryId = e.EntryId, SequenceId = e.SequenceId }));

    var applied = selected.OrderBy(k => k, StringComparer.Ordinal).ToList();
    var appliedText = string.Join(", ", applied);
    LogApplied(_logger, queueId, newPlan.Version, applied.Count, appliedText);
    return new LiveApplyOutcome { Status = LiveApplyStatus.Applied, Applied = applied, PlanVersion = newPlan.Version };
  }

  private sealed class Context {
    public LiveApplyStatus? Failure { get; init; }
    public QueueRunHandle? Handle { get; init; }
    public QueueRunSchedule? Schedule { get; init; }
    public QueueTemplate? Template { get; init; }
  }

  private async Task<Context> ResolveAsync(string queueId) {
    var queue = await _queues.GetAsync(queueId).ConfigureAwait(false);
    if (queue is null) return new Context { Failure = LiveApplyStatus.QueueNotFound };
    if (string.IsNullOrEmpty(queue.LinkedTemplateId)) return new Context { Failure = LiveApplyStatus.NoTemplate };
    var template = await _templates.GetAsync(queue.LinkedTemplateId).ConfigureAwait(false);
    if (template is null) return new Context { Failure = LiveApplyStatus.NoTemplate };
    if (_runtime.GetStatus(queueId) != QueueExecutionStatus.Running || !_runs.TryGet(queueId, out var handle) || handle.Schedule is null) {
      return new Context { Failure = LiveApplyStatus.NotRunning };
    }
    return new Context { Handle = handle, Schedule = handle.Schedule, Template = template };
  }

  private async Task<IReadOnlyDictionary<string, string>> SequenceNamesAsync() {
    var all = await _sequences.ListAsync().ConfigureAwait(false);
    return all.ToDictionary(s => s.Id, s => s.Name, StringComparer.Ordinal);
  }

  // The template passed these checks when it was saved. The apply checks the entries again, because a sequence or an
  // image can be gone since then (FR-016).
  private async Task<(List<string> Errors, List<ParameterValidationIssue> Issues)> ValidateAsync(
      IReadOnlyList<QueueTemplateEntry> touched, IReadOnlyDictionary<string, string> sequenceNames, CancellationToken ct) {
    var errors = new List<string>();
    var issues = new List<ParameterValidationIssue>();
    if (touched.Count == 0) return (errors, issues);

    var candidate = new QueueTemplate { Id = "apply", Name = "apply" };
    for (var i = 0; i < touched.Count; i++) {
      var entry = touched[i];
      if (!sequenceNames.ContainsKey(entry.SequenceId)) {
        errors.Add($"The entry {entry.EntryId} uses a sequence that does not exist: '{entry.SequenceId}'.");
        continue;
      }

      var timerError = QueueTemplateRules.ValidateTimerFields(entry.ScheduleType, entry.TimerTimeOfDay.HasValue, entry.TimerRelativeOffset.HasValue);
      if (timerError is not null) errors.Add($"The entry {entry.EntryId} {timerError}.");

      foreach (var bad in QueueTemplateRules.ValidateParameterNames(entry.ParameterValues)) {
        issues.Add(new ParameterValidationIssue(ParameterValidationCodes.InvalidValueName, $"Entry {entry.EntryId}: {bad.Error}.", null, bad.Name, i));
      }
      candidate.Entries.Add(entry);
    }

    if (errors.Count == 0 && issues.Count == 0) {
      issues.AddRange(await QueueTemplatesEndpoints.FindUnknownImageReferencesAsync(candidate, _sequences, _commands, _images, ct).ConfigureAwait(false));
    }
    return (errors, issues);
  }

  [LoggerMessage(EventId = 1136, Level = LogLevel.Information, Message = "Queue {QueueId} got template changes while paused (plan version {PlanVersion}, {Count} differences): {Keys}")]
  private static partial void LogApplied(ILogger logger, string queueId, int planVersion, int count, string keys);

  [LoggerMessage(EventId = 1174, Level = LogLevel.Information, Message = "Queue {QueueId} got {Count} template changes automatically ({Caller}, plan version {PlanVersion})")]
  private static partial void LogAutoApplied(ILogger logger, string queueId, int count, AutoApplyCaller caller, int planVersion);

  [LoggerMessage(EventId = 1175, Level = LogLevel.Warning, Message = "Queue {QueueId} could not get the template changes automatically: {Errors}")]
  private static partial void LogAutoApplyFailed(ILogger logger, string queueId, string errors);
}
