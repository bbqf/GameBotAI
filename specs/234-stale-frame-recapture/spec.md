# Feature Specification: When the frame is stale, get a new capture. Do not fail the step at once (B-053)

**Feature Branch**: `234-stale-frame-recapture`  
**Created**: 2026-12-15  
**Status**: Implemented  
**Input**: User description: "Fix B-053: when the frame is stale, get a new capture. Do not fail the step at once. Issue #465: a condition that finds only an old frame fails its step with `stale_frame`. The platform does not take a new capture. Closes #465."

## Background

The frame gate (feature 197, feature 223, issue #453) refuses a frame for a condition leaf when the frame is older than the age limit, or when the frame was captured before the end of the previous step (the not-before time). This rule is correct.

Before it refuses the frame, the gate waits passively for the capture loop to give a new frame. The wait limit is the frame age limit `max(FrameMaxAgeMs, 2 x capture interval)`, which is 5000 ms by default. The gate does not ask the capture loop for a new capture. When no new frame comes in that time, the leaf fails with `stale_frame` at once, and the step and the run fail.

Evidence: `PNS.GatherResources`, Exo, 2026-12-10 17:14 UTC, execution log `25e41fc2b7fd4dc08cc552c3d696126f`. Step `home-6` read the frame `aee1e890acdc47c89a72a4f26099db5f` (`ageMs` 4), and its condition skipped the step. The next step, `down-6`, has the step condition `imageVisible pns-gather-search`. It got the same frame, and the leaf failed:

```
"selectedBranch": "error",
"operandResults": [{ "targetRef": "pns-gather-search", "score": null,
  "captureId": "aee1e890acdc47c89a72a4f26099db5f", "frameAgeMs": 6193,
  "failureReason": "stale_frame: the frame aee1e890acdc47c89a72a4f26099db5f is 6193 ms old (captured before the end of the previous step)." }]
```

No new frame came for approximately 6 s. The trace does not show that the platform waited, or for how long. One run in approximately 1600 runs in 24 hours failed for this cause. A sequence cannot handle the error, because it occurs in the condition evaluation, before a step of the sequence can react.

## Clarifications

### Session 2026-12-15

- Q: Which condition leaves get the new behavior? → A: All the leaves that read the screen through the frame gate: `imageVisible` (one image or a list of images) and `ocrText`. Rationale: both leaves use the same gate and fail with the same `stale_frame` reason, so one rule for both prevents a second form of the same problem.
- Q: What does "request a new capture" mean when the capture loop is active? → A: The gate tells the capture loop of the session to start its next capture at once, and not at the end of the capture interval. When a capture is in progress, the loop does not start a second capture. When the loop is paused for idle time (feature 229), the request starts it again. Rationale: one unfinished capture for each device (feature 121) stays the rule, and the request makes the wait shorter.
- Q: What is the bounded time, and where is it configured? → A: The new setting `Service:DeviceLiveness:StaleFrameWaitMs`. The default is 10000 ms, the minimum is 0, and the maximum is 60000 ms. The wait limit of a leaf is `max(effective frame age limit, StaleFrameWaitMs)`. The value 0 gives the limit of today (the effective frame age limit only). Rationale: the same section holds `FrameMaxAgeMs` and `TransparentWaitMs`; 10 s is longer than the 6 s gap of the evidence, and it is shorter than the capture time limit plus one interval in most cases.
- Q: Which fields show the wait in the trace? → A: The operand result of a screen leaf gets `frameWaitMs` (the time that the leaf waited for an admissible frame, in milliseconds) and `frameWaitLimitMs` (the wait limit). Both are omitted when the leaf did not wait. The `stale_frame:` message adds the wait time, the limit, and a remediation hint (FR-008). The `imageVisible` step log line of the leaf also shows the wait. Rationale: the issue asks for the wait or the limit in the trace, and omitted fields keep the traces of the normal case the same.
- Q: How does the new wait work with the transparent wait of feature 232? → A: The transparent rule does not change. When the newest capture is transparent, the limit is `max(effective frame age limit, StaleFrameWaitMs, TransparentWaitMs)`, and a failure keeps the `capture_transparent:` reason. Rationale: feature 232 must keep its own reason, and the longest of the limits prevents a shorter failure than today.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - A condition gets a new frame and does not fail at once (Priority: P1)

An operator runs a scheduled sequence. A step ends, and the next step has an `imageVisible` step condition. The newest frame in memory is from before the end of the previous step, and the capture loop gives no new frame for some seconds. The condition does not fail at once. The platform asks the capture loop for a new capture and waits for it, up to the stale-frame wait limit. When a new frame comes, the condition is evaluated on it, and the step continues as normal.

**Why this priority**: This is the cause of the failed run of the issue. A failed run loses its booking for the day.

**Independent Test**: Use a test frame source whose newest frame is from before the not-before time, and give a new frame after 7 s. Evaluate an `imageVisible` leaf with the default settings. Make sure that the leaf evaluates the new frame and reports its real score, and that no `stale_frame` error occurs.

**Acceptance Scenarios**:

1. **Given** a run with a step condition `imageVisible`, **When** the newest frame is from before the end of the previous step and a new frame comes 7 s later, **Then** the leaf evaluates the new frame, reports its score and `captureId`, and the step continues as normal.
2. **Given** the same run with an `ocrText` leaf, **When** a new frame comes 7 s later, **Then** the leaf reads the text of the new frame and gives a normal result.
3. **Given** a stale frame, **When** the leaf starts its wait, **Then** the capture loop gets a request for a new capture, and the next capture starts with no wait for the rest of the capture interval.
4. **Given** a leaf whose frame becomes unusable between the wait and the read, **When** time is left in the wait limit, **Then** the leaf waits again and reads again, and it does not fail at once.

---

### User Story 2 - A step still fails when no new frame comes (Priority: P1)

The capture loop gives no new frame for longer than the wait limit, for example because the device does not answer. The condition fails with `stale_frame`, as it does now. The frame gate continues to refuse the old frame.

**Why this priority**: The frame gate protects the run from a decision on an old screen. The fix must not weaken it.

**Independent Test**: Use a test frame source that gives no new frame. Evaluate a leaf with a wait limit of 2 s. Make sure that the leaf fails with `stale_frame` after approximately 2 s and that it does not evaluate the old frame.

**Acceptance Scenarios**:

1. **Given** no new frame in the wait limit, **When** the limit ends, **Then** the leaf fails with a message that starts with `stale_frame:`, and the step reports the error as now.
2. **Given** a frame from before the end of the previous step, **When** the leaf evaluates, **Then** the leaf never uses that frame for a result, also not for a negated leaf.
3. **Given** `StaleFrameWaitMs = 0`, **When** no new frame comes, **Then** the leaf fails after the effective frame age limit, as it does today.
4. **Given** the run is stopped during the wait, **When** the stop comes, **Then** the wait ends at once and the leaf does not report `stale_frame`.

---

### User Story 3 - The trace shows the wait (Priority: P2)

An operator reviews a run in the execution log. For each screen leaf that waited for a new frame, the condition trace shows how long the leaf waited and the wait limit. For a leaf that failed, the failure reason also tells the wait and the limit.

**Why this priority**: Without this data, an operator cannot tell a long capture gap from a gate error, and cannot tune the limit.

**Independent Test**: Run a condition that waits 3 s for a new frame, and one that fails after the limit. Read the operand results. Make sure that each shows `frameWaitMs` and `frameWaitLimitMs`, and that the failure reason names the wait and the limit.

**Acceptance Scenarios**:

1. **Given** a leaf that waited 3 s and then evaluated a new frame, **When** the operator opens the trace, **Then** its operand result shows `frameWaitMs` (approximately 3000) and `frameWaitLimitMs` (10000), with the `captureId` and `frameAgeMs` of the new frame.
2. **Given** a leaf that failed after the limit, **When** the operator opens the trace, **Then** its operand result shows `frameWaitMs` and `frameWaitLimitMs`, and the `failureReason` has the form `stale_frame: the frame <id> is <n> ms old (captured before the end of the previous step); no new frame in <w> ms (limit <l> ms). Check the screen capture of the device, or increase Service:DeviceLiveness:StaleFrameWaitMs.`
3. **Given** a leaf that did not wait, **When** the operator opens the trace, **Then** its operand result has no `frameWaitMs` and no `frameWaitLimitMs`.

---

### Edge Cases

- No frame exists at all (the loop has no frame yet, or an idle pause removed it). A missing frame never reads as "absent" (feature 223). The leaf requests a new capture and waits in its wait limit, as for a stale frame. When no frame comes, the leaf fails with `stale_frame` and the frame id `none`.
- The newest capture is transparent (feature 232). The transparent rule and its `capture_transparent` reason do not change. The limit is the longest of the three limits.
- A capture is in progress when the leaf requests a new capture. The loop does not start a second capture. The leaf waits for the result of the capture in progress.
- The capture loop is paused for idle time (feature 229). The request starts it again.
- The new capture has the same bytes as the old frame after a failed capture, so the loop keeps it as a stale repeat with the old capture time (feature 197). The gate continues to refuse it, and the leaf continues to wait in its limit.
- A composite condition has some screen leaves. Each leaf that waits counts its own wait time. A new frame that one leaf got is fresh for the next leaves of the same evaluation, so they do not wait again.
- A list of images (`imageIds`, feature 180). The first check waits; the next checks of the same list use the same new frame.
- A run with no session or a dry-run has no frame gate. Nothing changes for it.
- A wait step (wait for an image) and a trigger do not use this path. They do not change.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The frame gate MUST continue to refuse a frame that was captured before the end of the previous step, or that is older than the effective frame age limit. A screen leaf MUST NOT use a refused frame for a result.
- **FR-002**: When the frame gate refuses the frame for an `imageVisible` or `ocrText` leaf in a sequence run, the system MUST request a new capture from the capture loop of the session, and it MUST wait for an admissible frame. The wait MUST check again at each capture interval. This applies to each condition that the step condition evaluator evaluates in a run with a frame gate: step conditions, If and Break conditions, and the conditions of while loops and repeatUntil loops. After an unusable read, each new wait of the same check MUST send one more capture request.
- **FR-003**: A request for a new capture MUST make the capture loop start its next capture at once, and not at the end of the capture interval. It MUST NOT start a second capture while a capture of the same device is in progress (feature 121). It MUST start a loop that is paused for idle time (feature 229).
- **FR-004**: The wait limit of a leaf MUST be `max(effective frame age limit, StaleFrameWaitMs)`. When the newest capture is transparent, it MUST be `max(effective frame age limit, StaleFrameWaitMs, TransparentWaitMs)`.
- **FR-005**: The setting `Service:DeviceLiveness:StaleFrameWaitMs` MUST configure the stale-frame wait. The default is 10000 ms, the minimum is 0, and the maximum is 60000 ms. The value 0 MUST give the wait limit of today (the effective frame age limit).
- **FR-006**: When an admissible frame comes in the wait limit, the leaf MUST evaluate that frame and give its normal result. The step MUST continue as normal, with no `stale_frame` error.
- **FR-007**: When the frame read by a leaf is unusable after the read (the frame became stale between the wait and the read), and time is left in the wait limit, the leaf MUST wait again and read again. The time of all waits of one check MUST count against one wait limit.
- **FR-008**: When no admissible frame comes in the wait limit, the leaf MUST fail with the reason `stale_frame`, as now. The message MUST start with `stale_frame:` and MUST include the wait time, the wait limit, and a remediation hint (check the screen capture of the device, or increase `Service:DeviceLiveness:StaleFrameWaitMs`). When the newest capture is transparent, the leaf MUST fail with `capture_transparent:` as in feature 232.
- **FR-009**: The operand result of a screen leaf that waited MUST include `frameWaitMs` (integer, the total wait of the check in milliseconds) and `frameWaitLimitMs` (integer, the wait limit). The operand result MUST omit both fields when the leaf did not wait. The `imageVisible` log line of the check MUST show the wait time when the check waited. An `ocrText` leaf shows the wait only in its operand result.
- **FR-010**: A stop or a cancel of the run MUST end the wait at once.
- **FR-011**: The system MUST NOT add a stale-frame handling at the sequence level. Wait steps (wait for an image), triggers, and readers outside a sequence run MUST NOT change. Their existing tests MUST pass with no change.
- **FR-012**: The documentation of the setting (API schema of the device liveness options, `docs/architecture.md`, and the configuration documentation) MUST describe the stale-frame wait, the capture request, and the new trace fields.

### Key Entities

- **Frame gate**: The rule of feature 197 and feature 223 that refuses a stale frame for a screen leaf of a sequence run. It does not change.
- **Stale-frame wait**: The bounded wait of a screen leaf for an admissible frame after the gate refused the frame. It includes a request for a new capture.
- **Capture request**: A signal from the gate to the capture loop of a session to start its next capture at once.
- **Stale-frame wait limit** (`StaleFrameWaitMs`): The configured bound of the stale-frame wait. The default is 10 s.
- **Wait trace fields**: `frameWaitMs` and `frameWaitLimitMs` in the operand result of a screen leaf.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: In a test with capture gaps of up to 9 s after the end of a step, 0 screen leaves fail with `stale_frame` with the default settings, and 100% of the leaves evaluate the new frame.
- **SC-002**: In a test with no new frame, 100% of the screen leaves fail with `stale_frame` within the wait limit plus one capture interval.
- **SC-003**: 0 screen leaves give a result from a frame that the gate refused.
- **SC-004**: 100% of the screen leaves that waited show `frameWaitMs` and `frameWaitLimitMs` in the trace, and 100% of the leaves that did not wait show neither field.
- **SC-005**: After a capture request, the next capture starts within 100 ms when no capture is in progress.

## Assumptions

- The root cause of the capture gap (a slow or blocked capture on the device) is not in the scope. The fix makes the condition evaluation tolerate a gap up to the limit.
- 10 s is a sufficient default. The evidence shows a gap of approximately 6 s. An operator can change the limit in the configuration.
- A longer wait makes a step slower only when the capture loop gives no new frame. In the normal case, a new frame comes within one capture interval, and the step time does not change.
- The web UI does not change. The execution log viewer shows the new operand fields as it shows the other fields. This feature has no new web UI, so a phone support level does not apply.

## Non-Goals

- Remove or weaken the frame gate rule that refuses a frame older than the end of the previous step.
- Add handling for this error at the sequence level.
- Change wait steps, triggers, or the screenshot endpoint.
- Change the PNS sequences. They are in another repository.
