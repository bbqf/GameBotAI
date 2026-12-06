# Feature Specification: The condition trace shows operand results for requireDispatch failure steps, If steps, and Break steps

**Feature Branch**: `224-fix-missing-operand-results`  
**Created**: 2026-12-06  
**Status**: Implemented  
**Input**: GitHub issue #453 (bug, reopened after PR #455, version 1.12.61), B-050: "operand results are missing for requireDispatch failure steps, If steps, and Break steps". Closes #453.

## Background

Feature 223 (PR #455, `specs/223-fix-stale-condition-frame`) added `conditionTrace.operandResults` for step guards. When a step guard is evaluated, a collector keeps one operand result for each condition leaf that the evaluation reaches. The runner keeps this trace as a pending trace for the step and puts it on the step record when it records the step.

Point 2 of issue #453 asks for operand results for each step. A test after the deploy of 1.12.61 (production queues, four accounts, run segments that started 2026-12-06 20:41:44 UTC) shows that Action and command step guards have operand results (3507 command nodes), and that no guard reported `stale_frame`. But three kinds of node still have no operand results:

1. **A `requireDispatch` failure step has no `conditionTrace`** (highest priority). The node has `status: not_executed`, no `conditionTrace` field, and only the message `requires dispatch but detection_failed_after_3_retries`. Examples:
   - Farm-1, `PNS.Nanoweapon`, step `require-building`, node execution id `0f40103f488b4418861cfb89ee1afa87`, 21:05:25 UTC. The guard is an `all` of three negated `imageVisible` leaves (`pns-nano-factory-body` 0.7 in region 0,130,540,500; `pns-nano-factory-body-2` 0.7 in the same region; `pns-nano-menu-item` 0.85).
   - Exo, `PNS.CollectResources`, step `fail-cluster-not-found`, node execution id `107a2f6f5de24bdcbcddcbbbabe05ee0`, 20:52:38 UTC (a step in a loop body).
2. **`If` nodes**: 1999 of 1999 `nodeKind: if` nodes have `conditionTrace.operandResults: []`. The data is only in the message text. Example: Exo `PNS.GatherResources` `if-send-1`, trace `{"finalResult":true,"selectedBranch":"true","operandResults":[]}`; the message has the `ocrText` read and the `imageVisible` score.
3. **Break steps**: 1656 nodes of `Break` steps (outcome `break` or `no_break`) have the data in the message but `operandResults: []`. Example: Farm-1 `PNS.Nanoweapon` `brk-city`, message `No break: imageVisible(imageId=pns-city-anchor, minSimilarity=0.85) evaluated to false [imageVisible(pns-city-anchor) capture=... ageMs=97 score=...]`.

### Root cause (verified against master 416bd53)

1. **requireDispatch failure node.** The step record in the runner has the guard trace: the failure path records the step with the step id, and the record takes the pending guard trace. The service writes this trace to the `conditionTrace` attribute of the step detail item. The loss is in the tree projection of the execution log (the subtree endpoint). When a step has a linked child command execution entry, the projection builds the step node from the child entry and copies only the order, label, status, message, delay, command name, and deep link from the step. It does not copy the condition trace of the step. The child command entry has no condition trace, so the node has none. This applies to each command step that has a linked child command entry, not only to failure steps. The contract test of feature 223 checked only the detail endpoint.
2. **If nodes.** The runner evaluates the If condition with no operand collector and sets no pending trace. The log reader then builds a fallback trace from the `conditionResult` value alone, with an empty `operandResults` list.
3. **Break nodes.** The runner evaluates the break condition in a loop body in the same way, with no operand collector and no pending trace. The result is the same fallback trace with an empty list.

## Clarifications

### Session 2026-12-06

- Q: In the subtree, which data of the step record goes to a command node that the projection builds from a linked child command entry? → A: Only `conditionTrace`. Rationale: the issue asks only for the trace; other fields (detail attributes, matched image) are a different change and can change the UI.
- Q: When both the step record and the child node have a `conditionTrace`, which one does the node show? → A: The trace of the step record. Rationale: the guard belongs to the step in the parent sequence; the detail endpoint shows the same trace, so the two endpoints agree (SC-005).
- Q: What is `failureReason` of the trace of an If or Break condition whose evaluation fails? → A: The failure message of the evaluation (the text of the exception), the same as a step guard in feature 223. Rationale: the contract of feature 223 says that for `"error"` `failureReason` holds the failure message; `finalResult` and `selectedBranch` stay as today.
- Q: Do while-loop and repeatUntil conditions also get operand results? → A: No. Rationale: the issue names failure, If, and Break steps; loop conditions use a different record path, so they are not "at no extra cost".
- Analyze loop 1 (C1): FR-010 had no test of the service path for If and Break. Task T011 adds an end-to-end integration test (detail and subtree). (C2): tasks.md now names T003/T004 as the failing reproduction tests of US1. (A1): US1 AS1 gives the node status `not_executed`. (A2): T002 names one test file. (I1): Key Entities define "step record" and "step outcome". (I2): an edge case names the new `failureReason` of an error trace. (D1): FR-002 stays; it makes the scope of FR-001 explicit. (U1): T009 says how to dispose the collector.
- Analyze loop 2 (I3): T011 says that it covers US2 and US3. (U2): T007 says how to dispose the collector.
- Q: Does the trace of a requireDispatch failure step come from the guard or from the detection retries of the command? → A: From the last guard evaluation of the step pass. Rationale: detection retries are not condition leaves; feature 223 excludes them from the frame rule and from the trace.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - A requireDispatch failure node shows the operand results of its guard (Priority: P1)

An operator opens the execution tree (subtree) of a run that failed because a `requireDispatch` step dispatched no input. The failure node shows a `conditionTrace` with one operand result for each leaf that the guard of the step evaluated. The operator can see why the guard let the step run (for example, each negated `imageVisible` leaf with its score, threshold, capture id, and frame age).

**Why this priority**: This is the measured case that the issue names first. A `requireDispatch` failure stops the run, and without the operand results the operator cannot find out why the guard was true.

**Independent Test**: Run a sequence with a step of the `require-building` shape: a guard that is an `all` of three negated `imageVisible` leaves, `requireDispatch: true`, and a command that finds no detection target. Read the execution subtree. The failure node has a non-empty `conditionTrace.operandResults`.

**Acceptance Scenarios**:

1. **Given** a `requireDispatch` step with a guard of three negated `imageVisible` leaves and a command that dispatches no input, **When** the operator reads the execution subtree, **Then** the failure node (`status: not_executed`, unchanged) has a `conditionTrace` with three operand results, each with `operandType`, image id (`targetRef`), `threshold`, `negate`, `rawResult`, `result`, `score`, `captureId`, and `frameAgeMs`.
2. **Given** the same run, **When** the operator reads the execution log detail, **Then** the step outcome has the same `conditionTrace`.
3. **Given** the same step in a loop body, **When** the operator reads the subtree, **Then** each failure node of the step has the operand results of its own guard evaluation.
4. **Given** a guarded command step that dispatched and has a linked child command entry, **When** the operator reads the subtree, **Then** the command node has the `conditionTrace` of its guard (the same data as in the detail endpoint).
5. **Given** a command step with a linked child command entry and no guard, **When** the operator reads the subtree, **Then** the node has no `conditionTrace` (unchanged).

---

### User Story 2 - An If node shows the operand results of its condition (Priority: P2)

An operator opens the execution log of a run with an `If` step. The `If` node has a `conditionTrace` with one operand result for each leaf that the If condition evaluated. The data that the message shows (OCR read text, OCR confidence, image score, capture id, frame age) is also in the trace.

**Why this priority**: All If nodes (1999 of 1999 in the test) have an empty list. The data is only in free text, so a tool cannot read it.

**Independent Test**: Run a sequence with an `If` step whose condition has an `ocrText` leaf and an `imageVisible` leaf. Read the subtree and the detail. The If node has two operand results.

**Acceptance Scenarios**:

1. **Given** an `If` step with an `imageVisible` leaf, **When** the step runs, **Then** the If node has one operand result with the image id, `threshold`, `negate`, `rawResult`, `result`, `score`, `captureId`, and `frameAgeMs`.
2. **Given** an `If` step with an `ocrText` leaf, **When** the step runs, **Then** the operand result has `readText`, `captureId`, `frameAgeMs`, and `ocrConfidence` as feature 223 defines them.
3. **Given** any `If` step, **When** the step runs, **Then** `finalResult` and `selectedBranch` of the trace are the same as before this feature (`"true"` or `"false"`), and the message text does not change.
4. **Given** an `If` condition whose evaluation fails, **When** the step fails, **Then** the trace has `selectedBranch: "error"` and the operand results of the leaves that were evaluated before the failure.

---

### User Story 3 - A Break node shows the operand results of its condition (Priority: P2)

An operator opens the execution log of a run with a loop that has a conditional `Break` step. Each Break node (outcome `break` or `no_break`) has a `conditionTrace` with the operand results of its break condition.

**Why this priority**: 1656 Break nodes in the test have an empty list. As for If, the data is only in free text.

**Independent Test**: Run a loop with a `Break` step whose condition is an `imageVisible` leaf. Read the subtree. Each Break node has one operand result.

**Acceptance Scenarios**:

1. **Given** a conditional `Break` step whose condition is true, **When** the step runs, **Then** the Break node (outcome `break`) has the operand results of the condition.
2. **Given** a conditional `Break` step whose condition is false, **When** the step runs, **Then** the Break node (outcome `no_break`) has the operand results.
3. **Given** a conditional `Break` step whose condition evaluation fails, **When** the step records `no_break`, **Then** the trace has `selectedBranch: "error"` and the operand results of the leaves evaluated before the failure.
4. **Given** an unconditional `Break` step, **When** the step runs, **Then** the node has no operand results.
5. **Given** any `Break` step, **When** the step runs, **Then** the message text does not change.

### Edge Cases

- A command step that the subtree projection links to a child command entry, but the step record has no condition trace (no guard): the node keeps the condition trace of the child node (normally none). The projection does not add an empty trace.
- A log entry stored before this feature: an If or Break step has no `conditionTrace` attribute, so the reader builds the fallback trace from `conditionResult` with empty lists (unchanged). For a command step with a child entry, the stored step outcome has the trace only if the log was written by 1.12.61 or later; the projection shows it if it is there.
- A step that the runner repeats in a loop: each record takes the pending trace of its own evaluation, because the record takes and removes the pending trace.
- A requireDispatch step whose command retried detection: the trace is from the guard evaluation before the command (the last guard evaluation of that step pass).
- An If or Break condition whose evaluation fails: before this feature, the trace had `failureReason: condition-evaluation-error` (fallback). Now `failureReason` has the failure message of the evaluation (clarify Q3). The step message does not change.
- A short-circuit in a composite If or Break condition: a leaf that the evaluation did not reach has no entry (same rule as feature 223).
- An If or Break condition with only plain leaves (for example `commandOutcome`): each leaf gives an entry with no frame keys (same rule as feature 223).
- An If step or Break step in a dry run, or in a run with no frame gate: frame keys are null (same rule as feature 223).
- A pending trace of an If or Break step must not go to a different step record. The pending trace is keyed by the step key, and the If and Break records use the same key.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: In the execution subtree, a command step node that the projection builds from a linked child command entry MUST have the `conditionTrace` of the step record when the step record has one.
- **FR-002**: FR-001 MUST apply (this list makes the scope of FR-001 explicit) to each command step with a linked child command entry, also a `requireDispatch` failure step (outcome `not_executed`) and a step in a loop body or an If branch.
- **FR-003**: When the step record has no `conditionTrace`, the node MUST keep the trace of the child node (no change). When both have a trace, the node MUST show the trace of the step record. The projection MUST NOT copy other fields of the step record for this feature.
- **FR-004**: The runner MUST collect one operand result for each leaf that the condition of an `If` step evaluates, with the same collector and the same entry format as a step guard of feature 223.
- **FR-005**: The `conditionTrace` of an `If` step MUST keep `finalResult` and `selectedBranch` as today (`"true"`/`"false"` for a result, `"error"` for a failed evaluation) and add the operand results. For `"error"`, `failureReason` MUST hold the failure message of the evaluation.
- **FR-006**: The runner MUST collect one operand result for each leaf that the condition of a conditional `Break` step evaluates, for the outcomes `break`, `no_break`, and `no_break` from an evaluation error.
- **FR-007**: The `conditionTrace` of a conditional `Break` step MUST keep `finalResult` and `selectedBranch` as the fallback trace gives them today (`true`/`"true"`, `false`/`"false"`, `false`/`"error"`) and add the operand results. For `"error"`, `failureReason` MUST hold the failure message of the evaluation.
- **FR-008**: An unconditional `Break` step MUST have no operand results (no change to its record).
- **FR-009**: The message text of If, Break, and command steps MUST NOT change.
- **FR-010**: The detail endpoint (`GET /api/execution-logs/{id}`) and the subtree endpoint (`GET /api/execution-logs/{id}/subtree`) MUST both return the operand results of FR-001 to FR-007.
- **FR-011**: The frame rules of feature 223 (not-before rule, `stale_frame`) MUST NOT change.
- **FR-012**: Operand results for while-loop and repeatUntil block conditions are out of scope. The step-through debugger (`SequenceStepper`) is out of scope.
- **FR-013**: Tests MUST cover the subtree endpoint, not only the detail endpoint.

### Key Entities

- **Condition trace (`conditionTrace`)**: The result of one condition evaluation of a step: `finalResult`, `selectedBranch`, `failureReason`, `operandResults`, `operatorSteps`. Feature 223 defines the format of an operand result.
- **Operand result**: One entry for each evaluated leaf: `operandType`, `targetRef`, `expectedState`, `threshold`, `negate`, `rawResult`, `result`, and for screen leaves `score`, `captureId`, `frameAgeMs` (image) or `readText`, `captureId`, `frameAgeMs`, `ocrConfidence` (OCR).
- **Step record**: The record of one step that the runner makes during a run. It holds the condition trace of the step.
- **Step outcome**: The record of one step in the stored execution log. The service makes it from the step record. The detail endpoint returns it, and the subtree endpoint builds nodes from it.
- **Execution tree node**: One node of the subtree endpoint. A command step node with a linked child command entry is built from the child entry and the step record.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: For the `require-building` shape, the failure node in the execution subtree has 3 operand results (one for each negated `imageVisible` leaf) instead of no `conditionTrace`.
- **SC-002**: 100% of `If` nodes whose condition has at least one leaf that the evaluation reached have a non-empty `operandResults` list (before: 0 of 1999).
- **SC-003**: 100% of conditional `Break` nodes whose condition has at least one reached leaf have a non-empty `operandResults` list (before: 0 of 1656).
- **SC-004**: 0 changes to the message text of If, Break, and command steps in the existing tests.
- **SC-005**: Each guarded command node in the subtree has the same `conditionTrace` as the same step in the detail endpoint.

## Assumptions

- The root cause analysis in the issue is correct. A read of master 416bd53 confirmed it (see Background).
- The service already writes `step.ConditionTrace` to the `conditionTrace` attribute of If and Break step detail items. Thus no service change is necessary for If and Break when the runner puts the trace on the step record.
- The entry format of operand results is the format of feature 223. No new keys are added.
- The API types of the web UI already have `conditionTrace.operandResults`. This feature does not change the web UI.
