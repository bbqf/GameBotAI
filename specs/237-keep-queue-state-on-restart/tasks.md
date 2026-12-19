# Tasks: Keep the queue resume state on a watchdog restart and on a service stop

**Input**: Design documents from `specs/237-keep-queue-state-on-restart/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/resume-and-shutdown.md, quickstart.md

**Tests**: The spec asks for tests ("Add tests for both"). Write each test first and make sure that it fails before the fix (Constitution Principle II).

**Paths**: All paths are relative to the repository root. Build: `dotnet build GameBot.sln -c Debug`. Unit tests: `dotnet test tests/unit/GameBot.UnitTests.csproj`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: The user story of the task (US1, US2)

---

## Phase 1: Setup

- [X] T001 Build the solution and run the unit tests of `QueueExecutionServiceResumeTests`, `QueueExecutionServiceWatchdogRestartTests`, and `QueueDeviceWatchdogServiceTests` to get a green baseline (`dotnet build GameBot.sln -c Debug`; `dotnet test tests/unit/GameBot.UnitTests.csproj --filter "FullyQualifiedName~QueueExecutionService|FullyQualifiedName~QueueDeviceWatchdog"`). Record a test that fails before any change.

---

## Phase 2: Foundational

No foundational task. The two stories change different code paths and can be done in either order.

---

## Phase 3: User Story 1 - A watchdog restart continues the schedule (Priority: P1) MVP

**Goal**: A watchdog restart keeps the resume state file and the new run reads it (spec FR-001 to FR-005, FR-011, FR-012).

**Independent Test**: A queue with a done once-per-run entry is restarted by `RestartForWatchdogAsync`; the entry does not run again, and the state file exists after the restart.

### Tests for User Story 1 (write first, make sure they fail)

Add the tests to `tests/unit/Queues/QueueExecutionServiceResumeTests.cs` (partial class `QueueExecutionServiceTests`). Use `ResumeService(h, store, lifetime)` with one service instance and a `FakeLifetime` that does not stop, and call `service.RestartForWatchdogAsync("q1")`.

- [X] T002 [US1] Test `WatchdogRestart_DoesNotRunAgainAOncePerRunEntryThatIsDone`: entries `OnceEntry("A")` and `RelEntry("R", 20 h)` (not cycling); start, wait until "A" ran and the store has "A" done (`store.Get("q1")?.Entries.Any(e => e.Key == "A" && e.OncePerRunDoneThisCycle) == true`), clear `Executed`, call `RestartForWatchdogAsync("q1")`, `SettleAsync()`; assert `Executed` is empty, `store.Get("q1")` is not null, and `store.Ops` after the restart contain "load" and no "delete". Stop the queue at the end.
- [X] T003 [US1] Test `WatchdogRestart_DoesNotFireATimeOfDayEntryThatFiredToday`: `TodEntry("T", 8)`, cycle true, clock 08:05; start, wait for "T" and its fired state, clear, restart by the watchdog, `SettleAsync()`; assert "T" did not run and the next due time is 08:00 of the next day (same check as `Resume_DoesNotFireATimeOfDayEntryThatFiredBeforeTheRestart`).
- [X] T004 [US1] Test `WatchdogRestart_KeepsABookingAndTheRelativeTimerAnchor`: `RelEntry("R", 20 h)`; start at 06:00, book `ScheduleSelf("q1","S",Timer,14:00)`, wait until the store has the booking; advance 1 h; restart by the watchdog; assert the handle has the pending booking for 14:00 and `ComputeNextDue` gives the earliest of 14:00 and 06:00 + 20 h (the saved anchor, not the restart time). Stop at the end.
- [X] T005 [US1] Test `WatchdogRestart_WithNoSavedStateUsesTheRunRecords`: put no state (or set `store.ForcedProblem = "damaged"` before the restart), use a `ResumeLogCapture` logger; restart by the watchdog; assert event 7312 was logged and its message contains `(WatchdogRestart)`.
- [X] T006 [US1] Test `WatchdogStop_SavesLastAndKeepsTheFile`: start, wait for the first save, clear `store.Ops`; call `RestartForWatchdogAsync`; assert that `store.Ops` before the first "load" holds a "save" and no "delete".
- [X] T007 [US1] Test `WatchdogRestart_WhenTheNewStartDoesNotOccurKeepsTheFile`: start q1 and wait for the first save; remove the queue from the repository with `await h.Queues.DeleteAsync("q1")` (the running run keeps its queue object); call `RestartForWatchdogAsync("q1")`; assert the outcome is `QueueStartOutcome.NotFound`, `store.Get("q1")` is not null, and `store.Ops` hold no "delete" (FR-012).
- [X] T008 [US1] Keep `ManualStart_DeletesTheOldStateAndFiresTheEntryAgain` as it is, and add `StopByThePerson_DeletesTheFile`: start, wait for a save, `StopAsync("q1")` with a host that runs; assert `store.Get("q1")` is null (FR-005).

### Implementation for User Story 1

- [X] T009 [US1] In `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs` add `private static bool ReadsSavedState(QueueStartMode mode) => mode is QueueStartMode.Resume or QueueStartMode.WatchdogRestart;`. Use `!ReadsSavedState(mode)` at the start delete (now `mode != QueueStartMode.Resume && _resumeState is not null`, near the comment "Feature 226 (FR-007b)"), and `ReadsSavedState(mode)` at the load (`LoadResumeStateAsync` call) and at the restore branch (`if (mode == QueueStartMode.Resume)`). Update the comments: a watchdog restart reads the state as a resume (feature 237).
- [X] T010 [US1] In the same file change `FinishResumeStateAsync(string queueId, QueueResumeStateWriter? writer)` to take `QueueStopReason reason`. Set `var keep = _appStopping.IsCancellationRequested || reason == QueueStopReason.StoppedByWatchdog;`, call `writer.FinishAsync(saveLast: keep)`, and delete only when `!keep`. Pass `reason` from the `finally` of `RunAsync`. Update the XML doc.
- [X] T011 [US1] In the same file add a `string mode` parameter to the log methods 7310, 7311, 7312, 7313, 7314, 7316 in `QueueExecutionLog` with the texts of `contracts/resume-and-shutdown.md`. Pass `mode.ToString()` through `RestoreFromSavedState`, `ApplyResumeFallbackAsync`, and `LogSkippedEntries` (add a `QueueStartMode mode` parameter to each). Update the tests in `tests/unit/Queues/QueueExecutionServiceResumeTests.cs` that assert the old message texts (search "resumed from the saved state", "resume:").
- [X] T012 [US1] In `src/GameBot.Service/Services/QueueExecution/QueueStartMode.cs` change the doc of `WatchdogRestart`: the run reads the saved resume state as for `Resume`, and it tries the emulator start again when it fails. Change the doc of `Manual` only if it says that other modes delete the file.
- [X] T013 [US1] Run the tests of T002 to T008 and all of `QueueExecutionServiceResumeTests` and `QueueExecutionServiceWatchdogRestartTests`; all pass.

**Checkpoint**: US1 is complete and testable alone.

---

## Phase 4: User Story 2 - A service stop waits for the queue runs (Priority: P1)

**Goal**: The service stop cancels and waits for the queue runs before the services are disposed (spec FR-006 to FR-010).

**Independent Test**: With two running queues, `QueueShutdownService.StopAsync` returns only after both runs ended; each run wrote its end entry; the files and the running records stay.

### Tests for User Story 2 (write first, make sure they fail)

- [X] T014 [P] [US2] New file `tests/unit/Queues/QueueExecutionServiceShutdownTests.cs` (partial class `QueueExecutionServiceTests`, reuse `Harness`, `FakeLifetime`, `InMemoryResumeStateStore`): test `StopAllForShutdown_WaitsForEachRunAndKeepsTheState`: two queues q1, q2 with `RelEntry("R", 20 h)`; start both; wait for the first save of each; `life.FireStopping()`; `var left = await service.StopAllForShutdownAsync(CancellationToken.None)`; assert `left` is empty, `service.IsRunning` is false for both, the store holds both states, and the execution log fake (`h.Log`) has a queue finalize entry for each queue.
- [X] T015 [P] [US2] In the same file, test `StopAllForShutdown_ReturnsTheRunsThatDidNotEndInTheTimeLimit`: a queue whose run blocks and ignores the token: give the queue an `EmulatorInstanceName` (for example "Farm-1"), build the service with `ensureEmulatorRunning: h.EnsureEmulator`, and set `h.EnsureEmulator.Gate = new TaskCompletionSource<bool>()` before the start (the gate waits without the token); wait until `h.EnsureEmulator.Calls == 1`; fire the host stop; call with a `CancellationTokenSource` that cancels after 100 ms; release the gate at the end of the test; assert the returned list contains the queue ID and the call returns in less than 2 s.
- [X] T016 [P] [US2] New file `tests/unit/Queues/QueueShutdownServiceTests.cs`: (a) `StopAsync_WithNoRunDoesNotBuildTheQueueEngine`: a `ServiceCollection` with a real `QueueRunRegistry` and an `IQueueExecutionService` factory that throws or counts; assert the factory was not called. (b) `StopAsync_WaitsForTheRunsAndLogsEachRunThatDidNotEnd`: register a handle in the registry, a fake `IQueueExecutionService` whose `StopAllForShutdownAsync` returns `["q1"]`; assert the fake was called with the token of `StopAsync`, and events 7320 and 7321 were logged. (c) `StopAsync_AFaultOfTheWaitIsLoggedAndDoesNotThrow`: the fake throws; assert no exception and event 7322.

### Implementation for User Story 2

- [X] T017 [US2] Add `IReadOnlyList<QueueRunHandle> Snapshot();` to `src/GameBot.Service/Services/QueueExecution/IQueueRunRegistry.cs` with an XML doc, and implement it in `QueueRunRegistry.cs` as `_runs.Values.ToArray()`.
- [X] T018 [US2] Add `Task<IReadOnlyList<string>> StopAllForShutdownAsync(CancellationToken ct);` to `src/GameBot.Service/Services/QueueExecution/IQueueExecutionService.cs` with the XML doc of the contract. Implement it in `QueueExecutionService.cs` as in plan D5: snapshot, `CancelAsync` on each `Cts` (catch `ObjectDisposedException`), await all run tasks with faults swallowed and `.WaitAsync(ct)`; on cancel of `ct`, return the queue IDs whose `RunTask` is not completed. Do not set a stop marker.
- [X] T019 [US2] Add `StopAllForShutdownAsync` to the five test fakes of `IQueueExecutionService` (return an empty list): `tests/unit/Updates/UpdateQueueStopperTests.cs`, `tests/integration/Updates/UpdateFlowIntegrationTests.cs`, `tests/unit/Queues/QueueDeviceWatchdogServiceTests.cs`, `tests/unit/Queues/QueueResumeOnStartupServiceTests.cs`, `tests/contract/Queues/QueueRunNextApiContractTests.cs`.
- [X] T020 [US2] New file `src/GameBot.Service/Hosted/QueueShutdownService.cs`: `internal sealed partial class QueueShutdownService : IHostedService` as in plan D6, with the log events 7320, 7321, 7322 of the contract and an XML doc that says why it exists (feature 237: the runs are not hosted, and `Program.cs` disposes the services after the host stop).
- [X] T021 [US2] Register `builder.Services.AddHostedService<GameBot.Service.Hosted.QueueShutdownService>();` in `src/GameBot.Service/GameBotServiceSetup.cs` directly after the line `builder.Services.AddHostedService<GameBot.Service.Hosted.QueueResumeOnStartupService>();`. The registration helpers (`AddUpdateServices`, `AddGameInstall`, `AddAccountBackups`, `AddEmulatorManagement`) are called earlier in the method, so their hosted services stop later. Only the conditional `NetworkSettingsProblemLogger` comes after; it stops first and does nothing that a run needs. Add a comment: the host stops hosted services in reverse order, so this one stops before the notification worker, the alert writer, and the watchdog.
- [X] T022 [US2] Run T014 to T016 and the integration tests of the update flow (`dotnet test tests/integration --filter "FullyQualifiedName~Update"`); all pass. Make sure that the integration test host still stops fast (no 30 s wait at dispose).

**Checkpoint**: US1 and US2 are complete.

---

## Phase 5: Polish & Cross-Cutting Concerns

- [X] T023 [P] Update `docs/architecture.md`: in the part about the resume state (feature 226) and the watchdog (features 235), say that a watchdog restart keeps and reads the resume state; add the service stop wait (`QueueShutdownService`, host shutdown time limit, log events 7320 to 7322). Update its "Last reviewed" date. Search `docs/` for the old text of event 7310 ("resumed from the saved state") and the other resume event texts, and update each match to the texts of `contracts/resume-and-shutdown.md`.
- [X] T024 [P] Add the line for `237-keep-queue-state-on-restart` to `specs/STATUS.md` in the format of the other lines.
- [X] T025 [P] Add a CHANGELOG entry in `CHANGELOG.md` (STE): the watchdog restart keeps the queue schedule; the service stop waits for the queue runs.
- [X] T026 Set the spec status to "Implemented" in `specs/237-keep-queue-state-on-restart/spec.md` and mark the tasks done in this file.
- [X] T027 Run the full build and the unit, integration, and contract tests: `dotnet build GameBot.sln -c Debug` and `dotnet test GameBot.sln`. Fix each failure, also old ones.

---

## Dependencies & Execution Order

- Phase 1 first.
- US1 (Phase 3) and US2 (Phase 4) do not depend on each other. Both touch `QueueExecutionService.cs`, so do them one after the other.
- In each story, write the tests first (they fail), then the implementation.
- Phase 5 after both stories.

## Parallel Opportunities

- T014, T015, T016 are in new files and can be written in parallel.
- T023, T024, T025 are in different files.

## Implementation Strategy

1. MVP: Phase 1 + US1. This stops the full catch-up after a watchdog restart, which is the main loss in the field.
2. Then US2: the clean service stop.
3. Then Phase 5.
