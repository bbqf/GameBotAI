---

description: "Task list for feature 235: retry a failed watchdog restart, and give a watchdog stop its own reason"
---

# Tasks: Retry a failed watchdog restart, and give a watchdog stop its own reason

**Input**: Design documents from `specs/235-fix-watchdog-restart-retry/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/watchdog-restart.md, quickstart.md

**Tests**: Required. This is a bug fix (issue #474), and Constitution Principle II says that a bug fix MUST include a test that shows the problem and fails before the fix. Write each test first and make sure that it fails.

**Organization**: Tasks are grouped by user story. All paths are relative to the repository root.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: The user story of the task (US1, US2, US3)

---

## Phase 1: Setup

**Purpose**: No new project or package is necessary.

- [ ] T001 Build the solution once before the change and make sure that it is green: `dotnet build GameBot.sln -c Release`

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Types, settings, and interface members that all stories use.

- [ ] T002 [P] Append `StoppedByWatchdog` (with an XML doc in STE: the device watchdog stopped the run to restart it; appended so the current numbers do not change) at the end of `QueueStopReason` in `src/GameBot.Domain/Queues/QueueStopReason.cs`
- [ ] T003 [P] Append `WatchdogRestart` (XML doc: the device watchdog starts the run again; the resume state acts as for `Manual`; the emulator start is tried again) at the end of `QueueStartMode` in `src/GameBot.Service/Services/QueueExecution/QueueStartMode.cs`, and change the `Manual` doc so it no longer says "or a watchdog"
- [ ] T004 [P] Add `QueueDeviceWatchdogStartAttempts` (default 3) and `QueueDeviceWatchdogStartRetryDelayMs` (default 60000) with the constants `DefaultQueueDeviceWatchdogStartAttempts = 3`, `MaxQueueDeviceWatchdogStartAttempts = 10`, `DefaultQueueDeviceWatchdogStartRetryDelayMs = 60000`, `MaxQueueDeviceWatchdogStartRetryDelayMs = 600000`, and the helpers `NormalizeQueueDeviceWatchdogStartAttempts(int?)` (null or < 1 gives 3; > 10 gives 10) and `NormalizeQueueDeviceWatchdogStartRetryDelayMs(int?)` (null gives 60000; < 0 gives 0; > 600000 gives 600000) in `src/GameBot.Domain/Config/AppConfig.cs`, next to the other `QueueDeviceWatchdog*` settings
- [ ] T005 [P] Add unit tests for the two normalize helpers (null, 0, -1, 1, default, max, max + 1) in a new file `tests/unit/Config/AppConfigWatchdogStartRetryTests.cs` (same style as `tests/unit/Config/AppConfigTextInputDelayTests.cs`)
- [ ] T006 Bind `GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_ATTEMPTS` and `GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_RETRY_DELAY_MS` through the normalize helpers in `src/GameBot.Service/GameBotServiceSetup.cs` (next to `GAMEBOT_QUEUE_DEVICE_WATCHDOG_COOLDOWN_MS`, and set both properties on the returned `AppConfig`)
- [ ] T007 [P] Add the two keys with the defaults 3 and 60000 after `GAMEBOT_QUEUE_DEVICE_WATCHDOG_COOLDOWN_MS` in the defaults of `src/GameBot.Service/Services/ConfigSnapshotService.cs`
- [ ] T008 [P] Apply the two keys with `AppConfig.Normalize...(GetNullableInt(snapshot, "<key>"))` after the watchdog cooldown line in `src/GameBot.Service/Services/IConfigApplier.cs`
- [ ] T009 Add to `QueueRunHandle` in `src/GameBot.Service/Services/QueueExecution/QueueRunHandle.cs`: `StopRequestedByWatchdog` (bool, read under `_policyLock`), `MarkStopRequestedByWatchdog()` (set BEFORE the cancel, under `_policyLock`), and `IsStartingEmulator` (volatile bool property with a public setter), each with an XML doc in STE
- [ ] T010 Add `Task<QueueStartOutcome> RestartForWatchdogAsync(string queueId, CancellationToken ct = default)` and `bool IsStartingEmulator(string queueId)` with XML docs (text from `contracts/watchdog-restart.md`) to `src/GameBot.Service/Services/QueueExecution/IQueueExecutionService.cs`
- [ ] T011 Add the two new members to each test fake of `IQueueExecutionService`, so that the solution builds: `tests/unit/Updates/UpdateQueueStopperTests.cs`, `tests/integration/Updates/UpdateFlowIntegrationTests.cs`, `tests/unit/Queues/QueueResumeOnStartupServiceTests.cs`, `tests/contract/Queues/QueueRunNextApiContractTests.cs`, `tests/unit/Queues/QueueDeviceWatchdogServiceTests.cs` (`RestartForWatchdogAsync` returns `QueueStartOutcome.Started`; `IsStartingEmulator` returns false). T028 then extends the fake of the watchdog tests.
- [ ] T012 Add a stub implementation of both members in `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs`: `IsStartingEmulator` returns `_registry.TryGet(queueId, out var h) && h.IsStartingEmulator`; `RestartForWatchdogAsync` throws `NotImplementedException` until T032 completes it. Build the solution.

**Checkpoint**: The solution builds and all current tests pass.

---

## Phase 3: User Story 1 - A failed watchdog restart tries the start again (Priority: P1) MVP

**Goal**: In `WatchdogRestart` mode, the run tries the emulator start step again after the delay, up to the maximum, and stays Running.

**Independent Test**: `QueueExecutionServiceTests`: a `WatchdogRestart` run whose first emulator start gives `RecoveryTimedOut` and whose second gives `Started` runs its sequences.

### Tests for User Story 1 (write first, make sure that they fail)

- [ ] T013 [US1] Change `FakeEnsureEmulatorRunning` in `tests/unit/Queues/QueueExecutionServiceTests.cs` so that it can give a different outcome for each call (for example a `Queue<EnsureEmulatorRunningOutcome> Outcomes`, then `Outcome` when the queue is empty) and can throw an exception for one call, and can block a call until the test releases it (an optional `TaskCompletionSource` gate, used by T018). Keep the current `Outcome` and `Calls` members.
- [ ] T014 [US1] Add test `WatchdogRestartRetriesTheEmulatorStartAndThenRuns` in `tests/unit/Queues/QueueExecutionServiceTests.cs`: queue with `EmulatorInstanceName = "PNS"`, outcomes `RecoveryTimedOut` then `Started`, config `QueueDeviceWatchdogStartRetryDelayMs = 60000`; `StartAsync("q1", QueueStartMode.WatchdogRestart)`; advance the fake clock by 60 s when the first call is done; expect `Calls == 2`, a connected session, executed sequences, and `IsRunning("q1")` true while it waits between the attempts. Also, while it waits, a start of a second queue with the same `EmulatorSerial` gives `QueueStartOutcome.DeviceInUse` (FR-003: the device claim stays). Also, make a fake of `INotificationDispatcher` in this test file: `SendAlert` records each `QueueAlert` in a list, and the other members of the interface do nothing. Pass it into the harness (`notifications:` argument of the `QueueExecutionService` constructor). Expect no `RecoveryFailed` alert (FR-005, success path). T016, T017, T024, and T025 use the same fake.
- [ ] T015 [US1] Add test `WatchdogRestartRetriesAfterAnExceptionOfTheEmulatorStart` in `tests/unit/Queues/QueueExecutionServiceTests.cs`: the first call throws `InvalidOperationException`, the second gives `Started`; expect that the run continues and runs sequences
- [ ] T016 [US1] Add test `AStopDuringTheRetryWaitEndsTheRunAsStoppedManually` in `tests/unit/Queues/QueueExecutionServiceTests.cs`: outcomes `RecoveryTimedOut` each time; call `StopAsync("q1")` during the wait; expect `Calls == 1`, the summary contains "stopped manually", and no `RecoveryFailed` alert (use the dispatcher fake that records `SendAlert` calls). A delete of the queue calls `StopAsync`, and a service shutdown cancels the same linked run token, so this test covers the same code path for FR-006.
- [ ] T017 [US1] Add test `ManualStartDoesNotRetryAFailedEmulatorStart` in `tests/unit/Queues/QueueExecutionServiceTests.cs`: manual `StartAsync("q1")` with `RecoveryTimedOut`; expect `Calls == 1`, final status `failure`, and no alert. Add the same test for a `QueueStartMode.Resume` start (`ResumeStartDoesNotRetryAFailedEmulatorStart`). Keep the current tests `RecoveryTimedOutEnsureFailsRunWithoutCreatingSession` and `InstanceNotFoundEnsureFailsRunWithoutCreatingSession` unchanged.
- [ ] T018 [US1] Add test `IsStartingEmulatorIsTrueOnlyDuringTheEmulatorStart` in `tests/unit/Queues/QueueExecutionServiceTests.cs`: during the retry wait `IsStartingEmulator("q1")` is true; after the session binds it is false. Also, for a manual start whose emulator start fake blocks until the test releases it (for example a `TaskCompletionSource`), `IsStartingEmulator("q1")` is true while it blocks and false after the release (FR-008 applies to each start mode)

### Implementation for User Story 1

- [ ] T019 [US1] In `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs`, change `EnsureEmulatorBeforeSessionAsync` to return a private `readonly record struct EmulatorStartResult(string? Failure, string? ReasonCode)` (Failure null on success or neutral outcome), and keep the failure text `emulator instance ('<target>') could not be started: <reasonCode>`
- [ ] T020 [US1] Add the private method `EnsureEmulatorWithRetryAsync(ExecutionQueue queue, QueueRunHandle handle, QueueStartMode mode, CancellationToken ct)` in `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs` (design D2 in plan.md): set `handle.IsStartingEmulator = true`, clear it in a `finally`; for a mode other than `WatchdogRestart`, make one attempt with the current behavior; for `WatchdogRestart`, loop up to `AppConfig.NormalizeQueueDeviceWatchdogStartAttempts(_config.QueueDeviceWatchdogStartAttempts)` attempts, treat a non-cancel exception as a failed attempt with the text `emulator instance ('<target>') could not be started: <message>`, stop the loop on `instance_not_found` or the last attempt, else wait `Task.Delay(delay, _timeProvider, ct)` with `delay = AppConfig.NormalizeQueueDeviceWatchdogStartRetryDelayMs(_config.QueueDeviceWatchdogStartRetryDelayMs)`. Return the last failure text and the count of attempts made. Keep each method under ~50 lines (split the attempt into its own method if necessary).
- [ ] T021 [US1] Add the logs `WatchdogStartAttemptFailed` (EventId 1147, Warning), `WatchdogStartRetryWait` (1148, Information), and `WatchdogStartGaveUp` (1149, Error) with the messages from `contracts/watchdog-restart.md` to `QueueExecutionLog` in `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs`, and call them from the loop
- [ ] T022 [US1] In `RunAsync` of `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs`, replace the call `EnsureEmulatorBeforeSessionAsync(queue, ct)` with `EnsureEmulatorWithRetryAsync(queue, handle, mode, ct)`, and change the resume-state delete check `mode == QueueStartMode.Manual` to `mode != QueueStartMode.Resume` (research R-008)
- [ ] T023 [US1] Run the tests T014 to T018 and all of `QueueExecutionServiceTests`; make sure that they pass

**Checkpoint**: A watchdog restart retries a failed emulator start. A manual start does not.

---

## Phase 4: User Story 2 - The operator gets an alert when all attempts fail (Priority: P1)

**Goal**: After the last failed attempt, one `RecoveryFailed` alert goes out with the count of attempts, and the run ends with `Failure`.

**Independent Test**: A `WatchdogRestart` run whose emulator starts all fail sends exactly one alert with `Attempts = 3`.

### Tests for User Story 2 (write first, make sure that they fail)

- [ ] T024 [US2] Add test `WatchdogRestartSendsOneRecoveryFailedAlertWhenAllAttemptsFail` in `tests/unit/Queues/QueueExecutionServiceTests.cs`: outcome `RecoveryTimedOut` each time, default settings; advance the fake clock past each wait; expect `Calls == 3`, final status `failure`, the summary contains "could not be started: recovery_timed_out", and exactly one alert with `Kind == QueueAlertKind.RecoveryFailed` and `Attempts == 3`. Use the dispatcher fake from T014.
- [ ] T025 [US2] Add test `WatchdogRestartDoesNotRetryInstanceNotFoundButSendsTheAlert` in `tests/unit/Queues/QueueExecutionServiceTests.cs`: outcome `InstanceNotFound`; expect `Calls == 1`, final status `failure`, and one alert with `Attempts == 1`. Also add `WatchdogRestartWithOneAttemptSendsTheAlertAfterTheFirstFailure` with `QueueDeviceWatchdogStartAttempts = 1`.

### Implementation for User Story 2

- [ ] T026 [US2] In `EnsureEmulatorWithRetryAsync` of `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs`, after a failed loop in `WatchdogRestart` mode, log `WatchdogStartGaveUp` and call `_notifications?.SendAlert(new QueueAlert(queue.Id, QueueAlertKind.RecoveryFailed, null, _timeProvider.GetLocalNow(), attempts, (at, ok, error) => handle.RecordNotification(at, ok, error)))` (design D3). Do not send it on a cancel. Do not read `queue.DeviceRecovery`.
- [ ] T027 [US2] Run T024, T025, and all of `QueueExecutionServiceTests`; make sure that they pass

**Checkpoint**: A failed watchdog restart always ends with an alert to the operator.

---

## Phase 5: User Story 3 - A watchdog stop has its own stop reason (Priority: P2)

**Goal**: The watchdog stop ends the old run with `StoppedByWatchdog` and the summary "stopped by the device watchdog". The watchdog uses `RestartForWatchdogAsync` and skips a run that still starts its emulator.

**Independent Test**: `RestartForWatchdogAsync` on a running queue gives the summary "stopped by the device watchdog" for the old run, and the new run uses `WatchdogRestart` mode.

### Tests for User Story 3 (write first, make sure that they fail)

- [ ] T028 [US3] Change the `FakeExecution` of `tests/unit/Queues/QueueDeviceWatchdogServiceTests.cs`: add `List<string> Restarted`, `HashSet<string> Starting`, `RestartForWatchdogAsync` (adds the ID to `Restarted` only, and keeps it in `Running`), and `IsStartingEmulator` (reads `Starting`). Change `RestartsTheQueueAfterASustainedOutage`, `DoesNotRestartAgainInsideTheCooldown`, and the other tests that read `Started` to expect `Restarted` (one entry for each restart), and expect `Stopped` and `Started` to stay empty (the watchdog does not call `StopAsync` or `StartAsync` directly).
- [ ] T029 [US3] Add test `DoesNotRestartAQueueWhoseRunStillStartsItsEmulator` in `tests/unit/Queues/QueueDeviceWatchdogServiceTests.cs`: `Starting` contains "q1", the probe fails for more sweeps than the strike limit; expect no restart; then remove "q1" from `Starting` and expect that the strikes start again from zero
- [ ] T030 [US3] Add test `WatchdogStopRecordsStoppedByWatchdog` in `tests/unit/Queues/QueueExecutionServiceTests.cs`: a queue with `cycle: true` runs; call `RestartForWatchdogAsync("q1")`; expect the first run summary to contain "stopped by the device watchdog" (not "stopped manually"), the final status of that run `success`, and a second run that starts. Add `ManualStopStillRecordsStoppedManually` if no current test covers it.

### Implementation for User Story 3

- [ ] T031 [US3] In `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs`, change `AttributeCancellation` to give `StoppedByFailurePolicy` when `StopRequestedByPolicy`, else `StoppedByWatchdog` when `StopRequestedByWatchdog`, else `StoppedManually`, and add the case `QueueStopReason.StoppedByWatchdog => $"Queue '{queueName}' stopped by the device watchdog after {r.SequencesExecuted} sequence(s) executed{failedNote}."` to `BuildSummary`
- [ ] T032 [US3] Implement `RestartForWatchdogAsync` in `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs`: if a run exists, call `handle.MarkStopRequestedByWatchdog()`, then the same cancel-and-wait steps as `StopAsync` (extract a private `CancelAndWaitAsync(QueueRunHandle)` to share them); then return `await StartAsync(queueId, QueueStartMode.WatchdogRestart, ct)`
- [ ] T033 [US3] In `src/GameBot.Service/Hosted/QueueDeviceWatchdogService.cs`: after the `IsRunning` check, if `execution.IsStartingEmulator(queue.Id)`, remove the strikes, log `SkippedWhileStarting` (EventId 7207, Debug, message from `contracts/watchdog-restart.md`), and continue; replace the `StopAsync` + `StartAsync` pair with `var outcome = await execution.RestartForWatchdogAsync(queue.Id, ct)`; update the class comment in STE (the restart uses `WatchdogRestart` mode, which tries the emulator start again and sends the alert when all attempts fail)
- [ ] T034 [US3] Run `QueueDeviceWatchdogServiceTests` and `QueueExecutionServiceTests`; make sure that they pass

**Checkpoint**: All three stories work.

---

## Phase 6: Polish & Cross-Cutting Concerns

- [ ] T035 [P] Update `docs/architecture.md`: the start modes (line about `QueueStartMode.Manual` "used by the REST start and by the watchdog" now names `WatchdogRestart` for the watchdog), the queue stop reasons (add `StoppedByWatchdog`), the device watchdog behavior (retry of the emulator start, the two settings, the `RecoveryFailed` alert, the skip while the run starts its emulator), and refresh the "Last reviewed" date to 2026-12-16
- [ ] T036 [P] Add the line for `235-fix-watchdog-restart-retry` to `specs/STATUS.md` (status `Implemented` after phase 2) and set `**Status**: Implemented` in `specs/235-fix-watchdog-restart-retry/spec.md`
- [ ] T037 [P] Add a CHANGELOG entry in STE to `CHANGELOG.md` (fix #474: a watchdog restart tries the emulator start again and sends the "recovery failed" alert; new stop reason `StoppedByWatchdog`; two new settings)
- [ ] T038 Run the full build with analyzers, with the CI command `dotnet build GameBot.sln --no-restore -c Release -warnaserror`, and the full unit, integration, and contract test projects; fix each failure and each analyzer warning (for example CA1873 for log arguments)
- [ ] T039 Check the CI test shard balance with `scripts/ci/measure-shards.ps1` (see `docs/ci-time.md`, "Shard balance rule") if the new tests make a shard more than 20% above the average of its project; split the shard if necessary
- [ ] T040 Check that all new comments, log messages, docs, and the CHANGELOG text obey STE (Principle VI)

---

## Dependencies & Execution Order

- Phase 1 (T001) first.
- Phase 2 (T002 to T012) blocks all stories. T002, T003, T004, T005, T007, T008 can run in parallel. T006 needs T004. T009 to T012 run in order.
- US1 (Phase 3) needs Phase 2.
- US2 (Phase 4) needs US1 (the alert is sent at the end of the retry loop of T020).
- US3 (Phase 5) needs Phase 2. T032 uses `QueueStartMode.WatchdogRestart` (T003), so its run uses the retry of US1 when US1 is done; US3 tests do not need US1.
- Phase 6 after all stories.

## Parallel Example

```text
# Phase 2, in parallel:
T002 QueueStopReason.cs
T003 QueueStartMode.cs
T004 AppConfig.cs (then T005 tests, T006 setup)
T007 ConfigSnapshotService.cs
T008 IConfigApplier.cs

# Phase 6, in parallel:
T035 docs/architecture.md
T036 specs/STATUS.md
T037 CHANGELOG.md
```

## Implementation Strategy

1. MVP: Phase 1, Phase 2, US1 (the retry). This removes the main cause of the 47-minute stop.
2. Add US2 (the alert) so that the operator knows when the retries cannot help.
3. Add US3 (the stop reason and the watchdog changes).
4. Polish: docs, STATUS, CHANGELOG, full build and tests. The version bump is done in phase 2 of the pipeline before the push.
