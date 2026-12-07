# Research: commandStepOutcome reads image_detected for a WaitForImage step that found its image

## R-001: Why does `expectedState: image_detected` read false?

**Decision**: The cause is in `SequenceExecutionService.ReadStepStates`. It copies only the `Status` of each depth 0 step outcome into the state map. A `WaitForImage` step that found its image has `Status: "executed"` and `Reason: "image_detected"` (`CommandExecutor.ExecuteWaitForImageStepAsync`). Thus the map holds `executed` for the step, and the compare with `image_detected` is false.

**Evidence**:
- `CommandExecutor.ExecuteWaitForImageStepAsync`, found branch: `new PrimitiveTapStepOutcome(step.Order, "executed", "image_detected", ..., StepType: "waitForImage", ...)`.
- The same method, timeout branch: `Status: "completed_timeout"`, `Reason: "timeout_elapsed"`. This is why `completed_timeout` works.
- The same method, no image (a delay): `Status: "executed"`, `Reason: "delay_elapsed"`.
- The same method, image not loaded: `Status: "completed_image_unavailable"`, `Reason: "image_unavailable"`. This is not an allowed state, so no state is recorded.
- `ExecutionLogService` maps the status `executed` to `success` and shows the reason as the message, so the log shows `status: success`, `message: image_detected`.
- `SequenceStepConditionEvaluator.EvaluateCommandStepOutcome` compares the map value with `expectedState`, not case-sensitive.
- The unit test `OnlyReadableStatusesAreKeptAndTheNestedStepIsLeftOut` uses an outcome with `Status: "image_detected"`. The executor never gives this status, so the test did not find the bug.

**Alternatives considered**:
- Change the executor to give `Status: "image_detected"`. Rejected: the command status is failure when a step is not `executed`, and the dispatch classification and the force-execute API read `executed`. This changes many behaviors (FR-005).
- Change the evaluator to read the reason. Rejected: the evaluator gets only a state map; the step outcome is not available there. The map is the correct place for the rule.

## R-002: Which outcome fields identify a found wait?

**Decision**: `StepType == "waitForImage"` and `Status == "executed"` and `Reason == "image_detected"` (not case-sensitive).

**Rationale**: Only `ExecuteWaitForImageStepAsync` gives the reason `image_detected`. The step type check makes the rule safe if another step type gets this reason later. The status check keeps the rule to the found branch.

**Alternatives considered**: Reason only. Rejected: less safe, and the step type is always set for a wait.

## R-003: Does `executed` still match a found wait?

**Decision**: No. The state is `image_detected` only (spec Clarifications).

**Rationale**: Feature 167 defines `image_detected` as the state of a wait that found the image. The issue says that this is the first production use on a `WaitForImage` step, so no saved condition depends on `executed` for a found wait.

## R-004: Do save and `dryRun` need a change?

**Decision**: No. `CommandStepOutcomeRules.ValidateFields` accepts `image_detected` now. The save and `dryRun` check the order against the command, and the name against `CommandStepOutcomeStates.All`. The issue asks for a refusal only "if the outcome names of a `WaitForImage` step are different". They are the same, so the fix is to make the run match the names. The documentation gets the list of states for each step type (FR-007).

**Alternatives considered**: Refuse a state that the named command step type cannot give (for example `image_detected` on a tap step). Rejected for this fix: it can refuse saved sequences that load today, and the issue does not ask for it.

## R-005: Test strategy

**Decision**:
1. Unit (failing first): `ClassifyDispatch` with the real outcome of a found wait gives `StepStates[1] == "image_detected"`.
2. Unit: a delay wait (`executed` / `delay_elapsed` / `waitForImage`) gives `executed`; a timeout gives `completed_timeout`; a tap `executed` gives `executed`; an `executed` outcome with reason `image_detected` and no step type `waitForImage` gives `executed`.
3. Correct the old unit test so that its order 3 uses the real found-wait outcome.
4. Integration (failing first): `SequenceRunner` runs the `PNS.EnhanceChip` shape. The dispatcher of `wait-success` returns `SequenceExecutionService.ClassifyDispatch` of a found-wait result. The step `fail-not-done` with the negated `commandStepOutcome` does not run, and the run succeeds. A second case with a timeout makes `fail-not-done` run.
5. Contract: the OpenAPI text of `expectedState` names the states of each step type (`tests/contract/Sequences/CommandStepOutcomeOpenApiTests.cs`).
