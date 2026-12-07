---

description: "Task list for feature 225: commandStepOutcome reads image_detected for a WaitForImage step that found its image"
---

# Tasks: commandStepOutcome reads image_detected for a WaitForImage step that found its image

**Input**: Design documents from `specs/225-fix-waitforimage-step-outcome/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/command-step-outcome-states.md, quickstart.md

**Tests**: Required. This is a bug fix: the constitution (Principle II) requires a failing test that shows the bug before the fix.

**Organization**: Tasks are grouped by user story.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: The user story of the task (US1, US2, US3)

---

## Phase 1: Setup

**Purpose**: Make sure that the start state is green.

- [X] T001 Build the solution and run the existing `commandStepOutcome` tests to get a green start state: `dotnet build "C:\src\GameBot\GameBot.sln"`, then `dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~CommandStepOutcome|FullyQualifiedName~CommandExecutorStepDepthTests"`. If the solution file has another name, use the `.sln` file in `C:\src\GameBot`.

---

## Phase 2: Foundational

No foundational task. The fix uses existing types only (`PrimitiveTapStepOutcome`, `CommandStepOutcomeStates`, `CommandDispatchOutcome`).

---

## Phase 3: User Story 1 - A condition that names image_detected reads true after the wait found the image (Priority: P1) MVP

**Goal**: A top-level `WaitForImage` command step that found its image gives the state `image_detected` in the state map, so `commandStepOutcome(expectedState: image_detected)` reads `true`.

**Independent Test**: The new unit test and the new integration test pass. Before the fix, both fail (the state is `executed`).

### Tests for User Story 1 (write first, make sure that they fail)

- [X] T002 [P] [US1] In `tests/unit/Commands/CommandExecutorStepDepthTests.cs`, add the fact `AWaitThatFoundItsImageGivesTheStateImageDetected`. Give `SequenceExecutionService.ClassifyDispatch` a `CommandForceExecutionResult` with one outcome that copies the real found-wait outcome of `CommandExecutor.ExecuteWaitForImageStepAsync`: `new PrimitiveTapStepOutcome(1, "executed", "image_detected", null, 0.9, StepType: "waitForImage")`. Assert `StepStates[1] == "image_detected"`. Also assert that `Dispatched` is `true` (FR-005: the dispatch classification does not change). Add a second fact `AListWaitThatFoundOneItemGivesTheStateImageDetected` with the same outcome plus `ReferenceImageId: "a"` and `MatchedImageId: "b"` (feature 180 edge case). Assert `StepStates[1] == "image_detected"`. Run the two facts and make sure that they fail before T004.
- [X] T003 [P] [US1] Create `tests/integration/Sequences/CommandStepOutcomeWaitForImageIntegrationTests.cs` (namespace `GameBot.IntegrationTests.Sequences`; copy the `StubRepo` and `CommandStep` helpers of `tests/integration/Sequences/CommandStepOutcomeEndRunIntegrationTests.cs`). Build the `PNS.EnhanceChip` shape with three command steps: `spend-enhance`, `wait-success`, and `fail-not-done` with `RequireDispatch = true` and the condition `all` of `commandOutcome(stepRef: spend-enhance, expectedState: success)` and `commandStepOutcome(stepRef: wait-success, commandStepOrder: 1, expectedState: image_detected, negate: true)`. (Leave out the `lastRun` leaf: it needs a run history and is not part of the bug.) The `commandDispatcher` of `SequenceRunner.ExecuteAsync` returns `SequenceExecutionService.ClassifyDispatch(new CommandForceExecutionResult(...), ct)` for `cmd-wait-success`, and `CommandDispatchOutcome.Executed` for the other commands. Facts:
  - `AWaitThatFoundTheImageStopsTheFailureStep`: the wait-success result has the found-wait outcome of T002. Assert that `cmd-fail-not-done` is not dispatched, that the run status is success, and that the `fail-not-done` step record has a `conditionTrace` operand for `commandStepOutcome` with `rawResult: true` and `result: false` (FR-006; read the trace the same way as the existing tests of feature 223/224 in `tests/unit/Sequences/GuardConditionTraceTests.cs`).
  - `AWaitThatTimedOutLetsTheFailureStepRun`: the wait-success result has `new PrimitiveTapStepOutcome(1, "completed_timeout", "timeout_elapsed", null, null, StepType: "waitForImage")`. Assert that the list of dispatched commands contains `cmd-fail-not-done`.
  - `TheRunLogShowsActualImageDetected`: for the found case, assert that the run log text of the condition contains `actual=image_detected` (FR-006, US1 AS4; read it the same way as `tests/unit/Sequences/CommandStepOutcomeLogTests.cs`).
  Run it and make sure that the first and third facts fail before T004.

### Implementation for User Story 1

- [X] T004 [US1] In `src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs`, add the private static helper `StateOf(PrimitiveTapStepOutcome outcome)` near `ReadStepStates`. It returns `CommandStepOutcomeStates.ImageDetected` when `StepType` equals `waitForImage`, `Status` equals `executed`, and `Reason` equals `CommandStepOutcomeStates.ImageDetected` (all `StringComparison.OrdinalIgnoreCase`). Else it returns `Status.ToLowerInvariant()` when `CommandStepOutcomeStates.IsAllowed(Status)`. Else it returns null. Change `ReadStepStates` to keep the depth 0 filter, call `StateOf`, skip a null, and keep `TryAdd`. Update the XML summary of `ReadStepStates`: "Feature 225: a WaitForImage step that found its image gives image_detected (its status is executed and its reason is image_detected)." Write all comments in STE.
- [X] T005 [US1] Run T002 and T003 again. They pass.

**Checkpoint**: US1 works. The production shape of issue #457 reads `true` for `image_detected`.

---

## Phase 4: User Story 2 - Existing conditions on tap steps and on other states do not change (Priority: P1)

**Goal**: The states of all other outcomes do not change (FR-003, FR-004).

**Independent Test**: The new regression facts and all existing `commandStepOutcome` tests pass.

### Tests for User Story 2

- [X] T006 [US2] In `tests/unit/Commands/CommandExecutorStepDepthTests.cs`, add a `[Theory]` `TheOtherOutcomesKeepTheirState` with these rows (status, reason, step type, expected state): (`executed`, `delay_elapsed`, `waitForImage`, `executed`); (`completed_timeout`, `timeout_elapsed`, `waitForImage`, `completed_timeout`); (`executed`, null, null, `executed`) for a tap; (`skipped_detection_failed`, `detection_failed_after_3_retries`, null, `skipped_detection_failed`); (`executed`, `image_detected`, null, `executed`) for a step that is not a wait. Add a `[Fact]` `AnImageThatCannotLoadGivesNoState`: `completed_image_unavailable` / `image_unavailable` / `waitForImage` gives `StepStates` null.
- [X] T007 [US2] In the same file, correct the fact `OnlyReadableStatusesAreKeptAndTheNestedStepIsLeftOut`: change the order 3 outcome from `new(3, "image_detected", null, null, null)` (a status that the executor never gives) to the real found-wait outcome `new(3, "executed", "image_detected", null, null, StepType: "waitForImage")`. The expected map stays `[3] = "image_detected"`.
- [X] T008 [US2] Run all unit and integration tests whose names contain `CommandStepOutcome` or `CommandExecutorStepDepth`, and all tests of `tests/integration/Sequences/CommandStepOutcomeEndRunIntegrationTests.cs`. All pass with no change to their asserts (SC-003). Also run the execution log tests (`--filter "FullyQualifiedName~ExecutionLog"` in the unit and contract projects). They pass with no change, so the log of a found wait stays `status: success`, `message: image_detected` (FR-005).

**Checkpoint**: US1 and US2 work.

---

## Phase 5: User Story 3 - The documentation lists the states that each command step type can give (Priority: P2)

**Goal**: The API description and `docs/architecture.md` give the states for each command step type (FR-007). Save and `dryRun` do not change (FR-008).

**Independent Test**: The contract test of the OpenAPI text passes, and the doc paragraph has the list.

### Tests for User Story 3

- [X] T009 [P] [US3] In `tests/contract/Sequences/CommandStepOutcomeOpenApiTests.cs`, add the fact `ExpectedStateDescriptionListsTheStatesOfEachStepType`. Assert that the `expectedState` description contains `WaitForImage step with an image gives image_detected or completed_timeout` and `tap step with an image gives executed or skipped_detection_failed`. Run it and make sure that it fails before T010.
- [X] T010 [P] [US3] Confirm FR-008 with the existing tests of `tests/contract/Sequences/CommandStepOutcomeValidationContractTests.cs` (they accept the four names and refuse other values). If no existing test sends `image_detected` through `dryRun`, add one fact that does it and asserts no `commandStepOutcome` error.

### Implementation for User Story 3

- [X] T011 [US3] In `src/GameBot.Service/Swagger/CommandStepOutcomeConditionSchemaFilter.cs`, extend the `expectedState` description with the text of `specs/225-fix-waitforimage-step-outcome/contracts/command-step-outcome-states.md` ("API description"). Keep the enum and the current meaning of each name. Run T009 again. It passes.
- [X] T012 [US3] In `docs/architecture.md`, in the `commandStepOutcome` paragraph (feature 167), add the states of each command step type (the table of `contracts/command-step-outcome-states.md` as text) and one sentence: "Feature 225: a `WaitForImage` step that found its image has the status `executed` and the reason `image_detected`; `SequenceExecutionService` records the state `image_detected` for it." Refresh the "Last reviewed" line at the top: change the date to 2026-12-07, and put this new first item before the item of feature 224: "feature 225, issue 457: a `WaitForImage` command step that found its image gives the `commandStepOutcome` state `image_detected`, not `executed`; see the `commandStepOutcome` paragraph;".

**Checkpoint**: All user stories work.

---

## Phase 6: Polish and cross-cutting concerns

- [X] T013 [P] Update `specs/STATUS.md`: add the row `| 225 | commandStepOutcome reads image_detected for a WaitForImage step that found its image | Implemented |` after row 224, and change row 167 to `Implemented (iterated by 225)`. Change the `**Status**:` line of `specs/167-command-step-outcome-condition/spec.md` to `Implemented (iterated by 225)`. Change the `**Status**:` line of `specs/225-fix-waitforimage-step-outcome/spec.md` to `Implemented`.
- [X] T014 [P] Add a `### Fixed` item to the `[Unreleased]` section of `CHANGELOG.md`, in STE, before the item of #453: the fix of #457 (what was wrong, what changed, what did not change: the command step status, `requireDispatch`, the retry booking, the execution log, the allowed names). The version line is added in phase 2 step 10 of the pipeline.
- [X] T015 Run `dotnet build` with zero warnings, then the full unit, integration, and contract test projects. All pass. If a shard of CI is above the shard balance limit, split it (`docs/ci-time.md`).
- [X] T016 Run the automatic part of `specs/225-fix-waitforimage-step-outcome/quickstart.md`.

---

## Dependencies & Execution Order

### Phase Dependencies

- Phase 1 (T001): no dependency.
- Phase 3 (US1): T002 and T003 before T004; T005 after T004.
- Phase 4 (US2): after T004 (T006 to T008 test the changed method).
- Phase 5 (US3): independent of US1 and US2. T009 before T011. T012 after T004 (it names the new rule).
- Phase 6: after all stories.

### User Story Dependencies

- US1 (P1): the MVP.
- US2 (P1): tests the same method as US1, so it runs after T004.
- US3 (P2): text only; can run in parallel with US1.

### Parallel Opportunities

- T002 and T003 (different files).
- T009 and T010 (different files), also in parallel with US1.
- T013 and T014.

## Parallel Example: User Story 1

```text
Task: "T002 unit fact AWaitThatFoundItsImageGivesTheStateImageDetected in tests/unit/Commands/CommandExecutorStepDepthTests.cs"
Task: "T003 integration tests in tests/integration/Sequences/CommandStepOutcomeWaitForImageIntegrationTests.cs"
```

## Implementation Strategy

### MVP First

1. T001.
2. T002, T003 (they fail).
3. T004, T005 (they pass).
4. Stop and check: the production shape reads `true`.

### Incremental Delivery

1. US1: the fix.
2. US2: the regression guard.
3. US3: the documentation.
4. Polish: status, changelog, full test run.
