# Tasks: Close the emulator during a long idle time

**Input**: Design documents from `/specs/240-idle-close-emulator/`
**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/api.md](contracts/api.md), [quickstart.md](quickstart.md)

**Tests**: Mandatory (constitution, Principle II). Write the tests of a story first, and check that they fail before the
implementation. Test names have no underscores.

**Organization**: One phase for each user story. The IDs D1 to D7 refer to plan.md. The IDs R-001 to R-014 refer to
research.md.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: The task can run in parallel (different files, no dependency on an open task)
- **[Story]**: The user story of the task (US1, US2, US3)

## Path Conventions

- `QE/` is `src/GameBot.Service/Services/QueueExecution/`
- `EM/` is `src/GameBot.Service/Services/Emulators/`
- `UT/` is `tests/unit/`

---

## Phase 1: Setup

- [ ] T001 Build the solution, and run the unit tests of the areas Queues and Emulators (commands in `specs/240-idle-close-emulator/quickstart.md`). All tests must pass before the first change. Repair each failure first.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: The stored close limit and the mark on the run handle. All stories use them.

### Tests (write first)

- [ ] T002 [P] Add `UT/Emulators/FileIdleCloseSettingsStoreTests.cs`: no file gives 20; a saved value comes back from a new store; a damaged file and a value out of the range give 20; a save after a damaged file writes a correct file; `IdleCloseSettings.IsValid` accepts 0 and 1440 and refuses -1 and 1441.
- [ ] T003 [P] Add `UT/Queues/QueueRunHandleIdleCloseTests.cs`: `EnterIdleClose` sets the time and the gap, and clears the other members; `ClearIdleClose` clears all members; `TryClaimIdleStartAlert` gives true one time for each idle close; `ClearIdlePause` does not clear the mark.

### Implementation

- [ ] T004 [P] Add `IdleCloseSettings.cs`, `IIdleCloseSettingsStore.cs`, and `FileIdleCloseSettingsStore.cs` in `src/GameBot.Domain/Emulators/` (D1; data-model, section 1). Use the pattern of `FileRecommendedSettingsStore.cs`. Register the store in `EM/EmulatorRegistration.cs`. Run T002; it passes.
- [ ] T005 [P] Add the idle close register to `QE/QueueRunHandle.cs` (D2; data-model, section 2), with one lock for all members. Run T003; it passes.

**Checkpoint**: The service can store the limit, and a run can carry the mark. No behavior changed.

---

## Phase 3: User Story 1 - The emulator closes during a long gap (Priority: P1) 🎯 MVP

**Goal**: A queue closes its emulator for a gap of more than the close limit. It starts the emulator again when a task is due (FR-001 to FR-013).
**Independent Test**: A queue with "pause when idle" on and the next task 30 minutes away closes its emulator. When the task is due, the emulator starts and the task runs.

### Tests for User Story 1 (write first)

- [ ] T006 [P] [US1] Add `UT/Queues/QueueIdleEmulatorCloserTests.cs` for each condition of R-003: limit 0; a gap of exactly the limit; a gap 1 second more than the limit; no instance name and no index; a provider without `Stop` or `Start`; no available provider; a foreign running session on the same serial; the own session of the queue (permitted); an emulator job that waits; a device recovery that runs. Also: with a name and an index, the target has only the name (R-009); a provider error gives false; a cancel is not caught.
- [ ] T007 [P] [US1] Add `UT/Queues/QueueExecutionServiceIdleCloseTests.cs` with `FakeTimeProvider` and `UT/Emulators/FakeEmulatorProvider.cs`. Cases for the close:
  - A gap of 30 minutes stops the instance one time, stops the session, and sets `handle.SessionId` to null.
  - A gap of 10 minutes, a gap of 20 minutes, and "pause when idle" off do not stop the instance.
  - A failed stop keeps the session and gives the usual idle pause.
  - A changed limit has no effect on the current gap and applies to the next idle pause.
  - The instance of a second queue does not change (FR-006).
  - The queue keeps its device claim during the full idle close (FR-005). The current tests of `AccountBackupServiceTests` and `GameInstallServiceTests` show that a claimed device refuses a backup and an install.
  - The close writes event 1180, and a failed close writes event 1181. Both have the queue, the instance, and the gap (FR-018).
- [ ] T008 [US1] In `UT/Queues/QueueExecutionServiceIdleCloseTests.cs` add cases for the start:
  - A due task starts the emulator, binds a new session, starts the game, and then runs the task, in this order. No start occurs before the due time.
  - The task waits until the game is in front (FR-008a, R-013). After 60 seconds, the task runs also when the game is not in front. With no linked game, there is no wait. A stop request ends the wait.
  - The start writes event 1182 with the queue, the instance, and the gap.
  - A live schedule that is due earlier starts the emulator earlier (FR-009).
  - A pause, a resume, and a template change do not start the emulator, and the game is not brought to the front (FR-011).
  - A pause that ends after the due time starts the emulator after the resume.
  - An emulator that somebody started by hand is used, and is not closed again in the same gap.
  - A stop during the hold ends the run and starts nothing (FR-013).
  - The run writes no execution log entry for the close and the start (FR-018).
- [ ] T009 [US1] In `UT/Queues/QueueExecutionServiceIdleCloseTests.cs` add cases for a failed start (R-006):
  - A failed group does the configured number of tries. The run continues, and all due tasks stay due, also a daily retry, a relative timer, and a run-next request.
  - The next group starts 10 minutes after the end of the failed group, and not earlier.
  - Three failed groups send exactly one "recovery failed" alert. A new idle close can send a new alert.
  - A later successful group runs the tasks that waited, in their order.
  - A successful start with a failed bind counts as a failed try.
  - A stop during a group ends the run with no alert and no more tries.
  - A stop just after the bind of the new session ends the run and stops this session. No session stays open.
  - A failed group writes event 1183 with the queue, the instance, and the gap. No log message of the group names the watchdog.

### Implementation for User Story 1

- [ ] T010 [US1] Add `QE/QueueIdleEmulatorCloser.cs` with `CanClose` and `CloseAsync` (D3, R-003, R-009). Register it in `EM/EmulatorRegistration.cs`. Run T006; it passes.
- [ ] T011 [US1] In `QE/QueueExecutionService.cs` move the loop of tries out of `EnsureEmulatorForWatchdogAsync` into `RunEmulatorStartGroupAsync` (D5). The group gets the action of one try, checks the stop request after each try, and sends no alert. The watchdog restart calls it, sends its own alert, and keeps its log messages. The group writes no message that names the watchdog. `UT/Queues/QueueExecutionServiceWatchdogRestartTests.cs` must pass with no change.
- [ ] T012 [US1] In `QE/QueueExecutionService.cs` add the closer as an optional last constructor parameter. Add the idle close to the idle part of the loop (D4):
  - Check the three cases of D4 in their order. Read the limit one time for each idle pause.
  - Do the four steps of the close. Set the local `sessionId` and `handle.SessionId` to null under `SessionBindLock`.
  - Add the hold for the idle close: no HOME key, no `MarkGameBackedOut`, no start of the game. Each new hold sets the idle pause display and an `unknown` report again.
  - Clear the mark at the end of the run. The cleanup stops the session of `handle.SessionId`, or of the local `sessionId` when the handle has none (D5, "End of the run").
  - Write the events 1180 and 1181 (data-model, section 4).
  - Run T007; it passes.
- [ ] T013 [US1] In `QE/QueueExecutionService.cs` add `TryReopenEmulatorAsync`, and call it as the first step of `HoldIfNotLiveAsync` (D5, R-005). The wait between two groups is a constant of 10 minutes and does not block the loop. Add the wait for the game (R-013). Write the events 1182 and 1183. Run T008 and T009; they pass. Then run all tests in `UT/Queues/`.

**Checkpoint**: User Story 1 works in the tests. Do not deliver it without User Story 2, because the watchdog still sees the closed emulator as a fault.

---

## Phase 4: User Story 2 - A closed emulator is not a fault (Priority: P1)

**Goal**: The device monitoring does nothing during an idle close, and the API shows the state (FR-014 to FR-018).
**Independent Test**: Keep the mark set for 8 hours of test time. No run restart, no recovery, no alert, and no start of the emulator occur.

### Tests for User Story 2 (write first)

- [ ] T014 [P] [US2] In `UT/Queues/QueueLivenessWatchTests.cs` add: with the mark set, a check does no evaluation, no bind, no alert, and no recovery; a recovery does not start when the mark is set after the evaluation; after `ClearIdleClose`, a dead device gives the alert and the recovery as now, with a new start time of the fault.
- [ ] T015 [P] [US2] In `UT/Queues/QueueDeviceWatchdogServiceTests.cs` add: a queue in an idle close gets no probe and no restart during 8 hours of sweeps; strikes from before the close do not count after it; a queue that is closed between the probe and the restart is not restarted; after the start, 3 failed probes restart the run as now.
- [ ] T016 [P] [US2] Extend `tests/integration/Queues/QueueHealthIdlePauseTests.cs` with each row of the table in `contracts/api.md`: `paused`, `pauseKind`, `emulatorClosed`, and `deviceLiveness.state`. Check that the monitor shows `IdlePause` with the resume time during an idle close, and no idle pause after a failed start (FR-012c). Check `deviceLiveness` of the monitor for each row of its table in the contract, and for a stopped queue (null).
- [ ] T017 [P] [US2] In `tests/contract/Queues/QueueHealthOpenApiTests.cs` add: the Swagger schema of the queue health has `emulatorClosed` with a description. In `tests/contract/Queues/QueueFailurePolicyApiContractTests.cs` add: the schema of the monitor answer has `deviceLiveness`.

### Implementation for User Story 2

- [ ] T018 [P] [US2] In `QE/QueueLivenessWatch.cs` return at once from `CheckOnceAsync` while the mark is set, and check the mark again in `StartRecoveryIfDue` (D6). Run T014; it passes.
- [ ] T019 [US2] Add `IsEmulatorIdleClosed(string queueId)` to `QE/IQueueExecutionService.cs` and `QE/QueueExecutionService.cs`. In `src/GameBot.Service/Hosted/QueueDeviceWatchdogService.cs` skip such a queue, remove its strikes, and check again before the restart. Add the member to the fakes in `tests/contract/Queues/QueueRunNextApiContractTests.cs`, `tests/integration/Updates/UpdateFlowIntegrationTests.cs`, `UT/Queues/QueueDeviceWatchdogServiceTests.cs`, `UT/Queues/QueueResumeOnStartupServiceTests.cs`, `UT/Queues/QueueShutdownServiceTests.cs`, and `UT/Updates/UpdateQueueStopperTests.cs`. Run T015; it passes.
- [ ] T020 [US2] Add `EmulatorClosed` to `src/GameBot.Service/Contracts/Queues/QueueHealthResponse.cs`, and set it in `ProjectHealth` in `src/GameBot.Service/Endpoints/QueuesEndpoints.cs`. In `QE/DeviceLivenessReader.cs` do not evaluate the session while the mark is set. Add `DeviceLiveness` (R-014) to `QE/QueueMonitorSnapshot.cs`, `QE/QueueMonitorService.cs`, `src/GameBot.Service/Contracts/Queues/QueueMonitorResponse.cs`, and `ProjectMonitor`. Add both fields to the descriptions and examples in `src/GameBot.Service/Swagger/SwaggerConfig.cs`. Run T016 and T017; they pass.

**Checkpoint**: User Stories 1 and 2 work together with the default limit of 20 minutes. This is the MVP.

---

## Phase 5: User Story 3 - Change the close limit through the API (Priority: P2)

**Goal**: An API client reads and changes the close limit (FR-019 to FR-024).
**Independent Test**: `GET` gives 20. After `PUT` with 45, `GET` gives 45, also after a service restart.

### Tests for User Story 3 (write first)

- [ ] T021 [P] [US3] In `tests/contract/EmulatorsContractTests.cs` add each row of the value table in `contracts/api.md` for `PUT /api/emulators/idle-close`. A refused value gives 400 with the range and keeps the stored value. Also: `GET` gives the four fields; a new service instance with the same data folder gives the saved value; the Swagger document has both methods with the unit, the default, the range, and the meaning of 0.
- [ ] T022 [P] [US3] Add `tests/contract/IdleCloseNotInConfigTests.cs`: after a `PUT`, the answers of `/api/config` and `/api/config/files` do not contain the close limit (FR-023).

### Implementation for User Story 3

- [ ] T023 [US3] Add `EM/IdleCloseSettingsService.cs` (check, save, event 1184), and add `IdleCloseResult` and `SaveIdleCloseRequest` to `EM/EmulatorModels.cs`. Register the service in `EM/EmulatorRegistration.cs`. The request member is a `JsonElement` (D1).
- [ ] T024 [US3] Add the route constant to `src/GameBot.Service/ApiRoutes.cs`, the two endpoints to `src/GameBot.Service/Endpoints/EmulatorEndpoints.cs`, and the description and the example to `src/GameBot.Service/Swagger/SwaggerConfig.cs`. A missing body must give the 400 answer of the contract. Run T021 and T022; they pass.

**Checkpoint**: All three stories work.

---

## Phase 6: Polish & Cross-Cutting Concerns

- [ ] T025 [P] Update `docs/architecture.md`:
  - The idle-pause section: the idle close, the start for a due task, the wait for the game, and the failed start.
  - The device watchdog and liveness sections: the skip rule.
  - The emulator section: the file, the routes, and the close limit.
  - The `health` and monitor fields, and the "Last reviewed" date.
- [ ] T026 [P] Set the status of `specs/240-idle-close-emulator/spec.md` to Implemented, and add its row to `specs/STATUS.md`. Add "iterated by 240" to the Status line of the specs 073 and 106 and to their rows in `specs/STATUS.md`.
- [ ] T027 [P] Add an entry to `CHANGELOG.md` under `[Unreleased]`, "Added". Write the function, its default after an update, and how to turn it off. Also write the routes, the two new API fields, and the log events 1180 to 1184.
- [ ] T028 Run the full build and the unit, integration, and contract tests. Repair each failure, also in old code. Check that the coverage of the touched areas is 80% of the lines and 70% of the branches or more.
- [ ] T029 Measure the shard balance (`docs/ci-time.md`, "Shard balance rule"): build in Release, then run `scripts/ci/measure-shards.ps1` with `-Project unit`, `-Project integration`, and `-Project contract`. Split each shard that the script reports in `scripts/ci/test-shards.json`, and measure again.
- [ ] T030 Do the manual checks of `specs/240-idle-close-emulator/quickstart.md` only with a test emulator that the user names. If no test emulator is available, write the open checks down for the PR description.
- [ ] T031 Before the push: run `git fetch origin master`, and set the version in `installer/versioning/version.override.json` (constitution, "Version bump"). Write the new version in the CHANGELOG entry.

---

## Dependencies & Execution Order

- Phase 1 → Phase 2 → Phase 3 (US1) → Phase 4 (US2).
- Phase 5 (US3) needs only T004 of Phase 2. It can run in parallel with Phase 3 and Phase 4.
- T018 needs only T005. T019 needs T012, because both change `QE/QueueExecutionService.cs`.
- T016 needs the run loop of T012 and T013.
- T010 → T012. T011 → T013. T012 → T013.
- Phase 6 comes last. T031 is the last task.
- `EM/EmulatorRegistration.cs` changes in T004, T010, and T023. `SwaggerConfig.cs` changes in T020 and T024. Do not do these tasks at the same time.

## Parallel Examples

```text
Foundational: T002 | T003, then T004 | T005
US1: T006 | T007, then T008 → T009; T010 → T011 → T012 → T013
US2: T014 | T015 | T016 | T017, then T018 | T019 → T020
US3: T021 | T022, then T023 → T024
Polish: T025 | T026 | T027, then T028 → T029 → T030 → T031
```

## Implementation Strategy

- **MVP**: Phases 1 to 4. Both P1 stories are necessary: without User Story 2, the watchdog starts the emulator again
  after some minutes.
- **Then**: User Story 3. Until then, the limit is 20 minutes, and the function cannot be turned off through the API.
- **Delivery**: one PR with all three stories.
