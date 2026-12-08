---

description: "Task list for feature 228: standard and verbose execution logs"
---

# Tasks: Standard and verbose execution logs

**Input**: Design documents from `specs/228-verbose-execution-logs/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/execution-logs-api.md,
contracts/execution-logs-ui.md, quickstart.md

**Tests**: Constitution Principle II requires tests. In each story, write the tests first and make sure that they fail
before the code change.

**Organization**: Tasks are grouped by user story. All text (code comments, OpenAPI text, UI text, docs) MUST obey STE
(constitution Principle VI).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies on open tasks)
- **[Story]**: The user story of the task (US1 to US5)

---

## Phase 1: Setup

**Purpose**: Make sure that the base is green before the change.

- [x] T001 Build the solution with `dotnet build "C:\src\GameBot\GameBot.sln" -c Debug`. Run `dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~ExecutionLog"` and `npm --prefix "C:\src\GameBot\src\web-ui" run test -- ExecutionLogs`. Record the result. A red result is a hard stop.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: The new data types, the two new stores, the new context fields, and the test default. All stories use them.

- [x] T002 [P] Create `src/GameBot.Domain/Logging/StandardLogModels.cs` with the types of `data-model.md`: `StandardLogEntry` (sealed class with `init` properties, the fields of the table), static classes `StandardLogKinds` (`Sequence = "sequence"`, `Queue = "queue"`) and `StandardLogResults` (`Running`, `Success`, `Failure`, `Cancelled`), `StandardLogQuery` (fields of the query table; `Kind` default `"sequence"`, `PageSize` default 50), and record `StandardLogPage(IReadOnlyList<StandardLogEntry> Items, string? NextCursor)`. Add STE XML summaries.
- [x] T003 [P] Create `src/GameBot.Domain/Logging/IStandardLogRepository.cs` with the five members of `data-model.md` (`UpsertAsync`, `GetAsync`, `QueryAsync`, `DeleteExpiredAsync`, `CloseAbandonedRunningAsync`) and STE XML summaries.
- [x] T004 [P] Create `src/GameBot.Domain/Logging/ExecutionLogSettings.cs` (`VerboseEnabled` bool, `UpdatedAtUtc` DateTimeOffset?) and `src/GameBot.Domain/Logging/ExecutionLogSettingsRepository.cs` with `IExecutionLogSettingsRepository` (`GetAsync`, `SaveAsync`) and the class `ExecutionLogSettingsRepository(string storageRoot, bool verboseDefault)`. It reads `<storageRoot>/config/execution-log-settings.json` one time and keeps the value in memory (lock with a `SemaphoreSlim`). A missing or broken file gives `VerboseEnabled = verboseDefault`. `SaveAsync` sets `UpdatedAtUtc`, writes through `AtomicFileWriter` (see `ExecutionLogRetentionPolicyRepository.cs` for the pattern), then updates the memory value.
- [x] T005 Write `tests/unit/ExecutionLogs/FileStandardLogRepositoryTests.cs` (tests first; they fail to build until T006): (a) `UpsertAsync` then `GetAsync` gives the same entry; a second `UpsertAsync` with the same id replaces it; (b) `QueryAsync` gives kind `sequence` only by default, newest `StartedAtUtc` first, `PageSize` and `Cursor` as in `ExecutionLogRepositoryQueryTests`; (c) `FilterObjectName` matches the sequence name or the queue name, no case; (d) `FilterStatus` `failure` gives `failure` and `cancelled`; `goalReached` gives only entries with `GoalReached`; (e) `FilterTimestamp` and `Origin`; (f) `QueueId` with `Kind = queue`; (g) `DeleteExpiredAsync` removes entries with `StartedAtUtc + retention <= now` and keeps `running` entries; (h) `CloseAbandonedRunningAsync` sets `failure`, `EndedAtUtc = StartedAtUtc`, and the message "The service stopped before the run ended." only for `running` entries that started before the process start; (i) a broken `.json` file is skipped at load; (j) a new repository on the same folder reads the files.
- [x] T006 Create `src/GameBot.Domain/Logging/FileStandardLogRepository.cs` (implements `IStandardLogRepository`, `IDisposable`) with the pattern of `FileExecutionLogRepository.cs`: folder `<storageRoot>/standard-logs`, an `ImmutableArray` cache loaded one time, one `SemaphoreSlim`, write through a `.tmp` file and `File.Move`, a broken file is skipped, the query and filter rules of T005 (reuse the local time text format of `FormatTimestampSearchText`), `DeleteExpiredAsync` with the same counters and stray-file rule, and `CloseAbandonedRunningAsync`. Make T005 pass.
- [x] T007 [P] Write `tests/unit/ExecutionLogs/ExecutionLogSettingsRepositoryTests.cs`: missing file gives the default (true and false cases); `SaveAsync` writes the file and a new repository reads the saved value; a broken file gives the default; `UpdatedAtUtc` is set. Make it pass with T004.
- [x] T008 Add the fields `OriginatingQueueName` (string?), `Stopped` (bool), and `GoalReached` (bool) with STE XML summaries to `src/GameBot.Service/Services/ExecutionLog/ExecutionLogContext.cs` (`data-model.md`, "ExecutionLogContext").
- [x] T009 Add to `IExecutionLogService` in `src/GameBot.Service/Services/ExecutionLog/ExecutionLogService.cs`: `Task<StandardLogPage> QueryStandardAsync(StandardLogQuery query, CancellationToken ct = default)`, `Task<ExecutionLogSettings> GetSettingsAsync(CancellationToken ct = default)`, and `Task<ExecutionLogSettings> UpdateSettingsAsync(bool verboseEnabled, CancellationToken ct = default)`. Change the `ExecutionLogService` constructor to `(IExecutionLogRepository repository, IExecutionLogRetentionPolicyRepository retentionRepository, IStandardLogRepository? standardRepository = null, IExecutionLogSettingsRepository? settingsRepository = null, ILogger<ExecutionLogService>? logger = null)`. A null `standardRepository` means "no standard log" (all standard writes are skipped). A null `settingsRepository` means "verbose on" (research R8). Implement the three new members: `QueryStandardAsync` calls the standard repository (empty page when null); `GetSettingsAsync` and `UpdateSettingsAsync` call the settings repository (when null: `VerboseEnabled = true`, and the update returns the value with no write).
- [x] T010 Add the new members of T009 to the four test fakes that implement `IExecutionLogService`: `tests/unit/Queues/RecordingExecutionLog.cs`, `tests/unit/Commands/CommandExecutorStepLogTests.cs` (`StepLogRecordingLog`), `tests/unit/Queues/QueueMonitorServiceTests.cs` (`FakeExecutionLog`), and `tests/unit/StepThrough/StepThroughServiceRig.cs` (`RecordingLog`). Return an empty page and `VerboseEnabled = true`.
- [x] T011 In `src/GameBot.Service/GameBotServiceSetup.cs`, near line 313, register `IStandardLogRepository` as a singleton `new FileStandardLogRepository(storageRoot)` and `IExecutionLogSettingsRepository` as a singleton `new ExecutionLogSettingsRepository(storageRoot, builder.Configuration.GetValue<bool>("Service:ExecutionLogs:VerboseDefault"))`. `ExecutionLogService` gets them through the constructor of T009.
- [x] T012 [P] Create `tests/integration/VerboseLogDefault.cs` and `tests/contract/VerboseLogDefault.cs`: an internal static class with a `[System.Runtime.CompilerServices.ModuleInitializer]` method that calls `Environment.SetEnvironmentVariable("Service__ExecutionLogs__VerboseDefault", "true")`. Add an STE comment: the existing tests read verbose entries, so the test hosts start with the verbose log on (research R8). If the analyzer reports CA2255 for a module initializer in a test assembly, add a local suppression with an STE justification.
- [x] T013 Build the solution and run the unit tests of T005 and T007 and the full test project `tests/unit/GameBot.UnitTests.csproj`. All MUST pass. No behavior change yet.

**Checkpoint**: The stores and the settings exist. No caller writes to them yet.

---

## Phase 3: User Story 1 - See which sequences ran and their results (Priority: P1) MVP

**Goal**: Each sequence run writes a standard entry. `GET /api/execution-logs/standard` lists them. The page shows the
standard log in a "Standard" tab, grouped by queue.

**Independent Test**: Run a queue with a sequence that succeeds and a sequence that fails. The standard log shows the
two runs under the queue name, with start time, end time, result, and the error message of the failed run.

### Tests for User Story 1

- [x] T014 [P] [US1] Write `tests/unit/ExecutionLogs/StandardLogWriterTests.cs` for the result rules of `data-model.md` ("Result rules"): `success` gives `success` and a null message; `success` with `GoalReached` gives `GoalReached = true`; `failure` with `CancellationReason` gives `cancelled` and the run summary; `failure` with `Stopped` gives `cancelled`; `failure` with step outcomes gives the `ReasonText` of the last step outcome whose `ExecutionLogService.MapStepStatus(Outcome)` is `failure`; `failure` with no step reason gives the summary; `failure` with an empty summary gives null; a message longer than 500 characters is cut to 500.
- [x] T015 [P] [US1] Write `tests/unit/ExecutionLogs/ExecutionLogServiceStandardTests.cs` with an in-memory `IStandardLogRepository` fake and the real `ExecutionLogService`: (a) `LogSequenceStartAsync` with a parent context that has `OriginatingQueueId` "q1" and `OriginatingQueueName` "Farm" writes a `running` standard entry with the returned id, kind `sequence`, queue id and name, sequence id and name, `StartedAtUtc`, and `Origin`; (b) `LogSequenceStartAsync` with no parent context writes an entry with null queue fields; (c) `LogSequenceFinalizeAsync` updates the entry: `EndedAtUtc`, result, and message; it keeps the queue fields from the start entry (the finalize context has no queue fields); (d) `LogSequenceExecutionAsync` (device fault) writes one final `failure` entry with the message `device_not_live: <reason>` and `EndedAtUtc = StartedAtUtc`; (e) `LogQueueStartAsync` and `LogQueueFinalizeAsync` write and update one entry of kind `queue` with the run id (`data-model.md`); `LogQueueFinalizeAsync` with a newer root id (after a rotation) and `runId` = the first root id updates the first queue entry to the final result, and writes no second queue entry; the queue entry `Message` is the run summary for `success` and for `failure`; (f) a standard repository that throws does not stop the verbose write and does not throw to the caller.
- [x] T016 [P] [US1] Write `tests/contract/ExecutionLogs/StandardLogApiContractTests.cs` for `GET /api/execution-logs/standard` (`contracts/execution-logs-api.md`): status 200, the shape `{ items[], nextCursor }`, the item field names and types, kind `queue` entries are not in the list, newest first, the filter parameters, and 401 with no token. Seed the entries by writing `standard-logs/*.json` files into the data folder before the host starts (see `ExecutionLogsApiContractTests.cs` for the host setup).
- [x] T017 [P] [US1] Write `tests/integration/ExecutionLogs/StandardLogIntegrationTests.cs`: (a) a queue run with one sequence that succeeds and one that fails (a missing image in a WaitForImage step, as other queue tests do) gives two standard entries under the queue, with results `success` and `failure` and the error message of the failed step; (b) a direct run (`POST /api/sequences/{id}/execute`) gives an entry with null queue fields; (c) a step-through run gives an entry with `origin` `step-through` and null queue fields; (d) a sequence run that is in progress shows `running` and no `endedAtUtc`; (e) after a queue run, rename the queue and the sequence (`PUT` on the queue and the sequence); the standard entries of that run still show the old names (spec FR-019).
- [x] T018 [P] [US1] Write `src/web-ui/src/pages/__tests__/standardLogGroups.test.ts` for the pure grouping of `standardLogGroups.ts`: groups by `queueId`, null queue gives the group "Direct runs", group order by the newest run, row order newest first, counts text ("Farm · 12 runs · 2 failed"; `cancelled` counts as failed), message text "No error message" for a `failure` with a null message, chip text and state of `contracts/execution-logs-ui.md` ("Status chip text").

### Implementation for User Story 1

- [x] T019 [US1] Create `src/GameBot.Service/Services/ExecutionLog/StandardLogWriter.cs` (internal static class): `BuildStart(...)`, `BuildFinal(...)`, and `ResolveResult(string finalStatus, ExecutionLogContext context, string summary, IReadOnlyList<ExecutionStepOutcome> stepOutcomes)` with the rules of T014. Make T014 pass.
- [x] T020 [US1] In `src/GameBot.Service/Services/ExecutionLog/ExecutionLogService.cs`, write the standard entries (research R2): in both `LogSequenceStartAsync` overloads (after the id is made), in `LogSequenceFinalizeAsync` (read the standard entry by id; if it does not exist, build one from the context), in `LogSequenceExecutionAsync`, and in `LogQueueStartAsync` and `LogQueueFinalizeAsync` (kind `queue`). Add the optional parameter `string? runId = null` to `LogQueueFinalizeAsync` in `IExecutionLogService` and in `ExecutionLogService` (and in the four test fakes of T010); the queue entry uses `runId ?? executionId` as its id, and its `Message` is the `summary` argument for all results (research R4, `data-model.md`). Set `HasVerboseEntry` and `VerboseRootId` from the verbose write of the same call (for now always true; T034 makes it depend on the setting). Use the same `RetentionExpiresUtc` formula as the verbose entry. Wrap each standard write in a `try`/`catch`; on a fault, log with a new `LoggerMessage` (event id 7106, Warning, STE text: "The standard log could not write the entry {Id}. The run continues.") and continue. Make T015 pass.
- [x] T021 [US1] Set the queue name (research R5): in `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs`, add `OriginatingQueueName = queue.Name` next to `OriginatingQueueId` near line 1169, and the queue name next to `OriginatingQueueId = queueId` near line 1612 (use the queue name that is in scope there; read the method to find it). In `src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs` near line 765, copy `OriginatingQueueName = parentContext?.OriginatingQueueName` to the child context. In `QueueExecutionService.RunAsync`, near line 1099, pass `runId: rootId` to `LogQueueFinalizeAsync` (`rootId` is the first root id of line 355; the rotation does not change it).
- [x] T022 [US1] In `src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs`: in the finalize context near line 838, set `GoalReached = res.IsGoalReached`; in `FinalizeAbandonedAsync` near line 257, set `Stopped = cancelled && timeLimitMs is null && !endedByChoice`. In `src/GameBot.Service/Services/StepThrough/StepThroughService.cs` near line 599, set the same flags if the finalize there has the data (read the method; set `Stopped` when the step-through ends by a user stop).
- [x] T023 [US1] Add DTOs to `src/GameBot.Service/Models/ExecutionLogs.cs`: `StandardLogEntryDto` (the fields of `contracts/execution-logs-api.md`, camelCase by the web defaults) and `StandardLogListResponseDto` (`Items`, `NextCursor`). Add `GET /standard` to `src/GameBot.Service/Endpoints/ExecutionLogsEndpoints.cs` before `/{id}` with the query parameters of the contract, `Kind = "sequence"`, `.WithName("ListStandardLogs")`, and the STE summary of the contract ("OpenAPI text"). Make T016 pass.
- [x] T024 [P] [US1] Add to `src/web-ui/src/services/executionLogsApi.ts`: the types `StandardLogEntryDto` and `StandardLogListResponseDto`, and `listStandardLogs(params)` with the same parameter names as `listExecutionLogs`. Add a test in `src/web-ui/src/services/__tests__/executionLogsApi.spec.ts` for the URL and the query string.
- [x] T025 [US1] Create `src/web-ui/src/pages/standardLogGroups.ts` (pure functions for T018) and `src/web-ui/src/pages/StandardLogView.tsx`. Props: the shared filter values, the time display mode, `layout: 'desktop' | 'phone'`, and `onOpenDetails?(rootId, executionId)`. Desktop: one table section per group with the group header and the columns Started, Sequence, Ended, Result, Message, Details (`contracts/execution-logs-ui.md`). Load with `listStandardLogs` (page size 50), "Load more" appends the next page, poll every 2 s while any loaded entry is `running` (same pattern as the existing grid), empty text "No runs found for the current filters.". Use `StatusChip` and the existing CSS classes; add new classes to `src/web-ui/src/pages/SettingsPages.css`. Make T018 pass.
- [x] T026 [US1] Split `src/web-ui/src/pages/ExecutionLogs.tsx`: move the existing grid (state for list, sort, expand, subtrees, polling, and `renderGrid` without the filter bar) to a new component `src/web-ui/src/pages/VerboseLogGrid.tsx` with no behavior change. It gets the filter values and the time display mode as props. `ExecutionLogsPage` keeps the filter state and the filter bar, and shows two tabs "Standard" (default) and "Verbose" (`role="tablist"`, the existing tab style of the Settings pages). The "Standard" tab shows `StandardLogView` with `layout="desktop"`. The "Verbose" tab shows `VerboseLogGrid`. The "Refresh" button reloads the active tab. The sort buttons stay in `VerboseLogGrid`.
- [x] T027 [US1] Update the existing web UI tests in `src/web-ui/src/pages/__tests__/` (`ExecutionLogs.test.tsx`, `ExecutionLogs.goalReached.test.tsx`, `ExecutionLogs.noBreak.test.tsx`, `ExecutionLogs.stepThrough.test.tsx`, `ExecutionLogsPolling.test.tsx`, `ExecutionLogsStandalone.test.tsx`, `ExecutionLogsTree.test.tsx`, `ExecutionLogs.settingsLayout.test.tsx`): mock `listStandardLogs`, and select the "Verbose" tab before the checks of the verbose grid. Do not change the expected verbose behavior. Write `src/web-ui/src/pages/__tests__/ExecutionLogs.levels.test.tsx` with the first checks: the "Standard" tab is selected at the start; it shows the groups and the rows of a mocked standard list; a `failure` row shows its message.
- [x] T028 [US1] Run T014 to T018 and T024, the unit, contract, and integration tests in the `ExecutionLogs` folders, and `npm --prefix "C:\src\GameBot\src\web-ui" run test`. All MUST pass.

**Checkpoint**: US1 works with the verbose log always on.

---

## Phase 4: User Story 2 - Turn the verbose log on and off (Priority: P1)

**Goal**: A "Verbose log" checkbox controls the verbose entries. The default is off. A run keeps the setting of its
start. The Monitor page still shows the last queue result.

**Independent Test**: Clear the checkbox and run a queue: no new verbose entries. Set the checkbox and run the queue
again: new verbose entries.

### Tests for User Story 2

- [x] T029 [P] [US2] Write `tests/unit/ExecutionLogs/ExecutionLogVerboseGateTests.cs` with the real repositories in a temp folder (or fakes) and a settings fake (research R3): (a) setting off: queue start, sequence start, sequence finalize, standalone command, command with a parent, `LogStepExecutionAsync`, `LogSequenceExecutionAsync`, and `LogQueueDeviceFaultAsync` write no verbose entry, and the standard entries exist with `HasVerboseEntry = false` and `VerboseRootId = null`; the start calls still return ids; (b) setting on: all verbose entries as today, and `HasVerboseEntry = true` with `VerboseRootId` = the queue root id (queue firing) or the own id (direct run); (c) a sequence started with the setting on and finalized after a change to off: the verbose entry is finalized (not left `running`); (d) a sequence started with the setting off and finalized after a change to on: no verbose entry is written; (e) a command with a parent id is written only when the parent verbose entry exists; (f) a queue run started with the setting off, then the setting on, then a sequence start: the service writes the queue root entry (status `running`, queue id and name from the context) before the sequence entry, and the sequence entry is a child of it; (g) `LogQueueFinalizeAsync` updates an existing root also when the setting is off, and writes nothing when no root exists (with the setting off or on); (h) settings repository null: verbose on; (i) setting on, a queue run, a rotation (`LogQueueRotateAsync`), one sequence before and one after the rotation, then `LogQueueFinalizeAsync` with the newest root id and `runId` = the first root id: the two standard sequence entries have the same `QueueId`, so the UI shows them in one group; exactly one standard queue entry exists, with a final result; (j) setting on, a queue run with a verbose root, then the setting off, then `LogQueueRotateAsync`: the old segment is closed (not `running`, no `RotatedToExecutionId`), no new verbose root exists, the method returns a new id, a later sequence start with that id as parent writes no verbose entry; then the setting on and one more sequence start: `EnsureQueueRootAsync` writes the root with that id, and the sequence entry is its child.
- [x] T030 [P] [US2] Extend `tests/unit/Queues/QueueMonitorServiceTests.cs` (or create `tests/unit/Queues/QueueMonitorLastOutcomeTests.cs`): the last outcome comes from the newest standard entry of kind `queue` that is not `running`; when no such entry exists, it comes from the verbose store as today; a queue run that rotated and then ended gives its final result (not `running`), with the run summary as the text. To make this testable, `QueueMonitorService` gets the standard data through `IExecutionLogService.QueryStandardAsync` with `Kind = "queue"` and `QueueId`.
- [x] T031 [P] [US2] Extend `tests/contract/ExecutionLogs/StandardLogApiContractTests.cs` (or create `tests/contract/ExecutionLogs/ExecutionLogSettingsContractTests.cs`): `GET /api/execution-logs/settings` gives `{ verboseEnabled, updatedAtUtc }`; `PUT` with `{ "verboseEnabled": false }` gives 200 and the new value; a GET after the PUT gives the new value; a PUT with a body that is not valid gives 400; 401 with no token. Add the three new endpoints to `tests/contract/ExecutionLogs/ExecutionLogsApiDescriptionTests.cs` (summary text of the contract).
- [x] T032 [P] [US2] Write `tests/integration/ExecutionLogs/VerboseLogSettingIntegrationTests.cs`: (a) a new host with the setting file `{"verboseEnabled": false}` in `config/`: a direct sequence run writes a standard entry and no file in `execution-logs/`; (b) `PUT /api/execution-logs/settings` with true, then a run: new verbose entries; (c) the value survives a new host on the same data folder; (d) with the verbose log off, a queue run that ends gives the Monitor "last outcome" (see `tests/integration/Queues/QueueMonitorEndpointTests.cs`); (e) a host with no setting file and the environment variable `Service__ExecutionLogs__VerboseDefault` set to `false` gives `verboseEnabled: false` (set the variable in the test and restore the old value at the end).
- [x] T033 [P] [US2] Extend `src/web-ui/src/pages/__tests__/ExecutionLogs.levels.test.tsx`: the checkbox "Verbose log" shows the value of a mocked `getExecutionLogSettings`; a click calls `setExecutionLogSettings` with the new value; the checkbox is disabled while the request runs; a failed request sets the old value back and shows the error text.

### Implementation for User Story 2

- [x] T034 [US2] Implement the verbose gate in `src/GameBot.Service/Services/ExecutionLog/ExecutionLogService.cs` (research R3, plan "Verbose gate"): a private `IsVerboseAsync(ct)`; skip the verbose write in the opener calls when it gives false; in `LogCommandExecutionAsync` with a parent id, write only when `_repository.GetAsync(parentId)` is not null; in `LogSequenceFinalizeAsync` and `LogQueueFinalizeAsync`, use one rule: write the verbose entry when it exists (the existing `existing` lookup is not null), and write nothing when it does not exist, whatever the setting is; in `LogQueueRotateAsync`, when the setting is off, close the old segment as today but with no `RotatedToExecutionId` and with the rotation detail text of research R3, write no continuation root, and return the new id (research R3); add `EnsureQueueRootAsync(rootId, queueId, queueName, ct)` and call it in `LogSequenceStartAsync` (parent overload) and `LogQueueDeviceFaultAsync` before the verbose write when the root does not exist. Set `HasVerboseEntry` and `VerboseRootId` on the standard entries from the real verbose write (replace the T020 placeholder). Make T029 pass.
- [x] T035 [US2] In `src/GameBot.Service/Services/QueueExecution/QueueMonitorService.cs`, change `BuildLastOutcomeAsync` (near line 245): read `_log.QueryStandardAsync(new StandardLogQuery { Kind = "queue", QueueId = queueId, PageSize = 20 })` first and use the newest entry that is not `running` (`RunOutcome(entry.Result, entry.Message ?? string.Empty)`; the queue entry result is `success` or `failure`, and its `Message` is the run summary from T020, so the Monitor text does not change); if none exists, use the current verbose query. Make T030 pass.
- [x] T036 [US2] Add DTOs `ExecutionLogSettingsDto` (`VerboseEnabled`, `UpdatedAtUtc`) and `ExecutionLogSettingsPatchDto` (`VerboseEnabled` as `bool?`; null gives 400) to `src/GameBot.Service/Models/ExecutionLogs.cs`, and `GET /settings` and `PUT /settings` to `src/GameBot.Service/Endpoints/ExecutionLogsEndpoints.cs` before `/{id}`, with the names `GetExecutionLogSettings` and `UpdateExecutionLogSettings` and the STE summaries of the contract. Make T031 pass.
- [x] T037 [US2] Add `getExecutionLogSettings()` and `setExecutionLogSettings(verboseEnabled)` to `src/web-ui/src/services/executionLogsApi.ts` (with a test in `executionLogsApi.spec.ts`). In `src/web-ui/src/pages/ExecutionLogs.tsx`, add the checkbox "Verbose log" with the hint text of `contracts/execution-logs-ui.md` in the page header actions, in the desktop layout and in the phone layout. Make T033 pass.
- [x] T038 [US2] Run T029 to T033, the full unit, contract, and integration test projects, and the web UI tests. All MUST pass. Fix each existing test that fails because of the gate (the module initializer of T012 must keep the verbose log on in the test hosts).

**Checkpoint**: US1 and US2 work. The default installation writes no verbose entries.

---

## Phase 5: User Story 3 - See the verbose log in the desktop layout (Priority: P2)

**Goal**: The "Verbose" tab has an empty-state text about the checkbox. A "Details" link on a standard row opens the
verbose entry of the same run.

**Independent Test**: With the verbose log on, run a queue, select "Details" on a row: the "Verbose" tab opens with the
run expanded and highlighted.

- [x] T039 [P] [US3] Extend `src/web-ui/src/pages/__tests__/ExecutionLogs.levels.test.tsx`: (a) a standard row with `hasVerboseEntry: true` has a "Details" link; a row with false has none; (b) a click on "Details" selects the "Verbose" tab, calls `getExecutionSubtree(verboseRootId)`, expands the root, and marks the row of the sequence execution id (a CSS class and `aria-current="true"`); (c) when the root is not in the loaded verbose page, the grid reads it with the single-entry call and shows it at the top; (d) with an empty verbose list and the setting off, the "Verbose" tab shows "No verbose log entries. Set the Verbose log checkbox to record all details of new runs."
- [x] T040 [US3] In `src/web-ui/src/services/executionLogsApi.ts`, add `getExecutionLog(id)` for `GET /api/execution-logs/{id}` if it does not exist (it gives the legacy entry fields). In `src/web-ui/src/pages/VerboseLogGrid.tsx`, add the prop `focus?: { rootId: string; executionId: string }`: when it is set, read the root if the current items do not have it and put it first, expand it, load its subtree, expand the path of nodes to the node with `executionId`, add the highlight to that row, and scroll it into view. Add the empty-state text of T039 (d) with the prop `verboseEnabled`. In `src/web-ui/src/pages/ExecutionLogs.tsx`, pass `onOpenDetails` to `StandardLogView`; it sets the focus and selects the "Verbose" tab. In `StandardLogView.tsx`, show the "Details" link in the desktop layout only. Make T039 pass.

**Checkpoint**: US3 works.

---

## Phase 6: User Story 4 - See the standard log on a phone (Priority: P2)

**Goal**: The phone layout shows the checkbox and the standard log as cards, with no verbose log.

**Independent Test**: Open the page in the phone layout: checkbox and cards, no "Verbose" tab, no horizontal scroll.

- [x] T041 [P] [US4] Update `src/web-ui/src/pages/__tests__/ExecutionLogsResponsive.test.tsx` and the navigation tests that check the phone level or the More rows (search `src/web-ui/src` for `MORE_DESKTOP_ONLY_ROWS` and `'execution-logs'` in `__tests__`): in the phone layout, the page shows the checkbox and the standard log cards; it shows no tab list, no "Verbose" tab, no "Details" link, and no desktop-only notice; the More page lists "Execution logs" as a normal row.
- [x] T042 [US4] In `src/web-ui/src/types/navigation.ts`, set `phone: 'reduced'` for `execution-logs`, remove `'execution-logs'` from `MORE_DESKTOP_ONLY_ROWS`, and add it to `MORE_ROWS` as the first item. In `src/web-ui/src/pages/ExecutionLogs.tsx`, use the existing layout mode hook (see how other `reduced` pages read the layout mode, for example the Queues page) and render, in the phone layout, the checkbox, the filter bar, and `StandardLogView` with `layout="phone"` and no tabs. In `StandardLogView.tsx`, add the phone card layout of `contracts/execution-logs-ui.md` (sequence name, result chip, start time, duration, message) with touch targets of 44 px and no horizontal scroll (`docs/mobile-ui-principles.md`, "Rules"). Make T041 pass.

**Checkpoint**: US4 works.

---

## Phase 7: User Story 5 - Same retention and options for both logs (Priority: P2)

**Goal**: One retention policy and one filter state apply to the two logs.

**Independent Test**: Retention 1 day, one old entry in each store: the cleanup removes the two entries and keeps new
entries. A status filter stays the same when the tab changes.

- [x] T043 [P] [US5] Write `tests/unit/ExecutionLogs/ExecutionLogServiceCleanupTests.cs`: `CleanupExpiredAsync` with the policy enabled calls `DeleteExpiredAsync` on the two stores with the same retention and returns the sum of the counts; with the policy disabled, it calls neither. Extend `tests/unit/ExecutionLogs/ExecutionLogRetentionCleanupServiceLogTests.cs` (or a new test file next to it): the start sweep calls `CloseAbandonedRunningAsync` on the two stores, and a fault in one store does not stop the sweep of the other store.
- [x] T044 [P] [US5] Write `tests/integration/ExecutionLogs/StandardLogRetentionIntegrationTests.cs` with the pattern of `ExecutionLogRetentionAgeIntegrationTests.cs`: an old entry in each store is removed and a new entry in each store stays; with the policy disabled, no entry is removed; a `running` standard entry from before the host start gets `failure` and the message "The service stopped before the run ended." after the start sweep.
- [x] T045 [P] [US5] Extend `src/web-ui/src/pages/__tests__/ExecutionLogs.levels.test.tsx`: a status filter "Failed", a name filter, an origin filter, a time filter, and the time display mode set on the "Standard" tab stay set on the "Verbose" tab, and the reverse; `listStandardLogs` and `listExecutionLogs` get the same filter values.
- [x] T046 [US5] In `src/GameBot.Service/Services/ExecutionLog/ExecutionLogService.cs`, change `CleanupExpiredAsync` to clean the two stores and add the counts (`ExecutionLogCleanupResult` with the sum; `FirstError` from the first store that has one). In `src/GameBot.Service/Hosted/ExecutionLogRetentionCleanupService.cs`, in the start sweep, also call `IStandardLogRepository.CloseAbandonedRunningAsync` in its own `try`/`catch` and add the count to the log line. Make T043 and T044 pass. Make T045 pass (the filter state is already shared by T026; fix it if a test fails).

**Checkpoint**: All user stories work.

---

## Phase 8: Polish & Cross-Cutting Concerns

- [x] T047 [P] Write `tests/integration/ExecutionLogs/StandardLogPerformanceIntegrationTests.cs` with the pattern of `ExecutionLogsPerformanceIntegrationTests.cs`: 10 000 standard entry files; `GET /api/execution-logs/standard` with a name filter answers in less than 200 ms after the first load (plan, Performance Goals). Use the same tolerance and CI rules as the existing performance test.
- [x] T048 [P] Update `docs/architecture.md`: in the execution log text, add in STE the standard log (store `standard-logs/`, one entry for each sequence run, always on), the verbose log setting (`config/execution-log-settings.json`, default off, `Service:ExecutionLogs:VerboseDefault`), the three new endpoints, the one retention policy for the two stores, and the Monitor last outcome source. Change line 68 if the Settings page list needs it. Refresh the `_Last reviewed:` line at the top (constitution Principle V): set the date to the implementation date and put "feature 228: standard and verbose execution logs, see the execution log text" before the current feature 227 note.
- [x] T049 [P] Update `docs/mobile-ui-principles.md`: in the table "Level of each current area" (line 43), set "Execution logs" to `reduced`. Add one STE sentence that the phone layout shows the standard log and the checkbox, but not the verbose log.
- [x] T050 [P] Add a `CHANGELOG.md` entry for feature 228 in STE, in the format of the existing entries: the new standard log (always on, one row for each sequence run, grouped by queue, with the last error message), the "Verbose log" checkbox (default off, also after an upgrade; set it to keep the full details), the "Standard" and "Verbose" tabs, the "Details" link, the phone support, and the one retention policy. Mention the version bump of T055.
- [x] T051 [P] Add a row `| 228 | Standard and verbose execution logs | Implemented |` to `specs/STATUS.md` after row 227, and set the **Status** line of `specs/228-verbose-execution-logs/spec.md` to `Implemented`.
- [x] T052 Check STE (constitution Principle VI) in all new and changed text: code comments, `LoggerMessage` texts, OpenAPI text, UI text, docs, and CHANGELOG.
- [x] T053 Run `npm --prefix "C:\src\GameBot\src\web-ui" run lint` and fix all errors in the changed files.
- [x] T054 Check the shard balance rule (constitution, Workflow; `docs/ci-time.md`, "Shard balance rule"): build the solution in Release, then run `& "C:\src\GameBot\scripts\ci\measure-shards.ps1" -Project unit`, `& "C:\src\GameBot\scripts\ci\measure-shards.ps1" -Project integration`, and `& "C:\src\GameBot\scripts\ci\measure-shards.ps1" -Project contract`. If a script exits with status 1, split the shard that it names in the same change, as `docs/ci-time.md` describes.
- [x] T055 Bump the version (constitution, Workflow, "Version bump"; CLAUDE.md): run `git fetch origin master` and compare `installer/versioning/version.override.json` with `git show origin/master:installer/versioning/version.override.json`. If `minor` or `major` changed, set `patch` to `"0"`. If not, set `patch` to the `patch` on `origin/master` plus 1. Do nothing if the file already has this value. Set `updatedBy` and `updatedAtUtc`. Use the Edit tool (not `Set-Content`). Name the new version in the CHANGELOG entry of T050.
- [x] T056 Build the solution with `dotnet build "C:\src\GameBot\GameBot.sln" -c Debug` (no new warnings; CI treats analyzer warnings as errors) and run the full test projects `tests/unit/GameBot.UnitTests.csproj`, `tests/integration/GameBot.IntegrationTests.csproj`, and `tests/contract/GameBot.ContractTests.csproj`, and `npm --prefix "C:\src\GameBot\src\web-ui" run test`. All MUST pass.
- [x] T057 Do the steps of `specs/228-verbose-execution-logs/quickstart.md` sections 1 to 4 against a local service with the web UI (desktop and 375 px width). Record the result.
  - Result (2026-12-08, local service with `GAMEBOT_USE_ADB=false`, queue "Farm" with a sequence that succeeds and a sequence id that does not exist):
    - Section 1: pass. With no setting file, `verboseEnabled` was false. The "Standard" tab showed "Farm · 2 runs · 1 failed", with "Done" and "Failed" and the error message. No "Details" link. The "Verbose" tab showed the checkbox text. 0 files in `execution-logs/`.
    - Section 2: pass. With the checkbox set, the next run wrote 3 verbose files (queue root and 2 sequences). The new rows had a "Details" link. "Details" opened the "Verbose" tab with the queue run expanded and the failed row highlighted. The setting stayed on after a service restart.
    - Section 3: direct run pass ("Direct runs · 1 run", no queue). Step-through not checked by hand: a step-through needs a sequence step that runs with no device. Integration test T017 (c) covers it.
    - Section 4: pass. At 375 px: cards, the checkbox, no tabs, no "Details" link, page width 375 px (no horizontal scroll). A change of the checkbox on the phone showed the same value in the desktop layout.
    - Note: at a width of 800 px, the Message column of the desktop table is narrow and cuts the text. The full text is in the cell title.

---

## Dependencies & Execution Order

- Phase 1 (T001) before all.
- Phase 2: T002, T003, T004 in parallel; T005 before T006; T007 after T004; T008 before T009; T009 before T010 and
  T011; T012 at any time in Phase 2; T013 last.
- US1 (Phase 3): after Phase 2. Tests T014 to T018 first. T019 before T020. T020 before T021 and T022. T023 after T020.
  T024 and T025 before T026. T026 before T027. T028 last.
- US2 (Phase 4): after US1 (it changes the same service methods and sets `HasVerboseEntry`). T034 before T035.
  T036 before T037. T038 last.
- US3 (Phase 5): after US1 and US2 (it needs `hasVerboseEntry` and the tabs).
- US4 (Phase 6): after US1 and US2 (it needs `StandardLogView` and the checkbox). Can run in parallel with US3, but
  both change `ExecutionLogs.tsx` and `StandardLogView.tsx`: do them one after the other in one working copy.
- US5 (Phase 7): after US1. T046 can run in parallel with US2 to US4, because it changes other methods; take care with
  `ExecutionLogService.cs` merges.
- Phase 8 after all stories. T050 before T055. T054 and T055 before T056. T056 and T057 last.

## Success criteria map

- SC-001: T025, T027, T057. SC-002: T029 (also the rotation cases i and j), T032 (no verbose files with the setting
  off), T057. SC-003: T015, T017. SC-004: T014, T017. SC-005: T041, T042, T057. SC-006: T043, T044.

## Parallel Example

```text
Phase 2:  T002 (StandardLogModels.cs) | T003 (IStandardLogRepository.cs) | T004 (settings) | T012 (module initializers)
US1 tests: T014 | T015 | T016 | T017 | T018
US2 tests: T029 | T030 | T031 | T032 | T033
Phase 8:  T047 | T048 | T049 | T050 | T051
```

## Implementation Strategy

- **MVP**: Phase 1, Phase 2, Phase 3 (US1). The standard log works, with the verbose log always on.
- Then US2 (P1): the checkbox and the gate. After US2, the default installation writes no verbose entries.
- Then US3, US4, and US5 (P2), then Polish.
- One commit for the implementation after T056 (the pipeline commits it).
