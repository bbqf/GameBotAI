# Feature Specification: A commandOutcome reference to a step that did not run reads as "not that state"

**Feature Branch**: `222-fix-unreached-action-outcome`  
**Created**: 2026-12-05  
**Status**: Implemented  
**Input**: GitHub issue #450 (bug, P2), B-049: "commandOutcome on an Action that a loop iteration did not reach fails the step ('reference is unavailable')". Closes #450.

## Background

A `commandOutcome` condition asks about the outcome of an earlier step of the same sequence (`stepRef`, `expectedState`, optional `negate`). The run keeps one outcome for each step that ran.

Feature 117 (issue #250, B-032) gave each Break step the default outcome `no_break` at the start of a run. Thus a reference to a Break that did not run (If branch not taken, loop body with zero iterations, or a Break after the point where an iteration stopped) evaluates as `no_break`, with no error.

A reference to a step that is **not** a Break and that did not run still has no outcome. The condition then fails with "commandOutcome reference '<stepId>' is unavailable". The step that owns the condition ends with outcome `failed`, and the run fails.

Measured case (production, 2026-12-05 12:19 UTC, service 1.12.58, sequence `PNS.GatherResources`, execution `f8e5e3a014894537b1a1791b14a51265`):

1. Loop `lvl-1` ran 1 iteration. The Break `brk-empty-1` in its body fired before the Action `ret-ok-1` in the same body. `ret-ok-1` did not run.
2. Loop `lvl-2` ran. Its Action `ret-ok-2` ran and was `skipped`.
3. The top-level Action `al-open-info` has a guard `all( any(brk-alert-1 = break, brk-alert-2 = break), not any(ret-ok-1 = success, ret-ok-2 = success), imageVisible(...) )`.
4. Result: `al-open-info` failed with "Step 'al-open-info' commandOutcome reference 'ret-ok-1' is unavailable". `brk-alert-1` also did not run, but it gave no error.

The failed step is the first step of a safety block, so the sequence did not do its recovery. The author cannot avoid the reference, because the level loops stop early by design.

## Clarifications

### Session 2026-12-05

- Q: Does a step that did not run match `expectedState: skipped`? → A: No. It matches no state. Rationale: the issue says "not that state" with no exception, and "skipped" means that the step ran and its guard was false.
- Q: Does the rule apply only to Action steps, or to each step type? → A: To each step type that has a step id. Rationale: the cause is the same for each type, and one rule is easier for authors than a rule for each type.
- Q: Does the run log get a new line or a new status for a reference to a step that did not run? → A: No. The guard trace shows the leaf as false (or true when negated), as for each other leaf. Rationale: no new log shape; the existing trace already shows the leaf result.
- Q: Does the step-through mode show the default in its outcome values form? → A: Yes. The form shows `not_executed` for each step that did not run, and the user can change it as before. Rationale: the step-through must give the same result as a real run (FR-007), and `not_executed` is already a choice in the form.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - An Action that a loop iteration did not reach reads as "not that state" (Priority: P1)

A sequence author writes a guard that asks about an Action inside a Loop body. A Break in the same body fires before the Action in each iteration, so the Action never runs. The guard must evaluate with no error. The reference gives "not that state" for each `expectedState`.

**Why this priority**: This is the measured production failure. The safety block of `PNS.GatherResources` did not run because of it.

**Independent Test**: Run a sequence with a count Loop whose body has a Break that fires, then an Action `ret-ok`. After the loop, an Action has the guard `commandOutcome(ret-ok, success)`. The guarded step is skipped (guard false), not failed. With `negate: true`, the guarded step runs.

**Acceptance Scenarios**:

1. **Given** a loop iteration that a Break ended before it reached the Action `ret-ok`, **When** a later step has the guard `commandOutcome(ret-ok, success)`, **Then** the guard is false, the step is skipped, and there is no "is unavailable" error.
2. **Given** the same sequence, **When** the guard is `commandOutcome(ret-ok, success)` with `negate: true`, **Then** the guard is true and the step runs.
3. **Given** the same sequence, **When** the guard asks for any other `expectedState` (`failed`, `skipped`, `break`, `no_break`, `restarted`, a quiz or WaitForStill state), **Then** the leaf is false.
4. **Given** the measured case (two level loops, the `al-open-info` guard of the issue), **When** `lvl-1` stops at `brk-empty-1` before `ret-ok-1`, and `ret-ok-2` is `skipped`, and the image is visible, **Then** the guard of `al-open-info` evaluates with no error, the `ret-ok-1` leaf is "not success", and the step does not fail because of the reference.

---

### User Story 2 - A step in an If branch that did not run reads as "not that state" (Priority: P1)

A sequence author writes a guard that asks about an Action in an If branch. The branch does not run. The guard must evaluate with no error, as in User Story 1.

**Why this priority**: The same defect, with a different cause for the step to not run. The issue names it in the expected behaviour.

**Independent Test**: Run a sequence with an If whose condition is false, and an Action `then-tap` in its body. A later step has the guard `commandOutcome(then-tap, success)`. The later step is skipped, not failed.

**Acceptance Scenarios**:

1. **Given** an If branch that did not run, with the Action `then-tap` in it, **When** a later step has the guard `commandOutcome(then-tap, success)`, **Then** the guard is false and the step is skipped with no error.
2. **Given** the same sequence, **When** the guard has `negate: true`, **Then** the step runs.
3. **Given** a Loop with zero iterations and an Action in its body, **When** a later step asks about that Action, **Then** the leaf is "not that state" with no error.

---

### User Story 3 - The existing rules stay (Priority: P2)

The Break rule of feature 117, the "last recorded outcome" rule, and the error for an unknown reference stay the same.

**Why this priority**: The fix must not change behaviour that the current sequences use.

**Independent Test**: Run the existing feature 117 tests with no change to their expected results, except the one test that asserted the old error for an Action in an If branch that did not run (that test now expects "not that state").

**Acceptance Scenarios**:

1. **Given** a Break that did not run, **When** a guard asks for `no_break`, **Then** the leaf is true (as before).
2. **Given** a step that ran in iteration 1 and that iteration 2 did not reach, **When** a later guard asks about it, **Then** the leaf uses the outcome that the step recorded in iteration 1 (as for Break steps).
3. **Given** a `stepRef` that names no step of the sequence, **When** the run evaluates the guard, **Then** the run still fails with the "is unavailable" error.
4. **Given** a condition that refers to a step that does not exist, **When** the author saves or runs a `dryRun`, **Then** the save validation and the `dryRun` validation give the same result as before.

### Edge Cases

- A step id that two steps share (one Break, one not a Break): the reference reads as "not that state" until one of the two steps records an outcome. Feature 117 did not give such an id the `no_break` default, and this feature does not change that.
- A step with an empty step id: it cannot be the target of a reference, so it gets no default.
- A step that ran and recorded `not_executed` (a command that sent no input): this is the same value as the default, so a guard reads it in the same way (no change).
- The step-through (stepper) mode: it must give the same result as a real run. The outcome values form of the step-through shows the default value for each step that did not run.
- A step-through user that removes an outcome in the values form: the step then has no outcome, and the "is unavailable" error can occur again. This is the user's own change, and the feature keeps it.
- The legacy flow-graph path (sequences with `entryStepId` and `flowSteps`) is out of scope. Its own `commandOutcome` operand does not change.
- A nested sequence (a sequence that calls another sequence) has its own outcomes. A reference cannot name a step of the other sequence. No change.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: At the start of a run, the system MUST give each step of the sequence that has a step id, at each depth (root, each Loop body, each If branch and else branch), a default outcome that means "did not run". A Break step keeps its default `no_break` from feature 117.
- **FR-002**: The "did not run" default MUST match no `expectedState` that a `commandOutcome` condition can name. Thus a non-negated leaf on that step is false, and a negated leaf is true.
- **FR-003**: When a step runs, the outcome that it records MUST replace the default. The last outcome that a step records stays until the step records a new one (also after later iterations that do not reach the step).
- **FR-004**: A `commandOutcome` reference to a step that did not run MUST NOT cause an evaluation error, and MUST NOT cause the step that owns the condition, or the run, to fail.
- **FR-005**: A `commandOutcome` reference to a step id that the sequence does not contain MUST still fail the run at evaluation with the "is unavailable" error.
- **FR-006**: The save validation and the `dryRun` validation of `commandOutcome` references MUST NOT change. The condition types and the allowed `expectedState` values MUST NOT change.
- **FR-007**: The step-through mode MUST apply the same default at the start and at each restart, so that a guard gives the same result as in a real run.
- **FR-008**: The published API text for the `commandOutcome` condition MUST state the new rule: a reference to a step that did not run evaluates as "not that state". The text that says such a reference fails with "reference is not available" MUST be removed or changed.
- **FR-009**: The run log MUST NOT get a new line type or a new status for this rule. The guard trace shows the leaf result as for each other leaf.

### Key Entities

- **Step outcome map**: For each run, the outcome of each step, by step id. Before this feature, only Break steps had a default. After this feature, each step with a step id has a default.
- **"Did not run" default**: The value `not_executed`. The runner already records this value for a command step that sent no input. It is not an allowed `expectedState`, so it matches no condition.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: In a reproduction of the measured case, the guarded step `al-open-info` does not fail. 0 steps of the run have a message that contains "is unavailable".
- **SC-002**: For each of the three causes (a Break ended the iteration first, an If branch did not run, a loop with zero iterations), a reference to a step that did not run gives "not that state" with no error, in a real run and in the step-through mode.
- **SC-003**: 100% of the existing tests for feature 117 (Break that did not run) and for unknown references pass with no change to their expected results, except the one test that asserted the old error for an Action in an If branch that did not run.
- **SC-004**: The save and `dryRun` validation tests pass with no change.

## Assumptions

- "Not that state" applies to each `expectedState`, also `skipped` and `failed`. A step that did not run is not a step that ran and was skipped. The issue says "evaluates as not that state" with no exception.
- The rule applies to each step type that has a step id (Action, Command, Loop, If, WaitForImage, and other types), not only to Action steps. The issue names Action steps because the measured case used them. The cause and the fix are the same for each type.
- The existing internal value `not_executed` is a good default, because the runner already uses it and it is not an allowed `expectedState`.
