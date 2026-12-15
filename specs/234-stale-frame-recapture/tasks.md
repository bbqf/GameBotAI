# Tasks: When the frame is stale, get a new capture. Do not fail the step at once (B-053)

**Input**: Design documents from `specs/234-stale-frame-recapture/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/stale-frame-wait.md, quickstart.md

**Tests**: Required. Constitution Principle II asks for a failing test that reproduces the bug first, and unit tests for each changed rule.

**Organization**: Tasks are grouped by user story. Each story can be tested on its own.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependency on an unfinished task)
- **[Story]**: The user story of the task (US1, US2, US3)

## Path Conventions

- Domain: `src/GameBot.Domain/`
- Capture loop: `src/GameBot.Emulator/Session/`
- Service: `src/GameBot.Service/`
- Tests: `tests/unit/`, `tests/integration/`

---

## Phase 1: Setup (Shared Infrastructure)

- [X] T001 Read `specs/234-stale-frame-recapture/research.md` (R-001 to R-009) and `contracts/stale-frame-wait.md`. Read the current code of `src/GameBot.Domain/Sessions/FrameReadScope.cs`, `src/GameBot.Domain/Services/SequenceStepConditionEvaluator.cs` (`CheckImageAsync`, `EvaluateOcrTextAsync`, `IsFrameUnusable`, `ImageVisibleLogLine`), `src/GameBot.Domain/Services/ConditionOperandTraceScope.cs` (`AddImage`, `AddOcr`), `src/GameBot.Emulator/Session/BackgroundScreenCaptureService.cs` (`SessionCaptureLoop.RunLoopAsync`, `Touch`, `Wake`), and `SequenceExecutionService.PushFrameReadScope` and `WaitForFreshFrameAsync` in `src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs`. Read the existing tests `tests/unit/Sequences/WaitForFreshFrameNotBeforeTests.cs` and `tests/unit/Sequences/WaitForFreshFrameTransparentTests.cs` for the test seams.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: The option and the scope members that all stories use.

- [X] T002 Write a failing unit test that reproduces the bug in `tests/unit/Sequences/StaleFrameWaitTests.cs`: a scope with `MaxAgeMs` 5000, `staleFrameWaitMs: 10000` (the default of the option), and a fake clock, `NotBefore` after the capture time of frame A, a frame source that gives frame A until 7 s and then a new frame B. Call `SequenceExecutionService.WaitForFreshFrameAsync` and assert that it returns true. Today it returns false after 5 s. Run it and make sure that it fails before the fix.
- [X] T003 [P] Add `StaleFrameWaitMs` (default 10000) with the constants `MinStaleFrameWaitMs = 0` and `MaxStaleFrameWaitMs = 60000`, an XML comment, and the clamp in `Normalized()` to `src/GameBot.Domain/Sessions/DeviceLivenessOptions.cs`. Add tests for the default and the clamp (-1 → 0, 70000 → 60000) to `tests/unit/Sessions/DeviceLivenessOptionsTests.cs`.
- [X] T004 Extend `src/GameBot.Domain/Sessions/FrameReadScope.cs` (data-model.md): new optional constructor parameters `Func<bool>? requestCapture = null` and `int staleFrameWaitMs = 0` (put them after the existing parameters so the existing calls compile; the constructor default 0 keeps the behavior of existing callers, and the service passes the option value, default 10000; in the tests of this feature, "the defaults" means `MaxAgeMs` 5000, `staleFrameWaitMs` 10000, and `TransparentWaitMs` 10000, passed explicitly); the property `StaleFrameWaitMs`; `WaitLimitMs(bool transparentNewer)` (`max(MaxAgeMs, StaleFrameWaitMs)`; with `transparentNewer`: 0 when `TransparentWaitMs` is 0, else `max(MaxAgeMs, StaleFrameWaitMs, TransparentWaitMs)`); `BeginCheck()` (sets `CheckStartedAt` to the clock time, `FrameWaitMs` to 0, and `FrameWaitLimitMs` to `WaitLimitMs(false)`); `CheckStartedAt`; `FrameWaitMs`; `FrameWaitLimitMs` (`BeginCheck` sets it; the wait sets it to `WaitLimitMs(true)` when it sees a transparent newest capture); `AddFrameWait(long ms)`; `WaitTimeLeft()` (true when `CheckStartedAt` is set and the clock time minus `CheckStartedAt` is less than `FrameWaitLimitMs`); `RequestCapture()` (calls the delegate and returns its result; false with no delegate; the wait calls it at most one time, at its first refused poll, so each new wait after an unusable read sends one more request). Use `Interlocked`/`Volatile` as the existing members do. XML comments in STE.
- [X] T005 Change `FrameReadScope.StaleMessage()` in `src/GameBot.Domain/Sessions/FrameReadScope.cs`: when `FrameWaitMs > 0`, append `; no new frame in <FrameWaitMs> ms (limit <FrameWaitLimitMs> ms). Check the screen capture of the device, or increase Service:DeviceLiveness:StaleFrameWaitMs.` to the two `stale_frame:` texts, in place of the final period (contract section 4; the hint is for Constitution Principle III). The `capture_transparent:` texts do not change. With `FrameWaitMs` 0 the text is the same as today. Add unit tests for the four texts (before not-before with and without wait, by age with and without wait, no frame `none`) in `tests/unit/Sessions/FrameReadScopeStaleMessageTests.cs`.

**Checkpoint**: The option and the scope compile, and their unit tests pass. T002 still fails.

---

## Phase 3: User Story 1 - A condition gets a new frame and does not fail at once (Priority: P1) MVP

**Goal**: A screen leaf requests a new capture, waits up to the stale-frame wait limit, and evaluates the new frame.

**Independent Test**: T002 and the tests of this phase pass. A leaf with a frame from before the end of the previous step and a new frame after 7 s gives its normal result.

### Tests for User Story 1 (write first, make sure they fail)

- [X] T006 [P] [US1] Add tests to `tests/unit/Sequences/StaleFrameWaitTests.cs` for `WaitForFreshFrameAsync`: (a) the request delegate is called exactly one time for each wait, at the first refused poll; a frame before `NotBefore` and a new frame after 9 s (SC-001) gives true with the defaults; (b) with no frame and a request delegate that returns true, the wait continues and returns true when a frame comes after 3 s; (c) with no frame and a request delegate that returns false (no loop), the wait returns true at once, as today; (d) the wait uses `CheckStartedAt` as its start, so a second call in the same check has only the rest of the limit; (e) `FrameWaitMs` is approximately the waited time, and `FrameWaitLimitMs` is 10000 with the defaults; (f) an admissible frame at the first poll gives `FrameWaitMs` 0 and calls no request.
- [X] T007 [P] [US1] Add capture loop tests in `tests/unit/Emulator/CaptureRequestTests.cs` with a fake `IAdbScreenCaptureProvider` (follow the existing capture loop tests in `tests/unit/` for the setup): with an interval of 5000 ms, after the first capture, `BackgroundScreenCaptureService.RequestCapture(sessionId)` returns true and the next capture starts within 100 ms (SC-005); a request during a capture in progress does not start a second capture at the same time (count the concurrent calls of the fake provider); a request to a paused loop (feature 229) starts it again; a request for an unknown session returns false.
- [X] T008 [P] [US1] Add evaluator tests in `tests/unit/Sequences/StaleFrameConditionEvaluatorTests.cs`: an `imageVisible` leaf with a frame scope whose wait delegate returns true after a simulated wait, evaluates the image and gives its normal result with no exception; a leaf whose first read is unusable (the image evaluator records a stale `LastRead`) and whose scope has time left, waits again and reads again, and gives the result of the second read; a leaf whose first poll is admissible (no wait) but whose read is then unusable also waits and reads again (the limit comes from `BeginCheck`); the same cases for an `ocrText` leaf with a fake `OcrTextEvaluationScope` reader; an `imageIds` list (feature 180) waits only on the first check when the new frame is admissible for the next checks; an `all` composite of two `imageVisible` leaves waits only on the first leaf, and the second leaf has no wait fields; an If condition (feature 224) with an `imageVisible` leaf on a stale frame and a new frame after 3 s gives its normal branch, not an error (FR-002).

### Implementation for User Story 1

- [X] T009 [US1] Add the capture request to `src/GameBot.Emulator/Session/BackgroundScreenCaptureService.cs`: in `SessionCaptureLoop`, a `SemaphoreSlim _captureNow = new(0, 1)`; `RequestCapture()` calls `Touch()`, then releases `_captureNow` when `CurrentCount == 0` (catch `SemaphoreFullException` and `ObjectDisposedException` as `Wake()` does); in `RunLoopAsync` replace `await Task.Delay(delay, ct)` with `await _captureNow.WaitAsync(delay, ct)`; when the delay is 0 and the signal is set, consume it with `_captureNow.Wait(0)` so an old request does not skip a later delay; dispose `_captureNow` in `Dispose()`. Add `public bool RequestCapture(string sessionId)` to `BackgroundScreenCaptureService` (false for an empty id or no loop). Do not change `_gate.TryBegin`, so feature 121 stays true. XML comments in STE.
- [X] T010 [US1] Change `PushFrameReadScope` in `src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs`: pass `requestCapture: () => captureService.RequestCapture(resolved)` and `staleFrameWaitMs: options.StaleFrameWaitMs` to the `FrameReadScope` constructor.
- [X] T011 [US1] Change `WaitForFreshFrameAsync` in `src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs` (contract section 2): the start is `scope.CheckStartedAt ?? now`; the limit is `scope.FrameWaitLimitMs` (when `CheckStartedAt` is null, use `scope.WaitLimitMs(false)`), and when a poll sees a transparent newest capture the wait sets `scope.FrameWaitLimitMs` to `scope.WaitLimitMs(true)`; at the first refused poll of this wait (stale frame, frame before `NotBefore`, or no frame) call `scope.RequestCapture()` one time; with no frame, return true at once only when `RequestCapture()` returned false and no transparent capture is newer (today's behavior for a session with no loop); add the time between two refused polls to the wait sum with `scope.AddFrameWait`; keep the transparent logic of feature 232 (`AddTransparentWait`, `TransparentBlocked`) as it is. Keep the existing `transparentState` test seam. Update the XML comment.
- [X] T012 [US1] Change `CheckImageAsync` in `src/GameBot.Domain/Services/SequenceStepConditionEvaluator.cs` (research R-004): call `frameScope.BeginCheck()` at the start; run a loop of wait (`EnsureFreshAsync`), read, and check; when `IsFrameUnusable` is true and `frameScope.WaitTimeLeft()` is true, go to the next iteration; when no time is left, add the operand entry and throw `StaleFrameFailure` as today. A wait that returns false throws as today. Keep one `ImageDetectionPassScope` for each read. A frame that the gate refused is never used for a result (FR-001).
- [X] T013 [US1] Change `EvaluateOcrTextAsync` in `src/GameBot.Domain/Services/SequenceStepConditionEvaluator.cs` the same way as T012: `BeginCheck()`, a wait-read loop with `WaitTimeLeft()`, and `StaleOcrFailure` only when no time is left.
- [X] T014 [US1] Run T002, T006, T007, and T008, and make sure that they pass. Run the existing tests `WaitForFreshFrameNotBeforeTests`, `WaitForFreshFrameTransparentTests`, and the condition evaluator tests, and fix each failure. An existing test that expects a failure after `MaxAgeMs` must set `staleFrameWaitMs` 0 or use the new limit; do not weaken a test that checks that a stale frame is never used. Run the existing wait-step tests (`WaitForImage`) and trigger tests, and make sure that they pass with no change to them (FR-011). Run the existing If, Break, while-loop, and repeatUntil condition tests, and fix each failure (FR-002).

**Checkpoint**: User Story 1 works on its own.

---

## Phase 4: User Story 2 - A step still fails when no new frame comes (Priority: P1)

**Goal**: The gate rule stays. With no new frame, the leaf fails with `stale_frame` after the wait limit.

**Independent Test**: The tests of this phase pass.

### Tests for User Story 2

- [X] T015 [P] [US2] Add tests to `tests/unit/Sequences/StaleFrameWaitTests.cs`: (a) no new frame, defaults: `WaitForFreshFrameAsync` returns false when the fake clock reaches 10000 ms and not before; (b) `staleFrameWaitMs` 0: returns false at `MaxAgeMs`, as today; (c) a transparent newest capture with `TransparentWaitMs` 20000: the limit is 20000 and the result keeps `TransparentBlocked = true`; with `TransparentWaitMs` 0: the result is false at once, as in feature 232; (d) a cancel of the token during the wait gives `OperationCanceledException` and not false (FR-010); (e) a stale repeat frame (feature 197) with the same capture time stays refused for the full limit.
- [X] T016 [P] [US2] Add evaluator tests to `tests/unit/Sequences/StaleFrameConditionEvaluatorTests.cs`: a negated `imageVisible` leaf on a frame from before `NotBefore` with no new frame throws `ConditionEvaluationException` with `Kind == StaleFrame` and never gives true; the message starts with `stale_frame:` and ends with `; no new frame in <w> ms (limit 10000 ms). Check the screen capture of the device, or increase Service:DeviceLiveness:StaleFrameWaitMs.`; an `ocrText` leaf gives the same kind and an OCR record with reason `stale_frame`.

### Implementation for User Story 2

- [X] T017 [US2] Make T015 and T016 pass with the code of T009 to T013. Fix the code, not the tests. Make sure that `FrameReadScope.Admit`, `IsBeforeNotBefore`, and `FrameFreshness.Describe` have no change in the diff (FR-001).

**Checkpoint**: User Stories 1 and 2 work.

---

## Phase 5: User Story 3 - The trace shows the wait (Priority: P2)

**Goal**: The operand result and the log line show the wait and the limit.

**Independent Test**: The tests of this phase pass, and the execution log of a run shows `frameWaitMs` and `frameWaitLimitMs`.

### Tests for User Story 3

- [X] T018 [P] [US3] Add tests to `tests/unit/Sequences/StaleFrameConditionEvaluatorTests.cs` with a `ConditionOperandTraceScope`: a leaf that waited has `frameWaitMs` (above 0) and `frameWaitLimitMs` (10000) in its operand result, and the `captureId` and `frameAgeMs` of the new frame; a leaf that failed has both keys and the `failureReason` of contract section 4; a leaf that did not wait has neither key; the same for an `ocrText` leaf; `ImageVisibleLogLine` gives `waitMs=<w>` only when the check waited.
- [X] T019 [P] [US3] Add an integration test in `tests/integration/ExecutionLogs/ExecutionLogStaleFrameWaitTests.cs` (follow `tests/integration/ExecutionLogs/ExecutionLogTransparentCaptureTests.cs` for the setup): a stored condition trace with an operand result that has `frameWaitMs` and `frameWaitLimitMs` comes back from the execution log endpoint with both keys and their values.

### Implementation for User Story 3

- [X] T020 [US3] Add the parameters `long? frameWaitMs` and `long? frameWaitLimitMs` to `ConditionOperandEntries.AddImage` and `AddOcr` in `src/GameBot.Domain/Services/ConditionOperandTraceScope.cs`. Write the keys `frameWaitMs` and `frameWaitLimitMs` only when `frameWaitMs > 0`. Pass `frameScope.FrameWaitMs` and `frameScope.FrameWaitLimitMs` from all calls in `src/GameBot.Domain/Services/SequenceStepConditionEvaluator.cs` (null when there is no frame scope).
- [X] T021 [US3] Change `ImageVisibleLogLine` in `src/GameBot.Domain/Services/SequenceStepConditionEvaluator.cs` to take an optional `long waitMs = 0`, and add ` waitMs=<w>` after `ageMs=<n>` when `waitMs > 0` (contract section 5). Pass `frameScope.FrameWaitMs` from `CheckImageAsync`.
- [X] T022 [US3] Check that `ExecutionLogService.TryGetConditionTrace` in `src/GameBot.Service/Services/ExecutionLog/ExecutionLogService.cs` keeps all keys of an operand result. If it copies a fixed list of keys, add `frameWaitMs` and `frameWaitLimitMs`.

**Checkpoint**: All three user stories work on their own.

---

## Phase 6: Polish and Cross-Cutting Concerns

- [X] T023 [P] Update the Swagger text: describe `StaleFrameWaitMs` in `src/GameBot.Service/Swagger/DeviceLivenessSchemaFilter.cs` (next to the existing text that names "it waits for a fresh frame, or it fails with stale_frame", line 93: the wait is now `max(that limit, StaleFrameWaitMs)` and it requests a new capture); add `frameWaitMs` and `frameWaitLimitMs` to the operand result example in `src/GameBot.Service/Swagger/SwaggerConfig.cs` next to `frameAgeMs` (line 2780) if that example is an operand result.
- [X] T024 [P] Update `docs/architecture.md`: in the device liveness configuration list (line 1304), add `StaleFrameWaitMs` 10000 (range 0 to 60000); in the "Frame freshness" section, describe the capture request, the wait limit `max(effective limit, StaleFrameWaitMs)`, one budget for each check, the second read, and the wait with no frame; in the condition trace text (line 1397 to 1400), add `frameWaitMs` and `frameWaitLimitMs` and the `waitMs=` field of the log line. Refresh the "Last reviewed" date. Write all new text in STE.
- [X] T025 [P] Add `StaleFrameWaitMs` with the value 10000 to the `Service:DeviceLiveness` section of the configuration files that list `TransparentWaitMs` (search `src/GameBot.Service/appsettings*.json` and `installer/` for `TransparentWaitMs`). If no configuration file lists it, do nothing.
- [X] T026 [P] Add the row `| 234 | When the frame is stale, get a new capture (B-053) | Implemented |` to `specs/STATUS.md`. Feature 234 changes the frame gate wait of features 197, 223, and 232 (Constitution Principle V). In `specs/STATUS.md` and in the `**Status**:` line of each spec, set: 197 → `Implemented (iterated by 223, 232, 234)` (`specs/197-fix-stale-capture-frame/spec.md`); 223 → `Implemented (iterated by 224, 234)` (`specs/223-fix-stale-condition-frame/spec.md`); 232 → `Implemented (iterated by 234)` (`specs/232-transparent-capture-retry/spec.md`). Set the `**Status**:` line of `specs/234-stale-frame-recapture/spec.md` to `Implemented`.
- [X] T027 [P] Add an entry to `CHANGELOG.md` in STE: a condition leaf that gets a stale frame now requests a new capture and waits up to `StaleFrameWaitMs` (default 10 s) before it fails with `stale_frame`; the trace shows `frameWaitMs` and `frameWaitLimitMs`; closes #465. The version line comes in phase 2, step 10 of the pipeline.
- [X] T028 Build the solution with `dotnet build "<repository root>\GameBot.sln" -c Debug` (the root of the current checkout or worktree) and fix all errors and analyzer warnings (CA rules, no underscores in method names).
- [X] T029 Run all unit, integration, and contract tests (`dotnet test` for each project in `tests/`). Fix each failure, also in old code. Run the quickstart filters of `specs/234-stale-frame-recapture/quickstart.md`. Collect the coverage of the touched files (`dotnet test --collect:"XPlat Code Coverage"`) and make sure that it is at least 80% for lines and 70% for branches (Constitution Principle II). Add tests where it is lower.
- [X] T030 Measure the CI test shards with `scripts/ci/measure-shards.ps1`. If a shard is more than 20% above the average of its project, split it as described in `docs/ci-time.md` ("Shard balance rule"). Add the new test classes to a shard if the shard files list classes by name. Result (unit, Release): unit-1 108.1 s, unit-2 103.1 s, unit-3 99.4 s; average 103.5 s, limit 124.2 s. No shard is above the limit. No split is necessary.
- [X] T031 Write the perf note for the PR: the time from `RequestCapture` to the start of the next capture from T007, and the statement that a check with an admissible frame at the first poll does no new work.

---

## Dependencies and Execution Order

### Phase Dependencies

- Phase 1 (Setup): no dependency.
- Phase 2 (Foundational): after Phase 1. Blocks all stories.
- Phase 3 (US1): after Phase 2. MVP.
- Phase 4 (US2): after Phase 3 (it uses the same code; it adds the failure tests).
- Phase 5 (US3): after Phase 2. T020 and T021 change the same file as T012 and T013, so do them after Phase 3.
- Phase 6 (Polish): after all stories.

### Within Each User Story

- Tests first. Make sure that they fail before the implementation.
- T009 (capture loop) and T010/T011 (service) before T014.
- T012 and T013 change the same file: do them one after the other.

### Parallel Opportunities

- T003 can run in parallel with T002.
- T006, T007, and T008 can run in parallel (different files).
- T015 and T016 can run in parallel.
- T018 and T019 can run in parallel.
- T023 to T027 can run in parallel.

---

## Parallel Example: User Story 1

```text
Task: "T006 [US1] WaitForFreshFrameAsync tests in tests/unit/Sequences/StaleFrameWaitTests.cs"
Task: "T007 [US1] capture request tests in tests/unit/Emulator/CaptureRequestTests.cs"
Task: "T008 [US1] evaluator tests in tests/unit/Sequences/StaleFrameConditionEvaluatorTests.cs"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Phase 1 and Phase 2.
2. Phase 3 (US1): the leaf requests a capture, waits, and evaluates the new frame.
3. Stop and validate: T002 passes, and the existing frame gate tests pass.

### Incremental Delivery

1. US1: the bug of the issue is fixed.
2. US2: the failure path with no new frame is proven, and the gate rule has no change.
3. US3: the trace shows the wait.
4. Polish: documentation, configuration, changelog, build, tests, shards.
