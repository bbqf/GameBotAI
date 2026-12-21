# Feature Specification: Make a long transparent capture a device fault that starts the queue recovery

**Feature Branch**: `238-transparent-capture-device-fault`
**Created**: 2026-12-21
**Status**: Implemented
**Input**: User description: "Fix GitHub issue #483 (B-055): a capture that stays transparent for minutes fails every step and starts no device recovery. A step fails with `capture_transparent` after `TransparentWaitMs` (10 s). In production the transparent state lasts 10 to 17 minutes, with short normal periods, so every queue entry in that period fails, and nothing recovers the device. Expected: a capture that stays transparent past the wait limit is a device fault, like `capture_stalled`. It starts the device recovery of the queue (or raises a queue event), and the queue does not start the next entry on the same device without recovery. Non-goals: no change to the transparent-frame detection or to the `TransparentWaitMs` wait (#462 / PR #471); no root-cause fix in the emulator or the game; no change to how a sequence fails by name or does a game restart."

## Background

Feature 232 (issue #462, PR #471) stopped image checks on fully transparent captures. A step now waits up to `TransparentWaitMs` (10 s) for a normal frame. When no normal frame comes, the step fails with a message that starts with `capture_transparent:`.

The field logs of 2026-12-21 (UTC) show that the transparent state can last 10 to 17 minutes, with short normal periods in it:

- Emulator of Farm-2: 01:16 to 01:25, 9 failed runs in a row.
- Emulator of Farm-1: 02:07 to 02:24, 10 failed runs in a row.
- Emulator of Monday: 01:24, 05:32, 05:48, one failed run each.
- 22 of 35 failures of the 24-hour window have `capture_transparent` in the log.

The liveness rules of the device (feature 106) do not see this state. A transparent capture is a completed capture for the liveness tracker, so the `capture_stalled` rule does not apply, and the device stays `live`. Thus the queue gate does not hold the next firing, the liveness watch finds no fault, and the device recovery (feature 121) does not start. The queue starts each next entry, and each entry fails in the same way.

## Clarifications

### Session 2026-12-21

- Q: Which event starts the device fault: a step failure with `capture_transparent`, or only the length of the transparent period in the capture loop? → A: A step failure with `capture_transparent` (a screen check ends with no normal frame after the transparent wait limit) starts the fault. A transparent period with no failed step does not start it. (Rationale: acceptance criterion 1 of the issue names the step failure, and a short transparent period that no step sees must not hold the queue.)
- Q: The transparent period has short normal periods in it. When does the fault end? → A: The fault ends when the device gives only normal captures, with no transparent capture, for a continuous time of `TransparentClearMs` (new option, default 60000 ms). A short normal period does not end it. A restart of the capture loop (for example after a recovery reboot, or a new session) also ends it. (Rationale: the field data show normal periods of seconds between transparent captures; a fault that ends at the first normal capture would let the next entry start and fail, which is the defect.)
- Q: Does a `WaitForImage` step that times out with the `staleReason` `capture_transparent` also start the fault? → A: No. Only a screen check of a condition (`imageVisible`, `ocrText`) that fails with `capture_transparent` starts it. (Rationale: a `WaitForImage` timeout is a normal, expected outcome for many sequences and does not fail the step by itself; the wait of a condition check is the place where #462 made the step fail.)
- Q: How does the queue react to the new fault? → A: Exactly as to `capture_stalled`: the new reason `capture_transparent` is a hard reason. The queue gate holds the firings, the liveness watch writes the fault entry after `QueueGracePeriodMs`, sends the alert after `AlertAfterMs`, and starts the device recovery (when the queue has `deviceRecovery`) after its `afterMs`. (Rationale: the issue asks to use the `capture_stalled` handling as the model; one path is simpler to test and to operate.)
- Q: Can the operator turn the new rule off? → A: Yes. `TransparentClearMs` 0 turns the rule off, and the behavior is then the same as before this feature. Range 0 to 600000. (Rationale: a safe way back without a new release, if the rule holds a queue in a case that the field data do not show.)
- Q: Does the fault apply to a run that is not a queue run (a sequence run from the API or the editor)? → A: The fault is a property of the device session, so the health report of the session shows it for each run on that session. Only a queue reacts to it (gate, watch, alert, recovery). (Rationale: the liveness data are per session; a second, per-run data path is not necessary.)
- Q: What does a second step failure with `capture_transparent` do while a fault is active, or after it ended? → A: Each step failure with `capture_transparent` records the fault again with the time of this failure, and the count of the normal period starts again from zero. So during a fault, the fault continues; after the fault ended, a new fault starts. (Rationale: one rule covers both cases and is simple to test; the newest failure is the best sign of the device state.)

## User Scenarios & Testing *(mandatory)*

### User Story 1 - The queue holds its firings on a device with a long transparent period (Priority: P1)

A queue runs on an emulator. A step fails with `capture_transparent`. The device then is `not_live` with the reason `capture_transparent`. The queue does not start its next entries on this device. It holds them, as for `capture_stalled`, until the device is live again.

**Why this priority**: This stops the chain of failed runs (9 to 10 runs in each period in production). It is the core of acceptance criterion 3.

**Independent Test**: Run a queue on a session whose capture loop gives only transparent captures. Let one step fail with `capture_transparent`. Make sure that the device report is `not_live`, `capture_transparent`, and that the next due firing is held with the entry `device_not_live: capture_transparent`.

**Acceptance Scenarios**:

1. **Given** a running queue, **When** a step of its run fails with `capture_transparent`, **Then** the liveness report of the session is `not_live` with the reason `capture_transparent`.
2. **Given** a device in the `capture_transparent` fault, **When** the next firing of the queue is due, **Then** the queue holds the firing and does not run it, the same as for `capture_stalled`.
3. **Given** a device in the `capture_transparent` fault, **When** the capture loop gives a short normal period (shorter than `TransparentClearMs`) and then a transparent capture again, **Then** the fault stays.
4. **Given** a device in the `capture_transparent` fault, **When** the capture loop gives only normal captures for longer than `TransparentClearMs`, **Then** the device is `live` again and the held firings run.
5. **Given** a transparent period that no step saw (no step failed with `capture_transparent`), **When** the queue evaluates the device, **Then** the report does not change (no `capture_transparent` fault).

---

### User Story 2 - The queue recovers the device (Priority: P1)

The fault stays. The liveness watch of the queue sees `not_live` with the reason `capture_transparent`. As for `capture_stalled`, it writes the fault entry after the grace period, sends the "device not live" alert, and, when the queue has a device recovery with the action `reboot-instance`, starts the recovery reboot.

**Why this priority**: Acceptance criteria 1 and 2 of the issue: the device fault must start the device recovery of the queue, not only fail the current step.

**Independent Test**: Run a queue with `deviceRecovery` `reboot-instance` on a device in the `capture_transparent` fault. Advance the clock past the grace period and `afterMs`. Make sure that the watch writes the fault entry, sends the alert, and starts the recovery runner, and that the new session after the reboot is live.

**Acceptance Scenarios**:

1. **Given** a device in the `capture_transparent` fault for longer than `QueueGracePeriodMs`, **When** the liveness watch runs, **Then** it writes one failed queue entry and calls the failure policy one time for the episode, the same as for `capture_stalled`.
2. **Given** a device in the fault for longer than `AlertAfterMs`, **When** the watch runs, **Then** it sends one alert "device not live (capture_transparent)".
3. **Given** a queue with `deviceRecovery` `reboot-instance` and a device in the fault for longer than `afterMs`, **When** the watch runs, **Then** it starts the device recovery.
4. **Given** a recovery that rebinds the session, **When** the new capture loop starts, **Then** the new session has no `capture_transparent` fault.

---

### Edge Cases

- `TransparentClearMs` is 0: the rule is off. A step failure with `capture_transparent` does not change the liveness report (the behavior before this feature).
- A step fails with `capture_transparent` a second time during a fault: the fault continues, and the count of the normal period starts again from zero.
- A new step failure with `capture_transparent` after the fault ended: a new fault starts.
- A transparent capture that comes hours after a fault ended, with no new step failure: no fault.
- The capture loop pauses (idle pause, feature 229) during a fault: no capture comes, so no normal period counts toward `TransparentClearMs`. The fault stays until the loop gives normal captures for `TransparentClearMs`, or until the loop restarts.
- The session stops or the capture loop restarts: the liveness record of the session starts again from nothing, so the fault ends.
- A device in the fault also matches an earlier rule (`transport_not_ready`, `input_timeout`, `capture_stalled`): the earlier rule gives the reason, as the rule order says.
- A dry-run, or a run with no session or no capture service: the run has no frame gate, so no step fails with `capture_transparent`, and no fault starts.
- A `WaitForImage` step that times out with the `staleReason` `capture_transparent`: no fault (see Clarifications).
- The queue gate evaluates the device one time for each firing group (the main firing, its before-each-run pass, and its every-step pass; feature 106). So after the first failed step, the other sequences of the same firing group can still run (and fail). The gate holds from the next firing group. This feature does not change the gate decision for each group.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: When a screen check of a condition (`imageVisible` or `ocrText`) in a run with a session fails with `capture_transparent` (no normal frame in the transparent wait limit), the platform MUST record a transparent fault for the device session of the run.
- **FR-002**: The device liveness evaluation MUST have a new reason `capture_transparent`. The state is `not_live` with this reason when a capture loop runs, a transparent fault is recorded, and, since that fault, the capture loop did not give normal captures with no transparent capture for a continuous time longer than `TransparentClearMs`.
- **FR-003**: The new rule MUST come after the `capture_stalled` rule and before the `no_change_after_input` rule in the rule order.
- **FR-004**: `capture_transparent` MUST be a hard reason, so the queue gate holds the firings for it, the same as for `capture_stalled`.
- **FR-005**: The liveness watch of a queue MUST treat `capture_transparent` the same as `capture_stalled`: fault entry and failure policy after `QueueGracePeriodMs`, alert after `AlertAfterMs`, the "device live again" message, and the device recovery after `afterMs` when the queue has `deviceRecovery` with the action `reboot-instance`.
- **FR-006**: A short normal period (continuous normal captures for `TransparentClearMs` or less) MUST NOT end the fault.
- **FR-007**: The fault MUST end when the capture loop gives only normal captures for a continuous time longer than `TransparentClearMs`, or when the liveness record of the session starts again (capture loop restart or session removal).
- **FR-008**: A new option `Service:DeviceLiveness:TransparentClearMs` MUST set the clear time. Default 60000, range 0 to 600000. A value out of range MUST be set to the nearest limit. 0 MUST turn the rule off.
- **FR-009**: A transparent period with no step failure with `capture_transparent` MUST NOT start a fault.
- **FR-010**: The session health report (`GET /api/sessions/{id}/health`), the queue health (`health.deviceLiveness`), and the OpenAPI document MUST accept and show the reason `capture_transparent`.
- **FR-011**: The platform MUST NOT change the transparent-frame detection, the `TransparentWaitMs` wait, the step failure message `capture_transparent: ...`, or the behavior of a sequence that fails by name or does a game restart.
- **FR-012**: The platform MUST write one log line when it records a transparent fault for a session (session ID and the time of the fault).
- **FR-013**: Each step failure with `capture_transparent` MUST record the fault again with the time of this failure and MUST start the count of the normal period again from zero.

### Key Entities

- **Transparent fault**: The record that a step of a run on a session failed with `capture_transparent`. It has the time of the failure, the start of the current normal period of the capture loop, and the longest closed continuous normal period since that time. It is part of the liveness record of the session.
- **Liveness reason `capture_transparent`**: A new hard reason of the `not_live` state.
- **`TransparentClearMs`**: The continuous time of normal captures that ends a transparent fault.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: In a transparent period of 10 to 17 minutes with short normal periods, a queue has failed runs with `capture_transparent` in not more than one firing group (the firing group of the first failed step) before the gate holds the next firings (today: 9 to 10 failed runs).
- **SC-002**: With `deviceRecovery` `reboot-instance`, the queue starts the device recovery for a `capture_transparent` fault within `QueueGracePeriodMs` plus `afterMs` plus one `QueueCheckIntervalMs` after the step failure.
- **SC-003**: After the device gives normal captures for longer than `TransparentClearMs`, the held firings run within one `QueueCheckIntervalMs`.
- **SC-004**: With `TransparentClearMs` 0, the queue behaves as before this feature (0 held firings because of `capture_transparent`).
- **SC-005**: 0 changes to the score of image checks on transparent captures (a transparent capture never scores 0 again).

## Assumptions

- The normal periods in a transparent period are much shorter than 60 s. The field logs show a failed run about each minute during a period, so the default `TransparentClearMs` of 60 s keeps the fault for the whole period.
- The device recovery (feature 121) is set for each production queue that needs it. A queue with no `deviceRecovery` holds its firings and sends the alert, but does not reboot.
- The root cause of the transparent captures is out of scope.
- The queue gate, the liveness watch, the alert, and the recovery runner do not need new logic. They already act on each hard reason.
