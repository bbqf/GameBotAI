# Feature Specification: Skip Unnecessary Catch-Up Runs After a Service Restart

**Feature Branch**: `226-skip-startup-catchup`  
**Created**: 2026-12-07  
**Status**: Implemented  
**Input**: User description: "Currently a service restart reruns all the queues that should have run "today" not to miss the scheduled runs in case the service was down when the scheduled time was due. This leads to 20-30 min. wasted time each restart. I want you to design a mechanism to identify the sequences not needed to be run at the service start. It can be storing a state and retrieving it or quickly checking the conditions of the sequences without actually running everything or something else, you make couple of proposals and I will decide. The main factor - don't block the emulator for a long time not doing anything useful."

## Clarifications

### Session 2026-12-07

- Q: Which mechanism must the system use to find work that is done? → A: Proposal A (save and restore the run schedule) is the main mechanism. Proposal B (read the existing run records) is the fallback when the saved state is missing or damaged. Proposal C is out of scope.
- Q: Must a manual start also skip work that is done today? → A: No. Only a resume after a service restart skips work that is done. A manual start keeps the current behavior.
- Q: Must at-queue-start entries run again when a queue resumes? → A: Yes, always. They prepare the device, and the screen is not known after a restart. The skip applies only to timer, once-per-run, daily retry, and booking work.
- Q: Which start time must relative-offset timers use after a resume? → A: The start time of the old run. A timer that fired stays fired. A timer whose time came during the down time fires one time at resume.
- Q: Where must the fallback window N be set? → A: One value in the service configuration, default 60 minutes. No UI change.

## Current Behavior (for reference)

When the service starts, it starts again each queue that was running when the service stopped and that has "resume on service start" set. The resumed run is a new run. It has no memory of the run before the restart:

- Each time-of-day timer entry whose time is earlier today fires again (catch-up). The run does not know that this entry fired before the restart.
- Each at-queue-start entry runs again.
- The once-per-run pass runs all its entries again.
- Self-reschedule bookings, live schedules, armed daily retries, and relative-offset timers of the old run are lost. The new run makes them again only when the sequences run again.

The service already keeps a persistent record of each completed sequence run for each queue (start time, end time, and status). The resumed run does not use this record to find work that is already done.

Result: each restart blocks the emulator for 20 to 30 minutes with sequences that ran a short time before the restart.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - A restart does not repeat work that is already done (Priority: P1)

The operator restarts the service (for example, for an upgrade). A queue resumes. The sequences that ran successfully a short time before the restart, and that are not due again, do not run again. The queue goes to the next work that is really due. The emulator becomes free for useful work in a short time.

**Why this priority**: This is the problem. Each restart now costs 20 to 30 minutes of emulator time with no useful result.

**Independent Test**: Run a queue until its daily timers and its once-per-run pass are done. Restart the service. Make sure that the resumed run does not run those sequences again, and that it waits for (or runs) only the work that is due.

**Acceptance Scenarios**:

1. **Given** a time-of-day entry at 08:00 whose sequence completed successfully at 08:05 today, **When** the service restarts at 10:00 and the queue resumes, **Then** that entry does not fire again today, and its next due time is 08:00 tomorrow.
2. **Given** a once-per-run entry whose sequence completed successfully before the restart and that is not due again, **When** the queue resumes, **Then** that entry does not run at resume.
3. **Given** a sequence that booked its next run (self-reschedule) for 14:00 before the restart, **When** the service restarts at 10:00, **Then** the sequence does not run at resume and runs at 14:00.

---

### User Story 2 - A restart still does the work that was missed (Priority: P1)

The service was down when a scheduled time came. After the restart, the queue runs that missed work as soon as possible, as it does now.

**Why this priority**: The current catch-up exists to prevent missed daily tasks. The fix must not lose this protection.

**Independent Test**: Stop the service before a time-of-day entry is due. Start it after the due time. Make sure that the entry fires at resume.

**Acceptance Scenarios**:

1. **Given** a time-of-day entry at 08:00 that did not run today, **When** the service starts at 09:00, **Then** the entry fires at resume.
2. **Given** a sequence that booked its next run for 09:00, **When** the service was down from 08:30 to 09:30, **Then** the sequence runs at resume.
3. **Given** a time-of-day entry whose last run today failed, **When** the queue resumes, **Then** the entry is still due (the failed run does not count as done).

---

### User Story 3 - The operator can see why an entry was skipped at resume (Priority: P2)

The operator looks at the queue monitor or the log after a restart. For each entry that the resumed run did not run, the operator can see that it was skipped because it was already done, and when it is due next.

**Why this priority**: Without this, the operator cannot tell a skipped entry from a lost entry. This is important for trust in the change, but the main value is in Stories 1 and 2.

**Independent Test**: Restart the service after some entries ran. Read the log and the monitor. Make sure that each skipped entry has a reason and a next due time.

**Acceptance Scenarios**:

1. **Given** a resumed run that skipped an entry, **When** the operator reads the service log, **Then** the log has one line for that entry with the reason and the next due time.
2. **Given** a resumed run that skipped an entry, **When** the operator opens the queue monitor, **Then** the monitor shows that entry with its next due time, not as "due now".

---

### Edge Cases

- The service stops when a sequence is in progress. That run has no completed record, so it is not done. It must run again at resume.
- The service is down past midnight. A time-of-day entry that ran yesterday is due today, and it must fire at resume if its time is past.
- The saved resume data (or run record) is missing, damaged, or from an older version. The run must then do the full catch-up of today, as it does now. A damaged record must never cause a missed run.
- The queue template changed between the stop and the start (an entry was added, removed, or its schedule changed). A new entry or an entry with a changed schedule has no "done" state, so it follows the normal rules. A removed entry is ignored.
- A sequence is in more than one queue, or more than one time in one queue. The "done" state belongs to the entry in its queue, not to the sequence in all queues. Exception: the fallback (FR-005a) reads records that are kept for each sequence in a queue, not for each entry. In the fallback, one run of a sequence can mark two entries of that sequence in the same queue as done.
- A daily retry was armed before the restart. The retry must stay pending with its due time and attempt number.
- The local clock changed (time zone or daylight saving time) during the down time. The run uses local time on resume, as the run loop does now.
- The service was down for a long time (days). Old bookings whose time is past fire one time at resume, not once for each missed occurrence.
- The operator starts the queue by hand (not a resume). The run does not load the saved state and runs all work, as it does now. A stop and a start by hand is the way to force a full rerun.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: When a queue resumes after a service restart, the system MUST find each entry whose work is already done and not due again, and MUST NOT run it at resume.
- **FR-002**: A time-of-day entry MUST count as done for today only when its sequence completed with status success or goalReached at or after its scheduled time today. A failed or cancelled run MUST NOT count as done.
- **FR-003**: Each entry that is not done, and whose due time is now or past, MUST run at resume, as it does now (catch-up).
- **FR-004**: Each entry that is not done, and whose due time is in the future, MUST wait until its due time.
- **FR-005**: The system MUST decide which entries to skip without the use of the emulator. The main source of the decision MUST be the saved resume state of the queue run (Proposal A).
- **FR-005a**: When the saved resume state is missing, damaged, or not compatible, the system MUST use the existing sequence run records as the fallback (Proposal B): a time-of-day entry with a success or goalReached run today at or after its scheduled time is done; a once-per-run entry with a success or goalReached run in the last N minutes is done. N is one value in the service configuration for all queues. Its default is 60 minutes. The web UI does not show it.
- **FR-005b**: At-queue-start entries MUST always run when a queue resumes, before any other work, as they do now. The saved state and the fallback MUST NOT skip them.
- **FR-006**: When the fallback data is also missing or damaged for an entry, the system MUST do the full catch-up for that entry (the current behavior). The system MUST log a warning each time it uses the fallback or the full catch-up.
- **FR-007**: Self-reschedule bookings, live schedules, run-next requests, and armed daily retries that were pending at the stop MUST stay pending after the restart with their due times. A booking whose due time is past MUST fire one time at resume.
- **FR-007c**: A resumed run MUST keep the start time of the old run as the anchor of its relative-offset timers. A relative-offset timer that fired before the stop MUST NOT fire again. A relative-offset timer whose time came during the down time MUST fire one time at resume. The fallback (FR-005a) has no anchor, so without the saved state the relative-offset timers start again from the resume time (the current behavior).
- **FR-007a**: The run MUST save its resume state after each change of that state, so that a stop at any time loses at most the change of the sequence that was in progress.
- **FR-007b**: Only a resume after a service restart MUST use the saved state and the fallback. A manual start of a queue MUST keep the current behavior. It MUST delete the saved state at start, and the new run MUST save its own state.
- **FR-008**: The system MUST log one line for each entry that the resumed run skips, with the queue, the entry, the reason, and the next due time.
- **FR-009**: The queue monitor MUST show each skipped entry with its next due time, from the same state that the run uses.
- **FR-010**: A change of the queue template between the stop and the start MUST follow the rules of a live apply: a new entry and an entry with a changed schedule start with no "done" state; a removed entry is ignored.
- **FR-011**: The feature MUST NOT change the behavior of a run that starts with no previous state (a new queue, or a queue with no resume data).

### Key Entities

- **Resume state of a queue run**: The state that tells which work of the queue is done and what is pending. For each entry: the day a time-of-day timer last fired, an armed daily retry (due time and attempt), and whether the entry completed in the current cycle. For each relative-offset timer: whether it fired. For the run: the start time of the run (the anchor of the relative-offset timers), and the pending bookings: self-reschedule Timer firings (each with a due time), once-per-run firings, next-cycle-start firings, every-step injections, live schedules (each with a due time), and run-next requests. It belongs to one queue. It has a version and the time it was saved.
- **Sequence run record**: Exists now. One completed run of one sequence in one queue, with start time, end time, and status.
- **Skip decision**: For one entry at resume: run now, wait until a time, or skip as done. It has a reason that the log and the monitor show.

## Proposals for the Mechanism (for decision)

**Decision (2026-12-07)**: A as the main mechanism, B as the fallback. C is out of scope. The table stays as the record of the options. It compares them on the main factor: emulator time that is not useful.

| Proposal | What it does | Emulator time at resume | Correctness | Risk and cost |
|----------|--------------|-------------------------|-------------|---------------|
| **A. Save and restore the run schedule** | The run saves its schedule state (time-of-day fired days, daily retries, once-per-run progress, self-reschedule bookings, live schedules) to disk after each change. At resume, the new run loads this state and continues as if no restart occurred. Work that came due during the down time fires one time (catch-up). | Zero for the decision. Only work that is really due runs. | Highest. The resumed run knows exactly what the old run knew, also the bookings that are now lost. | Medium. New persistent data, versioned. Each write must be safe on a crash. Template changes during the down time must map by entry key (the live-apply rules exist). |
| **B. Read the existing run records** | No new state. At resume, for each entry, read the existing sequence run records. Skip a time-of-day entry that had a success or goalReached run today after its time. Skip a once-per-run or at-queue-start entry that had a success run in the last N minutes (a setting). | Zero for the decision. | Medium. Self-reschedule bookings are still lost, so a self-rescheduling sequence must run again to book its next time, or the operator must set the "recent" window correctly. The window is a guess for once-per-run entries. | Low. The data exists now. Small change. |
| **C. Quick pre-check of the sequence entry guard** | Before a catch-up run, evaluate only the first guard of the sequence (for example a lastRun condition, or one image check of the current screen). When the guard says "nothing to do", skip the run. | Some seconds for each entry that has an image guard. Zero for a lastRun guard. | Depends on each sequence. Works only for sequences that have a guard at the start. The author must write good guards. | Low to medium. A new "check only" run mode. Does not help sequences that have no guard. |

**Recommendation**: Proposal A as the main mechanism, because it is the only proposal that keeps the self-reschedule bookings (production queues book each next run themselves, so the loss of the bookings is the main cause of the full rerun). Proposal B can be the fallback when the saved state is missing or damaged, instead of the full catch-up. Proposal C is independent and can come later.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: After a restart of a queue whose work is done and not due, the emulator becomes free (the queue goes idle or starts the next due work) in less than 1 minute after the resume, not 20 to 30 minutes.
- **SC-002**: 0 sequences that completed successfully before the restart, and that are not due again, run at resume.
- **SC-003**: 100% of entries whose due time came during the down time run at resume (no missed daily task).
- **SC-004**: 100% of self-reschedule bookings that were pending at the stop fire at their booked time after the restart, when the saved state is available.
- **SC-005**: For each entry skipped at resume, the operator can find the reason and the next due time in less than 1 minute from the log or the monitor.

## Assumptions

- Only queues that resume after a service restart are in scope. A manual start of a queue keeps the current behavior.- "Today" is the local calendar day of the service, as in the run loop now.
- The status goalReached counts as done, because the sequence found that the goal was already met.
- The resume state is stored in the data folder of the service, next to the existing per-queue run statistics, and is included in a backup.
- The feature does not change the web UI layout. The monitor uses its existing display of a next due time. Phone support level: no change (the monitor keeps its current support level).
- A crash between a sequence end and the save of the state can cause one extra run of that sequence at resume. This is acceptable (better one extra run than one missed run).
