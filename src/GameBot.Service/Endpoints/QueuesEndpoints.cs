using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GameBot.Domain.Commands;
using GameBot.Domain.Games;
using GameBot.Domain.Notifications;
using GameBot.Domain.Queues;
using GameBot.Domain.QueueTemplates;
using GameBot.Emulator.Session;
using GameBot.Service.Contracts.Queues;
using GameBot.Service.Services.Liveness;
using GameBot.Service.Services.Notifications;
using GameBot.Service.Services.QueueExecution;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GameBot.Service.Endpoints;

internal static class QueuesEndpoints {
  public static IEndpointRouteBuilder MapQueueEndpoints(this IEndpointRouteBuilder app) {
    var group = app.MapGroup(ApiRoutes.Queues).WithTags("Queues");

    group.MapPost("", async (CreateQueueRequest? req, IQueueRepository repo, IQueueRuntimeStore runtime, IOptions<FailureNotificationOptions> notifyOptions) => {
      var name = req?.Name?.Trim();
      if (string.IsNullOrWhiteSpace(name)) return Error(400, "invalid_request", "name is required");
      var serial = req?.EmulatorSerial?.Trim();
      if (string.IsNullOrWhiteSpace(serial)) return Error(400, "invalid_request", "emulatorSerial is required");
      if (req!.EmulatorInstanceIndex is < 0) return Error(400, "invalid_request", "emulatorInstanceIndex must be >= 0");
      if (!QueueFailurePolicyMapping.TryMap(req.FailurePolicy, notifyOptions.Value, out var createPolicy, out var policyError))
        return Error(400, "invalid_request", policyError!);
      var createInstanceName = NormalizeInstanceName(req.EmulatorInstanceName);
      if (!QueueDeviceRecoveryMapping.TryMap(req.DeviceRecovery, createInstanceName, out var createRecovery, out var recoveryError))
        return Error(400, "invalid_request", recoveryError!);
      var createLevel = NotificationLevel.None;
      if (req.NotificationLevel is not null && !NotificationLevelText.TryParse(req.NotificationLevel, out createLevel))
        return LevelError();
      if (SmartSchedulingWindowError(req.SmartSchedulingWindowMinutes) is { } createWindowError)
        return Error(400, "invalid_request", createWindowError);

      var created = await repo.CreateAsync(new ExecutionQueue {
        Name = name,
        EmulatorSerial = serial,
        CycleExecution = req.CycleExecution,
        PauseWhenIdle = req.PauseWhenIdle,
        IdleThresholdSeconds = CoerceThreshold(req.IdleThresholdSeconds),
        EmulatorInstanceName = createInstanceName,
        EmulatorInstanceIndex = req.EmulatorInstanceIndex,
        FailurePolicy = createPolicy,
        DeviceRecovery = createRecovery,
        ResumeOnServiceStart = req.ResumeOnServiceStart,
        NotificationLevel = createLevel,
        SmartScheduling = req.SmartScheduling ?? false,
        SmartSchedulingWindowMinutes = req.SmartSchedulingWindowMinutes ?? SmartSchedulingLimits.DefaultWindowMinutes
      }).ConfigureAwait(false);
      return Results.Created($"{ApiRoutes.Queues}/{created.Id}", BuildResponse(created, runtime));
    }).WithName("CreateQueue");

    group.MapGet("", async (IQueueRepository repo, IQueueRuntimeStore runtime, IQueueRunRegistry runs) => {
      var list = await repo.ListAsync().ConfigureAwait(false);
      var resp = list.Select(q => {
        var item = BuildResponse(q, runtime);
        if (TryGetLiveRun(q.Id, runtime, runs, out var handle)) {
          item.OperatorPause = OperatorPauseName(handle.OperatorPause);
          item.DeviceLiveness = handle.Liveness.Snapshot().MarkState;
          item.FailurePolicyPaused = handle.IsPolicyPaused;
        }
        return item;
      }).ToList();
      return Results.Ok(resp);
    }).WithName("ListQueues");

    group.MapGet("{id}", async (string id, IQueueRepository repo, IQueueRuntimeStore runtime, ISequenceRepository sequences, IQueueTemplateRepository templates, IGameRepository games, IQueueRunRegistry runs, ISequenceRunStatisticsStore stats, ISessionManager sessionManager, ISessionLivenessService liveness, TimeProvider time) => {
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();
      await MaybeAutoLoadAsync(queue, repo, runtime, templates).ConfigureAwait(false);
      return Results.Ok(await BuildDetailAsync(queue, runtime, sequences, templates, games, stats, runs, new DeviceLivenessReader(sessionManager, liveness, time)).ConfigureAwait(false));
    }).WithName("GetQueue");

    // Live monitor (feature 072): read-only snapshot of what a running queue is doing now and next.
    // Returns 200 with running:false (not 404/409) when the queue exists but is not running, so the
    // client can render the "not running / run ended" state and the last outcome. Safe to poll.
    group.MapGet("{id}/monitor", async (string id, IQueueRepository repo, IQueueMonitorService monitor, ISessionManager sessionManager) => {
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();
      var snapshot = await monitor.BuildAsync(id).ConfigureAwait(false);
      var response = ProjectMonitor(snapshot);
      // Feature 239: a recovery removes a session before the handle gets the new one. A link to it would fail.
      if (response.SessionId is { } sessionId && sessionManager.GetSession(sessionId) is null) response.SessionId = null;
      return Results.Ok(response);
    }).WithName("GetQueueMonitor");

    // Recent completed cycles of the current run (feature 086, issue #180). Readable WHILE the queue
    // runs — which is the whole point: the execution log's run detail only fills in after a stop, so
    // diagnosing a cycling queue used to require destroying the condition under investigation.
    // Same contract as {id}/monitor: 200 with running:false for a known but stopped queue (never
    // 404/409), so a polling client renders a state instead of handling an error. Safe to poll.
    group.MapGet("{id}/cycles", async (string id, int? limit, IQueueRepository repo, IQueueRuntimeStore runtime, ISequenceRepository sequences, IQueueRunRegistry runs) => {
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();
      var resp = new QueueCyclesResponse { QueueId = id };
      if (TryGetLiveRun(id, runtime, runs, out var handle)) {
        resp.Running = true;
        var allSequences = await sequences.ListAsync().ConfigureAwait(false);
        var namesById = allSequences.ToDictionary(s => s.Id, s => s.Name, StringComparer.Ordinal);
        // Out-of-range limits clamp rather than fail, so a careless caller still gets an answer.
        ProjectCycles(resp, handle, QueueCycleLedger.ClampLimit(limit ?? QueueCycleLedger.DefaultCycleLimit), namesById);
      }
      return Results.Ok(resp);
    }).WithName("GetQueueCycles");

    group.MapPut("{id}", async (string id, UpdateQueueRequest? req, IQueueRepository repo, IQueueRuntimeStore runtime, IOptions<FailureNotificationOptions> notifyOptions, INotificationDispatcher notifications) => {
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();
      // Feature 173: a running queue accepts new settings. The saved settings apply at the next start, but
      // device recovery applies at the next liveness check of the run (feature 199). The emulator is not part of this request.
      var name = req?.Name?.Trim();
      if (string.IsNullOrWhiteSpace(name)) return Error(400, "invalid_request", "name is required");
      if (req!.EmulatorInstanceIndex is < 0) return Error(400, "invalid_request", "emulatorInstanceIndex must be >= 0");
      if (!QueueFailurePolicyMapping.TryMap(req.FailurePolicy, notifyOptions.Value, out var updatePolicy, out var updatePolicyError))
        return Error(400, "invalid_request", updatePolicyError!);
      // Feature 199: an absent deviceRecovery keeps the stored settings. An explicit null clears them.
      var updateInstanceName = NormalizeInstanceName(req.EmulatorInstanceName);
      QueueDeviceRecovery? updateRecovery;
      if (req.DeviceRecoverySpecified) {
        if (!QueueDeviceRecoveryMapping.TryMap(req.DeviceRecovery, updateInstanceName, out updateRecovery, out var updateRecoveryError))
          return Error(400, "invalid_request", updateRecoveryError!);
      }
      else {
        updateRecovery = queue.DeviceRecovery;
        var keptError = QueueDeviceRecoveryValidator.Validate(updateRecovery, updateInstanceName);
        if (keptError is not null) return Error(400, "invalid_request", keptError);
      }
      // Feature 120 (FR-021): an absent level keeps the stored level.
      var updateLevel = queue.NotificationLevel;
      if (req.NotificationLevel is not null && !NotificationLevelText.TryParse(req.NotificationLevel, out updateLevel))
        return LevelError();
      if (SmartSchedulingWindowError(req.SmartSchedulingWindowMinutes) is { } updateWindowError)
        return Error(400, "invalid_request", updateWindowError);
      queue.FailurePolicy = updatePolicy;
      queue.DeviceRecovery = updateRecovery;
      queue.Name = name;
      queue.CycleExecution = req.CycleExecution;
      queue.PauseWhenIdle = req.PauseWhenIdle;
      queue.IdleThresholdSeconds = CoerceThreshold(req.IdleThresholdSeconds);
      queue.EmulatorInstanceName = updateInstanceName;
      queue.EmulatorInstanceIndex = req.EmulatorInstanceIndex;
      queue.ResumeOnServiceStart = req.ResumeOnServiceStart;
      queue.NotificationLevel = updateLevel;
      // Feature 189: an absent member keeps the stored value. A saved change applies to the next booking of a running queue.
      if (req.SmartScheduling is { } smart) queue.SmartScheduling = smart;
      if (req.SmartSchedulingWindowMinutes is { } window) queue.SmartSchedulingWindowMinutes = window;
      var saved = await repo.UpdateAsync(queue).ConfigureAwait(false);
      if (updateLevel == NotificationLevel.None) notifications.ResetStreaks(saved.Id);
      return Results.Ok(BuildResponse(saved, runtime));
    }).WithName("UpdateQueue");

    // Feature 120: sets the notification level of one queue. The new level applies to the next
    // sequence that ends in the queue. Level none closes the open failure streaks of the queue at once.
    // The body is read by hand, so a bad body gives 400 and never 500.
    group.MapPut("{id}/notification-level", async (string id, HttpRequest request, IQueueRepository repo, IQueueRuntimeStore runtime, INotificationDispatcher notifications) => {
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();
      SetNotificationLevelRequest? body;
      try {
        body = await request.ReadFromJsonAsync<SetNotificationLevelRequest>().ConfigureAwait(false);
      }
      catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException) {
        return LevelError();
      }
      if (!NotificationLevelText.TryParse(body?.Level, out var level)) return LevelError();
      queue.NotificationLevel = level;
      var saved = await repo.UpdateAsync(queue).ConfigureAwait(false);
      if (level == NotificationLevel.None) notifications.ResetStreaks(saved.Id);
      return Results.Ok(BuildResponse(saved, runtime));
    }).WithName("SetQueueNotificationLevel");

    // Duplicate (feature 083): a 1:1 copy of the source queue's configuration and currently
    // loaded entries under a new, required-to-differ name. Never mutates the source; the
    // duplicate is always created stopped since a brand-new queue ID has no runtime status yet.
    // The emulator fields are the one exception to "1:1 copy": the caller resubmits them
    // (pre-filled from the source by the client) so a duplicate can target a different
    // emulator/instance, but unlike the name they are allowed to come back unchanged.
    group.MapPost("{id}/duplicate", async (string id, DuplicateQueueRequest? req, IQueueRepository repo, IQueueRuntimeStore runtime) => {
      var source = await repo.GetAsync(id).ConfigureAwait(false);
      if (source is null) return NotFound();
      var name = req?.Name?.Trim();
      if (string.IsNullOrWhiteSpace(name)) return Error(400, "invalid_request", "name is required");
      if (string.Equals(name, source.Name, StringComparison.Ordinal))
        return Error(400, "invalid_request", "name must differ from the original queue's name");
      var serial = req?.EmulatorSerial?.Trim();
      if (string.IsNullOrWhiteSpace(serial)) return Error(400, "invalid_request", "emulatorSerial is required");
      if (req!.EmulatorInstanceIndex is < 0) return Error(400, "invalid_request", "emulatorInstanceIndex must be >= 0");
      // Feature 121: the copy keeps deviceRecovery. The new instance name must still fit the settings.
      var copyInstanceName = NormalizeInstanceName(req.EmulatorInstanceName);
      var copyRecovery = QueueDeviceRecoveryMapping.Clone(source.DeviceRecovery);
      var copyRecoveryError = QueueDeviceRecoveryValidator.Validate(copyRecovery, copyInstanceName);
      if (copyRecoveryError is not null) return Error(400, "invalid_request", copyRecoveryError);

      var created = await repo.CreateAsync(new ExecutionQueue {
        Name = name,
        EmulatorSerial = serial,
        CycleExecution = source.CycleExecution,
        PauseWhenIdle = source.PauseWhenIdle,
        IdleThresholdSeconds = CoerceThreshold(source.IdleThresholdSeconds),
        DeviceRecovery = copyRecovery,
        EmulatorInstanceName = copyInstanceName,
        EmulatorInstanceIndex = req.EmulatorInstanceIndex,
        LinkedTemplateId = source.LinkedTemplateId,
        LinkedGameId = source.LinkedGameId,
        // Part of the "1:1 copy of configuration" contract (feature 083): a duplicated roster that
        // silently lost its escalation policy would be exactly the silent-failure case this
        // feature exists to prevent. Copied by value so the two queues stay independent.
        FailurePolicy = QueueFailurePolicyMapping.Clone(source.FailurePolicy),
        ResumeOnServiceStart = source.ResumeOnServiceStart,
        SmartScheduling = source.SmartScheduling,
        SmartSchedulingWindowMinutes = source.SmartSchedulingWindowMinutes
        // Feature 120: the duplicate keeps the default level none.
      }).ConfigureAwait(false);

      var sourceEntries = runtime.GetEntries(id).Select(e => e.SequenceId);
      runtime.SetEntries(created.Id, sourceEntries);

      return Results.Created($"{ApiRoutes.Queues}/{created.Id}", BuildResponse(created, runtime));
    }).WithName("DuplicateQueue");

    group.MapDelete("{id}", async (string id, IQueueRepository repo, IQueueRuntimeStore runtime, ISequenceRunStatisticsStore stats, INotificationDispatcher notifications, ISentAlertStore sentAlerts, GameBot.Domain.Queues.IQueueResumeStateStore resumeState) => {
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();
      if (runtime.GetStatus(id) == QueueExecutionStatus.Running)
        return Error(409, "queue_running", "Stop the queue before deleting.");
      await repo.DeleteAsync(id).ConfigureAwait(false);
      // Feature 226: the saved resume state of a deleted queue goes too.
      await resumeState.DeleteAsync(id).ConfigureAwait(false);
      // Feature 105: the statistics of a deleted queue go too.
      await stats.DeleteQueueAsync(id).ConfigureAwait(false);
      // Feature 137: the sent-alert records of the queue go too.
      await sentAlerts.DeleteQueueAsync(id).ConfigureAwait(false);
      runtime.Remove(id);
      // Feature 120 (FR-023): the worker removes the failure streaks of the deleted queue.
      notifications.ResetStreaks(id);
      return Results.NoContent();
    }).WithName("DeleteQueue");

    group.MapPost("{id}/entries", async (string id, AddQueueEntryRequest? req, IQueueRepository repo, IQueueRuntimeStore runtime, ISequenceRepository sequences) => {
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();
      if (runtime.GetStatus(id) == QueueExecutionStatus.Running)
        return Error(409, "queue_running", RunningEntriesMessage);
      var sequenceId = req?.SequenceId?.Trim();
      if (string.IsNullOrWhiteSpace(sequenceId)) return Error(400, "invalid_request", "sequenceId is required");
      var entry = runtime.AddEntry(id, sequenceId);
      var resolved = await sequences.GetAsync(sequenceId).ConfigureAwait(false);
      return Results.Created($"{ApiRoutes.Queues}/{id}/entries/{entry.EntryId}", ProjectEntry(entry, resolved?.Name));
    }).WithName("AddQueueEntry");

    group.MapPut("{id}/entries", async (string id, ReplaceQueueEntriesRequest? req, IQueueRepository repo, IQueueRuntimeStore runtime, ISequenceRepository sequences, IQueueTemplateRepository templates, IGameRepository games, ISequenceRunStatisticsStore stats) => {
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();
      if (runtime.GetStatus(id) == QueueExecutionStatus.Running)
        return Error(409, "queue_running", "Stop the queue before loading a template.");
      runtime.SetEntries(id, req?.SequenceIds ?? Array.Empty<string>());
      return Results.Ok(await BuildDetailAsync(queue, runtime, sequences, templates, games, stats).ConfigureAwait(false));
    }).WithName("ReplaceQueueEntries");

    group.MapPut("{id}/template", async (string id, SetQueueTemplateLinkRequest? req, IQueueRepository repo, IQueueRuntimeStore runtime, ISequenceRepository sequences, IQueueTemplateRepository templates, IGameRepository games, ISequenceRunStatisticsStore stats) => {
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();
      var templateId = req?.TemplateId;
      if (!string.IsNullOrEmpty(templateId) && await templates.GetAsync(templateId).ConfigureAwait(false) is null)
        return Error(400, "invalid_request", "template not found");
      queue.LinkedTemplateId = string.IsNullOrEmpty(templateId) ? null : templateId;
      var saved = await repo.UpdateAsync(queue).ConfigureAwait(false);
      return Results.Ok(await BuildDetailAsync(saved, runtime, sequences, templates, games, stats).ConfigureAwait(false));
    }).WithName("SetQueueTemplateLink");

    group.MapPut("{id}/game", async (string id, SetQueueGameLinkRequest? req, IQueueRepository repo, IQueueRuntimeStore runtime, ISequenceRepository sequences, IQueueTemplateRepository templates, IGameRepository games, ISequenceRunStatisticsStore stats) => {
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();
      var gameId = req?.GameId;
      if (!string.IsNullOrEmpty(gameId) && await games.GetAsync(gameId).ConfigureAwait(false) is null)
        return Error(400, "invalid_request", "game not found");
      queue.LinkedGameId = string.IsNullOrEmpty(gameId) ? null : gameId;
      var saved = await repo.UpdateAsync(queue).ConfigureAwait(false);
      return Results.Ok(await BuildDetailAsync(saved, runtime, sequences, templates, games, stats).ConfigureAwait(false));
    }).WithName("SetQueueGameLink");

    group.MapDelete("{id}/entries/{entryId}", async (string id, string entryId, IQueueRepository repo, IQueueRuntimeStore runtime) => {
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();
      if (runtime.GetStatus(id) == QueueExecutionStatus.Running)
        return Error(409, "queue_running", RunningEntriesMessage);
      return runtime.RemoveEntry(id, entryId)
        ? Results.NoContent()
        : Error(404, "not_found", "Queue entry not found");
    }).WithName("RemoveQueueEntry");

    group.MapPost("{id}/start", async (
        string id,
        IQueueRepository repo,
        IQueueRuntimeStore runtime,
        IQueueExecutionService execution,
        IQueueTemplateRepository templates,
        ISequenceRepository sequences,
        ICommandRepository commands,
        IDeviceClaimRegistry deviceClaims,
        ILoggerFactory loggerFactory) => {
      // Feature 078 (FR-022): refuse the start BEFORE any session or device work when an enabled
      // entry has a required parameter nothing in scope can supply. Failing here beats discovering it
      // at 03:00 halfway through a run.
      var preflightQueue = await repo.GetAsync(id).ConfigureAwait(false);
      if (preflightQueue is null) return NotFound();
      var unsatisfied = await FindUnsatisfiedRequiredParametersAsync(
          preflightQueue, templates, sequences, commands).ConfigureAwait(false);
      if (unsatisfied.Count > 0) {
        return Results.Json(new {
          error = "missing_required_parameters",
          message = "One or more enabled entries have required parameters that nothing can supply.",
          entries = unsatisfied
        }, statusCode: 409);
      }

      var outcome = await execution.StartAsync(id).ConfigureAwait(false);
      if (outcome == QueueStartOutcome.NotFound) return NotFound();
      if (outcome == QueueStartOutcome.AlreadyRunning) return Error(409, "already_running", "The queue is already running.");
      if (outcome == QueueStartOutcome.DeviceInUse) {
        // Feature 079 (FR-009/FR-010): a different queue holds this emulator. Name the device and the
        // holder so the operator can act, and keep this distinct from "already_running".
        var serial = preflightQueue.EmulatorSerial;
        var holderId = deviceClaims.TryGetHolder(serial, out var holder) ? holder.QueueId : "another queue";
        var holderName = holder is null || string.IsNullOrWhiteSpace(holder.QueueName) ? holderId : holder.QueueName;
        loggerFactory.CreateLogger("Queues").LogQueueStartRefusedDeviceInUse(id, serial, holderId, holderName);
        return Error(409, "device_in_use",
          $"Emulator '{serial}' is already in use by queue '{holderName}'. Stop that queue before starting this one.");
      }
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();
      loggerFactory.CreateLogger("Queues").LogQueueStarted(id, queue.EmulatorSerial);
      return Results.Ok(BuildResponse(queue, runtime));
    }).WithName("StartQueue");

    group.MapPost("{id}/stop", async (string id, IQueueRepository repo, IQueueRuntimeStore runtime, IQueueExecutionService execution, ILoggerFactory loggerFactory) => {
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();
      await execution.StopAsync(id).ConfigureAwait(false);
      loggerFactory.CreateLogger("Queues").LogQueueStopped(id);
      return Results.Ok(BuildResponse(queue, runtime));
    }).WithName("StopQueue");

    // Resume a run parked by a tripped `pause` failure policy (feature 087, FR-020).
    //
    // Returns 200 for every known-queue case, with a `resumed` boolean the caller branches on,
    // rather than a 409 for "known but not paused" — the contract {id}/monitor and {id}/cycles
    // already established, so a polling or scripted client renders a state instead of handling an
    // error. Resuming is idempotent: a second call reports resumed:false and changes nothing.
    //
    // Since feature 171 the same call also ends the operator pause, and cancels its request while the state is
    // "pausing". It ends the operator pause first. When a failure-policy pause is in force too, a second call
    // ends that one. The response says which pause the call ended (`kind`).
    group.MapPost("{id}/resume", async (string id, IQueueRepository repo, IQueueRuntimeStore runtime, IQueueRunRegistry runs, ILoggerFactory loggerFactory) => {
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();
      string? kind = null;
      if (TryGetLiveRun(id, runtime, runs, out var handle)) {
        var wasPausing = handle.OperatorPause == OperatorPauseState.Pausing;
        if (handle.ReleaseOperatorPause()) {
          kind = QueuePauseKinds.Operator;
          loggerFactory.CreateLogger("Queues").LogQueuePauseReleased(id, wasPausing ? "pause request cancelled" : "resumed");
        }
        else if (handle.ResumeFromPolicyPause()) {
          kind = QueuePauseKinds.FailurePolicy;
        }
      }
      return Results.Ok(new QueueResumeResponse {
        Id = id,
        Status = runtime.GetStatus(id),
        Resumed = kind is not null,
        Kind = kind
      });
    }).WithName("ResumeQueue");

    // Operator pause (feature 171): the queue lets the running sequence and its helper sequences finish. Then it
    // starts no new sequence until a resume. The run, its cycle position, and all schedules stay as they are.
    // A repeat call is safe and returns the state. A queue that does not run answers 409.
    group.MapPost("{id}/pause", async (string id, IQueueRepository repo, IQueueRuntimeStore runtime, IQueueRunRegistry runs, TimeProvider time, ILoggerFactory loggerFactory) => {
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();
      if (!TryGetLiveRun(id, runtime, runs, out var handle))
        return Error(409, "not_running", "The queue does not run, so it cannot pause.", "Start the queue first.");
      if (handle.RequestOperatorPause(time.GetLocalNow())) {
        loggerFactory.CreateLogger("Queues").LogQueuePauseRequested(id);
      }
      return Results.Ok(new QueuePauseResponse {
        Id = id,
        OperatorPause = OperatorPauseName(handle.OperatorPause),
        RequestedAt = handle.OperatorPauseRequestedAt
      });
    }).WithName("PauseQueue");

    // Differences between a running queue and its linked template (feature 171). It reads and changes nothing.
    group.MapGet("{id}/template-diff", async (string id, QueueLiveApplyService live) => {
      var outcome = await live.GetDiffAsync(id).ConfigureAwait(false);
      switch (outcome.Status) {
        case LiveApplyStatus.QueueNotFound:
          return NotFound();
        case LiveApplyStatus.NoTemplate:
          return Error(404, "no_template", "The queue has no linked template.", "Link a template to the queue first.");
        case LiveApplyStatus.NotRunning:
          return Error(409, "not_running", "The queue does not run, so there is no run to compare.", "Start the queue first.");
      }

      var diff = outcome.Diff!;
      var response = new QueueTemplateDiffResponse {
        QueueId = outcome.QueueId,
        TemplateId = outcome.TemplateId,
        NeedsUpgrade = diff.NeedsUpgrade,
        BaseToken = diff.BaseToken
      };
      foreach (var d in diff.Differences) {
        response.Differences.Add(new TemplateDifferenceResponse {
          Key = d.Key,
          Type = d.Type,
          EntryId = d.EntryId,
          SequenceName = d.SequenceName,
          Summary = d.Summary,
          SelectedByDefault = d.SelectedByDefault,
          AffectsSchedule = d.AffectsSchedule
        });
      }
      if (outcome.Handle is { } liveHandle) {
        response.AutoApply = new AutoApplyStatusResponse {
          Pending = liveHandle.AutoApplyRequested,
          RequestedAt = liveHandle.AutoApplyRequestedAt,
          SequenceRunning = liveHandle.CurrentSequenceId is not null,
          LastResult = liveHandle.LastAutoApply is { } last ? ToAutoApplyResult(last) : null
        };
      }
      return Results.Ok(response);
    }).WithName("GetQueueTemplateDiff");

    // Apply selected differences to a paused queue (feature 171). All of them go in, or none (FR-015).
    group.MapPost("{id}/apply-template", async (string id, ApplyTemplateRequest? req, QueueLiveApplyService live, CancellationToken ct) => {
      if (string.IsNullOrWhiteSpace(req?.BaseToken))
        return Error(400, "invalid_request", "baseToken is required.", "Read the differences first and send back their baseToken.");

      var outcome = await live.ApplyAsync(id, req.BaseToken, req.SelectedKeys ?? Array.Empty<string>(), ct).ConfigureAwait(false);
      switch (outcome.Status) {
        case LiveApplyStatus.QueueNotFound:
          return NotFound();
        case LiveApplyStatus.NoTemplate:
          return Error(404, "no_template", "The queue has no linked template.", "Link a template to the queue first.");
        case LiveApplyStatus.NotRunning:
          return Error(409, "not_running", "The queue does not run, so it cannot get template changes.", "Start the queue first.");
        case LiveApplyStatus.NeedsUpgrade:
          return Error(409, "needs_upgrade", "The template has entries with no entry ID.", "Upgrade the template first.");
        case LiveApplyStatus.NotPaused:
          return Error(409, "not_paused", "The queue is not paused.", "Pause the queue first.");
        case LiveApplyStatus.TemplateChanged:
          return Error(409, "template_changed", "The template changed after you read the differences.", "Review the changes again.");
        case LiveApplyStatus.ApplyInProgress:
          return Error(409, "apply_in_progress", "Another apply runs for this queue.", "Wait for it to end, then read the differences again.");
        case LiveApplyStatus.UnknownKey:
          return Error(400, "invalid_request", "These keys are not differences of this template: " + string.Join(", ", outcome.UnknownKeys) + ".", "Read the differences again and send only their keys.");
        case LiveApplyStatus.Invalid:
          return outcome.Issues.Count > 0
            ? Results.BadRequest(ParameterDtoMapper.ToErrorBody(outcome.Issues.ToList()))
            : Error(400, "invalid_request", string.Join(" ", outcome.Errors), "Change the template, save it, and read the differences again.");
      }

      var response = new ApplyTemplateResponse { PlanVersion = outcome.PlanVersion };
      foreach (var key in outcome.Applied) response.Applied.Add(key);
      return Results.Ok(response);
    }).WithName("ApplyQueueTemplate");

    // Live relative scheduling (feature 059): schedule any library sequence to fire once after a
    // relative offset from now against the queue's active run. Ephemeral; never persisted.
    group.MapPost("{id}/live-schedule", async (string id, LiveScheduleRequest? req, IQueueRepository repo, ISequenceRepository sequences, IQueueExecutionService execution) => {
      // (1) Queue must exist.
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();

      // (2) Offset must be a well-formed, non-negative, in-range HH:mm:ss duration.
      if (!RelativeOffsetParser.TryParse(req?.Offset, out var offset, out var offsetError))
        return Error(400, "invalid_request", offsetError!);

      // (3) Target sequence must exist in the library.
      var sequenceId = req?.SequenceId?.Trim();
      if (string.IsNullOrWhiteSpace(sequenceId))
        return Error(400, "invalid_request", "sequenceId is required");
      if (await sequences.GetAsync(sequenceId).ConfigureAwait(false) is null)
        return Error(404, "not_found", "Sequence not found");

      // (4) The queue must have an active run to schedule against.
      var result = execution.ScheduleRelative(id, sequenceId, offset);
      if (result.Outcome == LiveScheduleOutcome.NotRunning)
        return Error(409, "not_running", "The queue has no active run to schedule against.");

      return Results.Ok(new LiveScheduleResponse {
        SequenceId = sequenceId,
        Offset = RelativeOffsetParser.Format(offset),
        ExpectedFireAt = result.ExpectedFireAt
      });
    }).WithName("LiveScheduleQueueSequence");

    // Run next (feature 184): queue one run of one template entry against the active run. The entry runs once,
    // right after the sequence that runs now. The call is safe to repeat: a repeat adds no second run.
    group.MapPost("{id}/run-next", async (string id, RunNextRequest? req, IQueueRepository repo, IQueueExecutionService execution) => {
      // (1) Queue must exist.
      var queue = await repo.GetAsync(id).ConfigureAwait(false);
      if (queue is null) return NotFound();

      // (2) The entry ID is required.
      var entryId = req?.EntryId?.Trim();
      if (string.IsNullOrWhiteSpace(entryId))
        return Error(400, "invalid_request", "entryId is required");

      // (3) The service checks the run and the state of the entry.
      var result = execution.RunNext(id, entryId);
      return result.Outcome switch {
        RunNextOutcome.Queued or RunNextOutcome.AlreadyQueued => Results.Ok(new RunNextResponse {
          EntryId = entryId,
          SequenceId = result.SequenceId,
          AlreadyQueued = result.Outcome == RunNextOutcome.AlreadyQueued
        }),
        RunNextOutcome.NotRunning => Error(409, "not_running", "The queue has no active run. Start the queue to use Run next."),
        RunNextOutcome.EntryRunning => Error(409, "entry_running", "The entry runs now. Wait until it ends."),
        RunNextOutcome.EntryScheduled => Error(409, "entry_scheduled", "The entry has a pending run. Wait for it, or change its timer."),
        _ => Error(409, "entry_not_available", "The entry is not in the plan of the queue run. Save the template and apply the changes. Check that the entry is enabled.")
      };
    }).WithName("RunNextQueueEntry");

    return app;
  }

  /// <summary>
  /// Auto-loads the linked template's entries into the queue's runtime on the first display
  /// after a service start. Skips when unlinked, running, or already materialized; clears and
  /// persists a now-unresolvable link instead of erroring (FR-006/010/011/012).
  /// </summary>
  private static async Task MaybeAutoLoadAsync(ExecutionQueue queue, IQueueRepository repo, IQueueRuntimeStore runtime, IQueueTemplateRepository templates) {
    if (string.IsNullOrEmpty(queue.LinkedTemplateId)) return;
    if (runtime.GetStatus(queue.Id) == QueueExecutionStatus.Running) return;
    if (runtime.HasRuntimeState(queue.Id)) return;
    var template = await templates.GetAsync(queue.LinkedTemplateId).ConfigureAwait(false);
    if (template is null) {
      queue.LinkedTemplateId = null;
      await repo.UpdateAsync(queue).ConfigureAwait(false);
      return;
    }
    // Feature 171: the runtime entry keeps the ID of its template entry (empty for an old template).
    runtime.ReplaceEntries(queue.Id, template.Entries.Select(e => new QueueEntry { EntryId = e.EntryId, SequenceId = e.SequenceId }));
  }

  /// <summary>
  /// Finds, per enabled template entry, the required parameters that neither the entry, the queue's
  /// built-ins, nor a declared default can supply (feature 078, FR-022). An unlinked template or a
  /// stale sequence reference contributes nothing — those are reported by their own existing checks.
  /// </summary>
  private static async Task<List<object>> FindUnsatisfiedRequiredParametersAsync(
      ExecutionQueue queue,
      IQueueTemplateRepository templates,
      ISequenceRepository sequences,
      ICommandRepository commands) {
    var problems = new List<object>();
    if (string.IsNullOrWhiteSpace(queue.LinkedTemplateId)) return problems;

    var template = await templates.GetAsync(queue.LinkedTemplateId).ConfigureAwait(false);
    if (template is null) return problems;

    var queueSuppliedNames = GameBot.Domain.Parameters.ParameterScope.FromQueue(queue)
        .Describe()
        .Where(e => e.Value is not null)
        .Select(e => e.Name)
        .ToHashSet(StringComparer.Ordinal);

    for (var index = 0; index < template.Entries.Count; index++) {
      var entry = template.Entries[index];
      if (!entry.Enabled) continue;

      var sequence = await sequences.GetAsync(entry.SequenceId).ConfigureAwait(false);
      if (sequence is null) continue;

      var reachable = await CollectReachableDeclarationsAsync(sequence, commands).ConfigureAwait(false);
      var missing = GameBot.Domain.Services.ParameterValidationService.FindUnsatisfiedRequired(
          entry, sequence, reachable, queueSuppliedNames);
      if (missing.Count == 0) continue;

      problems.Add(new {
        entryIndex = index,
        sequenceId = entry.SequenceId,
        sequenceName = sequence.Name,
        missing
      });
    }

    return problems;
  }

  /// <summary>
  /// Declarations of every command reachable from a sequence, following command steps and nested
  /// command steps. Cycles are guarded by a visited set.
  /// </summary>
  internal static async Task<List<GameBot.Domain.Parameters.ParameterDeclaration>> CollectReachableDeclarationsAsync(
      CommandSequence sequence,
      ICommandRepository commands) {
    var declarations = new List<GameBot.Domain.Parameters.ParameterDeclaration>();
    foreach (var command in await CollectReachableCommandsAsync(sequence, commands).ConfigureAwait(false)) {
      declarations.AddRange(command.Parameters);
    }

    return declarations;
  }

  /// <summary>
  /// Every command reachable from a sequence, following command steps and nested command steps
  /// (feature 114). Cycles are guarded by a visited set. Each command is in the list one time.
  /// </summary>
  internal static async Task<List<Command>> CollectReachableCommandsAsync(
      CommandSequence sequence,
      ICommandRepository commands) {
    var reachable = new List<Command>();
    var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var pending = new Queue<string>();

    foreach (var step in FlattenSequenceSteps(sequence.Steps)) {
      if (!string.IsNullOrWhiteSpace(step.CommandId)) pending.Enqueue(step.CommandId);
    }

    while (pending.Count > 0) {
      var commandId = pending.Dequeue();
      if (!visited.Add(commandId)) continue;
      var command = await commands.GetAsync(commandId).ConfigureAwait(false);
      if (command is null) continue;
      reachable.Add(command);
      foreach (var step in command.Steps) {
        if (step.Type == CommandStepType.Command && !string.IsNullOrWhiteSpace(step.TargetId)) {
          pending.Enqueue(step.TargetId);
        }
      }
    }

    return reachable;
  }

  private static IEnumerable<SequenceStep> FlattenSequenceSteps(IEnumerable<SequenceStep> steps) {
    foreach (var step in steps) {
      yield return step;
      foreach (var child in FlattenSequenceSteps(step.Body)) yield return child;
      if (step.ElseBody is null) continue;
      foreach (var child in FlattenSequenceSteps(step.ElseBody)) yield return child;
    }
  }

  private static QueueResponse BuildResponse(ExecutionQueue queue, IQueueRuntimeStore runtime) => new() {
    Id = queue.Id,
    Name = queue.Name,
    EmulatorSerial = queue.EmulatorSerial,
    CycleExecution = queue.CycleExecution,
    PauseWhenIdle = queue.PauseWhenIdle,
    IdleThresholdSeconds = queue.IdleThresholdSeconds,
    EmulatorInstanceName = queue.EmulatorInstanceName,
    EmulatorInstanceIndex = queue.EmulatorInstanceIndex,
    Status = runtime.GetStatus(queue.Id),
    EntryCount = runtime.GetEntries(queue.Id).Count,
    LinkedTemplateId = queue.LinkedTemplateId,
    LinkedGameId = queue.LinkedGameId,
    FailurePolicy = QueueFailurePolicyMapping.Project(queue.FailurePolicy),
    DeviceRecovery = QueueDeviceRecoveryMapping.Project(queue.DeviceRecovery),
    ResumeOnServiceStart = queue.ResumeOnServiceStart,
    NotificationLevel = NotificationLevelText.ToText(queue.NotificationLevel),
    SmartScheduling = queue.SmartScheduling,
    SmartSchedulingWindowMinutes = queue.SmartSchedulingWindowMinutes
  };

  private static async Task<QueueDetailResponse> BuildDetailAsync(ExecutionQueue queue, IQueueRuntimeStore runtime, ISequenceRepository sequences, IQueueTemplateRepository templates, IGameRepository games, ISequenceRunStatisticsStore stats, IQueueRunRegistry? runs = null, DeviceLivenessReader? liveness = null) {
    var entries = runtime.GetEntries(queue.Id);
    var allSequences = await sequences.ListAsync().ConfigureAwait(false);
    var namesById = allSequences.ToDictionary(s => s.Id, s => s.Name, StringComparer.Ordinal);
    var detail = new QueueDetailResponse {
      Id = queue.Id,
      Name = queue.Name,
      EmulatorSerial = queue.EmulatorSerial,
      CycleExecution = queue.CycleExecution,
      PauseWhenIdle = queue.PauseWhenIdle,
      IdleThresholdSeconds = queue.IdleThresholdSeconds,
      EmulatorInstanceName = queue.EmulatorInstanceName,
      EmulatorInstanceIndex = queue.EmulatorInstanceIndex,
      Status = runtime.GetStatus(queue.Id),
      EntryCount = entries.Count,
      LinkedTemplateId = queue.LinkedTemplateId,
      LinkedTemplateName = await ResolveTemplateNameAsync(queue.LinkedTemplateId, templates).ConfigureAwait(false),
      LinkedGameId = queue.LinkedGameId,
      LinkedGameName = await ResolveGameNameAsync(queue.LinkedGameId, games).ConfigureAwait(false),
      FailurePolicy = QueueFailurePolicyMapping.Project(queue.FailurePolicy),
      DeviceRecovery = QueueDeviceRecoveryMapping.Project(queue.DeviceRecovery),
      ResumeOnServiceStart = queue.ResumeOnServiceStart,
      NotificationLevel = NotificationLevelText.ToText(queue.NotificationLevel),
      SmartScheduling = queue.SmartScheduling,
      SmartSchedulingWindowMinutes = queue.SmartSchedulingWindowMinutes
    };
    foreach (var entry in entries) {
      var found = namesById.TryGetValue(entry.SequenceId, out var name);
      detail.Entries.Add(ProjectEntry(entry, found ? name : null));
    }
    // Feature 086: live health for the current run, or null when there is none (never a zeroed block).
    if (runs is not null && TryGetLiveRun(queue.Id, runtime, runs, out var handle)) {
      detail.Health = ProjectHealth(handle, queue);
      detail.Health.DeviceLiveness = liveness?.Project(handle, queue.DeviceRecovery);
    }
    await AddSequenceStatsAsync(detail, stats, namesById).ConfigureAwait(false);
    return detail;
  }

  /// <summary>
  /// Feature 105: fills the run statistics of each sequence that the queue ran. A damaged statistics
  /// file gives an empty map in the store, so this never makes the queue read fail.
  /// </summary>
  private static async Task AddSequenceStatsAsync(QueueDetailResponse detail, ISequenceRunStatisticsStore stats, Dictionary<string, string> namesById) {
    var entries = await stats.GetForQueueAsync(detail.Id).ConfigureAwait(false);
    foreach (var (sequenceId, entry) in entries) {
      detail.SequenceStats[sequenceId] = new QueueSequenceStatsResponse {
        SequenceName = namesById.TryGetValue(sequenceId, out var name) ? name : null,
        LastRunStartedAt = entry.LastRunStartedAt,
        LastRunEndedAt = entry.LastRunEndedAt,
        LastRunStatus = entry.LastRunStatus is { } status ? StatusText(status) : null,
        LastSuccessAt = entry.LastSuccessAt,
        SuccessCount = entry.SuccessCount,
        FailureCount = entry.FailureCount,
        CancelledCount = entry.CancelledCount,
        GoalReachedCount = entry.GoalReachedCount,
        LastGoalReachedAt = entry.LastGoalReachedAt,
        LastGoalMessage = entry.LastGoalMessage
      };
    }
  }

  private static string StatusText(SequenceRunStatus status) => status switch {
    SequenceRunStatus.Success => "success",
    SequenceRunStatus.Failure => "failure",
    SequenceRunStatus.Cancelled => "cancelled",
    SequenceRunStatus.GoalReached => "goalReached",
    _ => status.ToString()
  };

  private static async Task<string?> ResolveTemplateNameAsync(string? templateId, IQueueTemplateRepository templates) {
    if (string.IsNullOrEmpty(templateId)) return null;
    var template = await templates.GetAsync(templateId).ConfigureAwait(false);
    return template?.Name;
  }

  private static async Task<string?> ResolveGameNameAsync(string? gameId, IGameRepository games) {
    if (string.IsNullOrEmpty(gameId)) return null;
    var game = await games.GetAsync(gameId).ConfigureAwait(false);
    return game?.Name;
  }

  private static QueueMonitorResponse ProjectMonitor(QueueMonitorSnapshot snapshot) {
    var resp = new QueueMonitorResponse {
      QueueId = snapshot.QueueId,
      Name = snapshot.Name,
      Running = snapshot.Running,
      CycleExecution = snapshot.CycleExecution,
      RunStartedAt = snapshot.RunStartedAt,
      DeviceSerial = snapshot.DeviceSerial,
      Current = snapshot.Current is null ? null : ProjectMonitorItem(snapshot.Current),
      NothingScheduled = snapshot.NothingScheduled,
      HasDueWork = snapshot.HasDueWork,
      SessionId = snapshot.SessionId,
      DeviceLiveness = snapshot.DeviceLiveness,
      LastOutcome = snapshot.LastOutcome is null
        ? null
        : new RunOutcomeResponse { Status = snapshot.LastOutcome.Status, Summary = snapshot.LastOutcome.Summary },
      // Feature 189: the settings of the stored queue. A snapshot with no value shows off and 15.
      SmartScheduling = new QueueMonitorSmartSchedulingResponse {
        Enabled = snapshot.SmartScheduling?.Enabled ?? false,
        WindowMinutes = snapshot.SmartScheduling?.WindowMinutes ?? SmartSchedulingLimits.DefaultWindowMinutes
      }
    };
    foreach (var item in snapshot.Upcoming) resp.Upcoming.Add(ProjectMonitorItem(item));
    if (snapshot.EntryStates is not null) {
      foreach (var pair in snapshot.EntryStates) resp.EntryStates[pair.Key] = pair.Value;
    }
    return resp;
  }

  private static QueueMonitorItemResponse ProjectMonitorItem(QueueMonitorItem item) => new() {
    SequenceId = item.SequenceId,
    SequenceName = item.SequenceName,
    Stale = item.Stale,
    ScheduleKind = item.ScheduleKind.ToString(),
    Reason = item.Reason,
    ExpectedAt = item.ExpectedAt,
    RelativeLabel = item.RelativeLabel,
    Repeats = item.Repeats,
    Order = item.Order,
    RequestedAt = item.RequestedAt
  };

  // ── Queue cycle observability (feature 086, issue #180) ──────────────────────────────────────

  // A run's status and its run handle live in two stores that are NOT updated together: the handle is
  // registered before SetStatus(Running) at start, and removed after SetStatus(Stopped) at end. Keying
  // observability off the handle alone would therefore let a response report status "Stopped" while
  // carrying a populated health block — self-contradictory, and exactly the confusion the null health
  // block exists to prevent. Both read paths go through this one gate so they cannot drift apart.
  private static bool TryGetLiveRun(
    string queueId,
    IQueueRuntimeStore runtime,
    IQueueRunRegistry registry,
    out QueueRunHandle handle) {
    handle = null!;
    return runtime.GetStatus(queueId) == QueueExecutionStatus.Running
      && registry.TryGet(queueId, out handle);
  }

  private const string RunningEntriesMessage =
    "Stop the queue before changing its entries. Use the template to change a running queue.";

  private static string CycleStatus(bool succeeded) => succeeded ? "success" : "failure";

  /// <summary>The wire text of the operator pause state (feature 171).</summary>
  private static string OperatorPauseName(OperatorPauseState state) => state switch {
    OperatorPauseState.Pausing => "pausing",
    OperatorPauseState.Paused => "paused",
    _ => "none"
  };

  private static QueueHealthResponse ProjectHealth(QueueRunHandle handle, ExecutionQueue? queue = null) {
    var health = handle.Cycles.SnapshotHealth();
    var notification = handle.LastNotification;
    var pause = handle.SnapshotPause();
    return new QueueHealthResponse {
      RunStartedAt = handle.RunStartedAt,
      CyclesCompleted = health.CyclesCompleted,
      LastCycleStartedAt = health.LastCycleStartedAt,
      LastCycleCompletedAt = health.LastCycleCompletedAt,
      LastCycleStatus = health.LastCycleSucceeded is { } ok ? CycleStatus(ok) : null,
      ConsecutiveFailedCycles = health.ConsecutiveFailedCycles,
      CurrentEntryIndex = health.CurrentEntryIndex,
      CurrentSequenceId = handle.CurrentSequenceId,
      FailurePolicyConfigured = queue?.FailurePolicy is not null,
      FailurePolicyTripped = handle.PolicyTripped,
      // Feature 096 (issue #199): `paused` covers BOTH the idle pause (073) and the failure-policy
      // pause (087), read in one snapshot. Reporting only the policy pause made an idle-paused queue
      // read as not paused while /monitor showed Idle Pause; `pauseKind` keeps a routine idle gap
      // from being mistaken for a park that needs a resume.
      Paused = pause.Paused,
      PausedAt = pause.PausedAt,
      PauseReason = pause.Reason,
      PauseKind = pause.Kind,
      OperatorPause = OperatorPauseName(handle.OperatorPause),
      EmulatorClosed = handle.IsEmulatorIdleClosed,
      LastNotificationAt = notification.At,
      LastNotificationSucceeded = notification.Succeeded,
      LastNotificationError = notification.Error
    };
  }

  private static void ProjectCycles(
    QueueCyclesResponse resp,
    QueueRunHandle handle,
    int limit,
    Dictionary<string, string> sequenceNamesById) {
    foreach (var record in handle.Cycles.SnapshotCycles(limit)) {
      var cycle = new QueueCycleResponse {
        Ordinal = record.Ordinal,
        StartedAt = record.StartedAt,
        CompletedAt = record.CompletedAt,
        Status = CycleStatus(record.Succeeded)
      };
      foreach (var entry in record.Entries) {
        cycle.Entries.Add(new QueueCycleEntryResponse {
          SequenceId = entry.SequenceId,
          SequenceName = sequenceNamesById.TryGetValue(entry.SequenceId, out var name) ? name : null,
          Status = entry.GoalReached ? "goalReached" : CycleStatus(entry.Succeeded)
        });
      }
      resp.Cycles.Add(cycle);
    }
  }

  private static QueueEntryResponse ProjectEntry(QueueEntry entry, string? sequenceName) => new() {
    EntryId = entry.EntryId,
    SequenceId = entry.SequenceId,
    SequenceName = sequenceName,
    Stale = sequenceName is null
  };

  // Idle-detection threshold must be at least 1 second; absent (0) or non-positive coerces to the
  // default 30 (feature 073, FR-010).
  private static int CoerceThreshold(int seconds) => seconds < 1 ? 30 : seconds;

  // Trim the optional emulator instance name to null when blank so an empty string in the request
  // means "unset" (feature 074), matching how the runtime treats a missing identifier.
  private static string? NormalizeInstanceName(string? name) =>
    string.IsNullOrWhiteSpace(name) ? null : name.Trim();

  /// <summary>
  /// Checks the smart scheduling window of a create or update request (feature 189). Returns the error text for a value
  /// out of range, or null for a valid value and for no value.
  /// </summary>
  private static string? SmartSchedulingWindowError(int? minutes) =>
    minutes is { } value && !SmartSchedulingLimits.IsValidWindow(value)
      ? "smartSchedulingWindowMinutes must be from 1 to 120"
      : null;

  private static IResult LevelError() =>
    Error(400, "invalid_request", "level must be one of: none, failure, successAndFailure");

  // Feature 217: the wire form of the last automatic apply.
  private static AutoApplyResultResponse ToAutoApplyResult(AutoApplyResult result) {
    var response = new AutoApplyResultResponse {
      At = result.At,
      AppliedCount = result.AppliedCount,
      State = result.State switch {
        AutoApplyState.Applied => "applied",
        AutoApplyState.NothingToApply => "nothing_to_apply",
        AutoApplyState.NeedsUpgrade => "needs_upgrade",
        _ => "failed"
      }
    };
    foreach (var error in result.Errors) response.Errors.Add(error);
    return response;
  }

  private static IResult NotFound() => Error(404, "not_found", "Queue not found");

  private static IResult Error(int status, string code, string message, string? hint = null) =>
    Results.Json(new { error = new { code, message, hint } }, statusCode: status);
}
