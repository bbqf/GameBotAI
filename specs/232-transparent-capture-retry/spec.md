# Feature Specification: Discard a fully transparent emulator capture and capture again (B-052)

**Feature Branch**: `232-transparent-capture-retry`  
**Created**: 2026-12-15  
**Status**: Implemented (iterated by 234, 238)  
**Input**: User description: "Discard a fully transparent emulator capture and capture again (B-052). Issue #462: a screenshot is sometimes a fully transparent frame, and every condition then scores 0. Treat a fully transparent capture as no capture. Do not report a score of 0 for it. Closes #462."

## Background

Sometimes the emulator gives a screenshot that is fully transparent. The frame is 540 x 960, RGBA, and each pixel is (0, 0, 0, 0). The PNG file of such a frame is 2105 bytes. A normal frame is approximately 300 KB to 1.2 MB.

A period of transparent captures can continue for up to 20 s. In one case, the total was approximately 23 minutes in 4 runs. The periods occur between 02:10 and 02:50 UTC, on all four emulators, on one emulator at a time.

Each `imageVisible` check on a transparent frame scores exactly 0. On a real game frame, the lowest score of these images is approximately 0.3. Thus a wait times out, an arrival check fails, and a recovery step presses BACK on a correct screen. In one review, 9 runs of `PNS.TrainTroops` failed for this cause. The endpoint `GET /api/emulator/screenshot` also returns the transparent frame.

The root cause is in the emulator or on the host. This feature does not repair the root cause. The platform must continue to operate correctly when it gets a transparent frame.

## Clarifications

### Session 2026-12-15

- Q: When the newest capture is transparent, can a step use the newest normal frame? → A: Yes, when that frame passes the frame gate of feature 197 and feature 223 (age limit and not-before time). The step waits only when no admissible normal frame exists. Rationale: the normal frame shows the screen at a valid time, and this keeps one gate for all frame reads.
- Q: Does the transparent wait limit extend the timeout of a wait step? → A: No. A wait step keeps its own timeout and continues to read normal captures in it. The transparent wait limit applies to a step that reads one frame (a condition or an image detection) and to the screenshot endpoint. Rationale: a wait step already polls, and a longer timeout changes the timing of existing sequences.
- Q: How does a transparent capture change the device liveness data? → A: It is a completed capture with no change. The capture stall check does not fire, and the unchanged time continues to increase. Rationale: the device answered, so it is not stalled. A very long transparent period then gives the existing stale state after `StaleLimitMs` (default 5 min), which is correct for a device that gives no image.
- Q: Where is the transparent wait limit configured? → A: `Service:DeviceLiveness:TransparentWaitMs`, default 10000, minimum 0. The value 0 turns off the wait: the step fails at once with `capture_transparent`. Rationale: the other frame limits are in the same section.
- Q: Which fields does the step record use? → A: `transparentCaptureCount` (integer) and `transparentWaitMs` (integer), both omitted when no transparent capture occurred. A failed step has a message that starts with `capture_transparent:`, the same form as `stale_frame:`. Rationale: same pattern as the fields of feature 197.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - A sequence step does not read a transparent frame (Priority: P1)

An operator runs a scheduled sequence on an emulator at night. For some seconds, the emulator gives only transparent captures. The steps of the sequence (conditions, image detections, and waits) do not read these captures. They wait for the next capture that is not transparent and then evaluate it. The run then continues as if the transparent period did not occur.

**Why this priority**: This is the cause of the failed runs every night. A daily task can lose its day, and a run that reads 0 for its booking books its fallback.

**Independent Test**: Use a test capture source that gives some transparent frames between normal frames. Run a sequence with an `imageVisible` condition and a wait. Make sure that no step reads a transparent frame and that no step reports a score of 0 from a transparent frame.

**Acceptance Scenarios**:

1. **Given** a run with an `imageVisible` condition, **When** the newest capture is transparent and a normal capture comes 2 s later, **Then** the condition evaluates the normal capture and reports its real score.
2. **Given** a wait for an image that is on the screen, **When** the captures during the wait are transparent for some seconds, **Then** the wait finds the image on the first normal capture after the transparent period, in its timeout.
3. **Given** a step that detected an image at 0.999, **When** the next capture is transparent, **Then** the next step does not report a score of 0 for that image.
4. **Given** a condition, **When** all captures stay transparent for longer than the transparent wait limit, **Then** the step fails with a message that starts with `capture_transparent:`, and it does not report a score of 0.

---

### User Story 2 - The run log shows the transparent captures (Priority: P2)

An operator reviews a run that was slow or that failed. The step log shows that the step discarded transparent captures, how many it discarded, and for how long it waited. The operator can thus see that the emulator gave transparent frames, and can tell this cause from an unknown screen.

**Why this priority**: Without this record, a transparent period is not visible in a review. The fix of User Story 1 can hide the problem, so the record is necessary for diagnosis.

**Independent Test**: Run a sequence with a test capture source that gives transparent frames. Read the execution log of the run. Make sure that the step record shows the `capture_transparent` event with the count and the wait time.

**Acceptance Scenarios**:

1. **Given** a step during which 3 transparent captures occurred, **When** the operator opens the execution log, **Then** the step record shows the event `capture_transparent`, the count 3, and the wait time in milliseconds.
2. **Given** a condition step that failed because all captures stayed transparent, **When** the operator opens the execution log, **Then** the message of the step starts with `capture_transparent:`, and the condition trace entry of the leaf shows the `captureId` and `frameAgeMs` of the last normal frame, if one exists.
3. **Given** a wait step that timed out while the newest capture was transparent, **When** the operator opens the execution log, **Then** the step record shows `staleReason = capture_transparent`, and `captureId` and `frameAgeMs` of the last normal frame that a pass read, if one exists.
4. **Given** a step with no transparent capture, **When** the operator opens the execution log, **Then** the step record shows no `capture_transparent` data.

---

### User Story 3 - The screenshot endpoint does not return a transparent frame (Priority: P3)

A client (for example the web UI image cropper or an outside review tool) calls `GET /api/emulator/screenshot`. The endpoint does not return a transparent frame as a normal screenshot. It returns the newest normal frame and tells the client that transparent captures came after it. If no normal frame is available in the transparent wait limit, it returns a clear error.

**Why this priority**: Fewer clients use this endpoint for decisions than the sequence steps. But an operator can crop a transparent reference image from it, and an outside tool reads it for evidence.

**Independent Test**: Call the endpoint with a test capture source that gives a transparent frame after a normal frame. Make sure that the response is the normal frame and that a response header tells that the newest capture was transparent.

**Acceptance Scenarios**:

1. **Given** a session whose newest capture is transparent and whose earlier capture is normal, **When** a client calls `GET /api/emulator/screenshot`, **Then** the response is the normal frame, and the header `X-Capture-Transparent` is `true`.
2. **Given** a session whose newest capture is normal, **When** a client calls the endpoint, **Then** the header `X-Capture-Transparent` is `false`.
3. **Given** a session with no normal frame, **When** all captures stay transparent for the transparent wait limit, **Then** the endpoint returns the error `capture_transparent` with status 503 and a remediation hint.

---

### Edge Cases

- A frame is transparent in most pixels, but one pixel has an alpha value above 0. This frame is not fully transparent. The platform uses it as a normal frame, with no change to the scoring.
- A frame has no alpha channel (for example RGB). This frame is never fully transparent.
- A frame is fully transparent but its size is not 540 x 960, or its PNG is not 2105 bytes. The platform decides with the pixels, not with the size, so it discards this frame also.
- The first capture of a session is transparent. No normal frame exists. The readers get no frame until a normal capture comes.
- A transparent period starts during a wait. The wait does not stop. It continues to its timeout and reads each normal capture that comes.
- A transparent period is longer than the timeout of a wait. The wait times out with the reason `capture_transparent`, not with a score of 0.
- A capture that is the same as the transparent capture before it does not start the stale repeat rule (feature 197). A transparent capture is not a failed capture and not a new frame.
- The capture loop pauses for idle time (feature 229). A transparent capture is not a frame request and does not change the idle time.
- A trigger or another reader outside a sequence run reads the frame. It also gets no transparent frame, because the capture loop does not keep a transparent capture as the current frame.
- A direct capture (the capture loop is not active) gives a transparent frame. The platform captures again in the transparent wait limit before it returns a frame.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The system MUST identify a capture as fully transparent when each pixel of the capture has the alpha value 0. A capture with no alpha channel is never fully transparent.
- **FR-002**: The system MUST NOT keep a fully transparent capture as the current frame of a session. The current frame stays the newest normal frame. Its capture time and its frame id do not change.
- **FR-003**: The system MUST record, for each session, the count of transparent captures and the time of the newest transparent capture since the newest normal frame.
- **FR-004**: In a sequence run, a step MAY use the newest normal frame when it passes the frame gate of feature 197 and feature 223. When no admissible normal frame exists and the newest capture is transparent, a condition or an image detection MUST wait for a normal capture. It MUST check again at each capture interval, up to the transparent wait limit. A wait step MUST continue to its own timeout, with no extension.
- **FR-005**: The transparent wait limit MUST be configured with `Service:DeviceLiveness:TransparentWaitMs`. The default is 10000 ms, and the minimum is 0. The value 0 turns off the wait.
- **FR-006**: A condition, an image detection, or a wait MUST NOT report a score of 0 that comes from a transparent capture. When no normal capture comes in the transparent wait limit, a condition leaf or an image detection MUST fail with a message that starts with `capture_transparent:`. When a wait step times out while the newest capture is transparent, its outcome stays `timeout_elapsed`, and its step record MUST show `staleReason = capture_transparent`.
- **FR-007**: The step record in the execution log MUST show the event `capture_transparent` when one or more transparent captures occurred during the step. This applies also to a step that reads no frame, for example a delay step. The record MUST show the fields `transparentCaptureCount` (count of discarded captures) and `transparentWaitMs` (wait time in milliseconds). The record MUST omit both fields when no transparent capture occurred.
- **FR-008**: The service log MUST write one message when a transparent period starts and one message when it ends for a session. The message MUST include the session id, the device serial, and (at the end) the count and the duration.
- **FR-009**: `GET /api/emulator/screenshot` MUST NOT return a fully transparent capture. It MUST return the newest normal frame, with the header `X-Capture-Transparent` set to `true` when the newest capture was transparent, and `false` when not.
- **FR-010**: When the screenshot endpoint has no normal frame, it MUST capture again up to the transparent wait limit. If no normal capture comes, it MUST return status 503 with the error `capture_transparent` and a remediation hint.
- **FR-011**: A direct capture that is fully transparent MUST be discarded and captured again, with the same transparent wait limit. This applies to the direct path of `GET /api/emulator/screenshot` (no capture loop) and to `GET /api/sessions/{id}/snapshot`. When all captures stay transparent, `GET /api/sessions/{id}/snapshot` MUST return status 503 with the error code `capture_transparent`.
- **FR-012**: The device liveness data MUST record a transparent capture as a completed capture with no change. It is not a failed capture, and it is not a changed frame.
- **FR-013**: The system MUST NOT change the scoring of image matches for frames that are not fully transparent.
- **FR-014**: The check for a transparent capture MUST add no more than 5 ms to each capture of a 540 x 960 frame on the reference host.
- **FR-015**: The documentation of the screenshot endpoint (API schema), the step log fields, and `docs/architecture.md` MUST describe the transparent capture behaviour.

### Key Entities

- **Transparent capture**: A capture in which each pixel has the alpha value 0. It is not a frame. The system counts it and discards it.
- **Transparent state of a session**: The count of transparent captures and the time of the newest transparent capture since the newest normal frame. A normal capture resets it. An idle pause of the capture loop (feature 229) also resets it, because the pause removes the frame.
- **Transparent wait limit**: The longest time that a step or the screenshot endpoint waits for a normal capture after a transparent capture. The default is 10 s.
- **`capture_transparent` event**: The record in a step log that tells that the step discarded transparent captures, with the count and the wait time. It is also the failure reason of a step when no normal capture came.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: In a test with transparent periods of up to 9 s between normal frames, 0 steps report a score of 0 from a transparent capture.
- **SC-002**: In the same test, 100% of the conditions that have their image on the normal frames pass. 100% of the waits that have their image on the normal frames pass when the timeout of the wait is longer than the transparent period plus one capture interval.
- **SC-003**: In a test with a transparent period that is longer than the transparent wait limit, 100% of the affected steps fail with the reason `capture_transparent`, and none fail with a score of 0.
- **SC-004**: 100% of the steps that discarded a transparent capture show the `capture_transparent` event in the execution log.
- **SC-005**: The screenshot endpoint returns a transparent frame in 0 of the calls in the test.
- **SC-006**: The time of a capture with a normal frame increases by no more than 5 ms.

## Assumptions

- A fully transparent frame never occurs on a real game screen. The evidence shows a lowest score of approximately 0.3 on normal frames, and a fully transparent frame has no visible content.
- The decision uses the pixels, not the PNG size of 2105 bytes. The size is only evidence, and a different screen size gives a different PNG size.
- Triggers and other readers outside a sequence run get the same protection, because the capture loop does not keep a transparent capture as the current frame (FR-002).
- The default transparent wait limit of 10 s comes from the issue. The issue suggests a retry wait of approximately 500 ms; the capture interval of the loop (default 500 ms) gives the same retry pace.
- The web UI does not change. The image cropper gets a normal frame from the endpoint. This feature has no new web UI, so a phone support level does not apply.

## Non-Goals

- Find or repair the root cause in the emulator or on the host.
- Change task schedules or start offsets.
- Change the PNS sequences. They are in another repository.
- Change the image-match scoring for frames that are not fully transparent.
