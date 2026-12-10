# Feature Specification: Reduce the idle memory of the service

**Feature Branch**: `229-reduce-idle-memory`
**Created**: 2026-12-10
**Status**: Implemented
**Input**: User description: "I want to reduce the RAM footprint of the service. It's eating 4GB of RAM while idling. Check for the memory consumption, try to find out what's in RAM but unneeded, like the execution logs, maybe, etc. Think of some options and ask me what I think makes sense."

## Background: measured state (2026-12-10)

- The installed service process uses 4,261 MB working set and 4,473 MB private memory. It has run for 2 days and it is idle.
- The data folder has 100,168 execution log files (1,277 MB on disk). The oldest file is 7 days old, so the 7-day retention operates. The service writes approximately 14,000 execution logs each day. Verbose execution logs are on.
- At start, the service reads all execution log files and keeps every full entry in memory for all of its life. A new log or a log update copies the full list of 100,000 entries.
- The standard logs (3,793 files, 2.2 MB) use the same approach, but they are small.
- The background screen capture keeps one decoded frame for each open session. It captures a new frame each 500 ms while a session is open. A session stays open for 30 minutes after the last activity.
- The service uses the server garbage collector. This collector keeps large memory reserves for each processor core and it gives memory back to the operating system slowly.

## Clarifications

### Session 2026-12-10

- Q: How should the execution logs be kept in memory? → A: Keep only a small summary for each log in memory. Read the full log from disk on request.
- Q: Which garbage collector setting? → A: Workstation garbage collector.
- Q: What should the background screen capture do when nothing uses it? → A: Pause it after 60 seconds with no sequence run and no frame request. Start it again when it is needed.
- Q: What resets the 60-second capture idle timer? → A: Every request for a current frame of the session (web UI live view, image capture, steps, triggers).
- Q: How do we check the memory target? → A: An automated CI test of the log store memory for each entry, plus one manual measurement of the installed service.
- Q: Must the service show its own memory use? → A: Yes, through an authenticated API (private memory, managed heap, number of log summaries). No web UI change.
- Q: Does the capture stay on between the firings of a running queue? → A: No. Only a sequence that executes keeps the capture on. The wait between firings is idle time.
- Q: Must the 48-hour memory value be checked? → A: No. SC-002 and the matching acceptance scenario are removed.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - The idle service uses little memory (Priority: P1)

The operator runs the service all the time on a computer that also runs emulators. When no queue runs and no person uses the web UI, the service must use a small quantity of memory, so that the emulators and other programs have enough memory.

**Why this priority**: This is the problem that the user reports. The execution log list is the largest single memory holder.

**Independent Test**: Start the service with a data folder that has 7 days of execution logs (approximately 100,000 files). Wait until the start tasks are complete. Measure the private memory of the process.

**Acceptance Scenarios**:

1. **Given** a data folder with 100,000 execution logs, **When** the service starts and becomes idle, **Then** the private memory of the process is less than the target in SC-001.

---

### User Story 2 - The execution log page continues to work (Priority: P1)

The operator opens the execution log list, filters it, sorts it, and opens one log with its child entries. The results and the speed must stay acceptable after the memory change.

**Why this priority**: A memory reduction that makes the log page wrong or very slow is not acceptable.

**Independent Test**: With 100,000 execution logs, use the list, the filters, the sort, the detail view, and the subtree view. Compare the results with the current version.

**Acceptance Scenarios**:

1. **Given** 100,000 execution logs, **When** the operator opens the first page of the list, **Then** the list shows in less than 2 seconds.
2. **Given** a filter on status, object, or time, **When** the operator applies it, **Then** the result is the same as in the current version.
3. **Given** a log with child entries, **When** the operator opens it, **Then** the detail and all child entries show the same data as in the current version.

---

### User Story 3 - Memory goes down after activity stops (Priority: P2)

After a queue run or a session in the web UI, the operator stops all activity. The memory of the service must go down to near the idle level in a short time.

**Why this priority**: The emulator screen capture and the garbage collector keep memory after the activity stops.

**Independent Test**: Run a queue for 10 minutes, then stop it. Measure the private memory 10 minutes after the stop.

**Acceptance Scenarios**:

1. **Given** a queue ran for 10 minutes, **When** 10 minutes pass with no activity, **Then** the private memory is not more than 25% above the idle value from SC-001.

---

### Edge Cases

- One execution log file is very large (1.6 MB, a sequence with many detail lines). The list and the detail view must work with it.
- An execution log file is damaged or a person deleted it while the service runs. The list must skip it and the service must not stop.
- The retention policy is off. The memory for each execution log must stay small (FR-002). It must not depend on the size of the log details.
- A queue runs and writes many logs while the operator opens the log list. The list must show the new logs and must not show deleted logs.
- The screen capture of a session paused because of idle time, and then a queue run or the web UI needs a frame. The capture must start again and give a current frame, not an old frame.
- The service restarts while a run is in progress. The start sweep must continue to close abandoned "running" logs.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The service MUST NOT keep the full content of all execution logs in memory. The service MUST keep only a small summary of each execution log in memory (id, time, status, object type, object id, object display name, parent and root ids, origin). It MUST read the full log from disk when a person or a function needs the details.
- **FR-002**: The memory that the execution log store uses MUST NOT increase in proportion to the size of the log details on disk.
- **FR-003**: A new execution log or a log update MUST NOT copy the full list of logs.
- **FR-004**: The list, filter, sort, paging, detail, and subtree functions for execution logs MUST give the same results as before the change.
- **FR-005**: The start sweep that closes abandoned "running" logs and the retention cleanup MUST continue to operate.
- **FR-006**: The standard log store MUST NOT copy its full list for each write. It MAY keep the full entries in memory, because a standard log entry has no details and its size is the same as an execution log summary.
- **FR-007**: The service MUST use the workstation garbage collector, with concurrent collection on.
- **FR-008**: The background screen capture MUST pause for a session when no sequence executes on it and no request asks for a current frame of it for 60 seconds. The wait between two firings of a queue counts as idle time. Every request for a current frame of the session resets this timer: the web UI live view, image capture, step evaluation, and trigger evaluation. When the capture pauses, it MUST release the frame that it keeps. It MUST start again when a sequence starts on the session or a client needs a frame. The first frame after a pause can have a short delay.
- **FR-009**: The change MUST NOT change the format or the location of the log files on disk. Existing log files MUST stay readable.
- **FR-010**: An automated test MUST load a large set of generated execution logs (with large details) into the execution log store and check that the managed memory for each entry stays below a fixed limit. The test MUST run in CI.
- **FR-011**: The service MUST report its memory use through the API: private memory, managed heap size, and the number of execution log summaries in memory. Only an authenticated client MUST be able to read these values. The anonymous health check MUST NOT show them. The web UI does not change.

### Key Entities

- **Execution log entry**: One record of a run of a queue, sequence, step, or command. It has an id, time, status, object reference, parent and root ids, and details (step outcomes, loop iterations, condition trace, attributes). The details are the large part.
- **Execution log summary**: The small part of an entry that the list, filter, sort, and subtree functions need (id, time, status, object type, object id, object display name, parent and root ids, origin). It does not contain the details.
- **Standard log entry**: One record of a standard (non-verbose) log. It is small.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: With 100,000 execution logs on disk, the idle service uses less than 500 MB private memory (now 4,473 MB). A person measures this one time on the installed service after the change.
- **SC-003**: The first page of the execution log list shows in less than 2 seconds with 100,000 logs.
- **SC-004**: The detail view of one execution log shows in less than 1 second, also for a 1.6 MB log.
- **SC-005**: All existing tests for the execution log and standard log functions pass with no change to the expected results.

## Assumptions

- The measured target is the private memory of the service process. The memory of the emulators is not part of this feature.
- The 7-day retention and the number of logs each day (approximately 14,000) stay the same.
- Verbose execution logs stay on. The user does not want fewer logs; the user wants less memory for the logs.
- The disk is a local SSD, so a read of one log file on request is fast.
- The capture session store (maximum 10 images) and the other small stores are not part of this feature, because they are small and have limits.
