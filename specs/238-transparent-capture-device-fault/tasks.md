# Tasks: Make a long transparent capture a device fault that starts the queue recovery

**Input**: Design documents from `specs/238-transparent-capture-device-fault/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/transparent-device-fault.md, quickstart.md

**Tests**: Constitution Principle II asks for tests first. Write each test first and make sure that it fails before the fix.

**Paths**: All paths are relative to the repository root. Build: `dotnet build GameBot.sln -c Debug`. Unit tests: `dotnet test tests/unit/GameBot.UnitTests.csproj`. Contract tests: `dotnet test tests/contract/GameBot.ContractTests.csproj`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: The user story of the task (US1, US2)

---

## Phase 1: Setup

- [ ] T001 Build the solution and run the current liveness and transparent tests to get a green baseline: `dotnet build GameBot.sln -c Debug`; `dotnet test tests/unit/GameBot.UnitTests.csproj --filter "FullyQualifiedName~DeviceLiveness|FullyQualifiedName~FrameReadScope|FullyQualifiedName~QueueLiveness|FullyQualifiedName~Transparent"`.

---

## Phase 2: Foundational (blocks US1 and US2)

**Purpose**: The new reason, option, sample fields, and tracker members (plan D1 to D3). Both stories need them.

### Tests (write first, make sure they fail)

- [ ] T002 [P] In `tests/unit/Sessions/DeviceLivenessTrackerTests.cs` add tests with a `FakeTimeProvider`: (a) `RecordTransparentFault` on a running loop sets `Sample(...).TransparentFaultAt` to now, `LongestNormalRunMs` to 0, `NormalRunStartAt` to null; (b) after the fault, a normal capture at t1 and t2 gives `NormalRunStartAt = t1`; a transparent capture at t3 then gives `NormalRunStartAt = null` and `LongestNormalRunMs = t2 - t1`; (c) a second fault resets `LongestNormalRunMs` to 0 (FR-013); (d) `LoopStarted` clears all three fields; (e) `RecordTransparentCapture` sets `LastCaptureAt` and does not set `LastChangeAt`; (f) both new calls do nothing for an unknown session, and `RecordTransparentCapture` does nothing for a stopped loop.
- [ ] T003 [P] In `tests/unit/**/DeviceLivenessOptionsTests.cs` (the current file; find it with `Get-ChildItem tests/unit -Recurse -Filter DeviceLivenessOptionsTests.cs`) add: default `TransparentClearMs` is 60000; `Normalized()` sets -1 to 0 and 700000 to 600000.
- [ ] T004 [P] In `tests/unit/Queues/QueueLivenessGateTests.cs` add `TransparentFaultHoldsTheFiring`: the rig liveness gives `not_live`, `capture_transparent`; the due firing does not run and the entry summary is `device_not_live: capture_transparent`; when the liveness is `live` again, the held firing runs. Follow the current `capture_stalled` hold test. It fails until T005 puts `capture_transparent` in `DeviceLivenessReasons.Hard` (spec US1 scenario 2).

### Implementation

- [ ] T005 [P] In `src/GameBot.Domain/Sessions/DeviceLivenessStates.cs` add `DeviceLivenessReasons.CaptureTransparent = "capture_transparent"` with an XML doc ("A step failed because the captures stayed fully transparent, and the capture loop did not give normal captures for longer than the clear time since then (feature 238)."). Put it in `All` after `CaptureStalled` and in `Hard`. Run T004; it passes.
- [ ] T006 [P] In `src/GameBot.Domain/Sessions/DeviceLivenessOptions.cs` add `MinTransparentClearMs = 0`, `MaxTransparentClearMs = 600000`, `public int TransparentClearMs { get; set; } = 60000;` with an XML doc (0 turns the rule off), and the clamp in `Normalized()`.
- [ ] T007 [P] In `src/GameBot.Domain/Sessions/DeviceLivenessSample.cs` add the optional positional parameters `DateTimeOffset? TransparentFaultAt = null`, `DateTimeOffset? NormalRunStartAt = null`, `long LongestNormalRunMs = 0` at the end, with `<param>` docs (data-model section 2).
- [ ] T008 In `src/GameBot.Domain/Sessions/IDeviceLivenessTracker.cs` add `void RecordTransparentCapture(string sessionId) => RecordCapture(sessionId, changed: false);` and `void RecordTransparentFault(string sessionId) { }` as default interface members with XML docs (research R-005).
- [ ] T009 In `src/GameBot.Domain/Sessions/DeviceLivenessTracker.cs` add the record fields `TransparentFaultAt`, `NormalRunStartAt`, `LastNormalCaptureAt`, `LongestNormalRunMs`; in `RecordCapture` set `LastNormalCaptureAt = now` and `NormalRunStartAt ??= now`; implement `RecordTransparentCapture` and `RecordTransparentFault` by the transitions of data-model section 1; copy the three sample fields in `Sample`. Run T002 and T003; they pass.

**Checkpoint**: The data path exists and the gate holds for the new reason. The evaluator does not give the new reason yet.

---

## Phase 3: User Story 1 - The queue holds its firings on a device with a long transparent period (Priority: P1) MVP

**Goal**: A step failure with `capture_transparent` makes the device `not_live`, `capture_transparent`, and the queue gate holds the next firings until a normal period longer than `TransparentClearMs` (spec FR-001 to FR-004, FR-006 to FR-009, FR-011 to FR-013).

**Independent Test**: A failed leaf with `capture_transparent` records the fault; the evaluator gives `capture_transparent`; the queue holds the next firing with `device_not_live: capture_transparent` (T004).

### Tests for User Story 1 (write first, make sure they fail)

- [ ] T010 [P] [US1] In `tests/unit/Sessions/DeviceLivenessEvaluatorTests.cs` add rule 5 cases: (a) loop runs, fault set, no normal capture → `not_live`, `capture_transparent`; (b) normal period of 30 s in progress (`NormalRunStartAt` = last capture - 30 s) and `LongestNormalRunMs` 20000 → still `capture_transparent`; (c) current normal period 61 s → `live`; (d) `LongestNormalRunMs` 61000 and newest capture transparent → `live`; (e) `TransparentClearMs = 0` → `live`; (f) no fault → `live`; (g) loop not running → not `capture_transparent`; (h) `capture_stalled` and `transport_not_ready` still win over the new rule; (i) the new rule wins over `no_change_after_input`; (j) `DeviceLivenessReasons.Hard` contains `capture_transparent` and `All` has it at index 3.
- [ ] T011 [P] [US1] In `tests/unit/Sessions/FrameReadScopeTests.cs` add: (a) a scope whose wait delegate sets `TransparentBlocked = true` and returns false calls `onTransparentFault` one time from `EnsureFreshAsync`; (b) a wait that returns false with `TransparentBlocked` false does not call it; (c) a wait that returns true does not call it; (d) a callback that throws does not change the result (false) and does not throw; (e) a scope with no callback works as before.
- [ ] T012 [P] [US1] In `tests/unit/Sequences/ImageVisibleTransparentFrameTests.cs` add: an `imageVisible` leaf and an `ocrText` leaf that fail with `capture_transparent` call the fault callback of the scope one time; a leaf that fails with `stale_frame` does not call it. In a new file `tests/unit/Sequences/SequenceExecutionTransparentFaultTests.cs` add: the callback that `SequenceExecutionService.BuildTransparentFaultCallback(sessionId)` (new `internal` method, see T017) returns calls `RecordTransparentFault(sessionId)` one time on a recording `IDeviceLivenessTracker` double and writes log event 1178 one time to a capturing logger (FR-012); with no tracker, the method returns null.
- [ ] T013 [P] [US1] In `tests/unit/Emulator/BackgroundScreenCaptureTransparentTests.cs` add: a transparent capture calls `RecordTransparentCapture` on the tracker (use a recording tracker double or the real `DeviceLivenessTracker` and check `Sample().NormalRunStartAt` is null after a normal then a transparent capture).

### Implementation for User Story 1

- [ ] T014 [US1] In `src/GameBot.Domain/Sessions/DeviceLivenessEvaluator.cs` add the private rule `CaptureTransparent(sample, options)` of plan D4 and call it after the `CaptureStalled` check, before the `NoChangeAfterInput` check. Update the XML doc rule list (8 rules). Run T010; it passes.
- [ ] T015 [US1] In `src/GameBot.Domain/Sessions/FrameReadScope.cs` add the last optional constructor parameter `Action? onTransparentFault = null` and make `EnsureFreshAsync` call it when the wait result is false and `TransparentBlocked` is true (catch and ignore an exception of the callback). Update the XML docs (plan D5). Run T011; it passes.
- [ ] T016 [US1] In `src/GameBot.Emulator/Session/BackgroundScreenCaptureService.cs` change `DiscardTransparentCapture` to call `_tracker?.RecordTransparentCapture(_sessionId)` in place of `_tracker?.RecordCapture(_sessionId, changed: false)`. Update the comment (feature 238). Run T013; it passes.
- [ ] T017 [US1] In `src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs` add the last optional constructor parameter `GameBot.Domain.Sessions.IDeviceLivenessTracker? livenessTracker = null` and a field. Add `internal Action? BuildTransparentFaultCallback(string sessionId)`: null when the tracker is null; else `() => { tracker.RecordTransparentFault(sessionId); if (_logger is not null) SequenceExecutionLog.TransparentFaultRecorded(_logger, sessionId); }`. In `PushFrameReadScope` pass `onTransparentFault: BuildTransparentFaultCallback(resolved)`. Add log event 1178 (Warning) with the text of `contracts/transparent-device-fault.md` section 5 to `SequenceExecutionLog` (the `internal static partial class` at the end of the file). Make sure that `GameBotServiceSetup` resolves the parameter (the tracker is a registered singleton; the service is registered by type). Run T012; it passes.

**Checkpoint**: US1 works. A step failure with `capture_transparent` holds the queue.

---

## Phase 4: User Story 2 - The queue recovers the device (Priority: P1)

**Goal**: The liveness watch treats `capture_transparent` as `capture_stalled`: fault entry, failure policy, alert, recovery (spec FR-005, FR-010).

**Independent Test**: With the device `not_live`, `capture_transparent`, the watch writes the fault entry after the grace period, sends the alert after `AlertAfterMs`, and starts the recovery after `afterMs`.

### Tests for User Story 2 (write first)

- [ ] T018 [P] [US2] In `tests/unit/Queues/QueueLivenessWatchTests.cs` add `TheWatchHandlesCaptureTransparentAsCaptureStalled` (a theory over the steps, or four facts): (a) past `QueueGracePeriodMs` the watch records one fault `("root", "q1", "capture_transparent")`; (b) past `AlertAfterMs` one alert with reason `capture_transparent`; (c) with `deviceRecovery` `reboot-instance` past `afterMs` the recovery runner starts; (d) after the alert, when the liveness is `live` again, the watch sends one "device live again" message. Follow the current `capture_stalled` tests in the same file.
- [ ] T019 [P] [US2] In `tests/unit/Sessions/DeviceLivenessTrackerTests.cs` add `ALoopRestartAfterARecoveryEndsTheTransparentFault`: on the real `DeviceLivenessTracker` with a `FakeTimeProvider`, `LoopStarted`, a normal capture, a transparent capture, `RecordTransparentFault`; then `LoopStarted` again (the new loop after a recovery rebind) and one normal capture; `DeviceLivenessEvaluator.Evaluate(sample, new DeviceLivenessOptions(), now)` gives `live`, not `capture_transparent` (spec US2 scenario 4).
- [ ] T020 [P] [US2] In `tests/contract/DeviceLivenessOpenApiTests.cs` add: the `reason` enum of `SessionLivenessSchema` and of `QueueDeviceLivenessResponse` contains `capture_transparent`, and the reason description names `capture_transparent`. In `tests/contract/Sessions/SessionHealthLivenessContractTests.cs` add: a fixed sample with a fault and a running loop gives `liveness.reason` `capture_transparent`.

### Implementation for User Story 2

- [ ] T021 [US2] In `src/GameBot.Service/Swagger/DeviceLivenessSchemaFilter.cs` add the `capture_transparent` text of contract section 1 to `ReasonDescription`, and add `capture_transparent` to the hard reason lists in the `gatedFirings` description and in `QueueDeviceLivenessDescription`. Run T018 to T020; they pass. If T018 fails, find the reason filter in `src/GameBot.Service/Services/QueueExecution/QueueLivenessWatch.cs` or `QueueLivenessEpisode.cs` and make it accept each hard reason.

**Checkpoint**: US1 and US2 work.

---

## Phase 5: Polish & Cross-Cutting Concerns

- [ ] T022 [P] Update `docs/architecture.md`: the rules list in the liveness section (new rule 5 `capture_transparent`, renumber 6 to 8), the configuration paragraph (feature 238 adds `TransparentClearMs` 60000, range 0 to 600000, 0 turns the rule off), the queue gate list of hard reasons, the "Transparent captures (feature 232)" block (a condition leaf that fails with `capture_transparent` records a fault, log 1178; see `specs/238-transparent-capture-device-fault/contracts/transparent-device-fault.md`), and the "Last reviewed" date. Use STE.
- [ ] T023 [P] Add the line of feature 238 to `specs/STATUS.md` (follow the format of feature 237) and set the spec status to Implemented in `specs/238-transparent-capture-device-fault/spec.md`. Feature 238 changes the behavior of features 232 and 106 (constitution, spec status rule): set the `**Status**:` line of `specs/232-transparent-capture-retry/spec.md` to `Implemented (iterated by 234, 238)` and of `specs/106-wedged-device-liveness/spec.md` to `Implemented (iterated by 121, 197, 238)`, and make the same change in the lines of 232 and 106 in `specs/STATUS.md`.
- [ ] T024 [P] Add a `CHANGELOG.md` entry (STE): the new reason `capture_transparent`, the queue hold and recovery for it, the option `TransparentClearMs`, the log event 1178, "Closes #483".
- [ ] T025 Run the full build and the unit, contract, and integration tests (`dotnet build GameBot.sln -c Debug`; `dotnet test tests/unit/GameBot.UnitTests.csproj`; `dotnet test tests/contract/GameBot.ContractTests.csproj`; `dotnet test tests/integration/GameBot.IntegrationTests.csproj`). Fix each failure, also in old tests that assert the old `DeviceLivenessReasons.All` list or the old description texts.
- [ ] T026 Measure the shard balance (constitution, "Shard balance"; `docs/ci-time.md`, "Shard balance rule"): build the solution in Release, then run `& "<repo root>\scripts\ci\measure-shards.ps1" -Project unit` and `-Project contract`. If the script prints a `Split <shard>` line (exit status 1), split that shard as `docs/ci-time.md` says, in the same change, and measure again until the exit status is 0.

---

## Dependencies & Execution Order

- Phase 1 → Phase 2 → Phase 3 (US1) → Phase 4 (US2) → Phase 5.
- In Phase 2: the tests T002, T003, T004 come first. Then T005, T006, T007 are parallel; T008 then T009.
- US2 needs the reason, the sample fields, and the evaluator rule of US1 (T014) for its contract test T020; its watch test T018 only needs T005.
- In US1: the tests T010 to T013 are parallel. T014, T015, T016 are in different files and can run in parallel after the tests; T017 needs T015.

## Parallel Example: User Story 1

```text
T010 DeviceLivenessEvaluatorTests  |  T011 FrameReadScopeTests  |  T012 ImageVisibleTransparentFrameTests + SequenceExecutionTransparentFaultTests
T013 BackgroundScreenCaptureTransparentTests
then T014 evaluator  |  T015 frame scope  |  T016 capture loop
then T017 SequenceExecutionService wiring
```

## Implementation Strategy

- **MVP**: Phases 1 to 3 (US1). The queue stops the chain of failed runs.
- **Then**: US2 proves the recovery path and publishes the reason in the API.
- **Last**: docs, status, changelog, the full test run, and the shard balance check.
