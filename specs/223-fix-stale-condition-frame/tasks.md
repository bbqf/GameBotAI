---

description: "Task list for 223-fix-stale-condition-frame (issue #453)"
---

# Tasks: An imageVisible condition after a detecting WaitForImage reads a current frame, and the condition trace shows each operand result

**Input**: Design documents from `specs/223-fix-stale-condition-frame/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/condition-trace-operand-results.md, quickstart.md

**Tests**: This is a bug fix. Constitution Principle II requires a failing test that reproduces the issue before the fix. Thus each story has test tasks first.

**Organization**: Tasks are grouped by user story.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: The user story of the task (US1, US2, US3)

## Path Conventions

- Domain: `src/GameBot.Domain/`
- Service: `src/GameBot.Service/`
- Tests: `tests/unit/`, `tests/contract/`, `tests/integration/`

---

## Phase 1: Setup

- [ ] T001 Build the solution and run the related unit tests on the branch before any change, to get a green baseline: `dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~StaleFrame|FullyQualifiedName~FrameReadScope|FullyQualifiedName~FrameFreshness|FullyQualifiedName~OcrTextCondition|FullyQualifiedName~PerStepConditionRunner|FullyQualifiedName~ExecutionLogService"`

---

## Phase 2: Foundational (blocks all stories)

- [ ] T002 Add the optional parameter `DateTimeOffset? CapturedAt = null` (XML doc: "The capture time of the frame. Null when not known.") as the last parameter of the record in `src/GameBot.Domain/Sessions/FrameReadInfo.cs`. In `src/GameBot.Domain/Sessions/FrameFreshness.cs`, make `Describe` set `CapturedAt = frame.Timestamp`. No other caller changes.
- [ ] T003 In `src/GameBot.Domain/Sessions/FrameReadScope.cs` add: property `public DateTimeOffset? NotBefore { get; }` (backed by a field with `Volatile` access, as `LastRead`); method `public void MarkStepEnded()` that sets `NotBefore = Clock.GetUtcNow()`; method `public bool IsBeforeNotBefore(FrameReadInfo? read)` that is true when `NotBefore` and `read?.CapturedAt` are set and `read.CapturedAt < NotBefore`. Change `StaleMessage()`: when `IsBeforeNotBefore(LastRead)` is true, return `stale_frame: the frame <id> is <n> ms old (captured before the end of the previous step).`; else keep the existing text. XML docs in STE on each new member (data-model.md, "FrameReadScope").
- [ ] T004 [P] Create `src/GameBot.Domain/Services/ConditionOperandTraceScope.cs`: a sealed class with an `AsyncLocal` ambient value, `public static ConditionOperandTraceScope? Current`, `public static IDisposable Push()` (dispose restores the earlier scope, as in `ImageDetectionPassScope`), `public void Add(Dictionary<string, object?> entry)` (thread safe with a lock), and `public IReadOnlyList<Dictionary<string, object?>> Results` (a copy in add order). XML docs in STE.
- [ ] T005 [P] Add unit tests for T002 and T003 to `tests/unit/Sessions/FrameReadScopeTests.cs` and `tests/unit/Sessions/FrameFreshnessTests.cs`: `Describe` sets `CapturedAt`; `NotBefore` is null before `MarkStepEnded` and equals the `FakeTimeProvider` time after it; `IsBeforeNotBefore` for earlier, equal (false), and later capture times and for a null `CapturedAt` (false); `StaleMessage` gives the new text for a frame before `NotBefore` and the old text otherwise.

**Checkpoint**: The scope can hold a not-before time and a trace collector exists. Run behaviour does not change yet.

---

## Phase 3: User Story 1 - An imageVisible guard after a detecting WaitForImage reads a frame from after that step (Priority: P1) MVP

**Goal**: A screen leaf never evaluates a frame from before the end of the previous step, and an `imageVisible` check with no frame never reads as "absent" in a run with a frame gate.

**Independent Test**: `ImageVisibleStaleFrameTests`, the issue reproduction of T008, and `WaitForFreshFrameNotBeforeTests` (the existing `WaitForImageStaleFrameRunTests` stay green): a frame that is fresh by age but older than `NotBefore` makes the guard wait; a newer frame that shows X makes `NOT imageVisible(X)` false; no newer frame gives `stale_frame`.

### Tests for User Story 1 (write first, they must fail before T009 to T011; T012 adds its own test seam and tests after T011)

- [ ] T006 [P] [US1] In `tests/unit/Sequences/ImageVisibleStaleFrameTests.cs`, extend the test `Scope(...)` wait delegate to also wait while `Current.Timestamp < scope.NotBefore` (as the service delegate will do), and add tests: (a) `NotBefore` after the frame time, the wait delegate swaps `Current` to a newer frame that shows the image: `NOT imageVisible` is false; (b) `NotBefore` after the frame time and no newer frame (no wait delegate): the leaf throws `ConditionEvaluationException` with `Kind == StaleFrame` and a message with "captured before the end of the previous step"; (c) same as (b) for `imageVisible` with `negate: false` (never silently false); (d) a frame at exactly `NotBefore` is accepted; (e) with a scope, an evaluator pass with `FrameAvailable == false` and no `LastRead` throws `StaleFrame` with "the frame none"; (f) with no `FrameReadScope`, a pass with no frame still gives false (no change).
- [ ] T007 [P] [US1] In `tests/unit/Sequences/OcrTextConditionEvaluatorTests.cs` (or the existing OCR stale frame tests in the same folder), add: an `ocrText` leaf whose reader reports a `LastRead` with `CapturedAt` before `NotBefore` throws `StaleFrame` and adds a record with reason `stale-frame`.
- [ ] T008 [P] [US1] In `tests/unit/Sequences/PerStepConditionRunnerTests.cs` (or a new class `tests/unit/Sequences/SequenceRunnerNotBeforeTests.cs` if that file is large), add: with a `FrameReadScope` pushed and a `FakeTimeProvider`, each step record that the runner adds (`AddStep`, `AddLoopStep`, the flow-graph `AddConditionTrace`) moves `NotBefore` to the clock time; and a sequence `WaitForImage X` then an Action with guard `NOT imageVisible(X)` and `requireDispatch: true`, where the frame in memory is older than the end of the `WaitForImage` step and the wait delegate then gives a newer frame with X: the Action is `Skipped` and the run does not fail (issue #453 reproduction).

### Implementation for User Story 1

- [ ] T009 [US1] In `src/GameBot.Domain/Services/SequenceRunner.cs`, class `SequenceExecutionResult`: route each `_steps.Add(...)` call (in `AddStep`, `AddLoopStep`, and each other method that adds a `StepResult`: search the class for `_steps.Add` and cover each hit, which includes the If, Break, reschedule, and goal records) and `AddConditionTrace` through one private method `Record(...)` that adds the item and then calls `GameBot.Domain.Sessions.FrameReadScope.Current?.MarkStepEnded()`. XML doc: "Each record marks the end of a step for the not-before rule (feature 223)."
- [ ] T010 [US1] In `src/GameBot.Domain/Services/SequenceStepConditionEvaluator.cs`, `CheckImageAsync`: after the read, (1) when `frameScope is not null` and `frameScope.IsBeforeNotBefore(frame)` is true, throw `StaleFrameFailure(frameScope)`; (2) when `frameScope is not null` and `lastPass is { FrameAvailable: false }` and `frame` is not stale, throw `StaleFrameFailure(frameScope)` (the message then names "the frame none" when `LastRead` is null). Keep the existing stale check and the log line (write the log line before each throw). In `EvaluateOcrTextAsync`, after the read, throw `StaleOcrFailure(frameScope)` also when `frameScope.IsBeforeNotBefore(frameScope.LastRead)` is true. Keep each method small (analyzer limits): put the new checks in one private helper `ThrowIfFrameNotUsable(...)`.
- [ ] T011 [US1] In `src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs`: in `PushFrameReadScope`, call `scope.MarkStepEnded()` after the scope is made (run start). In `WaitForFreshFrameAsync`, treat a frame as not ready when `scope.NotBefore is { } nb && frame.Timestamp < nb`; record it in `scope.LastRead` and keep the existing poll and the existing total limit (`scope.MaxAgeMs` from the wait start). Change the poll delay to `Task.Delay(TimeSpan.FromMilliseconds(Math.Max(50, intervalMs)), scope.Clock, ct)` so that the delay and the limit use the same clock (testable with `FakeTimeProvider`). Update the XML docs of both methods (feature 223).
- [ ] T012 [US1] Make `SequenceExecutionService.WaitForFreshFrameAsync` `internal static` with a test seam for the frame source (a `Func<CachedFrame?>` overload that the existing method calls), and add tests to a new class `tests/unit/Sequences/WaitForFreshFrameNotBeforeTests.cs` (or the existing service test class of feature 197 if one exists): with a `FakeTimeProvider` that the test advances (for example, the frame source delegate advances the clock by one interval on each call, so the delay and the limit both move), (a) a frame before `NotBefore` and then a newer frame: returns true after the newer frame; (b) a frame before `NotBefore` that never changes: returns false when `MaxAgeMs` passed since the wait start, and `scope.LastRead.CapturedAt` is before `NotBefore`; (c) no frame: returns true (no change). The issue reproduction stays in the unit test T008. Run the existing `tests/integration/Sequences/WaitForImageStaleFrameRunTests.cs` and keep it green. Then run T005 to T008 and T012 and make them pass.

**Checkpoint**: The issue reproduction passes. A guard never reads a frame from before the end of the previous step.

---

## Phase 4: User Story 2 - The condition trace of a step guard lists each imageVisible operand result (Priority: P1)

**Goal**: Each evaluated step guard has a `conditionTrace` with one operand result for each evaluated leaf, in the execution log API.

**Independent Test**: `GuardConditionTraceTests` and the contract test: a `requireDispatch` step with an `imageVisible` guard shows a non-empty `operandResults` with the keys of the contract.

### Tests for User Story 2 (write first)

- [ ] T013 [P] [US2] Create `tests/unit/Sequences/GuardConditionTraceTests.cs`: with `ConditionOperandTraceScope.Push()`, evaluate through `SequenceStepConditionEvaluator.EvaluateAsync` and assert the entries: single `imageVisible` (keys `operandType`, `targetRef`, `expectedState` = `visible`, `threshold` = 0.85 default or the set `minSimilarity`, `negate`, `rawResult`, `result`, `score`, `captureId`, `frameAgeMs`); `all(NOT commandOutcome(...), NOT imageVisible(...))` gives two entries in order; a short-circuit leaf has no entry; `imageIds` with two images gives one entry for each checked image; `commandOutcome`, `commandStepOutcome`, `matchedImage`, `parameter`, and `lastRun` entries have the common keys; a `stale_frame` failure adds the entry with `failureReason` before the throw; with no scope, nothing is collected.
- [ ] T014 [P] [US2] In `tests/unit/Sequences/PerStepConditionRunnerTests.cs`, add: a run with an Action guard (true, false, and error cases) and a Loop guard gives a `StepResult.ConditionTrace` whose `FinalResult`, `SelectedBranch` (`true`/`false`/`error`), `FailureReason`, and `OperandResults` match; a step with no guard has a null `ConditionTrace`; the `Message` of a skipped and of a failed guarded step is the same text as before this feature (FR-011c); the step-through path (`SequenceStepper`) gives the same trace for the same guard.
- [ ] T015 [P] [US2] In `tests/unit/ExecutionLogs/ExecutionLogServiceMapStepStatusTests.cs`, add: a step detail whose `conditionTrace` attribute is a `JsonElement` with `operandResults` and `operatorSteps` keeps both lists after `TryGetConditionTrace`; a detail with only `conditionResult` still gives the trace with empty lists.
- [ ] T016 [P] [US2] In `tests/contract/ExecutionLogs/ConditionalExecutionLogsContractTests.cs`, add: the execution log detail (`GET /api/execution-logs/{id}`) and the subtree (`GET /api/execution-logs/{id}/subtree`) of a sequence run with a guarded Action returns `conditionTrace.operandResults` with at least one entry that has `operandType`, `targetRef`, `threshold`, `result`, `negate`, and (for `imageVisible`) `score`, `captureId`, `frameAgeMs` keys.

### Implementation for User Story 2

- [ ] T017 [US2] In `src/GameBot.Domain/Services/SequenceStepConditionEvaluator.cs`, add small private helpers that add one entry to `ConditionOperandTraceScope.Current` (when not null) for each leaf: in `EvaluateNodeAsync` for non-image leaves (after the leaf result, with `negate` applied), and in `CheckImageAsync` for each image check (with `score` from `lastPass?.BestScore`, `captureId` and `frameAgeMs` from `frame`, `threshold` = `image.MinSimilarity ?? 0.85`). For an `imageVisible` leaf the `result` key is the leaf result after `negate`. When a check throws, add the entry with `failureReason` = the exception message first. Use the keys of data-model.md ("Operand result"). Add the public constant `SequenceStepConditionEvaluator.DefaultImageThreshold = 0.85` and use it. Change `src/GameBot.Service/Services/Conditions/ImageVisibleConditionAdapter.cs` to use this constant in place of the literal `0.85`, so the two values cannot drift.
- [ ] T018 [US2] In `src/GameBot.Domain/Services/SequenceRunner.cs`: add `[JsonIgnore(Condition = WhenWritingNull)] public ConditionEvaluationTrace? ConditionTrace { get; set; }` to `StepResult`; add `internal void SetPendingConditionTrace(string stepKey, ConditionEvaluationTrace? trace)` to `SequenceExecutionResult`; make `AddStep`, `AddLoopStep`, and `SetConditionForLatestLoopStep` take the pending trace when the key matches (`stepId` or `commandId`, the same rule as the pending match).
- [ ] T019 [US2] In `SequenceRunner.EvaluateStepGuardAsync` (`src/GameBot.Domain/Services/SequenceRunner.cs`): push `ConditionOperandTraceScope` around the resolve and the evaluation; after the evaluation build `new ConditionEvaluationTrace(value, value ? "true" : "false", null, scope.Results, Array.Empty<...>())`; in `FailGuard` build it with `false`, `"error"`, the failure message; call `result.SetPendingConditionTrace(stepKey, trace)` before `record(...)` or before `return StepGuardDecision.Run`. Keep the method under the analyzer size limits: move the trace build into a private static helper.
- [ ] T020 [US2] In `src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs`, add `["conditionTrace"] = step.ConditionTrace` next to each `["conditionResult"] = step.ConditionResult` of a step detail (the Loop, Action, and command step items, about lines 453, 539, 631). Always write the attribute, also when the value is null, the same as `conditionResult`.
- [ ] T021 [US2] In `src/GameBot.Service/Services/ExecutionLog/ExecutionLogService.cs`, `TryGetConditionTrace`: for a `JsonElement`, read `operandResults` and `operatorSteps` arrays into `List<Dictionary<string, object?>>` (each property value as `JsonElement`, null for JSON null). Keep the existing fallback for a missing property. Then run T013 to T016 and make them pass.

**Checkpoint**: A guarded step shows a non-empty `operandResults` in the log API.

---

## Phase 5: User Story 3 - The condition trace shows the frame and confidence of an ocrText read (Priority: P2)

**Goal**: The `ocrText` operand result has the capture id, the frame age, the read text, and the OCR confidence.

**Independent Test**: `OcrTextConditionReaderTests` and `GuardConditionTraceTests`: the reader passes the confidence; the operand entry has `ocrConfidence`, `captureId`, `frameAgeMs`, `readText`.

### Tests for User Story 3 (write first)

- [ ] T022 [P] [US3] In `tests/unit/Services/Ocr/OcrTextConditionReaderTests.cs`, add: with `ReaderOverride` returning confidence 0.42, `ReadAsync` returns `Confidence == 0.42`; a failed read has `Confidence == null`.
- [ ] T023 [P] [US3] In `tests/unit/Sequences/GuardConditionTraceTests.cs`, add: an `ocrText` leaf gives an entry with `operandType` = `ocrText`, `region` (`x,y,w,h`), `expectedState` (pattern or expected text), `parser`, `readText`, `captureId`, `frameAgeMs`, `ocrConfidence`, `failureReason`, `negate`, `rawResult`, `result`; two reads give two entries with their own capture ids. In `tests/unit/Sequences/OcrTextConditionEvaluatorTests.cs`, add: the log line ends with ` confidence=0.42` when the value is set, and has no `confidence=` part when it is null.

### Implementation for User Story 3

- [ ] T024 [US3] In `src/GameBot.Domain/Services/OcrTextEvaluationScope.cs`, add `double? Confidence = null` as the last optional parameter of `OcrTextReadResult` and of `OcrTextEvaluationRecord`; in `ToLogLine`, add ` confidence=<c>` (format `0.###`, invariant culture) after the capture part when the value is set. XML docs in STE.
- [ ] T025 [US3] In `src/GameBot.Service/Services/Ocr/OcrTextConditionReader.cs`, set `Confidence = read.Confidence` on each successful `OcrTextReadResult` (also the parse-failed result, which has a read).
- [ ] T026 [US3] In `src/GameBot.Domain/Services/SequenceStepConditionEvaluator.cs`, `EvaluateOcrTextAsync`: pass `read.Confidence` into each `OcrTextEvaluationRecord`, and add the `ocrText` operand entry (keys of T023) through the helper of T017 for each path (match, fail, stale). Then run T022 and T023 and make them pass.

**Checkpoint**: All three stories work.

---

## Phase 6: Polish and cross-cutting

- [ ] T027 [P] Update `docs/architecture.md`: in the feature 197 frame gate paragraph, add the not-before rule and the no-frame failure (feature 223); in the execution log / condition trace part, add that step guards now record operand results (keys of the contract). Update "Last reviewed".
- [ ] T028 [P] Update `specs/STATUS.md`: add row 223 (Implemented); change row 197 to "Implemented (iterated by 223)". Change the `Status` line of `specs/197-fix-stale-capture-frame/spec.md` the same way. Set `**Status**: Implemented` in `specs/223-fix-stale-condition-frame/spec.md`.
- [ ] T029 [P] Add a `CHANGELOG.md` entry for issue #453 in STE (not-before rule, no-frame failure, operand results in the guard trace, OCR confidence in the trace).
- [ ] T030 Run the full build with zero warnings and all test projects: `dotnet build "C:\src\GameBot\GameBot.sln" -c Release` and `dotnet test` for `tests/unit`, `tests/contract`, `tests/integration`. Fix each failure, also in older tests that assumed a pass with no frame reads as false inside a `FrameReadScope` (update them to the new rule, FR-003a).
- [ ] T031 Before the push, bump the version (constitution, "Version bump"): run `git fetch origin master`, compare `installer/versioning/version.override.json` with `origin/master`; if `minor` or `major` changed set `patch` to `"0"`, else set `patch` to the `origin/master` patch plus 1; set `updatedBy` and `updatedAtUtc`; add the version line to the `CHANGELOG.md` entry of T029.
- [ ] T032 Run the quickstart (`specs/223-fix-stale-condition-frame/quickstart.md`) filters and confirm the expected results.

---

## Dependencies and execution order

- Phase 1 -> Phase 2 -> US1 (Phase 3) and US2 (Phase 4) -> US3 (Phase 5) -> Phase 6.
- US1 and US2 both edit `SequenceStepConditionEvaluator.cs` and `SequenceRunner.cs`. Do US1 first (T009, T010), then US2 (T017 to T019), to avoid edit conflicts.
- US3 needs the trace helper of T017.
- Tests of a story come before its implementation and must fail first.

## Parallel examples

- Phase 2: T004 and T005 in parallel (different files).
- US1 tests: T006, T007, T008 in parallel.
- US2 tests: T013, T014, T015, T016 in parallel.
- US3 tests: T022, T023 in parallel.
- Polish: T027, T028, T029 in parallel.

## Implementation strategy

- MVP: Phase 1, Phase 2, and US1. This stops the false run failures of the issue.
- Then US2 (the trace that the issue asks for as acceptance 2), then US3 (diagnostics for `ocrText`).
- Each story ends with its tests green, so each story is a safe stop point.
