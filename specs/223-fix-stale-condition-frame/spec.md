# Feature Specification: An imageVisible condition after a detecting WaitForImage reads a current frame, and the condition trace shows each operand result

**Feature Branch**: `223-fix-stale-condition-frame`  
**Created**: 2026-12-06  
**Status**: Implemented (iterated by 224, 234)  
**Input**: GitHub issue #453 (bug), B-050: "imageVisible after a detecting WaitForImage reads a stale frame; conditionTrace has no operand result". Closes #453.

## Background

A sequence step can have a guard (the step condition). An `imageVisible` leaf of the guard reads the screen of the session and compares it with a reference image. An `ocrText` leaf reads the text of a screen region.

Feature 197 added a frame freshness gate. Before a condition reads the screen, the gate waits until the frame in memory is not older than a limit (`max(FrameMaxAgeMs, 2 x capture interval)`). This rule uses only the age of the frame. It does not compare the frame time with the time when the previous step ended. Thus a frame that is "fresh" by age can still be older than the end of the previous step.

The execution log of a sequence step shows a `conditionTrace`. For a step guard, the service builds this trace from one value (`conditionResult`). The trace then has an empty `operandResults` list. The log cannot show which frame each leaf read, what it scored, or which threshold it used.

Measured cases (production queues, service 1.12.58 and 1.12.59):

1. `PNS.TrainTroops`, 2026-12-06 02:16 UTC, execution `20c7fb92fbce41718b8333188d770c75`. The `WaitForImage` step `p1-input-rider` detected `pns-troop-input-ok` (`bestScore` 1.000, capture `09791ef5ad7e4ea59acc1ab0289f01d5`). The next step `p1-fail-input-rider` has the guard `all(NOT commandOutcome(p1-field-rider, skipped), NOT imageVisible(pns-troop-input-ok, 0.85))` and `requireDispatch: true`. Its guard read the image as absent, the step ran its command, and the run failed (`requires dispatch but detection_failed_after_3_retries`). The input box stays open until the user taps OK, and nothing between the two steps taps or closes it.
2. `PNS.Nanoweapon`, 2026-12-05 15:52 UTC, execution `32a67382c9fe485db7d731cf567880f6`. `wait-menu` detected `pns-nano-menu-item` at 15:52:29.6. `require-menu` (a `requireDispatch` step on `NOT imageVisible(pns-nano-menu-item)`) read the image as absent at 15:52:32.3 and failed the run. A screenshot at 15:52:32 shows the menu (local match score 0.966).
3. `PNS.Nanoweapon`, 2026-12-05 15:36 UTC: the same pattern.
4. Related (issue comment): `PNS.GatherResources`, 2026-12-06 16:17 UTC, execution `23247384da564e3da2f10251b92ae908`. Two `ocrText` reads of the same region with the same pattern, about 0.6 s apart, on a screen that did not change. The first read matched; the second read was empty. The log does not show the frame or the OCR confidence of the empty read.

Impact: a run fails after the screen arrived. A daily task then gets no success, and its retry repeats work (for example, `PNS.EnhanceChip` enhanced two times and used one more material).

## Clarifications

### Session 2026-12-06

- Analyze loop 1 (C1): FR-011 named "list and detail". The step outcomes with `conditionTrace` are returned by the log detail only, so FR-011 now names the detail and the subtree endpoints.
- Analyze loop 1 (U2): a nested run has its own not-before time (see Edge Cases).
- Analyze loop 1 (D1): FR-001, FR-003, and FR-011b overlap on purpose. FR-001 and FR-003 give the behaviour; FR-011b gives the scope limit. No merge.

- Q: Does the not-before rule also apply to the detection passes of a `WaitForImage` step and to the detection retries of a dispatched command? → A: No. It applies only to the condition leaves that read the screen (`imageVisible`, `ocrText`) in step guards, Loop, If, and Break conditions. Rationale: a `WaitForImage` step already polls new frames until it detects; the issue names only condition reads; a smaller scope keeps the change safe.
- Q: Which names do the new operand result fields use? → A: Keep the existing keys (`operandType`, `targetRef`, `expectedState`, `threshold`, `result`) and add camelCase keys: `negate`, `rawResult`, `score`, `captureId`, `frameAgeMs`, `readText`, `ocrConfidence`, `failureReason`. Rationale: the flow-graph trace already uses the existing keys, so readers of the log keep working; new keys are additive.
- Q: Is a clock tolerance needed between the frame stamp and the step end time? → A: No. Both use the system clock of the service, and the rule is "frame capture time >= not-before time" with no tolerance. Rationale: the capture loop and the runner run in one process with one clock (feature 197 uses the same clock for the age rule).
- Q: Does the failure message of a `requireDispatch` step get the score and the capture id too? → A: No. The step message stays as it is; the operand results of the `conditionTrace` hold the score and the capture id. Rationale: the issue accepts a non-empty `operandResults` as the fix; changing message texts can break log readers on the authoring side.
- Q: What does the trace show for the OCR confidence when the OCR engine gives no confidence? → A: `ocrConfidence: null`. When the engine gives a confidence for the read, the trace shows the same value and scale as `POST /api/ocr/read` gives for the same read. Rationale: the issue says "where the OCR engine supplies one"; engine accuracy is out of scope.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - An imageVisible guard after a detecting WaitForImage reads a frame from after that step (Priority: P1)

A sequence author puts a `WaitForImage` step for image X before a step whose guard contains `imageVisible X` (negated or not). The guard must read a frame that the capture made at or after the end of the `WaitForImage` step. While the screen still shows X, the guard reads X as visible.

**Why this priority**: This is the measured production failure. It fails runs that are correct and makes daily tasks repeat work.

**Independent Test**: Run a sequence with a `WaitForImage` step for X, then a `requireDispatch` step with the guard `NOT imageVisible(X)`. Make the frame in memory older than the end of the `WaitForImage` step, but not older than the age limit. The guard must wait for a newer frame and read X as visible, so the step is skipped and the run does not fail.

**Acceptance Scenarios**:

1. **Given** a `WaitForImage` step that detected X, and a screen that still shows X, **When** the next step evaluates `imageVisible X`, **Then** the guard reads a frame captured at or after the end of the `WaitForImage` step, and the leaf is true.
2. **Given** the same sequence, **When** the guard is `NOT imageVisible X` on a `requireDispatch` step, **Then** the guard is false, the step is skipped, and the run does not fail.
3. **Given** a frame in memory that is fresh by age but older than the end of the previous step, **When** a guard with an `imageVisible` leaf is evaluated, **Then** the guard waits for a newer frame. It does not evaluate the older frame.
4. **Given** that no frame newer than the end of the previous step comes within the wait limit, **When** the guard is evaluated, **Then** the step fails with a `stale_frame` reason, and the message gives the frame id and the frame age. The guard does not silently evaluate the old frame.

---

### User Story 2 - The condition trace of a step guard lists each imageVisible operand result (Priority: P1)

An operator opens the execution log of a run. For each step with a guard, the `conditionTrace` lists one operand result for each leaf that the guard evaluated. For an `imageVisible` leaf, the result gives the image id, the best score, the threshold, the capture id, the frame age, and the leaf result.

**Why this priority**: Without this data, the operator cannot find the cause of a failure such as User Story 1. The issue names it as acceptance criterion 2.

**Independent Test**: Run a sequence with a `requireDispatch` step whose guard has an `imageVisible` leaf. Open the execution log detail of the step. The `conditionTrace.operandResults` list is not empty and has the fields above.

**Acceptance Scenarios**:

1. **Given** a step whose guard is a single `imageVisible` leaf, **When** the guard is evaluated, **Then** `operandResults` has one entry with the operand type, the image id, the score, the threshold, the capture id, the frame age in milliseconds, the `negate` flag, and the result.
2. **Given** a composite guard (for example `all(NOT commandOutcome(...), NOT imageVisible(...))`), **When** the guard is evaluated, **Then** `operandResults` has one entry for each leaf that the evaluation reached, in the evaluation order. A leaf that the short-circuit did not reach has no entry.
3. **Given** an `imageVisible` leaf with a list of images (any-of), **When** the guard is evaluated, **Then** `operandResults` has one entry for each image that the leaf checked.
4. **Given** a guard that fails with `stale_frame`, **When** the operator opens the log, **Then** the trace has the operand entries that the evaluation made before the failure, and the `failureReason` of the trace gives the stale frame message.

---

### User Story 3 - The condition trace shows the frame and confidence of an ocrText read (Priority: P2)

An operator opens the execution log of a step whose guard has an `ocrText` leaf. The operand result of the leaf gives the capture id, the frame age, the read text, and the OCR confidence (when the OCR engine supplies one).

**Why this priority**: This is the related case of the issue comment. It is diagnostics only and does not change a run result.

**Independent Test**: Run a sequence with a step whose guard has an `ocrText` leaf. Open the execution log detail. The operand result of the `ocrText` leaf has the capture id, the frame age, and the confidence field.

**Acceptance Scenarios**:

1. **Given** a guard with an `ocrText` leaf, **When** the guard is evaluated, **Then** the operand result gives the region, the pattern or expected text, the read text, the capture id, the frame age in milliseconds, the OCR confidence (or null when the engine does not supply one), the failure reason (if any), and the result.
2. **Given** two `ocrText` reads of the same region in one run, **When** the second read is empty, **Then** each read has its own operand result with its own capture id and frame age, so the operator can compare the two reads.

---

### Edge Cases

- The first step of a run has a guard. There is no previous step, so the "not older than the end of the previous step" rule uses the start of the run.
- The previous step did not use the screen (for example, a delay or a command with no detection). The rule still uses the end of the previous step, because the screen can change during any step.
- A run with no session or with no capture service (dry-run, step-through with no device). There is no frame gate, as before. The operand results still list each leaf, with null frame fields.
- The capture loop stops (device gone). The wait ends at the limit, and the guard fails with `stale_frame`, as in feature 197.
- A guard that has only non-screen leaves (`commandOutcome`, `parameter`, `lastRun`). It does not wait for a frame. Its operand results list these leaves with their type, target, expected state, and result, and no frame fields.
- Loop, If, and Break conditions use the same leaf code. They get the same frame rule. They do not get the new operand results (FR-006).
- A step-through run uses the same leaf code as a real run, so it gets the same rule and trace.
- An old log entry stored before this change has no operand results. The log view shows it as before.
- A step that runs another sequence (a nested run) pushes its own frame gate when the nested run has a session. The not-before time of the nested run starts at the nested run start, and the records of the nested run move it. When the nested run ends, the outer gate is current again, and the record of the outer step moves the outer not-before time.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Before an `imageVisible` leaf reads the screen, the system MUST make sure that the frame in memory was captured at or after the end of the previous step of the run (the "not-before" time), and that it is not older than the existing age limit.
- **FR-002**: If the frame in memory is older than the not-before time, the system MUST wait for a newer frame, for not more than the existing freshness limit of feature 197.
- **FR-003**: If no frame at or after the not-before time comes within the limit, the system MUST fail the condition with the existing `stale_frame` failure. The message MUST give the frame id and the frame age. The system MUST NOT evaluate the older frame.
- **FR-003a**: In a run with a frame gate, an `imageVisible` check that gets no frame at all MUST fail with `stale_frame` (`the frame none`). It MUST NOT read as "absent". (Research R-001: with no ambient device and two sessions, the screen source gives no frame.)
- **FR-004**: The not-before time MUST be the end of the previous step of the run (including a `WaitForImage` step, an Action step, a command step, a Loop, an If, a Break, and a reschedule step). The end of a step is the time when the run adds the record of that step. For the first step of a run, it MUST be the start of the run.
- **FR-005**: An `ocrText` leaf MUST use the same not-before rule as an `imageVisible` leaf.
- **FR-006**: The `conditionTrace` of each step guard (the step `condition` of an Action, command, or Loop step, also in the step-through mode) MUST list one operand result for each leaf that the evaluation reached, in evaluation order. The conditions of If, while-Loop, and Break steps get the not-before rule (FR-001 to FR-005) but no new trace field, because their records have no `conditionTrace` today.
- **FR-007**: The operand result of an `imageVisible` leaf MUST give: operand type, image id, threshold (`minSimilarity`, or the default that the evaluation used), best score (or null when no score was made), capture id (or null), frame age in milliseconds (or null), `negate` flag, and the leaf result before and after `negate`.
- **FR-008**: The operand result of an `ocrText` leaf MUST give: operand type, region, pattern or expected text, parser (if any), read text, capture id, frame age in milliseconds, OCR confidence (or null when the engine does not supply one), failure reason (or null), `negate` flag, and the result.
- **FR-009**: The operand result of each other leaf type (`commandOutcome`, `commandStepOutcome`, `matchedImage`, `parameter`, `lastRun`) MUST give at least: operand type, target (step ref, image id, parameter name, or sequence), expected state or value, `negate` flag, and the result.
- **FR-010**: When a guard fails with an error (for example `stale_frame`), the trace MUST keep the operand results that the evaluation made before the error, and `failureReason` MUST give the error message.
- **FR-011**: The execution log API (the log detail `GET /api/execution-logs/{id}` and the subtree `GET /api/execution-logs/{id}/subtree`, which hold the step outcomes) MUST return the operand results of FR-006 to FR-010 in `conditionTrace.operandResults`. A stored log entry with no operand results MUST still load, with an empty list.
- **FR-011a**: The operand result MUST keep the existing keys (`operandType`, `targetRef`, `expectedState`, `threshold`, `result`) and add these camelCase keys where they apply: `negate`, `rawResult` (the leaf result before `negate`), `score`, `captureId`, `frameAgeMs`, `readText`, `ocrConfidence` (the engine value, or null), `failureReason`, and for `ocrText` also `region` and `parser`.
- **FR-011b**: The not-before rule MUST apply only to condition leaves that read the screen (`imageVisible`, `ocrText`). It MUST NOT change the detection passes of a `WaitForImage` step or the detection retries of a dispatched command. The rule compares the frame capture time with the not-before time with no tolerance (both use the system clock of the service).
- **FR-011c**: The failure message of a step (for example a `requireDispatch` failure) MUST NOT change. The score and the capture id are in the operand results only.
- **FR-012**: The system MUST NOT change the template matching algorithm, the thresholds, the OCR engine, or the result of a leaf for the same frame.
- **FR-013**: The existing step log lines of feature 197 (`imageVisible(<id>) capture=<id> ageMs=<n> score=<s>`) MUST stay.

### Key Entities

- **Not-before time**: The time when the previous step of the run ended. A frame that a condition reads must be captured at or after this time.
- **Operand result**: One entry in `conditionTrace.operandResults` for one evaluated leaf. It has the leaf type, the target, the threshold or expected value, the leaf result, and, for a screen leaf, the frame data (capture id, frame age) and the score or OCR confidence.
- **Condition trace**: The existing record of a guard evaluation: final result, selected branch, failure reason, operand results, and operator steps.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: In a test that reproduces the measured case (a `WaitForImage` step detects X, then a `requireDispatch` step with `NOT imageVisible X`, and a frame in memory that is older than the end of the `WaitForImage` step), the run does not fail in 100% of the test runs.
- **SC-002**: In 100% of the test runs, a guard never evaluates a frame captured before the end of the previous step. It reads a newer frame or it fails with `stale_frame`.
- **SC-003**: For 100% of evaluated step guards with at least one leaf, the execution log shows a non-empty `operandResults` list.
- **SC-004**: For each `imageVisible` operand result, the operator can read the image id, the score, the threshold, the capture id, and the frame age from the log, with no other tool.
- **SC-005**: For each `ocrText` operand result, the operator can read the capture id, the frame age, and the confidence field from the log.
- **SC-006**: The wait that the not-before rule adds is not more than the existing freshness limit for each guard.

## Assumptions

- The capture loop stamps each frame with the time of capture. This stamp is the "capture time" of the not-before rule.
- The end of a step is the time when the runner records the step result, before the inter-step delay. The inter-step delay only makes the wait shorter.
- The OCR engine of the service may not give a confidence for each read. In that case the confidence field is null. Engine accuracy is not in scope.
- A new endpoint that serves a capture by id is optional in the issue. This feature does not add it. The capture id and the frame age in the trace are sufficient.
- The authoring-side task definitions (`PNS.*`) are in a different repository and do not change.
- The web UI shows `conditionTrace` data as it shows it today. This feature does not change the web UI layout.
