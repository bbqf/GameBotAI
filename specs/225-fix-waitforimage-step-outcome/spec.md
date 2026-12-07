# Feature Specification: commandStepOutcome reads image_detected for a WaitForImage step that found its image

**Feature Branch**: `225-fix-waitforimage-step-outcome`  
**Created**: 2026-12-07  
**Status**: Implemented  
**Input**: GitHub issue #457 (bug), B-051: "commandStepOutcome reads false for a WaitForImage step that logged image_detected". Closes #457.

## Background

Feature 167 added the `commandStepOutcome` sequence condition. The condition is true when the step with order `commandStepOrder` of the command of a previous sequence step (`stepRef`) ended in the state `expectedState`. The allowed states are `executed`, `skipped_detection_failed`, `completed_timeout`, and `image_detected`.

### Measured behavior

Production, 2026-12-07 05:25 to 05:26 UTC, build of commit 515c07a (branch 224). Sequence `PNS.EnhanceChip`, step `fail-not-done`. All four accounts, 4 of 4 runs (executions `583eccb336914819945bd794c4216503`, `893af0a3b0944105a1a4204cc0260ace`, `567650bd64054998a06e6ad720215db6`, `123b8ab2c1f84c398cf8d008bd142afe`).

1. Step `wait-success` runs command `PNS.EnhanceChipWaitSuccess`. The command has one step: `WaitForImage`, `order: 1`, image `pns-enhance-success`, confidence 0.85, timeout 6000 ms.
2. In the queue segment log, the child node of `wait-success` is `order: 1`, `label: waitForImage`, `status: success`, `message: image_detected`, `detailAttributes.exitCondition: image_detected`.
3. The next step `fail-not-done` (`requireDispatch: true`) has the condition `all` of: `none(lastRun self success since 03:00)`, `commandOutcome(spend-enhance, success)`, and `commandStepOutcome(stepRef: wait-success, commandStepOrder: 1, expectedState: image_detected, negate: true)`.
4. The `conditionTrace` operand for `commandStepOutcome` is `targetRef: wait-success`, `expectedState: "order 1: image_detected"`, `negate: true`, `rawResult: false`, `result: true`. `finalResult: true`.
5. Result: `fail-not-done [not_executed] ... requires dispatch but detection_failed_after_3_retries`. The run status is `failure`.

The same operand with `executed` or `skipped_detection_failed` on tap steps works in `PNS.GatherResources` (about 340 uses).

### Root cause (verified against master 92f8428)

When a `WaitForImage` command step finds its image, the command executor records the step outcome with the **status** `executed` and the **reason** `image_detected`. The execution log shows the reason as the message and as `exitCondition`, so the log reads `image_detected`.

The state map of `commandStepOutcome` is built from the **status** of each top-level step outcome only. Thus the map holds `executed` for order 1, not `image_detected`. The comparison `executed` = `image_detected` is false. No path records `image_detected` in the map, so `expectedState: image_detected` is always false. The state `completed_timeout` works, because the timeout outcome has the status `completed_timeout`.

The save and `dryRun` checks accept `image_detected` (it is an allowed name). Thus the name is correct, and the fix is in the state map, not in the validation.

### Impact

The game showed the "Enhance successful" toast and the upgrade was done. The run gets the status failure, so its retry booking runs and spends the material a second time on each account. The check exists to stop that double spend. The toast is transient, so a second `imageVisible` read is not possible (see #453).

## Clarifications

### Session 2026-12-07

- Q: For a `WaitForImage` step that found its image, does `expectedState: executed` still read `true`? → A: No. The state is `image_detected` only, so `executed` reads `false` for this step. Rationale: feature 167 (spec FR-003, US1 AS2) defines `image_detected` as the state of a wait that found the image, and one state for one step is clear. The issue says that this is the first production use of `commandStepOutcome` on a `WaitForImage` step, so no saved condition depends on the old `executed` value.
- Q: Does the fix also apply to a `WaitForImage` step of a sequence (not of a command)? → A: No. Rationale: `commandStepOutcome` reads only the steps of a command; a sequence step is read by `commandOutcome` or by the step outcome, which this feature does not change.
- Q: Does a `WaitForImage` step whose image cannot be loaded (`completed_image_unavailable`) get a state? → A: No (unchanged). Rationale: it is not one of the four allowed names; a new name is a different change, and the issue does not ask for it.
- Analyze loop 1 (S1, S2): STE fixes in the contract (one long sentence split) and in this spec (two passive sentences). (A1): T003 asserts that `cmd-fail-not-done` is dispatched in the timeout case. (A2): T012 gives the full "Last reviewed" text. (C1): T002 adds a found list wait (feature 180). (I1): research R-005 names a contract test for the API text. (I2): SC-001 says that the test leaves out the `lastRun` leaf. (A3): SC-004 counts the 4 step-type groups. (C2): T008 runs the execution log tests to show that FR-005 holds.
- Analyze loop 2 (U1): T002 says to run its two facts. (I3): the plan names the two contract test files of T009 and T010.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - A condition that names image_detected reads true after the wait found the image (Priority: P1)

A sequence author has a step that runs a command with a `WaitForImage` step. A later step has a `commandStepOutcome` condition with `expectedState: image_detected` for that command step. When the wait found the image, the condition reads `true` (before `negate`).

**Why this priority**: This is the bug. A wrong `false` fails the run and causes a second spend of game material.

**Independent Test**: Run a sequence with step `wait-success` (a command with one `WaitForImage` step, order 1, that finds its image) and a next step with `commandStepOutcome(stepRef: wait-success, commandStepOrder: 1, expectedState: image_detected)`. The operand of the condition trace has `rawResult: true`.

**Acceptance Scenarios**:

1. **Given** a `WaitForImage` step with order 1 that found its image, **When** a later step evaluates `commandStepOutcome` with `commandStepOrder: 1` and `expectedState: image_detected`, **Then** the leaf reads `true` and the operand trace has `rawResult: true`.
2. **Given** the same condition with `negate: true` (the shape of `fail-not-done`), **When** it is evaluated, **Then** the operand has `rawResult: true` and `result: false`, the `all` condition is `false`, and the guarded failure step does not run.
3. **Given** a `WaitForImage` step that ended because of the timeout, **When** a condition with `expectedState: image_detected` is evaluated, **Then** the leaf reads `false`; with `expectedState: completed_timeout`, the leaf reads `true` (unchanged).
4. **Given** a `WaitForImage` step that found its image, **When** the run log line of the condition is written, **Then** it shows `actual=image_detected`.

---

### User Story 2 - Existing conditions on tap steps and on other states do not change (Priority: P1)

A sequence author has `commandStepOutcome` conditions with `executed` or `skipped_detection_failed` on tap steps (for example `PNS.GatherResources`). These conditions give the same results as before.

**Why this priority**: About 340 production uses depend on this behavior (non-goal of the issue).

**Independent Test**: Run the existing tests of feature 167 for tap steps. All pass with no change.

**Acceptance Scenarios**:

1. **Given** a tap step that ran, **When** a condition with `expectedState: executed` is evaluated, **Then** the leaf reads `true` (unchanged).
2. **Given** a tap step that did not find its image, **When** a condition with `expectedState: skipped_detection_failed` is evaluated, **Then** the leaf reads `true` (unchanged).
3. **Given** a `WaitForImage` step with no image (a plain delay), **When** a condition with `expectedState: executed` is evaluated, **Then** the leaf reads `true` (unchanged).

---

### User Story 3 - The documentation lists the states that each command step type can give (Priority: P2)

A sequence author reads the documentation of `commandStepOutcome` and sees which `expectedState` values each command step type can give. The author can then choose a value that can match.

**Why this priority**: The second acceptance criterion of the issue asks that the documentation lists the valid names.

**Independent Test**: Read `docs/architecture.md` and the API description of `expectedState`. Both say that a `WaitForImage` step with an image gives `image_detected` or `completed_timeout`.

**Acceptance Scenarios**:

1. **Given** the documentation of `commandStepOutcome`, **When** the author reads it, **Then** it lists for each step type the states that the step type can give.
2. **Given** a `dryRun` or a save with `expectedState: image_detected`, **When** the request is checked, **Then** the value is accepted (unchanged); a value that is not an allowed name is refused with the list of allowed names (unchanged).

### Edge Cases

- A `WaitForImage` step with a list of images (feature 180) that found one item: the state is `image_detected`.
- A `WaitForImage` step whose image does not load (`completed_image_unavailable`): no state is recorded, so each `expectedState` reads `false` and the log shows `actual=none (no outcome recorded)` (unchanged).
- A nested command (depth 1 or more) with a `WaitForImage` step: not recorded (unchanged, only depth 0 steps count).
- A `WaitForImage` step that found the image and a condition with `expectedState: executed`: the leaf reads `false`, because the state is `image_detected` (see Clarifications).
- A `WaitForImage` step of a sequence (not of a command): out of scope; `commandStepOutcome` does not read it.
- A tap step whose reason text is `image_detected` (not possible today; only `WaitForImage` gives this reason): the rule applies only to `WaitForImage` step outcomes.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The system MUST record the state `image_detected` (and not `executed`) for a top-level `WaitForImage` command step that ended because its image appeared. A condition with `expectedState: executed` for this step reads `false`.
- **FR-002**: A `commandStepOutcome` condition with `expectedState: image_detected` MUST read `true` (before `negate`) when the named command step of the latest run of `stepRef` has the state `image_detected`.
- **FR-003**: The state of a `WaitForImage` step that ended because of the timeout MUST stay `completed_timeout`. The state of a `WaitForImage` step with no image (a plain delay) MUST stay `executed`.
- **FR-004**: The states of all other command step types (tap, key, swipe, and the others) MUST not change.
- **FR-005**: The step outcome of the command (its status `executed`, its reason `image_detected`), the command status, the dispatch classification, `requireDispatch`, the retry booking, and the execution log MUST not change.
- **FR-006**: The condition trace operand and the run log line of `commandStepOutcome` MUST show the recorded state (`image_detected`) for a `WaitForImage` step that found its image.
- **FR-007**: The documentation (`docs/architecture.md`) and the API description of `expectedState` MUST list the states that each command step type can give.
- **FR-008**: Save and `dryRun` MUST keep the current check of `expectedState`: they accept the four allowed names and refuse other values with the list of allowed names.

### Key Entities

- **Command step outcome**: the record of one step of a command run: order, depth, step type, status, and reason.
- **Command step state map**: for each sequence step that ran a command, the state of each top-level command step, keyed by order. The `commandStepOutcome` condition reads this map.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: In a test that copies the `PNS.EnhanceChip` shape (with no `lastRun` leaf, because this leaf needs a run history and is not part of the bug), the `commandStepOutcome` operand with `expectedState: image_detected` has `rawResult: true` in 100% of runs where the wait found the image.
- **SC-002**: In the same test, the guarded failure step does not run and the run does not fail.
- **SC-003**: All existing tests of `commandStepOutcome` for tap steps and for `completed_timeout` pass with no change.
- **SC-004**: The documentation and the API description give the valid states for each of the 4 step-type groups of `contracts/command-step-outcome-states.md`.

## Assumptions

- The fix is in the step state map, not in the command executor: the command step outcome status `executed` is used by the command status and by the dispatch classification, so it must not change.
- Only the `WaitForImage` step type gives the reason `image_detected`.
- The web UI already offers `image_detected` (label "Found"); no UI change is necessary.
