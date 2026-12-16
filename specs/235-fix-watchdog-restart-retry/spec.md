# Feature Specification: Retry a failed watchdog restart, and give a watchdog stop its own reason

**Feature Branch**: `235-fix-watchdog-restart-retry`
**Created**: 2026-12-16
**Status**: Implemented
**Input**: User description: "Fix GitHub issue #474 (B-054): https://github.com/bbqf/GameBotAI/issues/474. Closes #474. A queue stays Stopped after a watchdog restart fails with `recovery_timed_out`. Expected: (1) after a failed start of a watchdog restart, the platform tries the start again after a delay, for a bounded number of attempts; (2) when the last attempt fails, the platform sends the 'recovery failed' alert; (3) a watchdog stop has its own stop reason (for example `StoppedByWatchdog`), not `StoppedManually`. Non-goals: no change to `EmulatorBootWaitMs`, the ADB probe, or the capture-stall detection; no retries for a start by a person."

## Background

The device watchdog (`QueueDeviceWatchdogService`) finds a queue in the state Running whose emulator does not answer ADB. It stops the queue run and starts it again. The start brings the emulator instance up and waits for boot-complete for `EmulatorBootWaitMs` (300 s). If the instance does not boot in that time, the run ends with `Failure` and the text `emulator instance ('<account>') could not be started: recovery_timed_out`.

On 2026-12-15 this occurred on four production queues at the same time. Nothing tried the start again and no alert went to the operator. The queues stayed Stopped for 47 minutes, until the operator started them by hand. Each manual start then booted its instance in about 30 s. Also, the log said `Queue '...' stopped manually` for each watchdog stop, but nobody stopped a queue.

## Clarifications

### Session 2026-12-16

- Q: What does one retry attempt do: run the same emulator start step again, or a different, stronger restart? → A: Run the same emulator start step again. That step already launches a stopped instance and reboots an instance that runs but does not answer, so a second run of it is the correct retry. (Rationale: the manual start at 15:22 used the same step and booted each instance in about 30 s.)
- Q: Which failures of the emulator start does the platform retry? → A: `recovery_timed_out` and an unexpected error (exception) of the start step. `instance_not_found` is not retried: the run ends at once with `Failure` and the platform sends the "recovery failed" alert with the count of attempts made. (Rationale: an instance that does not exist is a configuration fault that a wait cannot repair, but the operator must still know.)
- Q: What are the limits of the two settings? → A: Attempts from 1 to 10 (default 3). Delay from 0 to 600 000 ms (default 60 000 ms). A value that is not set, or is not a number, gives the default. A value below the minimum gives the default (attempts) or 0 (delay). A value above the maximum gives the maximum. (Rationale: same clamp style as the other watchdog and emulator settings.)
- Q: Does the "recovery failed" alert need the queue to have device recovery (feature 121) set to `reboot-instance`? → A: No. The alert goes out for each queue whose watchdog restart fails, with any device recovery setting. (Rationale: the watchdog runs for each queue with an emulator serial, and the operator must know of a Stopped queue in all cases.)

## User Scenarios & Testing *(mandatory)*

### User Story 1 - A failed watchdog restart tries the start again (Priority: P1)

The watchdog restarts a queue run because the emulator does not answer. The emulator does not boot in time. The platform waits a short time and tries to bring the emulator up again. It does this a bounded number of times. When an attempt boots the emulator, the run continues as a usual run. The operator does not have to do anything.

**Why this priority**: This is the cause of the production stop. Without it, a queue stays Stopped until a person sees it.

**Independent Test**: Make a watchdog restart where the first emulator start fails with `recovery_timed_out` and the second start succeeds. Make sure that the queue is Running after the second attempt, binds a session, and runs its sequences.

**Acceptance Scenarios**:

1. **Given** a queue in the state Running with an emulator instance that the watchdog restarts, **When** the first emulator start of the new run fails, **Then** the platform waits for the retry delay and tries the emulator start again, and the queue stays Running while it waits.
2. **Given** a watchdog restart whose first emulator start failed, **When** a later attempt succeeds, **Then** the run binds its session and runs its sequences as a usual run, and no "recovery failed" alert goes out.
3. **Given** a watchdog restart that waits between two attempts, **When** a person or the API stops the queue, **Then** the wait ends at once, no more attempts occur, and the run ends with `StoppedManually`.
4. **Given** a queue that a person starts by hand, **When** its emulator start fails, **Then** the run ends with `Failure` after one attempt, the same as before this feature.

---

### User Story 2 - The operator gets an alert when all attempts fail (Priority: P1)

All start attempts of a watchdog restart fail. The platform sends the "recovery failed" alert for the queue, so the operator knows that the queue is Stopped and needs a person.

**Why this priority**: A queue that stays Stopped with no alert causes long production loss. The alert is the safety net when the retries cannot help.

**Independent Test**: Make a watchdog restart where each emulator start fails. Make sure that the run ends with `Failure` after the last attempt and that exactly one "recovery failed" alert goes out with the count of attempts.

**Acceptance Scenarios**:

1. **Given** a watchdog restart, **When** each of the allowed attempts fails, **Then** the run ends with `Failure`, the queue becomes Stopped, and exactly one "recovery failed" alert goes out for the queue with the count of attempts.
2. **Given** a watchdog restart, **When** an attempt succeeds, **Then** no "recovery failed" alert goes out.
3. **Given** a watchdog restart that a person stops during the attempts, **When** the run ends, **Then** no "recovery failed" alert goes out.

---

### User Story 3 - A watchdog stop has its own stop reason (Priority: P2)

When the watchdog stops a queue run to restart it, the run records the stop reason `StoppedByWatchdog`. The run summary in the log says that the device watchdog stopped the queue, not that a person stopped it.

**Why this priority**: The wrong reason sends the operator to look for a person who stopped production. It does not cause a production loss itself.

**Independent Test**: Let the watchdog restart a queue in the state Running. Make sure that the old run segment ends with the reason `StoppedByWatchdog` and the summary text names the watchdog.

**Acceptance Scenarios**:

1. **Given** a queue in the state Running, **When** the watchdog stops it to restart it, **Then** the old run ends with the stop reason `StoppedByWatchdog` and the summary `Queue '<name>' stopped by the device watchdog after N sequence(s) executed.`
2. **Given** a queue in the state Running, **When** a person or the API stops it, **Then** the run ends with `StoppedManually`, the same as before.

---

### Edge Cases

- The emulator boots during the delay between two attempts: the next attempt finds that it runs and answers, and succeeds at once.
- The service shuts down while a watchdog restart waits between attempts: the wait ends at once. The queue stays recorded as Running, so the resume on the next service start starts it again (current resume behavior).
- The watchdog sweep runs while a watchdog restart still tries to start the emulator: the watchdog does not stop and start that run again. The run already does the recovery.
- The queue has no emulator instance name and no instance index: the run does not try to start an emulator, so no retry occurs (current behavior).
- The run fails for a different cause (no linked template, the session cannot bind): no retry occurs. The retry applies only to a failed emulator start.
- The failure policy stops a run (feature 087): the reason stays `StoppedByFailurePolicy`.
- The emulator start of a watchdog restart fails with `instance_not_found`: no retry occurs. The run ends with `Failure` and the "recovery failed" alert goes out.
- The emulator start step throws an unexpected error: this counts as a failed attempt, and the platform tries again.
- The setting for the number of attempts is 1: the platform makes one attempt, and when it fails it sends the "recovery failed" alert.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: When the device watchdog restarts a queue run and the emulator start of the new run fails with `recovery_timed_out` or with an unexpected error, the platform MUST run the same emulator start step again after a delay, until an attempt succeeds or the maximum number of attempts is used. A failure with `instance_not_found` MUST NOT be retried: it is the last attempt.
- **FR-002**: The maximum number of attempts (the first attempt included) and the delay between two attempts MUST be configurable service settings. The defaults MUST be 3 attempts and 60 000 ms. The attempts MUST be in the range 1 to 10, and the delay in the range 0 to 600 000 ms. A value that is not set or is not a number gives the default. A value below the minimum gives the default (attempts) or 0 (delay). A value above the maximum gives the maximum.
- **FR-003**: While the attempts continue, the queue MUST stay in the state Running, and its device claim MUST stay with the queue.
- **FR-004**: When an attempt succeeds, the run MUST continue as a usual run (session bind, liveness watch, sequences).
- **FR-005**: When the last allowed attempt fails, the run MUST end with the stop reason `Failure` and the current failure text, and the platform MUST send exactly one "recovery failed" alert for the queue. The alert MUST include the count of attempts. The alert MUST go out with any device recovery setting of the queue (also `none`).
- **FR-006**: A stop by a person or the API, a delete of the queue, or a service shutdown during the attempts MUST end the attempts at once with no more attempts and with no "recovery failed" alert.
- **FR-007**: A start by a person, by the API, or by the resume on service start MUST NOT retry a failed emulator start and MUST NOT send the "recovery failed" alert for it. For these starts, one failed emulator start ends the run with `Failure`, as before.
- **FR-008**: The watchdog MUST NOT stop and restart a queue run that still tries to start its emulator. This applies to each run, with any start mode: a run that a person started and that still waits for its emulator boot is also not restarted.
- **FR-009**: The platform MUST have the stop reason `StoppedByWatchdog`. A run that the watchdog stops MUST end with this reason, and its summary MUST say that the device watchdog stopped it.
- **FR-010**: A stop by a person or the API MUST still end with `StoppedManually`. A stop by the failure policy MUST still end with `StoppedByFailurePolicy`.
- **FR-011**: The platform MUST log each failed attempt with the attempt number, the maximum, and the failure reason, and log the wait before the next attempt.

### Key Entities

- **Queue stop reason**: Why a queue run ended. Gets the new value `StoppedByWatchdog`. The current values keep their numbers.
- **Watchdog start attempt**: One try to bring up the emulator instance during the start of a run that the watchdog restarted. It has a number (1 to the maximum) and a result (success or a failure reason).
- **Watchdog restart settings**: The maximum number of attempts and the delay between two attempts. They are service settings, the same as the other watchdog settings.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: In a test where the first emulator start of a watchdog restart fails and the second succeeds, the queue runs sequences again with no action by a person.
- **SC-002**: In a test where all emulator starts of a watchdog restart fail, the operator gets exactly one "recovery failed" alert, at the end of the last attempt.
- **SC-003**: With the default settings, the time from a watchdog restart to the "recovery failed" alert is about 17 minutes (3 boot waits of 300 s and 2 delays of 60 s, plus the time of the emulator start commands). Before this feature, no alert came at all.
- **SC-004**: No watchdog stop writes "stopped manually" to the run log. Each watchdog stop writes the watchdog stop text.
- **SC-005**: A start by a person or by the resume on service start whose emulator start fails ends after one attempt, the same as before.

## Assumptions

- "A recovery" in the issue means the watchdog restart. The liveness recovery of feature 121 never stops the queue, so it has no failed start to retry.
- The retry occurs in the new run. The new run does not end and start again for each attempt, so the queue does not go to Stopped between attempts.
- The current emulator start step (with its `EmulatorBootWaitMs` wait) is the step that the platform tries again. Its timeout and probe do not change.
- The "recovery failed" alert is the current alert kind of feature 121. Its delivery follows the current notification settings of the queue.
- The resume on service start is out of scope. It does not follow a watchdog stop, and the issue does not ask for it.
