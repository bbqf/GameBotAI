---

description: "Task list for feature 229: reduce the idle memory of the service"
---

# Tasks: Reduce the idle memory of the service

**Input**: Design documents from `specs/229-reduce-idle-memory/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/memory-metrics.md, quickstart.md

**Tests**: The spec requires tests. FR-010 asks for an automated memory test. SC-005 says that the existing log store tests must pass with no change. Constitution Principle II asks for tests of all new logic. Write each test before its implementation, and make sure that it fails first.

**Organization**: The tasks are in groups for each user story, so you can do and test each story alone.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: You can do the task at the same time as other [P] tasks (different files, no dependency on an open task).
- **[Story]**: The user story of the task (US1, US2, US3).
- Each task gives the exact file path.

## Path Conventions

- Domain code: `src/GameBot.Domain/`
- Emulator code: `src/GameBot.Emulator/`
- Service code: `src/GameBot.Service/`
- Tests: `tests/unit/`, `tests/integration/`

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Make sure that the start point is green.

- [X] T001 Build the solution and run the unit tests of the log stores and the capture service: `dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~ExecutionLog|FullyQualifiedName~StandardLog|FullyQualifiedName~BackgroundScreenCapture"`. Record the result. If a test fails, repair it before you continue (constitution "Release blocker").

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: The new types that more than one story uses.

**⚠️ CRITICAL**: Do not start a user story before this phase is complete.

- [X] T002 [P] Create `ExecutionLogSummary` (sealed record with `Id`, `TimestampUtc`, `FinalStatus`, `ObjectType`, `ObjectId`, `DisplayNameSnapshot`, `RootExecutionId`, `ParentExecutionId`, `Origin`) and the static method `ExecutionLogSummary.From(ExecutionLogEntry entry)` in `src/GameBot.Domain/Logging/ExecutionLogSummary.cs`. In the same file, add the internal read type `ExecutionLogSummaryFile` with only the properties of the summary and the nested `objectRef` and `hierarchy` objects (see `specs/229-reduce-idle-memory/data-model.md`). Add a method that converts it to an `ExecutionLogSummary`, and that returns `null` when `id`, `objectRef`, or `hierarchy` is missing.
- [X] T003 [P] Create the interfaces `IExecutionLogStoreStats` (property `int SummaryCount`) and `IStandardLogStoreStats` (property `int EntryCount`) in `src/GameBot.Domain/Logging/ILogStoreStats.cs`. Add XML comments that say that the value is 0 before the first load.
- [X] T004 [P] Add `CaptureIdleStopSeconds` (default 60, 0 turns off the pause) and the static method `NormalizeCaptureIdleStopSeconds(int? value)` (a negative value or null gives 60) to `src/GameBot.Domain/Config/AppConfig.cs`. Write the XML comment in STE and name the environment variable `GAMEBOT_CAPTURE_IDLE_STOP_SECONDS`.
- [X] T005 [P] Add unit tests for `ExecutionLogSummary.From`, for the `ExecutionLogSummaryFile` conversion (a full file gives the correct summary, a file with no `hierarchy` gives `null`), and for `AppConfig.NormalizeCaptureIdleStopSeconds` in `tests/unit/ExecutionLogs/ExecutionLogSummaryTests.cs`.

**Checkpoint**: The foundation is ready. The user stories can start.

---

## Phase 3: User Story 1 - The idle service uses little memory (Priority: P1) 🎯 MVP

**Goal**: The execution log store keeps only summaries. The standard log store stops the full copy on each write. The service uses the workstation garbage collector. An authenticated endpoint shows the memory values.

**Independent Test**: `ExecutionLogRepositoryMemoryTests` passes. On the installed service with approximately 100,000 logs, the idle private memory is less than 500 MB (`quickstart.md` section 2), and `/api/metrics/memory` shows the values.

### Tests for User Story 1 ⚠️

> **NOTE: Write these tests FIRST. Make sure that they FAIL before the implementation.**

- [X] T006 [P] [US1] Create `ExecutionLogRepositoryMemoryTests` in `tests/unit/ExecutionLogs/ExecutionLogRepositoryMemoryTests.cs` (research R-007). Put the class in a new xUnit collection `MemoryMeasurement` with `[CollectionDefinition("MemoryMeasurement", DisableParallelization = true)]`. Write 2,000 generated log files with a details list of approximately 50 KB each into a temporary folder. Measure `GC.GetTotalMemory(true)` before and after `QueryAsync` loads the store. Keep the repository alive with `GC.KeepAlive` after the second measurement. Assert that the increase for each entry is less than 2,048 bytes. Delete the folder at the end.
- [X] T007 [P] [US1] Create `ExecutionLogRepositorySummaryTests` in `tests/unit/ExecutionLogs/ExecutionLogRepositorySummaryTests.cs`. Cover these cases:
  - A store started on a folder with files gives the same `QueryAsync` page as the old behavior, and the page items have their full `Details` and `StepOutcomes`.
  - `AddAsync` and `UpsertAsync` after the load change the summary, and the next query shows the new status.
  - `CloseAbandonedRunningAsync` closes a "running" entry older than the process start, and rewrites only that file (check the `LastWriteTimeUtc` of the other files).
  - `SummaryCount` is 0 before the load and equals the number of valid files after the load.
- [X] T008 [P] [US1] Create a test in `tests/unit/ExecutionLogs/FileStandardLogRepositoryDictionaryTests.cs`: 1,000 upserts of new entries and 1,000 upserts of existing entries give the correct `QueryAsync` result and the correct `GetAsync` result, and `EntryCount` is correct.
- [X] T009 [P] [US1] Create `ServiceGcModeTests` in `tests/unit/Configuration/ServiceGcModeTests.cs`. Find `GameBot.Service.runtimeconfig.json` next to the `GameBot.Service` assembly in the test output. Assert that `configProperties["System.GC.Server"]` is `false` and that `configProperties["System.GC.Concurrent"]` is `true` or absent. If the test project does not copy the file, add a `None` item with `CopyToOutputDirectory` for it in `tests/unit/GameBot.UnitTests.csproj`.
- [X] T010 [P] [US1] Add tests for `GET /api/metrics/memory` to `tests/integration/MetricsEndpointTests.cs`:
  - A signed-in client gets 200 with all fields of `specs/229-reduce-idle-memory/contracts/memory-metrics.md`, and `gcMode` is `workstation` or `server`.
  - A client with no sign-in does not get the values, when the access gate is on. Use the same set-up as the existing access gate tests.
  - The response of `/health` does not contain `privateMemoryBytes`.

### Implementation for User Story 1

- [X] T011 [US1] Change `FileExecutionLogRepository` in `src/GameBot.Domain/Logging/FileExecutionLogRepository.cs` (research R-002):
  - Replace `ImmutableArray<ExecutionLogEntry> _entries` with `Dictionary<string, ExecutionLogSummary> _summaries` (comparer `StringComparer.OrdinalIgnoreCase`) and a private string pool (`Dictionary<string, string>`) for `FinalStatus`, `ObjectType`, `ObjectId`, `DisplayNameSnapshot`, `Origin`, and `RootExecutionId`.
  - `EnsureEntriesLoadedAsync`: deserialize each file as `ExecutionLogSummaryFile`, skip files that give `null` or a `JsonException`, and add the summary.
  - `AddAsync` and `UpsertAsync`: write the file, then set `_summaries[entry.Id]` when the store is loaded. Do not copy the dictionary.
  - `QueryAsync`: hold `_mutex` while you filter and sort the summaries with the same rules as now. Compute the page ids and the next cursor. Release the mutex, then read each page file with the existing `GetAsync` method. A missing or damaged file removes its summary (take the mutex again) and is not in the result.
  - `GetSubtreeAsync`: select the ids with `RootExecutionId == rootId` (ordinal) while you hold the mutex. Read the files with at most 8 parallel reads (`Parallel.ForEachAsync` with `MaxDegreeOfParallelism = 8`). Keep the order of the summaries. Remove the summaries of missing files.
  - `DeleteExpiredAsync`: use the summaries for the age rule. Use `_summaries.ContainsKey` in `DeleteStrayFiles` in place of the `HashSet`. Keep `RemoveStepHookForTests` and `DeleteFileForTests`.
  - `CloseAbandonedRunningAsync`: select the "running" summaries with `TimestampUtc < processStartUtc`, read each full file, call `ExecutionLogAbandonedRun.Close`, write the file, and update the summary.
  - Implement `IExecutionLogStoreStats.SummaryCount`.
  - Write all new comments in STE.
- [X] T012 [US1] Change `FileStandardLogRepository` in `src/GameBot.Domain/Logging/FileStandardLogRepository.cs` (research R-003): replace `ImmutableArray<StandardLogEntry>` with `Dictionary<string, StandardLogEntry>` (comparer `OrdinalIgnoreCase`). `UpsertAsync` sets one item. `GetAsync` does a look-up. `DeleteExpiredAsync`, `CloseAbandonedRunningAsync`, and `QueryAsync` keep the same results. Implement `IStandardLogStoreStats.EntryCount`. Change the class comment, which says now that the list is kept in memory.
- [X] T013 [US1] Register the two stats interfaces in `src/GameBot.Service/GameBotServiceSetup.cs` (near line 313 and line 316). Each interface must resolve to the same singleton instance as `IExecutionLogRepository` and `IStandardLogRepository`, not to a new instance.
- [X] T014 [US1] Add `<ServerGarbageCollection>false</ServerGarbageCollection>` and `<ConcurrentGarbageCollection>true</ConcurrentGarbageCollection>` to the first `PropertyGroup` of `src/GameBot.Service/GameBot.Service.csproj`. Add an XML comment in STE that gives the reason (feature 229, research R-004).
- [X] T015 [US1] Add `GET /memory` to the `ApiRoutes.Metrics` group in `src/GameBot.Service/Endpoints/MetricsEndpoints.cs` (contract `specs/229-reduce-idle-memory/contracts/memory-metrics.md`). Use `Process.GetCurrentProcess()` (dispose it), `GC.GetGCMemoryInfo().HeapSizeBytes`, `GCSettings.IsServerGC`, `IExecutionLogStoreStats`, `IStandardLogStoreStats`, and the capture loop counts. Until T024 is done, return 0 for the capture counts. Give the endpoint a name and a Swagger description in STE.
- [X] T016 [US1] Run the tests T005 to T010 and the existing tests in `tests/unit/ExecutionLogs/`. All must pass. Do not change the expected results of the existing tests (SC-005).

**Checkpoint**: User Story 1 is complete. The memory test passes, and the endpoint shows the values.

---

## Phase 4: User Story 2 - The execution log page continues to work (Priority: P1)

**Goal**: Prove that the list, the filters, the sort, the paging, the detail view, and the subtree view give the same results and are fast enough with the new store.

**Independent Test**: The existing query, hierarchy, and cleanup tests pass with no change. The new edge-case tests and the speed test pass.

**Dependency**: This story checks the store that T011 changes. Start it after T011.

### Tests for User Story 2 ⚠️

- [X] T017 [P] [US2] Add edge-case tests to `tests/unit/ExecutionLogs/ExecutionLogRepositorySummaryTests.cs`:
  - A page file that a test deletes after the load is not in the page, and the next query does not show it.
  - A page file that a test replaces with damaged JSON is not in the page.
  - A query while a parallel `AddAsync` occurs shows the new entry in a later query, and the store does not throw.
  - A 1.6 MB entry (a sequence with many details) loads, shows in the page with all its details, and `GetAsync` returns it in less than 1 second (SC-004).
- [X] T018 [P] [US2] Add subtree tests to `tests/unit/ExecutionLogs/ExecutionLogRepositoryHierarchyTests.cs` (new test methods only, no change to the existing methods): a root with 300 child entries returns all 301 entries with full details, in the same order as the old behavior, and a deleted child file is skipped.
- [X] T019 [P] [US2] Create `ExecutionLogRepositorySpeedTests` in `tests/unit/ExecutionLogs/ExecutionLogRepositorySpeedTests.cs`. Write 20,000 small log files. After the load, assert that the first `QueryAsync` page (50 items, default sort) takes less than 500 ms, a name sort with a name filter takes less than 500 ms, and `GetAsync` of one entry takes less than 100 ms. Put the class in the `MemoryMeasurement` collection, so it does not run in parallel with the memory test.

### Implementation for User Story 2

- [X] T020 [US2] Run `tests/unit/ExecutionLogs/` and the integration tests of the execution log endpoints (`tests/integration` with the filter `FullyQualifiedName~ExecutionLog`). Repair `src/GameBot.Domain/Logging/FileExecutionLogRepository.cs` until all tests pass. Do not change the expected results of the existing tests.
- [X] T021 [US2] Check `QueueMonitorService` in `src/GameBot.Service/Services/QueueExecution/QueueMonitorService.cs` (lines near 249 and 257). Each monitor query now reads its page files from disk. The monitor MUST NOT do more than one execution log query each 5 seconds for each queue, with not more than 50 items in a page. If it does more, reduce the page size or the frequency, record the reason in a STE comment, and add a unit test for the limit.
  - Result: no change is necessary. The monitor queries the logs only when the queue does not run, with a page size of 20. The web UI (`QueueMonitor.tsx`) stops its 2.5 s poll at the first answer with `running:false`. A 5 s cache was tried and removed, because it kept an empty outcome after the end of a run (`ConcurrentQueueRunTests`).

**Checkpoint**: User Stories 1 and 2 work. The log page gives the same results.

---

## Phase 5: User Story 3 - Memory goes down after activity stops (Priority: P2)

**Goal**: The capture loop of a session pauses after 60 seconds with no frame request and no sequence run. It releases its frame and starts again on request.

**Independent Test**: The unit tests in `BackgroundScreenCaptureIdleTests` pass. On the installed service, `quickstart.md` section 4 shows the pause and the resume in the service log.

### Tests for User Story 3 ⚠️

- [X] T022 [P] [US3] Create `BackgroundScreenCaptureIdleTests` in `tests/unit/Emulator/BackgroundScreenCaptureIdleTests.cs`. Use a fake `IAdbScreenCaptureProvider` that counts captures and returns a small valid PNG, and an idle time of 200 ms. Cover these cases:
  - With no `GetCachedFrame` call, the loop pauses: the capture count stops, `GetCachedFrame` returns `null` on the first call after the pause, and the tracker got `LoopStopped`.
  - After `GetCachedFrame`, the loop resumes: a new frame comes, its `FrameId` is different from the frame before the pause, and the tracker got `LoopStarted`.
  - While a lease from `AcquireActivity` is open, the loop does not pause, also with no frame request. After the lease is disposed and 200 ms pass, the loop pauses.
  - `AcquireActivity` on a paused loop resumes it.
  - With an idle time of 0, the loop never pauses.
  - `StopCapture` on a paused loop ends it with no error, and the frame bitmap is disposed.
  - `GetCaptureLoopCounts()` returns the correct active and paused counts.

### Implementation for User Story 3

- [X] T023 [US3] Change `SessionCaptureLoop` in `src/GameBot.Emulator/Session/BackgroundScreenCaptureService.cs` (research R-005, state diagram in `data-model.md`):
  - Add the fields `_lastRequestTicks`, `_activityLeases`, `_paused`, `_wake` (`SemaphoreSlim(0, 1)`), and `_idleStopMs`.
  - Add `Touch()`: set `_lastRequestTicks` to `Environment.TickCount64`. If the loop is paused, release `_wake` one time only.
  - Add `AddLease()` and `RemoveLease()` with `Interlocked`. `AddLease()` also calls `Touch()`. `RemoveLease()` sets `_lastRequestTicks`, so the idle time starts at the end of the run.
  - At the top of each pass of `RunLoopAsync`: when `_idleStopMs > 0`, no lease is open, and the idle time is more than `_idleStopMs`, pause. On pause: release the frame (`Interlocked.Exchange(ref _currentFrame, null)`, dispose the bitmap), call `_tracker?.LoopStopped(_sessionId)`, write log EventId 5007, set `_paused = 1`, and wait on `_wake` with the loop token. On resume: set `_paused = 0`, call `_tracker?.LoopStarted(_sessionId)`, write log EventId 5008, and capture at once.
  - Add `IsPaused` for the counts.
  - Dispose `_wake` in `Dispose`.
- [X] T024 [US3] Change `BackgroundScreenCaptureService` in the same file:
  - Add the constructor parameter `int captureIdleStopSeconds = 0` and pass it to each new loop.
  - `GetCachedFrame` calls `loop.Touch()` before it reads the frame.
  - Add `IDisposable AcquireActivity(string sessionId)`. It returns a lease that calls `AddLease()` now and `RemoveLease()` one time on dispose. It returns an empty lease when the session has no loop.
  - Add `(int Active, int Paused) GetCaptureLoopCounts()`.
  - Add `UpdateIdleStopSeconds(int seconds)` for the config applier.
  - Add the `LoggerMessage` methods `LoopPaused` (EventId 5007, Information, "Background capture loop paused for session {SessionId} after {IdleSeconds} s with no frame request.") and `LoopResumed` (EventId 5008, Information, "Background capture loop resumed for session {SessionId}.").
- [X] T025 [US3] Pass `AppConfig.CaptureIdleStopSeconds` to the capture service constructor in `src/GameBot.Service/GameBotServiceSetup.cs` (near line 577). Read `GAMEBOT_CAPTURE_IDLE_STOP_SECONDS` in `BuildAppConfigFromEnvironment` (near line 415) with `AppConfig.NormalizeCaptureIdleStopSeconds`.
- [X] T026 [US3] Add `GAMEBOT_CAPTURE_IDLE_STOP_SECONDS` with the default 60 to the defaults in `src/GameBot.Service/Services/ConfigSnapshotService.cs` (near line 325). In `src/GameBot.Service/Services/IConfigApplier.cs` (near line 52), set `AppConfig.CaptureIdleStopSeconds` and call `UpdateIdleStopSeconds` on the capture service. Add a test for the applier in the existing config applier test file in `tests/unit`.
- [X] T027 [US3] Open an activity lease for the full time of a sequence run in `SequenceExecutionService.ExecuteAsync` in `src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs` (line 180). Use `using var lease = captureService?.AcquireActivity(sessionId)` after the session is known. Add a unit test that a run of a sequence with only a delay step keeps the loop active.
- [X] T038 [US3] Open an activity lease for the full time of a step-through session in `src/GameBot.Service/Services/StepThrough/StepThroughService.cs`. The step-through does not use `SequenceExecutionService`, so T027 does not cover it. Acquire the lease in `StartAsync` (line 67) after the session is known, and keep it with the step-through state. Dispose it one time in `EndAsync` (line 386) and in `SweepExpiredAsync` (line 417) for each expired session. Add unit tests in the existing step-through test file in `tests/unit`: an open session keeps the loop active, and `EndAsync` and the sweep release the lease.
- [X] T028 [US3] Give the real capture counts in `GET /api/metrics/memory` in `src/GameBot.Service/Endpoints/MetricsEndpoints.cs` with `GetCaptureLoopCounts()`. Change the test of T010 to check the counts.
- [X] T029 [US3] Check the reaction to the liveness state `unknown` while a loop is paused. Read `src/GameBot.Service/Services/QueueExecution/QueueLivenessWatch.cs`, `QueueDeviceRecoveryRunner.cs`, `QueueLivenessEpisode.cs`, `DeviceLivenessReader.cs`, `src/GameBot.Service/Services/Liveness/SessionLivenessService.cs`, and `src/GameBot.Service/Services/Monitoring/SessionRestartService.cs`. Confirm that `unknown` with `needsProbe` starts only a probe, and no restart or recovery. If a restart or a recovery can start for a paused loop, change the code so that a paused loop counts as "no loop", and add a unit test for it.
- [X] T030 [US3] Run `tests/unit` with the filter `FullyQualifiedName~BackgroundScreenCapture|FullyQualifiedName~Liveness|FullyQualifiedName~SequenceExecution`. All tests must pass.

**Checkpoint**: All user stories work.

---

## Phase 6: Polish & Cross-Cutting Concerns

**Purpose**: Documentation, version, and the full checks.

- [X] T031 [P] Update `docs/architecture.md`: the execution log persistence (summary in memory, file read on request), the standard log store dictionary, the capture pause and the activity lease, the setting `GAMEBOT_CAPTURE_IDLE_STOP_SECONDS`, the endpoint `GET /api/metrics/memory`, and the workstation garbage collector. Refresh the "Last reviewed" date. Use STE.
- [X] T032 [P] Add the line for feature 229 to `specs/STATUS.md`, and set `**Status**:` in `specs/229-reduce-idle-memory/spec.md` to `Implemented`.
- [X] T033 [P] Add a CHANGELOG entry in `CHANGELOG.md` in STE: less idle memory, the capture pause and its setting, the new memory endpoint, and the version bump.
- [X] T034 Run `git fetch origin master` and set the version in `installer/versioning/version.override.json`: if `minor` or `major` changed against `origin/master`, set `patch` to `"0"`. If not, set `patch` to the `patch` on `origin/master` plus 1. Set `updatedBy` and `updatedAtUtc`.
- [X] T035 Run the full build and all test projects (`tests/unit`, `tests/integration`, `tests/contract`). Repair all failures and all new analyzer warnings, also in old code.
- [X] T036 Measure the CI test shards with `scripts/ci/measure-shards.ps1`. If a shard is more than 20% above the average of its project, split it as `docs/ci-time.md` ("Shard balance rule") says.
  - Result (Release, local): unit-1 140.6 s, unit-2 124.7 s, unit-3 109.4 s (limit 149.9 s). integration-1 106.1 s, integration-2 106.3 s, integration-3 94.3 s, integration-pinned 98.8 s, integration-rest 111.8 s (limit 124.2 s). No split is necessary. No contract test changed.
- [ ] T037 Do the manual checks in `specs/229-reduce-idle-memory/quickstart.md` sections 2 to 4 on the installed service. Record the private memory before and after, the `/api/metrics/memory` response, and the log page times in the PR description as the perf note (constitution Principle IV).
  - Open: this check needs the installed service with the new build. It is not done yet.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: No dependencies.
- **Foundational (Phase 2)**: Starts after Phase 1. It blocks all user stories.
- **User Story 1 (Phase 3)**: Starts after Phase 2.
- **User Story 2 (Phase 4)**: Starts after T011, because it checks the changed execution log store.
- **User Story 3 (Phase 5)**: Starts after Phase 2. It does not need US1 or US2, except T028, which needs T015.
- **Polish (Phase 6)**: Starts after all user stories.

### User Story Dependencies

- **US1 (P1)**: No dependency on another story.
- **US2 (P1)**: Needs T011 from US1.
- **US3 (P2)**: No dependency on US1 or US2. Only T028 needs T015.

### Within Each User Story

- Write the tests first and make sure that they fail.
- Types before stores, stores before registration, registration before endpoints.
- T011 and T012 change different files, but T013 needs both.
- T023 and T024 change the same file. Do them in sequence.

### Parallel Opportunities

- T002, T003, T004, and T005 change different files.
- T006, T007, T008, T009, and T010 change different files.
- T017, T018, and T019 change different files.
- US3 (T022 to T027) can run at the same time as US1 and US2, because it changes different files. T025 changes `GameBotServiceSetup.cs`, the same file as T013. Do not do T013 and T025 at the same time.
- T031, T032, and T033 change different files.

---

## Parallel Example: User Story 1

```text
Task: "T006 Create ExecutionLogRepositoryMemoryTests in tests/unit/ExecutionLogs/ExecutionLogRepositoryMemoryTests.cs"
Task: "T007 Create ExecutionLogRepositorySummaryTests in tests/unit/ExecutionLogs/ExecutionLogRepositorySummaryTests.cs"
Task: "T008 Create FileStandardLogRepositoryDictionaryTests in tests/unit/ExecutionLogs/FileStandardLogRepositoryDictionaryTests.cs"
Task: "T009 Create ServiceGcModeTests in tests/unit/Configuration/ServiceGcModeTests.cs"
Task: "T010 Add memory endpoint tests to tests/integration/MetricsEndpointTests.cs"
```

## Parallel Example: User Story 3

```text
Task: "T022 Create BackgroundScreenCaptureIdleTests in tests/unit/Emulator/BackgroundScreenCaptureIdleTests.cs"
Then, in sequence: T023 -> T024 (same file) -> T025 -> T026 -> T027 -> T038
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Do Phase 1 and Phase 2.
2. Do Phase 3 (US1). This part removes the largest memory holder.
3. **STOP and VALIDATE**: Run the memory test. Measure the installed service with `quickstart.md` section 2.

### Incremental Delivery

1. Setup and Foundational: the foundation is ready.
2. US1: most of the saving (the log store and the garbage collector).
3. US2: proof that the log page did not change.
4. US3: the saving after activity (the capture pause).
5. Polish: documentation, version, full test run, manual measurement.

---

## Notes

- [P] tasks change different files and have no dependency on an open task.
- The [Story] label connects a task to its user story.
- Make sure that each test fails before you write its implementation.
- Commit after each task or each group of tasks.
- Write all comments, log messages, and API descriptions in STE.
- Do not use underscores in method names (constitution, Definition of Done).
