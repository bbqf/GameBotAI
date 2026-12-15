---

description: "Task list for feature 232: discard a fully transparent emulator capture and capture again (B-052)"
---

# Tasks: Discard a fully transparent emulator capture and capture again (B-052)

**Input**: Design documents from `specs/232-transparent-capture-retry/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/transparent-capture.md, quickstart.md

**Tests**: The constitution (Principle II) requires a failing test that reproduces the bug before the fix, and tests for each changed contract. Thus this list has test tasks.

**Organization**: Tasks are grouped by user story. Each story can be tested on its own.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: The user story of the task (US1, US2, US3)

## Path Conventions

- Source: `src/GameBot.Domain/`, `src/GameBot.Emulator/`, `src/GameBot.Service/`
- Tests: `tests/unit/`, `tests/integration/`, `tests/contract/`

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Make the shared test data.

- [ ] T001 [P] Add the test helper `TransparentPngFactory` in `tests/unit/Helpers/TransparentPngFactory.cs` with the methods `Transparent(int width = 540, int height = 960)` (a `Format32bppArgb` PNG with all pixels `Color.Transparent`), `Opaque(Color color, int width = 540, int height = 960)`, `TransparentWithOnePixel(int x, int y)` (alpha 1 at one pixel), and `RgbNoAlpha(int width, int height)` (a `Format24bppRgb` PNG). Link the same file into `tests/integration/GameBot.IntegrationTests.csproj` and `tests/contract/GameBot.ContractTests.csproj` with `<Compile Include="..\unit\Helpers\TransparentPngFactory.cs" Link="Helpers\TransparentPngFactory.cs" />`, or copy it into `tests/integration/Helpers/` if a link is not possible.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: The detector, the state record, and the configuration value. All stories need them.

- [ ] T002 [P] Write unit tests in `tests/unit/Sessions/TransparentFrameDetectorTests.cs`: a transparent 540 x 960 frame gives true; a frame with one pixel of alpha 1 gives false; an opaque frame gives false; an RGB frame with no alpha gives false; a transparent 1 x 1 frame and a transparent 100 x 50 frame give true (the decision uses the pixels, not the size); `IsFullyTransparentPng` gives false for an empty array and for bytes that are not a PNG; a transparent 540 x 960 check completes in less than 5 ms (median of 20 runs after one warm-up run, FR-014).
- [ ] T003 [P] Create `src/GameBot.Domain/Sessions/TransparentFrameDetector.cs` as a `[SupportedOSPlatform("windows")]` static class with `IsFullyTransparent(Bitmap bitmap)` and `IsFullyTransparentPng(byte[]? png)` (research R-002, data-model). Use `Image.IsAlphaPixelFormat` first. Use `LockBits` with `ImageLockMode.ReadOnly` and `PixelFormat.Format32bppArgb`, read the alpha byte (offset 3 of each 4-byte pixel) row by row with `Stride`, and return false at the first alpha byte above 0. Always call `UnlockBits` in `finally`. Add XML comments in STE.
- [ ] T004 [P] Create `src/GameBot.Domain/Sessions/TransparentCaptureState.cs`: an immutable `sealed record TransparentCaptureState(long TotalCount, int CountSinceFrame, DateTimeOffset? FirstAt, DateTimeOffset? LastAt)` with `static Empty`, `WithTransparent(DateTimeOffset now)`, `WithNormal()`, and `IsNewerThan(CachedFrame? frame)` as in data-model.md. Add unit tests in `tests/unit/Sessions/TransparentCaptureStateTests.cs` for each transition and for `IsNewerThan`.
- [ ] T005 [P] Add `TransparentWaitMs` (default 10000), `MinTransparentWaitMs = 0`, and `MaxTransparentWaitMs = 60000` to `src/GameBot.Domain/Sessions/DeviceLivenessOptions.cs`. Clamp it in `Normalized()`. Add the cases (default, negative to 0, 70000 to 60000) to `tests/unit/Sessions/DeviceLivenessOptionsTests.cs`.

**Checkpoint**: The detector, the state, and the option build and pass their tests.

---

## Phase 3: User Story 1 - A sequence step does not read a transparent frame (Priority: P1) MVP

**Goal**: No reader of the capture loop gets a transparent frame. A condition or a detection waits for a normal frame up to `TransparentWaitMs` and then fails with `capture_transparent:`. A wait step continues to its own timeout.

**Independent Test**: With a fake capture provider that returns normal, transparent, and normal PNGs, a run with an `imageVisible` condition and a wait reports the real score of the normal frame and never a score of 0 from a transparent frame.

### Tests for User Story 1 (write first, make sure they fail)

- [ ] T006 [P] [US1] Write the reproduction test in `tests/unit/Emulator/BackgroundScreenCaptureTransparentTests.cs`: a fake `IAdbScreenCaptureProvider` returns an opaque PNG, then a transparent PNG. After the second capture, `GetCachedFrame` must still return the opaque frame with the same `FrameId` and `Timestamp`. (This test fails before T010.) Add tests: `GetTransparentState` gives `CountSinceFrame = 1` and `TotalCount = 1` after the transparent capture; a normal capture after it resets `CountSinceFrame` to 0 and keeps `TotalCount`; a first capture that is transparent gives `GetCachedFrame == null`; the tracker gets `RecordCapture(sessionId, changed: false)` for a transparent capture; the frame count does not increase; a transparent capture after a failed capture and then the same opaque bytes as before keep the stale repeat behaviour of feature 197 unchanged; `GetTransparentState` does not reset the idle time (feature 229); an idle pause clears `CountSinceFrame`, `FirstAt`, and `LastAt` and keeps `TotalCount`; a new loop (`StartCapture`) starts with `TransparentCaptureState.Empty`. Use the patterns of `tests/unit/Emulator/BackgroundScreenCaptureGateTests.cs`.
- [ ] T007 [P] [US1] Add tests to `tests/unit/Sessions/FrameReadScopeTests.cs`: `MarkStepEnded` stores `TotalCount` as the base; `TakeStepTransparency` gives the count since the base and the wait sum and then resets the wait sum; `TransparentCountSinceStepEnd` gives the count with no reset; `StaleMessage` gives the two `capture_transparent:` texts of contract section 3 when `TransparentBlocked` is true, and the existing `stale_frame:` text when it is false; a scope with no transparent state function gives a count of 0.
- [ ] T008 [P] [US1] Add tests in `tests/unit/Sequences/WaitForFreshFrameTransparentTests.cs` for `SequenceExecutionService.WaitForFreshFrameAsync` with a fake `TimeProvider` (patterns of `tests/unit/Sequences/WaitForFreshFrameNotBeforeTests.cs`): (a) an admissible frame and a newer transparent capture give true at once (clarification 1); (b) a frame from before the not-before time and transparent captures for 3 s, then a new normal frame, give true after approximately 3 s, and the scope wait sum is approximately 3000 ms; (c) transparent captures for longer than `TransparentWaitMs` give false and `TransparentBlocked = true`; (d) no frame and no transparent capture gives true at once (no change); (e) no frame and transparent captures give a wait; (f) `TransparentWaitMs = 0` gives false at once with `TransparentBlocked = true` when the newest capture is transparent and no admissible frame exists.
- [ ] T009 [P] [US1] Add tests in `tests/unit/Sequences/ImageVisibleTransparentFrameTests.cs` (patterns of `tests/unit/Sequences/ImageVisibleStaleFrameTests.cs`): an `imageVisible` leaf after a transparent period gives the real score of the next normal frame; an `imageVisible` leaf in a transparent period longer than the limit throws the `StaleFrame` failure with a message that starts with `capture_transparent:`, and the operand entry has no score of 0; a negated leaf is never true in a transparent period; an `ocrText` leaf in a transparent period longer than the limit throws the `StaleFrame` failure with a message that starts with `capture_transparent:`.

### Implementation for User Story 1

- [ ] T010 [US1] In `src/GameBot.Emulator/Session/BackgroundScreenCaptureService.cs` (`SessionCaptureLoop.RunLoopAsync`), after the `Bitmap` decode, call `TransparentFrameDetector.IsFullyTransparent(bitmap)`. For a transparent capture: dispose the bitmap, do not change `_currentFrame`, do not change `_lastCaptureFailed`, do not increment `_frameCount`, call `_tracker?.RecordCapture(_sessionId, changed: false)`, and set the state with `Volatile.Write(ref _transparentState, state.WithTransparent(now))`. For a normal capture (new frame or stale repeat), set the state with `WithNormal()`. In `PauseUntilNeededAsync`, set the state with `WithNormal()` (the pause removes the frame). A new `SessionCaptureLoop` starts with `TransparentCaptureState.Empty`. Keep `_gate.Completed` for a transparent capture (research R-004). Add the property `TransparentState` to `SessionCaptureLoop`, and add `public TransparentCaptureState? GetTransparentState(string sessionId)` to `BackgroundScreenCaptureService` (it must not call `Touch()`). Add XML comments in STE.
- [ ] T011 [US1] Add the `LoggerMessage` methods `TransparentCaptureStarted` (event 5009, Warning) and `TransparentCaptureEnded` (event 5010, Information) to `BackgroundCaptureLog` in `src/GameBot.Emulator/Session/BackgroundScreenCaptureService.cs` with the texts of contract section 5. Call 5009 on the first transparent capture of a period (`CountSinceFrame` was 0) and 5010 on the first normal capture after a period, with the count and `now - FirstAt` in ms. Add log assertions to `tests/unit/Emulator/BackgroundScreenCaptureTransparentTests.cs`.
- [ ] T012 [US1] Extend `src/GameBot.Domain/Sessions/FrameReadScope.cs` as in data-model.md and research R-005: constructor parameters `Func<TransparentCaptureState?>? transparentState = null` and `int transparentWaitMs = 0`; properties `TransparentWaitMs`, `TransparentBlocked`, `TransparentCountSinceStepEnd`; methods `CurrentTransparentState()`, `AddTransparentWait(long ms)`, `TakeStepTransparency()`; `MarkStepEnded()` stores the base `TotalCount`; `StaleMessage()` gives the `capture_transparent:` texts of contract section 3 when `TransparentBlocked` is true (use `max(MaxAgeMs, TransparentWaitMs)` as the limit). Keep all existing behaviour when no transparent state function is given.
- [ ] T013 [US1] In `src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs`, change `PushFrameReadScope` to give the scope `() => captureService.GetTransparentState(resolved)` and `options.TransparentWaitMs`. Change `WaitForFreshFrameAsync` as in research R-005: reset `TransparentBlocked` at the start; return true for an admissible frame; when the frame is null or not admissible and `state.IsNewerThan(frame)` is true, continue up to `max(scope.MaxAgeMs, scope.TransparentWaitMs)` from the start, add the time of each delay to `scope.AddTransparentWait`, and at the end set `TransparentBlocked = true` and return false; when the frame is null and no transparent capture exists, return true (no change). Add the test seam as a new optional last parameter `Func<GameBot.Domain.Sessions.TransparentCaptureState?>? transparentState = null` of `WaitForFreshFrameAsync`. When it is null, use the function of the scope. The existing tests then compile with no change.
- [ ] T014 [US1] In `src/GameBot.Domain/Services/SequenceStepConditionEvaluator.cs`, make sure that `CheckImageAsync` and `EvaluateOcrTextAsync` use `frameScope.StaleMessage()` for the failure (they do now), so the `capture_transparent:` text reaches the operand entry and the condition trace. Make sure that `IsFrameUnusable` gives true for a pass with `FrameAvailable = false` in a transparent period, so the leaf reports no score. Change code only if T009 fails after T012 and T013.
- [ ] T015 [US1] In `src/GameBot.Domain/Services/SequenceRunner.cs`, add the constant `CaptureTransparentReason = "capture_transparent"` next to `StaleFrameReason`. At each timeout of a `WaitForImage` step (present and absent paths), set `detail.StaleReason` to `CaptureTransparentReason` when the last pass had no usable frame (`FrameAvailable = false` or a stale frame) and `FrameReadScope.Current?.TransparentCountSinceStepEnd > 0`. Otherwise keep `StaleReasonOf(...)`. Do not change the deadline of the wait (clarification 2).
- [ ] T016 [US1] Add integration tests in `tests/integration/Sequences/WaitForImageTransparentRunTests.cs` (patterns of `tests/integration/Sequences/WaitForImageStaleFrameRunTests.cs`): a wait with a transparent period of 2 s in its timeout detects the image; a wait whose timeout ends in a transparent period gives `staleReason = capture_transparent`; a wait "until absent" does not count transparent captures as absent captures.

**Checkpoint**: User Story 1 works on its own. No step reads a transparent frame, and no step reports a score of 0 from a transparent frame.

---

## Phase 4: User Story 2 - The run log shows the transparent captures (Priority: P2)

**Goal**: Each step record shows `captureEvent = capture_transparent`, `transparentCaptureCount`, and `transparentWaitMs` when transparent captures occurred.

**Independent Test**: A run with a fake capture provider that gives transparent frames writes the three attributes into the execution log step record, and a run with no transparent capture writes none of them.

### Tests for User Story 2

- [ ] T017 [P] [US2] Add unit tests in `tests/unit/Sequences/StepResultTransparentCaptureTests.cs`: `SequenceExecutionResult.AddStep` with an ambient `FrameReadScope` whose transparent count increased by 3 and whose wait sum is 1500 ms gives a `StepResult` with `TransparentCaptureCount = 3` and `TransparentWaitMs = 1500`; the next step with no new transparent capture gives null for both; `AddConditionTrace` also takes the data of its step.
- [ ] T018 [P] [US2] Add integration tests in `tests/integration/ExecutionLogs/ExecutionLogTransparentCaptureTests.cs`: after a run with transparent captures, `GET` of the execution log detail gives a step item with `captureEvent = "capture_transparent"`, `transparentCaptureCount`, and `transparentWaitMs`; a failed condition step has a message that starts with `capture_transparent:`, and its condition trace operand entry has the `captureId` and `frameAgeMs` of the last normal frame when one exists; a wait step that timed out in a transparent period has `staleReason = "capture_transparent"` and the `captureId` and `frameAgeMs` of the last normal frame that a pass read; a run with no transparent capture has no such attributes (contract section 4).

### Implementation for User Story 2

- [ ] T019 [US2] In `src/GameBot.Domain/Services/SequenceRunner.cs`, add `TransparentCaptureCount` (`int?`) and `TransparentWaitMs` (`long?`) to `StepResult`. In `SequenceExecutionResult.Record(StepResult step)`, call `FrameReadScope.Current?.TakeStepTransparency()` before `MarkStepEnded()`, and set the two fields (with a `with` copy or a settable property) only when the count is above 0. In `AddConditionTrace`, take the data in the same way and keep it on `ConditionStepTraceResult` with the same two fields.
- [ ] T020 [US2] In `src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs` (`BuildStepDetailItemsAsync`), add the attributes `captureEvent` (`"capture_transparent"` when the count is set, else null), `transparentCaptureCount`, and `transparentWaitMs` to the step detail item and to the condition trace detail item.
- [ ] T021 [US2] Read the new attributes in `src/GameBot.Service/Services/ExecutionLog/ExecutionLogService.cs` (next to `TryGetLong(attributes, "frameAgeMs")`), add the fields `CaptureEvent`, `TransparentCaptureCount`, and `TransparentWaitMs` with `JsonIgnore(WhenWritingNull)` to the step DTOs in `src/GameBot.Service/Models/ExecutionLogs.cs` (including `ExecutionLogWaitForImageDetailAttributesDto`), read `src/GameBot.Domain/Logging/ExecutionLogModels.cs` and add the three fields to the record that carries `StalePassCount` and `StaleReason` (the step attributes pass through that record to the endpoint), and map them in `src/GameBot.Service/Endpoints/ExecutionLogsEndpoints.cs` (both places that map `StaleReason`).

**Checkpoint**: User Stories 1 and 2 work. The execution log shows each transparent period of a step.

---

## Phase 5: User Story 3 - The screenshot endpoint does not return a transparent frame (Priority: P3)

**Goal**: `GET /api/emulator/screenshot` and `GET /api/sessions/{id}/snapshot` never return a transparent frame. The screenshot endpoint has the header `X-Capture-Transparent`. With no normal frame in `TransparentWaitMs`, both return 503 `capture_transparent`.

**Independent Test**: With a fake capture source, the endpoint returns the normal frame with `X-Capture-Transparent: true` after a transparent capture, and 503 `capture_transparent` when only transparent captures come.

### Tests for User Story 3

- [ ] T022 [P] [US3] Add integration tests in `tests/integration/EmulatorScreenshotTransparentTests.cs` (patterns of `tests/integration/EmulatorScreenshotCaptureTests.cs`): newest capture transparent after a normal one gives 200, the normal frame bytes, and `X-Capture-Transparent: true`; a normal newest capture gives `X-Capture-Transparent: false`; no normal frame and only transparent captures give 503 with `error = "capture_transparent"` and a hint after `TransparentWaitMs` (set it to a small value in the test configuration); the direct path (no loop) with a fake direct capture that gives a transparent PNG and then a normal PNG returns the normal PNG.
- [ ] T023 [P] [US3] Add integration tests in `tests/integration/SnapshotTransparentTests.cs` (patterns of `tests/integration/SnapshotTests.cs`): `GET /api/sessions/{id}/snapshot` with a transparent capture and then a normal capture returns the normal capture and `X-Capture-Transparent: false`; only transparent captures give 503 with `error.code = "capture_transparent"`, and the failure is logged with `ScreenshotFailed(..., "capture_transparent")`.
- [ ] T024 [P] [US3] Add contract tests in `tests/contract/EmulatorScreenshotTransparentContractTests.cs`: the header `X-Capture-Transparent` is present with `true` or `false` on each 200 response of the screenshot endpoint, it is in `Access-Control-Expose-Headers`, and the 503 body has the form of contract section 1.2.

### Implementation for User Story 3

- [ ] T025 [US3] In `src/GameBot.Service/Services/Liveness/CaptureHeaders.cs`, add the constant `Transparent = "X-Capture-Transparent"`, add it to `ExposedHeaders`, and add `ApplyTransparent(HttpResponse response, bool transparent)`. Make sure that the CORS setup in `src/GameBot.Service/GameBotServiceSetup.cs` uses `ExposedHeaders`.
- [ ] T026 [US3] Create `src/GameBot.Service/Services/Liveness/TransparentCaptureRetry.cs` (research R-009): `static async Task<TransparentCaptureResult> CaptureAsync(Func<CancellationToken, Task<byte[]>> capture, int transparentWaitMs, int intervalMs, int captureTimeoutMs, TimeProvider clock, CancellationToken ct)`. Each attempt has its own `captureTimeoutMs` limit. A transparent PNG (`TransparentFrameDetector.IsFullyTransparentPng`) waits `max(50, intervalMs)` and captures again until `transparentWaitMs` ends. The result has the PNG (or null), the count of transparent attempts, and a flag `AllTransparent`. Add unit tests in `tests/unit/Liveness/TransparentCaptureRetryTests.cs` with a fake clock.
- [ ] T027 [US3] In `src/GameBot.Service/Endpoints/EmulatorImageEndpoints.cs`: on the cached path, apply `X-Capture-Transparent` from `captureService.GetTransparentState(session.Id)?.IsNewerThan(frame) == true`; when no cached frame exists and `CountSinceFrame > 0`, read `GetCachedFrame` again at each capture interval up to `TransparentWaitMs`, and return 503 `{ error = "capture_transparent", hint = ... }` (contract section 1.2) when no frame comes; in `DirectScreenshotAsync`, use `TransparentCaptureRetry.CaptureAsync`, return 503 `capture_transparent` when all attempts are transparent, and apply `X-Capture-Transparent: false` on success. Keep the 504 `capture_timeout` behaviour for a single attempt that times out.
- [ ] T028 [US3] In `src/GameBot.Service/Endpoints/SessionsEndpoints.cs` (`{id}/snapshot`), use `TransparentCaptureRetry.CaptureAsync`, return 503 with `error.code = "capture_transparent"` (contract section 2) and log `MonitoringLog.ScreenshotFailed(monitoringLogger, id, "capture_transparent")` when all attempts are transparent, and apply `X-Capture-Transparent: false` on success.

**Checkpoint**: All three user stories work on their own.

---

## Phase 6: Polish and Cross-Cutting Concerns

- [ ] T029 [P] Update the Swagger text in `src/GameBot.Service/Swagger/SwaggerConfig.cs`: add the response header `X-Capture-Transparent` and the 503 `capture_transparent` answer to the screenshot endpoint (next to the `X-Capture-Id` header at the `ok.Headers` block) and to the snapshot endpoint; add `captureEvent`, `transparentCaptureCount`, and `transparentWaitMs` to the step attribute example next to `frameAgeMs`. Describe `TransparentWaitMs` in `src/GameBot.Service/Swagger/DeviceLivenessSchemaFilter.cs` if that filter lists the options.
- [ ] T030 [P] Update `docs/architecture.md`: the capture loop discards a fully transparent capture (detector, state, log events 5009 and 5010, liveness effect); the frame gate waits up to `TransparentWaitMs` and fails with `capture_transparent:`; the screenshot and snapshot endpoints (header `X-Capture-Transparent`, 503 `capture_transparent`); the configuration value `Service:DeviceLiveness:TransparentWaitMs`; the step attributes `captureEvent`, `transparentCaptureCount`, and `transparentWaitMs`. Refresh the "Last reviewed" date. Write all new text in STE.
- [ ] T031 [P] Add the row `| 232 | Discard a fully transparent emulator capture and capture again (B-052) | Implemented |` to `specs/STATUS.md`. Change the row of feature 197 to `Implemented (iterated by 223, 232)`. Set the `**Status**:` line of `specs/232-transparent-capture-retry/spec.md` to `Implemented`, and the `**Status**:` line of `specs/197-*/spec.md` to `Implemented (iterated by 223, 232)` if it has the same form as the STATUS row.
- [ ] T032 [P] Add an entry to `CHANGELOG.md` in STE: a fully transparent emulator capture is no longer a frame; steps wait for a normal frame and fail with `capture_transparent` after the limit; the run log and the screenshot endpoint show transparent captures; closes #462. The version line comes in phase 2, step 10 of the pipeline.
- [ ] T033 Build the solution with `dotnet build "C:\src\GameBot\GameBot.sln" -c Debug` and fix all errors and analyzer warnings (CA rules, no underscores in method names).
- [ ] T034 Run all unit, integration, and contract tests (`dotnet test` for each project in `tests/`). Fix each failure, also in old code. Run the quickstart filters of `specs/232-transparent-capture-retry/quickstart.md`. Make sure that the existing image match, wait, and condition tests pass with no change to their expected scores (FR-013). Collect the coverage of the touched files (`dotnet test --collect:"XPlat Code Coverage"`) and make sure that it is at least 80% for lines and 70% for branches (Constitution Principle II). Add tests where it is lower.
- [ ] T035 Measure the CI test shards with `scripts/ci/measure-shards.ps1`. If a shard is more than 20% above the average of its project, split it as described in `docs/ci-time.md` ("Shard balance rule"). Add the new test classes to a shard if the shard files list classes by name.
- [ ] T036 Write the perf note for the PR: the median time of the transparent check on a 540 x 960 frame from T002, and the statement that a normal frame exits at the first pixel.

---

## Dependencies and Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: No dependencies.
- **Foundational (Phase 2)**: Depends on Phase 1. Blocks all user stories.
- **User Story 1 (Phase 3)**: Depends on Phase 2. It is the MVP.
- **User Story 2 (Phase 4)**: Depends on T012 and T013 of User Story 1 (the scope counts the transparent captures and the wait time).
- **User Story 3 (Phase 5)**: Depends on Phase 2 and on T010 (`GetTransparentState`). It does not depend on User Story 2.
- **Polish (Phase 6)**: Depends on all user stories.

### Within Each User Story

- Write the tests first and make sure that they fail.
- Then the loop (T010, T011), then the scope (T012), then the service gate (T013), then the step paths (T014, T015).
- T019 before T020 before T021.
- T025 and T026 before T027 and T028.

### Parallel Opportunities

- T002, T003, T004, T005 can run in parallel (different files).
- T006, T007, T008, T009 can run in parallel.
- T017 and T018 can run in parallel.
- T022, T023, T024 can run in parallel.
- T029, T030, T031, T032 can run in parallel.

---

## Parallel Example: User Story 1

```text
Task: "T006 [US1] Reproduction test in tests/unit/Emulator/BackgroundScreenCaptureTransparentTests.cs"
Task: "T007 [US1] FrameReadScope tests in tests/unit/Sessions/FrameReadScopeTests.cs"
Task: "T008 [US1] WaitForFreshFrameAsync tests in tests/unit/Sequences/WaitForFreshFrameTransparentTests.cs"
Task: "T009 [US1] imageVisible tests in tests/unit/Sequences/ImageVisibleTransparentFrameTests.cs"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Complete Phase 1 and Phase 2.
2. Complete Phase 3 (User Story 1).
3. Stop and validate: the reproduction test T006 passes, and no step reports a score of 0 from a transparent frame.

### Incremental Delivery

1. Setup and Foundational.
2. User Story 1: the run does not fail on a transparent period (MVP).
3. User Story 2: the run log shows the period.
4. User Story 3: the endpoints do not return a transparent frame.
5. Polish: documentation, status, changelog, build, tests, shards.

All stories go into one PR, because the issue #462 asks for all four acceptance criteria.
