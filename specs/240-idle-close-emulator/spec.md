# Feature Specification: Close the emulator during a long idle time

**Feature Branch**: `240-idle-close-emulator`  
**Created**: 2026-12-30  
**Status**: Implemented  
**Input**: User description: "I want a feature to close the emulator automatically when the queue is switching to idle if the next scheduled task is in more than 20 minutes. Make this number configurable on the api, default 20 min, but don't expose it to the UI yet, we'll do it later when reworking emulator ui."

## Terms

- **Idle pause**: the state of a running queue that has no task due (feature 073). GameBot sends the game to the
  background and brings it back when the next task is due. A queue does this only when its "pause when idle" setting
  is on.
- **Gap**: the time from now to the next scheduled task of the queue.
- **Close limit**: the new setting of this feature. When the gap is more than the close limit, GameBot closes the
  emulator.
- **Idle close**: the state of an idle pause in which GameBot closed the emulator.

## Clarifications

### Session 2026-12-30

- Q: When does GameBot start the emulator again after an idle close? → A: When the task is due, not before. The first
  task after the gap is late by the start time of the emulator and the game.
- Q: Which queues close their emulator? → A: Only queues with "pause when idle" on. Other queues do not change.
- Q: Is there one close limit, or one for each emulator or queue? → A: One value for the service. It applies to all
  emulators and queues.
- Q: What occurs when the emulator does not start for a due task? → A: The run continues. After a failed group of tries,
  GameBot sends the alert one time, and the due tasks wait. GameBot does the group of tries again every 10 minutes.
- Q: What does GameBot do between the start of the game and the due task? → A: It waits until the game is in front, for a
  maximum of 60 seconds. Then it runs the task in all cases.
- Q: What occurs when the stop of the emulator reports a failure, but the emulator closes later? → A: No special rule. The
  risk of one run restart and an early start is accepted.
- Q: Does SC-008 change, because the worst case can be about 20 minutes? → A: No. The value stays at 15 minutes.
- Q: Where does the API show that the device is not available after a failed start? → A: In the queue health and in the
  queue monitor.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - The emulator closes during a long gap (Priority: P1)

The operator runs a queue that has long gaps between its tasks. At this time, the emulator runs during the full gap and
uses CPU and memory for no result. The operator wants GameBot to close the emulator when the queue goes idle and the
next task is more than 20 minutes away. GameBot starts the emulator again when the next task is due.

**Why this priority**: This is the function that the user asks for. The close has no value without the start, because
the next task must run. Thus the two parts are one story.

**Independent Test**: Start a queue with "pause when idle" on and the next task 30 minutes away. The emulator closes when
the queue goes idle. When the task is due, the emulator starts and the task runs with success.

**Acceptance Scenarios**:

1. **Given** a running queue with "pause when idle" on and the default close limit. **When** the queue goes idle and the
   next task is 30 minutes away. **Then** GameBot closes the emulator of the queue.
2. **Given** the same queue. **When** the queue goes idle and the next task is 10 minutes away. **Then** the emulator
   continues to run, and the queue does the usual idle pause.
3. **Given** the same queue. **When** the queue goes idle and the next task is exactly 20 minutes away. **Then** the
   emulator continues to run.
4. **Given** GameBot closed the emulator for a gap. **When** the next task becomes due. **Then** GameBot starts the
   emulator, waits until it is ready, brings the game to the front, and runs the task.
5. **Given** GameBot closed the emulator for a gap. **When** the operator adds a task that is due earlier. **Then**
   GameBot starts the emulator for the earlier task and does not wait for the initial time.
6. **Given** a task is due after an idle close and all tries to start the emulator fail. **When** a later group of tries
   is successful. **Then** the run did not end, GameBot sent one alert, and the tasks that waited run in their order.

---

### User Story 2 - A closed emulator is not a fault (Priority: P1)

GameBot monitors the device of each running queue. It restarts an emulator that does not answer, and it sends alerts.
When GameBot closes the emulator itself, these functions must not see a fault. If they do, they start the emulator
again during the gap, or they send a false alert.

**Why this priority**: Without this story, the device recovery cancels the effect of User Story 1 after some minutes.

**Independent Test**: Keep a queue in an idle close for more time than the device recovery needs to act. The emulator
stays closed, the run continues, and no alert goes out.

**Acceptance Scenarios**:

1. **Given** a queue in an idle close with device recovery on. **When** the gap continues for 60 minutes. **Then** GameBot
   does not restart the run, does not start the emulator, and does not send a device alert.
2. **Given** a queue in an idle close. **When** the operator opens the queue monitor. **Then** the monitor shows the idle
   pause with the resume time, as it does now, and shows no device fault.
3. **Given** a queue in an idle close. **When** an API client reads the queue detail. **Then** the answer tells that
   GameBot closed the emulator for the idle time.
4. **Given** the emulator started again after an idle close. **When** the emulator then does not answer
   anymore. **Then** the device recovery operates as it does now.

---

### User Story 3 - Change the close limit through the API (Priority: P2)

The operator reads and changes the close limit through the API. The default is 20 minutes. The value 0 turns the function
off. The web UI does not show the value at this time.

**Why this priority**: The default value gives the full result of User Story 1. The change of the value is an adjustment.

**Independent Test**: Read the close limit through the API and get 20. Set it to 45. A queue that goes idle with a gap of
30 minutes keeps its emulator open. Restart the service and read the value again. It is 45.

**Acceptance Scenarios**:

1. **Given** a new installation or an update from an older version. **When** an API client reads the close limit.
   **Then** the answer is 20 minutes.
2. **Given** the close limit is 20. **When** an API client sets it to 45. **Then** the next queue that goes idle uses 45,
   with no service restart.
3. **Given** the close limit is 0. **When** a queue goes idle with a gap of 5 hours. **Then** GameBot does not close the
   emulator.
4. **Given** an API client sends a value that is not valid (for example -5, 1441, or a text). **When** the service gets
   the request. **Then** it refuses the request, tells the permitted range, and keeps the stored value.
5. **Given** the operator opens the web UI. **When** the operator looks at all pages. **Then** no page shows the close
   limit.

---

### Edge Cases

- **The queue has no emulator instance in its settings**: GameBot cannot start the emulator again. It does not close the
  emulator and does the usual idle pause.
- **"Pause when idle" is off**: the queue does not go into the idle pause, so GameBot does not close the emulator.
- **Something else uses the emulator**: GameBot does not close the emulator and does the usual idle pause. This applies to
  an account backup, a game install, an emulator job, and a session that the queue does not own. It also applies to a
  device recovery of the queue.
- **The idle threshold of the queue is more than the close limit**: a gap that is less than the idle threshold starts no
  idle pause. Thus GameBot does not close the emulator, also when the gap is more than the close limit.
- **The close fails**: GameBot writes the failure to the service log and does the usual idle pause. The run continues.
  If the emulator closes later, the device monitoring can see a fault and restart the run (accepted risk).
- **The game is not in front 60 seconds after its start**: GameBot runs the task. The first task after a gap must be able
  to handle a loading screen.
- **The start fails when the task is due**: GameBot tries again. If all tries of the group fail, GameBot sends the
  "recovery failed" alert, the due tasks wait, and the run continues. GameBot does the group of tries again every 10
  minutes until the emulator starts or the run stops.
- **The operator stops the queue while GameBot tries to start the emulator**: the queue stops and does no more tries.
- **The operator stops the queue during an idle close**: the queue stops immediately. The emulator stays closed.
- **The operator pauses the queue during an idle close**: the emulator stays closed. After the resume, GameBot starts the
  emulator only when a task is due.
- **A template change applies during an idle close**: GameBot computes the next task again. The emulator stays closed if
  no task is due.
- **Somebody starts the emulator by hand during an idle close**: GameBot does not close it again in the same gap. When the
  next task is due, GameBot uses the emulator that runs.
- **The service restarts during an idle close**: the queue resumes as it does now, and this includes the start of the
  emulator. When the queue goes idle again, GameBot applies the close limit again.
- **The queue has no next task**: the run ends as it does now, or the queue waits as it does now. GameBot does not close
  the emulator, because there is no gap to compare.
- **The close limit changes during an idle close**: the change has no effect on the current gap.

## Requirements *(mandatory)*

### Functional Requirements

**Close**

- **FR-001**: When a queue goes into an idle pause with a gap of more than the close limit, the system MUST close its
  emulator instance.
- **FR-002**: When the gap is equal to or less than the close limit, the system MUST do the idle pause as it does now.
  It MUST NOT close the emulator.
- **FR-003**: The system MUST make the decision one time for each idle pause, when the pause starts. The gap MUST include
  all schedule sources that the idle pause uses now.
- **FR-004**: The system MUST NOT close the emulator in these cases:
  - The queue has "pause when idle" off.
  - The queue has no emulator instance in its settings.
  - The emulator type cannot stop and start an instance.
- **FR-005**: The system MUST NOT close the emulator while one of these uses the instance:
  - An account backup, a game install, or an emulator job.
  - A session that the queue does not own.
  - A device recovery of the queue.
- **FR-006**: The system MUST close only the instance of the queue that goes idle. Other instances MUST NOT change.
- **FR-007**: When the close fails, the system MUST continue the run with the usual idle pause.

**Start**

- **FR-008**: When a task becomes due during an idle close, the system MUST start the emulator and wait until it is
  ready. Then the system MUST connect the queue to it again and start the game. The system MUST NOT start the emulator
  before the task is due.
- **FR-008a**: After it starts the game, the system MUST wait until the game is in front, for a maximum of 60 seconds. Then
  the system MUST run the task, also when the game is not in front. If the queue has no linked game, the system MUST NOT
  wait.
- **FR-009**: The system MUST start the emulator for a task that becomes due earlier than the initial resume time.
- **FR-010**: An idle close MUST NOT remove a task or change the order of the tasks. The only permitted delay is the time
  that the emulator and the game need to start, and the wait time after a failed start (FR-012a).
- **FR-011**: During an idle close, the system MUST start the emulator of the queue only when a task is due. A pause, a
  resume, or a template change MUST NOT start it.
- **FR-012**: When the start fails, the system MUST try again. The number of tries and the wait time MUST be the values
  that the device recovery uses for a failed emulator start (defaults: 3 tries, 1 minute). These tries are one group.
- **FR-012a**: When all tries of a group fail, the run MUST continue and the due tasks MUST wait. The system MUST do a new
  group of tries 10 minutes after the end of the failed group. This continues until the emulator starts or the run stops.
- **FR-012b**: The system MUST send the "recovery failed" alert one time, after the first failed group. It MUST NOT send
  it again for the same idle close.
- **FR-012c**: While the due tasks wait because of a failed start, the queue monitor and the queue health MUST show that
  the device is not available. They MUST NOT show an idle pause.
- **FR-013**: A stop of the queue during an idle close MUST take effect as fast as a stop during a usual idle pause. It
  MUST NOT start the emulator.

**Device monitoring and visibility**

- **FR-014**: During an idle close and the start that follows it, the device monitoring MUST NOT count the closed emulator
  as a fault. It MUST NOT restart the run, start a recovery, or send a device alert. The only permitted alert is the
  alert of FR-012b.
- **FR-015**: After the emulator is ready again, the device monitoring MUST operate as it does now.
- **FR-016**: During an idle close, the queue monitor and the queue health MUST show the idle pause and its resume time as
  they do now.
- **FR-017**: The queue detail of the API MUST tell if GameBot closed the emulator for an idle pause. The API MUST
  continue to tell this until the emulator is ready again.
- **FR-018**: The system MUST write each idle close, each start after it, and each failure of these to the service log.
  Each entry MUST have the queue, the instance, and the gap. The system MUST NOT write execution log entries for them.

**Setting**

- **FR-019**: The system MUST have one close limit in minutes for the service, which applies to all emulators and queues.
  The default MUST be 20.
- **FR-020**: An API client MUST be able to read and change the close limit. The permitted values MUST be whole numbers
  from 0 to 1440. The value 0 MUST turn the function off.
- **FR-021**: The system MUST refuse a value that is not permitted, tell the permitted range, and keep the stored value.
- **FR-022**: A changed close limit MUST apply to the next idle pause with no service restart. It MUST stay after a
  service restart and after an update.
- **FR-023**: The web UI MUST NOT show the close limit on any page. This includes the Configuration page, which lists the
  service parameters.
- **FR-024**: The API description MUST document the close limit with its unit, default, range, and the meaning of 0.

### Key Entities

- **Close limit**: one value for the service, in minutes. Default 20, range 0 to 1440, 0 is off. It is stored and stays
  after a restart.
- **Idle close state**: a part of the idle pause of a run. It tells that GameBot closed the emulator for this pause. It
  belongs to the run, and the system does not store it.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: With the default setting, the emulator is closed in less than 1 minute after the queue goes idle. This
  applies to 100% of the gaps of more than 20 minutes that have no exception (FR-004, FR-005).
- **SC-002**: The emulator stays open in 100% of the gaps that are 20 minutes or less.
- **SC-003**: No task is lost because of an idle close. In a 24-hour run, the same tasks run in the same order as with the
  function off.
- **SC-004**: After an idle close, the task starts in less than 5 minutes after its due time when the emulator starts
  correctly.
- **SC-005**: An idle close of 8 hours causes 0 device alerts, 0 run restarts, and 0 early starts of the emulator.
- **SC-006**: During an idle close, the emulator of the queue uses no CPU and no memory on the computer.
- **SC-007**: An API client can change the close limit with one request, and the next idle pause uses the new value.
- **SC-008**: The emulator does not start for 1 hour after a due task and then can start again. The queue then continues
  in less than 15 minutes with no operator action. The operator gets exactly 1 alert.

## Assumptions

- "The queue is switching to idle" means the start of the idle pause of feature 073 (Clarifications).
- The function is on by default with 20 minutes, also after an update. The user gave this default.
- A close limit for each emulator or queue is out of scope. It is possible later, with the new emulator UI.
- The late start of the first task after a long gap is acceptable (Clarifications). An early start of the emulator is out
  of scope.
- Two running queues cannot use the same emulator (feature 079), so a close cannot stop the work of another queue.
- The current functions to stop, start, and check an emulator instance (features 070 and 234) are sufficient.
- The end of a queue run and a manual stop do not close the emulator. Only the idle pause does.
- The web UI does not change in this feature. The UI for the close limit comes with the rework of the emulator UI.
