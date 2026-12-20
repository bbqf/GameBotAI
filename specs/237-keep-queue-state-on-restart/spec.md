# Feature Specification: Keep the queue resume state on a watchdog restart and on a service stop

**Feature Branch**: `237-keep-queue-state-on-restart`
**Created**: 2026-12-19
**Status**: Implemented
**Input**: User description: "Fix: queues lose their saved schedule state after an update. Two defects. (1) A device-watchdog restart deletes the resume state (feature 226): RestartForWatchdogAsync cancels the run, FinishResumeStateAsync in QueueExecutionService deletes the state file because the host is not stopping, and StartAsync with QueueStartMode.WatchdogRestart deletes the file again (only Resume mode reads the saved state). After an update the watchdog often restarts all queues 3 minutes after start (probe 60 s, 3 strikes, 10 min cooldown), so every queue does all its once-per-run sequences again (seen on 16.12.2026 06:49/06:59/07:09 and 19.12.2026 18:07). Required: a watchdog restart keeps the state file (last save on finish, no delete) and the new run reads the saved state like a resume; only a manual start begins from zero (FR-007b of feature 226). (2) The update stops queues hard: Program.cs calls app.DisposeAsync() after WaitForShutdownAsync and nothing waits for the queue runs (Task.Run, not hosted), so the process exits before the run teardown (last resume save, session stop, queue finalize log). On 19.12.2026 16:40 three of four queues did not finalize and the next start marked them "The service stopped before the run ended." Required: a hosted service whose StopAsync cancels all running queue runs and waits for them, bounded by the host shutdown timeout, before the DI container is disposed; the running-queue record and the resume state stay for the next start. Add tests for both."

## Background

Feature 226 saves the schedule state of each running queue (the resume state): which time-of-day timers fired today, which relative-offset timers fired, which once-per-run entries are done, and the pending bookings. When the service starts again, a resumed queue reads this state and does not do the done work again.

The field logs of the bot PC show two defects:

1. **The watchdog restart deletes the state.** After an update on 2026-12-16 at 06:46, the four queues resumed with their saved state. At 06:49:11, the device watchdog restarted all four queues (3 failed ADB probes at 60 s, then a 10-minute cooldown, so again at 06:59:15 and 07:09:18). The end of the old run deleted the state file, because the service did not stop. The start of the new run deleted the file again and did not read it. Each queue then did all its once-per-run sequences again (ClaimSupplyDepot, NovaInteract, ClaimLoginGift, RuinsChallenge, ClaimDailyQuests). The same occurred on 2026-12-19 at 18:07:56 for the queue "Exo".
2. **The update stops the queue runs hard.** On 2026-12-19 at 16:40, the update stopped the service. Only one of four queue runs completed its end steps. The process exited while the three other runs were still in their end steps. The next service start marked those three runs with "The service stopped before the run ended." The last state save, the session stop, and the end entry of the run log did not occur.

## Clarifications

### Session 2026-12-19

- Q: Does a watchdog restart use the fallback of feature 226 (run records) when the saved state is missing or not usable? → A: Yes. A watchdog restart reads the state exactly as a resume after a service restart: saved state first, then the run-record fallback. (Rationale: the two cases have the same goal, "do not do done work again", and one code path is simpler to test.)
- Q: Does a watchdog restart keep the run start time as the anchor of the relative-offset timers? → A: Yes, the same as a resume (feature 226 FR-007c). (Rationale: the queue run continues from the view of the operator; only the emulator was restarted.)
- Q: How long does the service wait for the queue runs when it stops? → A: Up to the shutdown time limit of the host (default 30 s). The updater waits 60 s for the bot to exit, so the wait fits. A run that does not end in this time is left; the next start marks it as before. (Rationale: an unbounded wait can block an update or a service stop.)
- Q: Do the at-queue-start entries run again on a watchdog restart? → A: Yes, the same as a resume today (feature 226 runs them before it reads the state). (Rationale: after an emulator restart, entries such as "ensure the emulator is ready" must run; a change of this order is out of scope.)
- Q: The watchdog stopped the old run, but the new start does not occur (the start gives "not found" or "device in use"). What happens to the state file? → A: The file stays. A later manual start deletes it (FR-004), and a later resume or watchdog restart reads it. (Rationale: a file that stays does no harm, and a delete would lose the state of a queue that the operator starts again soon.)
- Q: How does the log tell a watchdog restart with the saved state from a resume after a service restart? → A: The current resume log events (7310 to 7314, and 7316) also apply to a watchdog restart, and each one names the start mode (`Resume` or `WatchdogRestart`). (Rationale: the operator must see why a queue skipped work; new event IDs are not necessary.)

## User Scenarios & Testing *(mandatory)*

### User Story 1 - A watchdog restart continues the schedule (Priority: P1)

The device watchdog finds a queue whose emulator does not answer ADB. It stops the run and starts it again. The new run continues with the schedule of the old run: the time-of-day timers that fired today, the relative-offset timers that fired, and the once-per-run entries that are done stay done. The pending bookings stay pending.

**Why this priority**: After each update the watchdog can restart all queues. Each restart does all daily work again. This wastes game resources and hours of bot time, and the operator sees the queue "start from zero".

**Independent Test**: Run a queue with a once-per-run entry until the entry is done. Make the watchdog restart the queue. Make sure that the new run does not run the once-per-run entry again in the same cycle and that the state file exists after the restart.

**Acceptance Scenarios**:

1. **Given** a running queue whose once-per-run entry is done, **When** the watchdog restarts the queue, **Then** the new run does not run that entry again in the same cycle.
2. **Given** a running queue whose time-of-day timer fired today, **When** the watchdog restarts the queue, **Then** the timer does not fire again today.
3. **Given** a running queue with a pending self-reschedule booking, **When** the watchdog restarts the queue, **Then** the booking stays pending with its due time.
4. **Given** a running queue, **When** the watchdog stops the old run, **Then** the old run saves its state one last time and does not delete the state file.
5. **Given** a watchdog restart whose saved state is missing or not usable, **When** the new run starts, **Then** it uses the run-record fallback of feature 226, the same as a resume.
6. **Given** a running queue, **When** a person or the API stops it and starts it again, **Then** the new run begins from zero and the old state file is deleted (feature 226 FR-007b, no change).

---

### User Story 2 - A service stop waits for the queue runs (Priority: P1)

The service stops for an update or for a stop by the operator. Before the service ends, it stops each running queue run and waits until the run completed its end steps: the last state save, the session stop, and the end entry of the run log. The record "this queue was running" and the state file stay, so the next start resumes the queue.

**Why this priority**: Without the wait, the last state change is lost, the run log shows "The service stopped before the run ended", and the session of the emulator is not closed in a clean way.

**Independent Test**: Start two queues. Stop the host. Make sure that the stop returns only after both runs ended, that each run wrote its end entry, that the state files exist, and that the two queues stay recorded as running.

**Acceptance Scenarios**:

1. **Given** two running queues, **When** the service stops, **Then** both runs end before the service ends, and each run writes its end entry to the run log.
2. **Given** a running queue, **When** the service stops, **Then** its state file and its "running" record stay, and the next start resumes it.
3. **Given** a run whose end steps take longer than the shutdown time limit, **When** the service stops, **Then** the service does not wait longer than the time limit.
4. **Given** no running queues, **When** the service stops, **Then** the stop does not wait and does not build the queue engine.

---

### Edge Cases

- The watchdog restarts a run before its first state save: no state file exists, so the new run uses the run-record fallback.
- The template of the queue changed between the save and the watchdog restart: the saved state is "not usable" (template), and the run-record fallback applies, the same as a resume.
- The service stops while a watchdog restart is in progress, or the watchdog restarts a queue during the shutdown wait: the service stop has priority. The new run ends at once, and the state file and the "running" record stay for the next start.
- A failed watchdog restart (all emulator start attempts fail, feature 235): the run ends with `Failure` while the service runs, so the state file is deleted, as for each other run end with `Failure`. The next manual start begins from zero.
- The update stops the queues itself (`UpdateQueueStopper`) after it asked the host to stop: the two stops of one run do not conflict. The second stop finds no run or waits for the same run.
- A run ends with `CompletedFullRun`, `Failure`, or `StoppedByFailurePolicy` while the service runs: the state file is deleted, as before.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: When the device watchdog stops a run to restart it, the run MUST save its state one last time and MUST NOT delete the state file.
- **FR-002**: The start of a watchdog restart MUST NOT delete the state file. It MUST read the saved state and use it as a resume after a service restart does (feature 226), with the run-record fallback when the state is missing or not usable.
- **FR-003**: A watchdog restart MUST keep the start time of the old run as the anchor of its relative-offset timers when the saved state has it (feature 226 FR-007c).
- **FR-004**: A manual start (person, API, managed gamepack update) MUST keep the current behavior: it deletes the state file and begins from zero.
- **FR-005**: A run that ends with `CompletedFullRun`, `Failure`, `StoppedManually`, or `StoppedByFailurePolicy` while the service runs MUST delete the state file, as before.
- **FR-006**: When the service stops, it MUST stop each running queue run and wait until each run completed its end steps, before the services of the bot are disposed.
- **FR-007**: The wait of FR-006 MUST end at the shutdown time limit of the host, also when a run did not end.
- **FR-008**: A run that ends because the service stops MUST keep its "running" record and its state file (current behavior of features 098 and 226).
- **FR-009**: When no queue runs, the service stop MUST NOT build the queue engine (the queue-execution services stay lazy).
- **FR-010**: The platform MUST log the start of the shutdown wait with the count of running queues, and log each run that did not end in the time limit.
- **FR-011**: The resume log events (saved state used, entry skipped, state not usable, run-record fallback, run records not readable, item dropped) MUST also be written for a watchdog restart, and each event MUST name the start mode (`Resume` or `WatchdogRestart`).
- **FR-012**: When the watchdog stopped the old run but the new start does not occur, the state file MUST stay.

### Key Entities

- **Resume state**: The saved schedule state of one queue (feature 226). This feature changes when it is kept and when it is read.
- **Start mode**: Why a run starts: manual, resume after a service restart, or watchdog restart. The watchdog restart now reads the resume state.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: After a watchdog restart, 0 once-per-run entries that were done before the restart run again in the same cycle.
- **SC-002**: After a watchdog restart, 0 time-of-day timers that fired today fire again today.
- **SC-003**: After a service stop with running queues, each run that ends in the time limit has its end entry in the run log; the next start marks 0 of these runs with "The service stopped before the run ended".
- **SC-004**: A service stop with running queues does not take longer than the shutdown time limit of the host plus 1 s.
- **SC-005**: A manual start after a stop still begins from zero (no change to feature 226 FR-007b).

## Assumptions

- The shutdown time limit of the host is the default of the host (30 s). This feature does not add a setting for it.
- The updater waits 60 s for the bot process to exit, which is longer than the shutdown time limit.
- The watchdog itself (probe, strikes, cooldown) does not change. Why the probes fail after an update is out of scope.
- The order "at-queue-start pass, then read the state" of feature 226 does not change.
