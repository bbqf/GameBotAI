# Tasks: Skip Unnecessary Catch-Up Runs After a Service Restart

**Input**: Design documents from `specs/226-skip-startup-catchup/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/, quickstart.md

**Tests**: Constitution Principle II requires tests for all new logic. Each story has test tasks. Write each test before the code that it tests, and make sure that it fails first.

**Organization**: Tasks are grouped by user story. Paths are from the repository root `C:\src\GameBot`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: The task can run in parallel (different files, no open dependency).
- **[Story]**: The user story of the task (US1, US2, US3).

---

## Phase 1: Setup

- [X] T001 Build the solution and run the unit tests of `tests/unit/GameBot.UnitTests.csproj` with the filter `FullyQualifiedName~Queue` to record a green baseline before any change. Record the result in the implementation notes of the commit message.

---

## Phase 2: Foundational (blocks all user stories)

**Purpose**: The saved-state data, the file store, the configuration value, and the start mode.

- [X] T002 [P] Create the records `QueueResumeState`, `ResumeEntryState`, `ResumeBooking`, `ResumePostponement`, `ResumeLiveSchedule`, and `ResumeRunNext` in `src/GameBot.Domain/Queues/QueueResumeState.cs`, with the fields of `specs/226-skip-startup-catchup/data-model.md`. Add `public const int CurrentSchemaVersion = 1;`. Use `DateOnly?` for `TimeOfDayFiredOn` and string for `Option` and `TargetKind`. Lists default to empty.
- [X] T003 [P] Create `IQueueResumeStateStore` in `src/GameBot.Domain/Queues/IQueueResumeStateStore.cs` with `Task<QueueResumeStateLoadResult> LoadAsync(string queueId, CancellationToken ct = default)`, `Task SaveAsync(QueueResumeState state, CancellationToken ct = default)`, and `Task DeleteAsync(string queueId, CancellationToken ct = default)`. `QueueResumeStateLoadResult` has `QueueResumeState? State` and `string? Problem` (`missing`, `damaged`, `version`, `queue`). Put the result record in the same file.
- [X] T004 Write the tests of the file store in `tests/unit/Queues/FileQueueResumeStateStoreTests.cs`: a save and a load give equal values for each field; a missing file gives `Problem = "missing"`; a file with bad JSON gives `"damaged"` and no exception; `schemaVersion` 2 gives `"version"`; a different `queueId` in the file gives `"queue"`; a leftover `.tmp` file does not change a load; an unsafe queue ID (`..\x`) throws `ArgumentException`; a delete of a missing file does not throw; unknown JSON members are ignored; an item with no `sequenceId` is dropped and the other items stay.
- [X] T005 Implement `FileQueueResumeStateStore` in `src/GameBot.Domain/Queues/FileQueueResumeStateStore.cs`: folder `<dataRoot>/queue-resume-state`, file `<queueId>.json`, write to `<queueId>.json.tmp` and then `File.Move(tmp, path, overwrite: true)`, one `SemaphoreSlim` gate, camelCase JSON with `JsonStringEnumConverter`, the queue ID check of `FileSequenceRunStatisticsStore.EnsureSafeQueueId` (copy the rule, do not share private code). It must never throw on a read problem. Make T004 pass.
- [X] T006 [P] Add `QueueResumeFallbackWindowMinutes` (int, default 60) to `src/GameBot.Domain/Config/AppConfig.cs`, with a doc comment. In `src/GameBot.Service/GameBotServiceSetup.cs`, read `GAMEBOT_QUEUE_RESUME_FALLBACK_WINDOW_MINUTES`; accept 0 to 1440; use 60 for any other value. Add a unit test of the parse rule (values -1, 0, 60, 1440, 1441, and `abc`) next to the existing environment tests (search for `GAMEBOT_QUEUE_DAILY_RETRY_DELAY_MS` in `tests/unit`). If the search finds no such test file, create `tests/unit/Config/QueueResumeFallbackWindowConfigTests.cs`.
- [X] T007 Register `IQueueResumeStateStore` as a singleton `FileQueueResumeStateStore` on the data root in `src/GameBot.Service/GameBotServiceSetup.cs`, next to the registration of `FileQueueRunStateStore`. Inject it into `QueueExecutionService` as an optional constructor parameter (null in old tests), the same way as `IQueueRunStateStore _runState`.
- [X] T008 [P] Create `public enum QueueStartMode { Manual, Resume }` in `src/GameBot.Service/Services/QueueExecution/QueueStartMode.cs` with doc comments. Add the overload `Task<QueueStartOutcome> StartAsync(string queueId, QueueStartMode mode, CancellationToken ct = default)` to `src/GameBot.Service/Services/QueueExecution/IQueueExecutionService.cs`. In `QueueExecutionService.StartAsync(queueId, ct)`, call the new overload with `Manual`. Pass the mode to `RunAsync` as a new parameter. Update each test double of `IQueueExecutionService` in `tests/` (find them with a search for `: IQueueExecutionService`).
- [X] T009 In `src/GameBot.Service/Hosted/QueueResumeOnStartupService.cs`, call `execution.StartAsync(queueId, QueueStartMode.Resume, ct)`. Update `tests/unit/Queues/QueueResumeOnStartupServiceTests.cs` so that the fake records the mode, and add one test that checks that the resume pass uses `Resume`.

**Checkpoint**: The build is green. No behavior change yet.

---

## Phase 3: User Story 1 - A restart does not repeat work that is already done (P1) MVP

**Goal**: The run saves its schedule state, and a resume restores it, so done work does not run again and bookings stay.

**Independent Test**: Run a queue until its time-of-day timer fired and a sequence booked a Timer firing. Stop the host. Start a new run in `Resume` mode. The timer does not fire again, and the booking fires at its booked time.

### Tests for User Story 1

- [X] T010 [P] [US1] Write `tests/unit/Queues/QueueResumeStateMapperTests.cs` for the capture: a schedule with a time-of-day fired today, an armed daily retry, a fired relative timer, a once-per-run entry done this cycle, `OncePerRunPassDone`, and `RanThisRun` gives one `ResumeEntryState` for each key with the right fields and the right `ScheduleSignature` (format of data-model.md); a handle with each booking register gives the right lists in order; a booking with the `at-queue-start:` ID prefix is not captured; `EntryKey` comes from `ParameterScope.EntryKey`; `RunId` is not captured; a booking that is in flight (taken out of its register, firing not ended) is captured in its register at its old position (first place for a queue register and for the run-next register).
- [X] T011 [P] [US1] In the same file, write the tests for the restore with each row of the "Restore rules" table of data-model.md: same key and same signature restores the state; a different signature drops it; a key not in the plan drops it; a booking with a null entry key gets the queue scope; a booking with an entry key in the plan gets the entry scope; a booking with an entry key not in the plan is dropped; a run-next request with an entry not in the plan is dropped; live schedules are restored; a restored Timer firing has `RunId == null`; `RanThisRun` of an at-queue-start entry is not restored.
- [X] T012 [P] [US1] Write `tests/integration/Queues/QueueResumeSkipDoneWorkTests.cs` with `FakeTimeProvider`, a fake sequence runner, and a temporary data root: (a) a time-of-day entry at 08:00 fires at 08:05; the host stops at 10:00; a `Resume` run does not fire it again, its next due time is 08:00 the next day (spec US1 scenario 1), and the fake sequence runner records no sequence run other than the at-queue-start entries before the run reaches its first idle wait (SC-001, SC-002); (b) a non-cyclic queue with a once-per-run entry that completed does not run it again after a resume (US1 scenario 2); (c) a sequence books a Timer firing for 14:00; resume at 10:00; the sequence does not run at resume and runs at 14:00 (US1 scenario 3); (d) relative-offset timer `+2h`, start 06:00, fired at 08:00; resume at 09:00; it does not fire again (FR-007c); (e) at-queue-start entries run again on resume (FR-005b); (f) a `Manual` start after the same stop fires the 08:00 entry again, and the old resume state file is deleted before the first save (FR-007b, FR-011); (f2) a cycling queue with three once-per-run entries, stopped after the first two ran in the current cycle: after a resume, only the third entry runs before the next cycle starts (partial pass rule of plan.md).

### Implementation for User Story 1

- [X] T013 [US1] Add `event Action? Changed` to `QueueRunSchedule` in `src/GameBot.Service/Services/QueueExecution/QueueRunSchedule.cs`. Raise it outside the lock after each mutating member (`Mark*`, `ArmDailyRetry`, `ClearDailyRetry`, `BeginCycle`, `SwapPlan`). Add `IReadOnlyList<ResumeEntryState> CaptureEntryStates()` (under the lock, one item for each key with consumed state, with the schedule signature of the plan entry) and `void RestoreEntryStates(IEnumerable<ResumeEntryState> states, ...)` that applies the rules of data-model.md and returns the restored and dropped keys. Add a constructor parameter for a restored `RunStartedAt` (the existing constructors keep their behavior). Add the static helper `ScheduleSignature(QueueTemplateEntry entry)`.
- [X] T014 [US1] Add `event Action? Changed` to `QueueRunHandle` in `src/GameBot.Service/Services/QueueExecution/QueueRunHandle.cs`. Raise it after `AddTimerFiring`, `RearmTimerFiring`, `DrainDueTimerFirings` (only when it removed an item), `RemovePendingBookings`, `TryAddRunNext` (when it added), `TryTakeRunNext`, `PutBackRunNext`, and add `NotifyChanged()` for the callers that change `PendingLiveSchedules`, `PendingOncePerRun`, `PendingNextCycleStart`, or `EveryStepInjections` directly. Call `NotifyChanged()` from each such caller (search for `PendingLiveSchedules[`, `PendingLiveSchedules.TryAdd`, `PendingOncePerRun.Enqueue`, `PendingNextCycleStart.Enqueue`, `EveryStepInjections[` and `EveryStepInjections.TryAdd` in `src/GameBot.Service`).
- [X] T015 [US1] Create `QueueResumeStateMapper` in `src/GameBot.Service/Services/QueueExecution/QueueResumeStateMapper.cs` with `static QueueResumeState Capture(string queueId, string templateId, QueueRunSchedule schedule, QueueRunHandle handle, DateTimeOffset now)` and `static ResumeRestoreResult Restore(QueueResumeState state, QueueRunSchedule schedule, QueueRunHandle handle, Func<QueueTemplateEntry, ParameterScope> entryScope, ParameterScope queueScope)`. `ResumeRestoreResult` lists the restored entry keys, the number of restored bookings, and the dropped items with a reason. `Capture` also reads `QueueRunHandle.InFlightBooking` (see T018) and adds it to its register, so a crash during the firing keeps the booking (spec edge case 1). Make T010 and T011 pass.
- [X] T016 [US1] Create `QueueResumeStateWriter` in `src/GameBot.Service/Services/QueueExecution/QueueResumeStateWriter.cs`: it holds the store, the queue ID, the template ID, and a capture delegate; `RequestSave()` sets a dirty flag and starts one background save when none runs; `SaveNowAsync()` writes at once when the flag is set; one `SemaphoreSlim` makes sure that one write runs at a time; a store exception is logged with event 7315 and never thrown. Subscribe it to `QueueRunSchedule.Changed` and `QueueRunHandle.Changed`. Add unit tests in `tests/unit/Queues/QueueResumeStateWriterTests.cs` with a fake store: many requests give fewer writes; a store exception does not throw; a save after the last change has the newest state.
- [X] T017 [US1] In `RunAsync` of `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs`: after the at-queue-start pass and before `new QueueRunSchedule(...)`, when the mode is `Resume` and the store is not null, call `LoadAsync`. When `State` is not null and `State.TemplateId` equals `template.Id`, build the schedule with `state.RunStartedAt`, call `QueueResumeStateMapper.Restore`, and set a local flag `resumedMidPass` with the partial pass rule of plan.md ("What the restore does", step 6): true when at least one once-per-run entry of the plan has `OncePerRunCompletedThisCycle` and at least one has not. Do not read `OncePerRunPassDone` for this flag. Put the rule in a small static method `IsPartialPass(QueueRunSchedule schedule)` and use it after the restore and after the fallback (T025). Then create the writer and subscribe it. Only the mapper drops `NextCycleStartFirings` with the `at-queue-start:` prefix; `RunAsync` does not filter them again. In `Manual` mode with a store, call `DeleteAsync(queue.Id)` before the at-queue-start pass (FR-007b), then create the writer after the schedule. Keep the existing code path for a null store.
- [X] T018 [US1] In the loop of `RunAsync`, use `resumedMidPass` like `oncePerRunPassHeld` for the first iteration only, so the first pass after a resume does not call `BeginCycle` and skips the done entries. Call `writer.SaveNowAsync()` after each firing in `FireGroupAsync` returns and after the daily retry branch, and at the end of each loop iteration before the idle wait. Add the property `InFlightBooking` to `QueueRunHandle` (a small record with the register kind and the `SelfRescheduleEntry`, `PendingRunNext`, or live schedule item). Set it before the loop fires a booking that it took out of a register (Timer firings, run-next requests, once-per-run firings, next-cycle-start firings, live schedules), and clear it after the firing ends or after the booking is put back. Add an integration test (f3) to `tests/integration/Queues/QueueResumeSkipDoneWorkTests.cs`: a Timer booking fires, a background save occurs during the firing, the host crashes before the firing ends, and after a resume the booking fires again.
- [X] T019 [US1] At the end of `RunAsync` (the `finally` that calls `ForgetRunningUnlessShuttingDownAsync`): when the host stops, call `writer.SaveNowAsync()` one last time; when the host does not stop, call `store.DeleteAsync(queueId)`. Both calls never throw (log event 7315). Put this in a new private method `FinishResumeStateAsync` of 20 lines or fewer.
- [X] T020 [US1] In the queue delete endpoint (`group.MapDelete("{id}"...)` in `src/GameBot.Service/Endpoints/QueuesEndpoints.cs`), also call `IQueueResumeStateStore.DeleteAsync(id)`. Add a test that checks that the file is gone: put it in the existing queue delete tests of `tests/integration/Queues` (search for `MapDelete` callers or `DeleteAsync` in that folder), or create `tests/integration/Queues/QueueDeleteResumeStateTests.cs` when no such file exists.
- [X] T021 [US1] Run T012 (a) to (f) and make them pass.

**Checkpoint**: US1 works with a saved state. This is the MVP.

---

## Phase 4: User Story 2 - A restart still does the work that was missed (P1)

**Goal**: Missed work runs at resume, also without a saved state (fallback B), and a damaged file never causes a missed run.

**Independent Test**: Stop before 08:00, start at 09:00 in `Resume` mode: the 08:00 entry fires. Delete the file: the run records decide. Damage the file: the run records decide, and nothing throws.

### Tests for User Story 2

- [X] T022 [P] [US2] Write `tests/unit/Queues/ResumeFallbackPlannerTests.cs`: a time-of-day entry 08:00 with a `Success` record that ended today at 08:05 is marked fired today; a `GoalReached` record counts; a `Failure` or `Cancelled` record does not count (FR-002, US2 scenario 3); a record that ended at 07:59 does not count; a record of yesterday does not count; a time-of-day entry whose time is later today is not changed; a once-per-run entry with a `Success` record 30 minutes ago and N = 60 is marked done; 61 minutes ago is not; N = 0 marks none; a non-cyclic queue with all once-per-run entries done gets `OncePerRunPassDone`; a cyclic queue does not; relative-offset, at-queue-start, and every-step entries are not changed; the result lists each marked entry with its reason.
- [X] T023 [P] [US2] Add to `tests/integration/Queues/QueueResumeSkipDoneWorkTests.cs`: (g) no file, time-of-day 08:00 did not run today, resume at 09:00: it fires (US2 scenario 1); (h) a booking for 09:00, down from 08:30 to 09:30: it fires one time at resume (US2 scenario 2); (i) a failed 08:00 run today with an armed retry: the retry stays armed with its due time and attempt (edge case); (j) a damaged file: the run uses the run records, logs 7312, and does not throw (FR-006); (k) a file with another `templateId`: same as (j); (l) the saved state is from yesterday and the service starts after midnight: the 08:00 entry that fired yesterday fires today (edge case); (m) the run records store throws: the run does the full catch-up and logs 7314; (n) a template change during the down time: a new entry and an entry with a changed time have no done state, and a removed entry is ignored (FR-010); (n2) a stop of 3 days with a booking that was due on the first day: the booking fires one time at resume, and the 08:00 entry fires one time (edge case "down for a long time"); (n3) a cycling queue with no file, three once-per-run entries, and run records for the first two in the window: only the third entry runs before the next cycle (partial pass rule after the fallback).

### Implementation for User Story 2

- [X] T024 [US2] Create `ResumeFallbackPlanner` in `src/GameBot.Service/Services/QueueExecution/ResumeFallbackPlanner.cs` with `static ResumeFallbackResult Apply(QueueRunSchedule schedule, IReadOnlyDictionary<string, SequenceRunStatistics> stats, DateTimeOffset now, TimeSpan window, bool cycling)`. Use `SequenceRunStatistics.HasRunInWindow` for `Success` and `GoalReached`. Make T022 pass.
- [X] T025 [US2] In `RunAsync` of `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs`: in `Resume` mode, when `LoadAsync` gives a `Problem`, or the `TemplateId` is different, log 7312 with the problem, read `ISequenceRunStatisticsStore.GetForQueueAsync(queue.Id)`, and call `ResumeFallbackPlanner.Apply` with `AppConfig.QueueResumeFallbackWindowMinutes`. The anchor is the resume time (FR-007c). When the read throws, log 7314 and continue with no marks. After the fallback, set `resumedMidPass = IsPartialPass(schedule)` (T017). Inject `ISequenceRunStatisticsStore` if `QueueExecutionService` does not have it yet (search the constructor first).
- [X] T026 [US2] Run T023 (g) to (n) and make them pass.

**Checkpoint**: US1 and US2 work. No missed run in any test.

---

## Phase 5: User Story 3 - The operator can see why an entry was skipped (P2)

**Goal**: One log line for each skipped entry, and the monitor shows the restored next due times.

**Independent Test**: Resume a queue with done work. The log has 7310 and one 7311 line for each skipped entry. The monitor shows the next due time of each skipped entry.

- [X] T027 [P] [US3] Add the `LoggerMessage` methods for events 7310 to 7316 to the nested `QueueExecutionLog` class in `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs`, with the levels and the message texts of `specs/226-skip-startup-catchup/contracts/runtime-contract.md`.
- [X] T028 [US3] After the restore or the fallback in `RunAsync`, log 7310 (saved state) or 7313 (fallback). Then, for each skipped entry, log 7311 with the reason `saved state` or `run record` and the next due time: use `schedule.NextTimeOfDayDue` for a time-of-day entry, `RunStartedAt + offset` or `none` for a relative-offset entry, and `none` for a once-per-run entry of a non-cyclic run. Log 7316 for each dropped item of `ResumeRestoreResult`. Put this in a new private method `LogResumeDecisions` of 30 lines or fewer.
- [X] T029 [US3] Add tests to `tests/integration/Queues/QueueResumeSkipDoneWorkTests.cs` with a capture logger: (o) a resume with one done time-of-day entry logs 7310 and one 7311 with the reason `saved state` and the next day 08:00; (p) a fallback logs 7312, 7313, and one 7311 with the reason `run record`; (q) the monitor projection (`QueueMonitorService`) after a resume shows the 08:00 entry due the next day and the booking at its booked time (FR-009, US3 scenario 2).

**Checkpoint**: All stories work.

---

## Phase 6: Polish and Cross-Cutting Concerns

- [X] T030 [P] Update `docs/architecture.md`: add `<data>/queue-resume-state/<queueId>.json` to the persistence layout next to `queue-run-state.json` and `queue-sequence-stats`; add a "Resume of done work (feature 226)" paragraph to the resume block of feature 098 with the save points, the restore rules, the fallback, the start mode, and the environment variable; refresh the "Last reviewed" line with a short 226 entry at the start.
- [X] T031 [P] Set `**Status**: Implemented` in `specs/226-skip-startup-catchup/spec.md` and add the 226 line to `specs/STATUS.md` in the format of the 225 line. Change the Status of `specs/098-*/spec.md` to "Implemented (iterated by 226)" if it has no such line yet, and keep `specs/STATUS.md` consistent.
- [X] T032 [P] Add a `CHANGELOG.md` entry in STE: a resume after a service restart does not run again the work that is done; it keeps bookings, daily retries, and timer state; the new setting `GAMEBOT_QUEUE_RESUME_FALLBACK_WINDOW_MINUTES`.
- [X] T033 Run `scripts/ci/measure-shards.ps1` when the new test files go into a CI shard. If a shard is more than 20% above the average of its project, split it in the same change (`docs/ci-time.md`, "Shard balance rule").
- [X] T034 Run the full unit and integration test projects. Fix each failure and each analyzer warning (also in old code on this branch). Check all new comments, log messages, and docs for STE (Principle VI).
- [X] T035 Do the steps of `specs/226-skip-startup-catchup/quickstart.md` "Automated checks".
- [X] T036 [P] Add a timing test to `tests/unit/Queues/FileQueueResumeStateStoreTests.cs`: save and load a state with 100 entries and 100 bookings 20 times, and record the median times in the test output. Assert only a loose limit (load under 500 ms, save under 200 ms) so that CI stays stable. Put the measured medians in the PR description as the performance note (plan.md, "Performance note").

---

## Dependencies and Execution Order

- Phase 1, then Phase 2 (T002 to T009). T004 before T005. T008 before T009.
- US1 (T010 to T021) needs Phase 2. T013 and T014 before T015. T015 and T016 before T017. T017 before T018 and T019.
- US2 (T022 to T026) needs T017 (the load point in `RunAsync`). T024 before T025.
- US3 (T027 to T029) needs T017 and T025. T027 can start after Phase 2.
- Phase 6 after all stories. T036 can start after T005.

## Parallel Examples

- Phase 2: T002, T003, T006, and T008 are in different files.
- US1: T010, T011, and T012 (tests) at the same time; then T013 and T014.
- US2: T022 and T023 at the same time.
- Polish: T030, T031, and T032 at the same time.

## Implementation Strategy

1. MVP: Phases 1 to 3. A resume with a saved state skips done work. This removes most of the 20 to 30 minutes.
2. Then US2: the fallback and the damaged-file protection.
3. Then US3: the log lines and the monitor check.
4. Then Phase 6.
