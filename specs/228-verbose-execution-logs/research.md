# Research: Standard and verbose execution logs

**Feature**: 228-verbose-execution-logs | **Date**: 2026-12-08

The Technical Context of the plan has no open questions. This file records the design decisions.

## R1. Where to keep the standard log

- **Decision**: Keep the standard log in a new file store, `<storageRoot>/standard-logs/<id>.json`, with one file for
  each sequence run. A new class `FileStandardLogRepository` (in `GameBot.Domain/Logging`) uses the same pattern as
  `FileExecutionLogRepository`: an in-memory list, one mutex, and a write through a `.tmp` file.
- **Rationale**: The verbose log can be off. Then no verbose sequence entry exists, so the standard log cannot be a
  view of the verbose entries. A separate store keeps the verbose entries unchanged (spec FR-008). The standard store
  is small: one file of less than 1 KB for each run.
- **Alternatives considered**:
  - A `Level` field on `ExecutionLogEntry` in the same store, with a short sequence entry when the verbose log is off.
    Rejected: the "Verbose" tab then shows short entries, and each reader of the verbose store must know the level.
  - A view of the verbose entries only. Rejected: it gives no standard log when the verbose log is off (spec FR-004).

## R2. Where to write the standard entries

- **Decision**: `ExecutionLogService` writes the standard entries in the three sequence calls:
  `LogSequenceStartAsync` (both overloads), `LogSequenceFinalizeAsync`, and `LogSequenceExecutionAsync` (the
  `device_not_live` firing of a queue). The standard entry has the same id as the sequence execution id that
  `LogSequenceStartAsync` returns.
- **Rationale**: All sequence runs go through these calls: direct runs and queue firings
  (`SequenceExecutionService`), step-through runs (`StepThroughService`), and device faults
  (`QueueExecutionService`). The callers do not change, except for the new queue name in the context (R5).
- **Alternatives considered**: a write in each caller. Rejected: four places, and a new caller can forget it.

## R3. How the verbose log setting stops the verbose entries

- **Decision**:
  - A new setting file `<storageRoot>/config/execution-log-settings.json` holds `verboseEnabled` (default `false`).
    A new class `ExecutionLogSettingsRepository` reads it one time and keeps the value in memory. A write goes to the
    file and to memory.
  - `ExecutionLogService` reads the value before each write that opens a verbose entry: a queue start, a sequence
    start, a standalone command, a single step (`LogStepExecutionAsync`), a sequence run with one call
    (`LogSequenceExecutionAsync`), and a queue device fault. When the value is `false`, the service does not write
    the verbose entry. It still returns a new id, so the callers do not change.
  - A child entry (a command of a sequence) is written only when its parent verbose entry exists. Thus a run keeps
    the decision that applied at its start (spec FR-009).
  - A verbose entry that was opened is always closed. `LogSequenceFinalizeAsync` and `LogQueueFinalizeAsync` update
    an existing verbose entry also when the setting is now `false`. They write no verbose entry when no open entry
    exists.
  - A queue run can be longer than one day. When the operator sets the checkbox during a queue run, the queue root
    entry does not exist. Before the first verbose sequence entry of that run, the service writes the missing queue
    root entry with the status "running". It uses the queue id and the queue name from the context (R5).
  - `LogQueueRotateAsync` is called only when the root entry exists (the current code returns early when
    `GetAsync` gives null). When the setting is `true`, it works as today. When the setting is `false`, it closes the
    old segment, but it writes no continuation root. It still returns a new id, and the queue handle keeps it as the
    root id. Thus the later sequence entries of the run have no verbose root and are not written. If the operator sets
    the checkbox again, `EnsureQueueRootAsync` writes the root with that id before the first verbose sequence entry.
    The closed segment gets no `RotatedToExecutionId`, and its rotation detail says: "Log rotation: this run segment
    was closed after 24 hours. The verbose log is off, so no new segment was opened."
- **Rationale**: One check in one class. No caller change. No orphan child entry, because the list of roots shows
  only entries with no parent.
- **Alternatives considered**: a flag on the queue run handle. Rejected: the step-through and direct runs have no
  handle, and the flag does not survive a restart.

## R4. Readers of the verbose store that must work with the verbose log off

- **Decision**:
  - `QueueMonitorService.BuildLastOutcomeAsync` reads the last queue run result. It now reads the standard store
    first (the newest standard entry of kind `queue` for that queue). If no such entry exists, it reads the verbose
    store as today, for runs from before the upgrade.
  - For this reason, the standard store also has one entry of kind `queue` for each queue run (start and finalize).
    The `/api/execution-logs/standard` list does not return the `queue` kind. The UI does not show it. Its `Message`
    holds the queue run summary, so the Monitor text does not change.
  - The id of the queue entry is the **run id**: the first root id that `LogQueueStartAsync` returns. The rotation after
    24 hours gives the verbose log a new root id, and `LogQueueFinalizeAsync` gets the newest root id. Thus
    `LogQueueFinalizeAsync` gets a new optional parameter `runId`. `QueueExecutionService.RunAsync` passes its local
    `rootId` (the first root id, which the rotation does not change). The standard entry uses `runId ?? executionId`.
    Without this, the first queue entry stays `running`, the retention never deletes it, and the Monitor never sees
    the end of the run.
  - `QueueExecutionService.RotateRootIfDueAsync` reads the root entry for its age. With the verbose log off, the entry
    does not exist, and the method returns the current id. No rotation is necessary because no verbose entry grows.
- **Rationale**: The Monitor page must show the last result with the verbose log off.
- **Alternatives considered**: always write the verbose queue root entry. Rejected: it breaks spec SC-002 (0 verbose
  entries when the setting is off).

## R5. Queue name in the context

- **Decision**: Add `OriginatingQueueName` to `ExecutionLogContext`. `QueueExecutionService` sets it next to
  `OriginatingQueueId` at the two places that build a firing context (the device fault firing and
  `RunOneSequenceAsync`). `SequenceExecutionService` copies it to the child context, as it does with
  `OriginatingQueueId`.
- **Rationale**: The standard entry keeps the queue name from the time of the run (spec FR-019). The service does
  not need a queue repository lookup.

## R6. Result and message of a standard entry

- **Decision**:
  - `running`: from the start call.
  - `success`: the finalize status is `success`. `GoalReached` is `true` when the caller sets the new context flag
    `GoalReached`. `SequenceExecutionService` sets it from `res.IsGoalReached`.
  - `cancelled`: the finalize status is `failure`, and the context has `CancellationReason` (time limit) or the new
    flag `Stopped` (a user stop). `SequenceExecutionService.FinalizeAbandonedAsync` sets `Stopped` when `cancelled`
    is true and no time limit applied. The message is the summary of the run.
  - `failure`: any other `failure`. The message is the `ReasonText` of the last step outcome whose status
    (`ExecutionLogService.MapStepStatus`) is `failure`. If no step has a reason text, the message is the summary of
    the run. If the summary is also empty, the message is null, and the UI shows "No error message".
  - A run with the status `success` that ended at its time limit by choice (feature 170) is `success`.
- **Rationale**: The step outcomes are already built in `LogSequenceFinalizeAsync`, so the last error costs nothing.
  The flags come from the callers that know the cause, and the verbose entry does not change.

## R7. Retention, cleanup, and the start sweep

- **Decision**:
  - `ExecutionLogService.CleanupExpiredAsync` calls `DeleteExpiredAsync` on the two stores with the same policy and
    adds the counts. When the policy is disabled, it deletes nothing from the two stores.
  - The age of a standard entry comes from `StartedAtUtc`, as the verbose age comes from `TimestampUtc`. An entry with
    the result `running` is not deleted.
  - The start sweep in `ExecutionLogRetentionCleanupService` also calls `CloseAbandonedRunningAsync` on the standard
    store. A `running` standard entry from an earlier process gets the result `failure`, an end time equal to its
    start time, and the message "The service stopped before the run ended."
  - `RetentionExpiresUtc` uses the same formula as the verbose entries.
- **Rationale**: Spec FR-016 and the edge case for a service stop.

## R8. Default value and existing installations

- **Decision**: The default value of `verboseEnabled` is `false`, also after an upgrade (spec Assumptions). The
  installer does not write the setting file. Existing verbose entries stay until the retention removes them.
- **Default from the configuration**: when the setting file does not exist, the repository uses the configuration
  value `Service:ExecutionLogs:VerboseDefault` (default `false`). The installer does not set this value.
- **Tests**: Most existing integration and contract tests read verbose entries. The tests use many hosts and data
  folders, so a seed file is not practical. A `[ModuleInitializer]` in the integration test assembly and in the
  contract test assembly sets the environment variable `Service__ExecutionLogs__VerboseDefault=true`. The new tests
  for the default value set the setting to `false` through `PUT /api/execution-logs/settings`, or they write the
  setting file before the host starts. Unit tests that create `ExecutionLogService` directly pass no settings
  repository. The constructor parameter is optional, and `null` means "verbose on". Production code always registers
  the repository in `GameBotServiceSetup`.
- **Test fakes**: four unit test classes implement `IExecutionLogService` (`RecordingExecutionLog`,
  `StepLogRecordingLog`, `QueueMonitorServiceTests.FakeExecutionLog`, `StepThroughServiceRig.RecordingLog`). They get
  the new interface members.
- **Rationale**: The existing tests keep their meaning. New tests cover the `false` value.

## R9. API

- **Decision**:
  - `GET /api/execution-logs/standard`: list of standard entries (kind `sequence`), newest first, with the same filter
    parameters as the verbose list (`filterObjectName`, `filterStatus`, `filterTimestamp`, `origin`, `pageSize`,
    `cursor`). The name filter matches the sequence name or the queue name.
  - `GET /api/execution-logs/settings` and `PUT /api/execution-logs/settings`: read and set `verboseEnabled`.
  - The literal routes `/standard` and `/settings` are more specific than `/{id}`, so ASP.NET Core routes them first.
    The same is true today for `/retention`.
- **Rationale**: Same group, same authorization, same filter names. The UI shares one filter state (spec FR-017).

## R10. UI

- **Decision**:
  - `ExecutionLogs.tsx` keeps the filter state and the time display option, and shows a "Verbose log" checkbox in the
    page header actions.
  - Desktop layout: two tabs, "Standard" (default) and "Verbose". The existing grid moves to a new component
    `VerboseLogGrid.tsx` with no behavior change. A new component `StandardLogView.tsx` shows the groups.
  - Phone layout: `StandardLogView` as a card list, and the checkbox. No tabs. The area changes from `desktop-only`
    to `reduced` in `navigation.ts`. `MORE_DESKTOP_ONLY_ROWS` loses `execution-logs`, and `MORE_ROWS` gets it.
  - "Details" link: it sets the tab to "Verbose" and a focus target (`rootId`, `executionId`). `VerboseLogGrid` reads
    the root with `GET /api/execution-logs/{rootId}`, adds it at the top of the list if the current page does not
    have it, expands it, loads its subtree, and scrolls to the row of the sequence execution with a highlight.
- **Rationale**: The existing tree tests keep their meaning. The phone layout follows `docs/mobile-ui-principles.md`
  (no horizontal scroll, touch targets of 44 px, cards instead of tables).
