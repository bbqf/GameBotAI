# Feature Specification: Clearer Monitor and Queues pages, and tabs that always open their main view

**Feature Branch**: `239-monitoring-queues-ui`
**Created**: 2026-12-23
**Status**: Implemented
**Input**: User description: "let's improve the monitoring and queues parts of the UI. 1) list of emulators in the monitoring tab is showing queue name twice, instead the second line could show currently running sequence if any. 2) the same on the detail page, the running sequence is already shown there. Also there there's State and Device state - if they are not the same, what's the difference? 3) Queues tab. The list is showing running even if the queue is idling, this can be fixed. 4) detail queue page misses the actual next to be run sequence (showing only, running works fine), e.g. when it show running EnsureCityScreen, the Up Next is not the sequence that will run after it, but the one after, maybe it happens only with the "run before each" sequences. 5) it would be great to have the Device clickable in the queue detail page, that should open the monitor of this queue detail page. 6) navigation in general gets inconsistent if you click another tab, e.g. queues, having monitoring tab open - if you click back it goes to the details page, which is ok, but if you click monitor again, it lands in the detail page instead of the list, check all tabs, if you click a tab, it should always land in the "main" view of those tab."

## Background

The operator uses the Monitor and Queues pages to see what each emulator does now and what it does next. Six problems make these pages hard to trust:

- **The queue name shows two times.** The name of a session on the Monitor page already starts with the queue name, for example "Farm-1 (emulator-5556)". The list and the detail page then show the queue name again.
- **State and Device look the same.** They are two different checks:
  - **State** is the state of the emulator session now. The system calculates it at each refresh from the screen captures. It can be Live, No answer, Restarting, or Stopping.
  - **Device** is the last result of the device check of the queue. The queue uses this result to hold its work and to start a device recovery. It has a value only while a queue runs on the emulator. It also includes a check of the connection to the emulator.
  - The two values are usually the same. They can be different for a short time, or when the connection is lost but the last captures are still new.
- **An idle queue shows "Running".** The status shows only that the queue is started. It does not show that the queue waits for its next time.
- **"Up next" does not show the next sequence.** When the time of a booked sequence comes, the queue takes the booking off its waiting list. Then it runs the "before each run" sequences. The "Up next" list reads only the waiting list. Thus the booked sequence is missing while a "before each run" sequence runs. When some bookings are due at the same time, all of them are missing until each one runs.
- **There is no direct way from a queue to its emulator.** The operator must open the Monitor page and find the emulator in the list.
- **A tab does not always open its main view.** The operator goes to a different tab, but the address of the page keeps the opened session. The Monitor tab then opens the detail page again.

## Clarifications

### Session 2026-12-23

- Q: Which sequences count as "next" in "Up next", when a queue has more than one helper sequence ("before each run" or "after every step")? → A: The next main sequence shows first. The helper sequences stay in one group at the end of the list, as they are now.
- Q: How does the Monitor page show the State and the device check of the queue? → A: It shows the State only, plus the device check of the queue when that check failed. The value of the State does not matter for this rule.
- Q: What does the status filter "Running" find in the Queues list? → A: Only the queues with the status "Running". A new option "Idle" finds the idle queues.
- Q: What does the Monitor list show for an emulator when no sequence runs? → A: What the queue does, with the same text as the Activity text on the Queues list, for example "Next run at 14:30", "Paused", or "Nothing scheduled". It shows "No queue" when no queue uses the emulator.
- Q: Which status does a queue show when the failure policy paused it? → A: "Paused", with the Activity text "Paused after failures" and a "Resume" button.
- Q: What does the Queues list show when a queue holds its due work because the device check failed? → A: The status stays "Running", with the "Not live" mark (also on the desktop) and the Activity text "Waiting for the device".
- Q: Which page does the Authoring tab open? → A: Always the list of Sequences. Sequences is also the default sub-tab and the first sub-tab in the row.
- Q: What happens to edits that are not saved when the operator selects a tab? → A: Each tab, sub-tab, and Settings entry asks first when an open editor has edits that are not saved.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - "Up next" shows the sequence that runs next (Priority: P1)

The operator opens the detail page of a running queue. A "before each run" sequence (for example EnsureCityScreen) runs now. The first item of "Up next" is the sequence that EnsureCityScreen prepares for, not the sequence after it.

**Why this priority**: The list gives incorrect information now. The operator uses it to decide if it is safe to pause the queue, to stop it, or to book more work.

**Independent Test**: Use a queue with one "before each run" sequence and two booked sequences at different times. Wait until the first booking is due and the "before each run" sequence runs. Then compare the first item of "Up next" with the sequence that runs next.

**Acceptance Scenarios**:

1. **Given** a queue with a "before each run" sequence H and the bookings A (due now) and B (due later), **When** H runs before A, **Then** "Now" shows H, and "Up next" shows A first and B after it.
2. **Given** the same queue, **When** H ends and A runs, **Then** "Now" shows A, "Up next" does not show this run of A, and B is the first item.
3. **Given** the bookings A, B, and C, all due now, **When** the queue runs A, **Then** "Up next" shows B and C in the order in which they run.
4. **Given** sequence A runs now and has one more booking at a later time, **When** the operator reads "Up next", **Then** the later booking of A shows with its time.
5. **Given** a daily entry D is due and H runs before D, **When** the operator reads "Up next", **Then** D shows first. **When** D itself runs, **Then** "Up next" does not show D as due.
6. **Given** a queue with two "before each run" sequences H1 and H2, and the booking A (due now), **When** H1 runs, **Then** A shows first, and H1 and H2 show only in the group at the end of the list.

---

### User Story 2 - A tab always opens its main view (Priority: P1)

The operator opens the detail page of an emulator on the Monitor tab. The operator goes to the Queues tab and then selects the Monitor tab again. The list of emulators opens. The same rule applies to all tabs.

**Why this priority**: The tabs are the main navigation. A tab that opens a different page each time makes each task slower.

**Independent Test**: On each tab, open an item, go to a different tab, and select the first tab again. The main view opens each time.

**Acceptance Scenarios**:

1. **Given** the detail page of an emulator is open, **When** the operator selects Queues and then Monitor, **Then** the list of emulators opens.
2. **Given** the detail page of an emulator is open, **When** the operator selects the Monitor tab, **Then** the list of emulators opens.
3. **Given** the operator went from the detail page of an emulator to Queues with a tab, **When** the operator uses the back control of the browser on a phone, **Then** the detail page of the emulator opens again, as it does now.
4. **Given** a queue is open, **When** the operator goes to a different tab and selects Queues again, **Then** the list of queues opens, not the item. **Given** a command, a sequence, a game, or an image is open, **When** the operator goes to a different tab and selects Authoring again, **Then** the list of sequences opens.
5. **Given** the operator opened a link to one item (for example a sequence), **When** the operator goes to a different tab and comes back with the tab, **Then** the list opens. The link opens the item only one time.
6. **Given** an open editor has edits that are not saved, **When** the operator selects a main tab, a sub-tab, or a Settings entry, **Then** the page asks first. When the operator stays, the editor, the edits, and the active tab do not change. When the operator leaves, the main view of the selected tab opens, and the edits are lost.
7. **Given** the operator opened the main view with a tab, **When** the operator reloads the page, **Then** the main view opens again.
8. **Given** the sub-tab Games of Authoring is open, **When** the operator selects the Authoring tab, **Then** the list of sequences opens.
9. **Given** the Authoring tab is open, **When** the operator reads the row of sub-tabs, **Then** the order is Sequences, Commands, Games, Images, Backup & Restore.
10. **Given** a command is open, **When** the operator selects the sub-tab Commands, **Then** the list of commands opens.

---

### User Story 3 - The Queues list shows an idle queue as "Idle" (Priority: P2)

The operator looks at the Queues list. A queue that runs a sequence shows "Running". A queue that is started, but waits for its next time, shows "Idle".

**Why this priority**: The operator can then see which queues work now, without a read of the Activity text of each row.

**Independent Test**: Start two queues: one with a long sequence, and one with a booking in one hour. Compare the status of the two rows.

**Acceptance Scenarios**:

1. **Given** a started queue that runs a sequence, **When** the list shows, **Then** its status is "Running".
2. **Given** a started queue with no work due now, **When** the list shows, **Then** its status is "Idle", and the Activity text shows the next time, as it does now.
3. **Given** a started queue in an idle pause (the game is in the background), **When** the list shows, **Then** its status is "Idle".
4. **Given** a queue that the operator paused, **When** the list shows, **Then** its status is "Paused" or "Pausing", not "Idle".
5. **Given** the status filter, **When** the operator selects "Idle", **Then** only the idle queues show. **When** the operator selects "Running", **Then** the idle queues do not show.
6. **Given** an idle queue, **When** the operator opens its detail page, **Then** the header shows "Idle", and the Pause and Stop controls stay available.
7. **Given** the failure policy paused a queue, **When** the list or the detail page shows, **Then** its status is "Paused", its Activity text is "Paused after failures", and it has a "Resume" button in place of "Pause".
8. **Given** the same queue, **When** the operator selects "Resume", **Then** the queue continues, and its status changes to "Running" or "Idle".
9. **Given** a started queue that holds due work because its device check failed, **When** the list shows on the desktop or on a phone, **Then** its status is "Running", the "Not live" mark shows, and the Activity text is "Waiting for the device".

---

### User Story 4 - The Monitor page shows each fact one time (Priority: P2)

The operator opens the Monitor page on a phone. Each emulator shows its name on the first line and the sequence that runs now on the second line. When no sequence runs, the second line shows what the queue does. The queue name shows one time. The detail page shows one state, and shows the device check of the queue only when that check failed.

**Why this priority**: The second line has more use when it shows the current work. One clear state removes the question about the difference between the two values.

**Independent Test**: Use three emulators: one with a running queue, one with an idle queue, and one with no queue. Open the list and each detail page. Count how many times the queue name shows.

**Acceptance Scenarios**:

1. **Given** a queue runs a sequence on an emulator, **When** the list shows on a phone, **Then** the second line is the name of the sequence, not the queue name.
2. **Given** a queue uses the emulator and runs no sequence, **When** the list shows on a phone, **Then** the second line is the Activity text of the queue, for example "Next run at 14:30", "Paused", or "Nothing scheduled".
3. **Given** the desktop list, **When** it shows, **Then** the queue name is only in the Name column. One column shows the same text as the second line on a phone.
4. **Given** the detail page of an emulator with a queue, **When** it shows, **Then** the queue name is only in the title, and the Sequence row stays.
5. **Given** the device check of the queue is live, or has no result, **When** the list or the detail page shows, **Then** only the State shows, with no separate Device value.
6. **Given** the device check of the queue is not live, **When** the detail page shows, **Then** a separate line tells that the queue holds its work because its device check failed. The line shows for each value of the State, for example "Live" and "No answer".
7. **Given** the device check of the queue is not live, **When** the list shows, **Then** the emulator has a mark for the failed check, on the desktop and on a phone.
8. **Given** no queue uses the emulator, **When** the list shows on a phone, **Then** the second line is "No queue".

---

### User Story 5 - Open the emulator monitor from the queue (Priority: P3)

The operator is on the detail page of a running queue. The operator selects the Device value. The Monitor page opens and shows the emulator of this queue.

**Why this priority**: It saves some steps, but the operator can already get to the same page through the Monitor tab.

**Independent Test**: Start two queues on two emulators. Open each queue and select its Device value. The Monitor page shows the correct emulator each time.

**Acceptance Scenarios**:

1. **Given** the detail page of a running queue, **When** the operator selects the Device value, **Then** the Monitor detail page of the emulator of this queue opens, and the Monitor tab is the active tab.
2. **Given** the Monitor detail page that opened from a queue, **When** the operator uses the back arrow of the page, **Then** the detail page of the same queue opens.
3. **Given** the Monitor detail page that opened from a queue, **When** the operator selects the Monitor tab, **Then** the list of emulators opens (User Story 2).
4. **Given** the queue has no emulator session now (for example during a device recovery), **When** the detail page shows, **Then** the Device value is plain text and is not a link.

---

### Edge Cases

- **No monitor data yet**: The status of a started queue is "Running" until the first data arrive. The status does not change to "Idle" without data.
- **The short time between two sequences**: A queue with work that is due now does not show "Idle" between two sequences.
- **The queue holds due work because the device is not live**: The status is "Running", not "Idle", because the work is late. The Activity text is "Waiting for the device".
- **The device is not live, but the queue has no work due now**: The status is "Idle", the Activity text shows the next time, and the "Not live" mark shows.
- **The failure policy paused the queue**: The status is "Paused", because the queue does not continue by itself. The filter "Paused" finds this queue.
- **The failure policy and the operator both paused the queue**: The Activity text is "Paused after failures". Each "Resume" ends one pause, the pause of the operator first, as it does now. The status stays "Paused" until the two pauses end.
- **A "before each run" sequence fails**: The booked sequence still runs, thus it stays first in "Up next".
- **The device check holds a booked sequence**: The sequence goes back to the waiting list. "Up next" shows it one time, not two times.
- **An operator cancels a booking that is due**: "Up next" does not show it after the next refresh.
- **The same sequence has more than one booking**: Each booking is one item. The run in progress removes only its own item.
- **A session with no queue**: The name is the game or the emulator. The second line is "No queue".
- **The title does not contain the queue name** (for example a session that started for a game): The page shows the queue name one time, in its own line.
- **The automatic save of a running queue failed or still runs**: The page asks before a tab leaves the queue, as the back arrow does now.
- **The session ends while its detail page is open**: The page shows "Session ended" and the list, as it does now.
- **The session ends between the refresh and the selection of the Device value**: The Monitor page shows "Session ended" and the list.
- **The queue is deleted while its Monitor detail page is open**: The back arrow opens the Queues list, and the list shows an error message.

## Requirements *(mandatory)*

### Functional Requirements

**Up next (User Story 1)**

- **FR-001**: While a "before each run" sequence runs, the first item of "Up next" MUST be the main sequence that it prepares for. This applies also when more "before each run" sequences must run first. The helper sequences ("before each run" and "after every step") MUST show one time each, in one group at the end of the list.
- **FR-002**: "Up next" MUST contain each booking that is due and did not start, also when the queue already took it off its waiting list.
- **FR-003**: "Up next" MUST NOT contain the run that is in progress. Other bookings of the same sequence MUST stay in the list.
- **FR-004**: The items that are due MUST show in the order in which the queue runs them, before the items with a later time.
- **FR-005**: "Up next" MUST contain all types of booked work of the run: run-next requests, live schedules, daily and relative timers, and retries of daily entries. It MUST also contain the bookings that a sequence made: for a time, for the end of the cycle, or for the start of the next cycle.
- **FR-006**: This feature MUST NOT change which sequences the queue runs, or when it runs them.

**Navigation (User Story 2)**

- **FR-007**: A click on a main tab MUST open the main view of that tab, from each page, also when the tab is already active.
- **FR-008**: The same rule MUST apply to the sub-tabs of Authoring and to the entries of the Settings menu. On a phone, it MUST apply to the tab bar and the More page.
- **FR-009**: A click on a tab MUST remove the opened item of the old page from the address of the page.
- **FR-010**: An item that the address names at the start MUST open only one time. A later click on its tab MUST open the main view. This also applies to an old address that names the item in its path, for example `/commands/<id>/edit`. After the click, a reload MUST NOT open the item again. A click on a tab MUST also leave the "Not Found" page of an old address.
- **FR-011**: The back and forward controls of the browser MUST continue to work as they do now. They MUST open the detail page that the operator left.
- **FR-012**: An open editor can have edits that are not saved. Each main tab, sub-tab, Settings entry, and phone tab MUST then ask the operator before it leaves the editor. This applies to each editor that asks on its back arrow today: commands, sequences, games, the queue settings, and the entry page of a queue on a phone. The page MUST ask one time for each click, and MUST NOT ask when there are no such edits. The checks on the back arrow and on a reload of the page MUST continue to work as they do now.
- **FR-029**: A click on the Authoring tab MUST always open the list of sequences, also when a different sub-tab was open last. Sequences MUST be the first sub-tab, and the default sub-tab when the address names none. The order of the other sub-tabs MUST NOT change. An address that names a sub-tab MUST continue to open that sub-tab.

**Queue status (User Story 3)**

- **FR-013**: A queue is idle when it is started, has no pause, runs no sequence, and has no work due now. The Queues list, the queue cards on a phone, and the header of the queue detail page MUST show "Idle" for this queue.
- **FR-014**: "Idle" MUST have a look that is different from "Running", "Paused", and "Stopped", in color and in text.
- **FR-015**: The status filter MUST have the new option "Idle", which finds only the queues with the status "Idle". The option "Running" MUST find only the queues with the status "Running". The filter MUST always agree with the status that the row shows. The option "Paused" MUST find the queues with the status "Paused" or "Pausing", as it does now.
- **FR-016**: The controls of an idle queue (Pause, Stop, Edit) MUST be the same as the controls of a running queue.
- **FR-026**: A queue that the failure policy paused MUST show the status "Paused" and the Activity text "Paused after failures". It MUST have a "Resume" button in place of "Pause". This applies to the Queues list, the queue cards on a phone, and the queue detail page. The text of an operator pause MUST stay "Paused".
- **FR-027**: The Queues list MUST show the "Not live" mark for each started queue whose device check failed, on the desktop and on a phone. Such a queue can have work due now and run no sequence. Its status MUST then be "Running", and its Activity text MUST be "Waiting for the device".
- **FR-028**: A started queue with no pause MUST show "Running" when it runs a sequence or has work due now. In all other cases, FR-013 applies.

**Monitor page (User Story 4)**

- **FR-017**: The Monitor list and the Monitor detail page MUST show the queue name one time for each emulator that a queue uses.
- **FR-018**: The Monitor list MUST show the name of the sequence that runs now on each emulator. When no sequence runs, it MUST show the Activity text of the queue, with the same text as the Queues list. When no queue uses the emulator, it MUST show "No queue". On a phone, this text is the second line of the list item. On the desktop, it is one column.
- **FR-019**: The list and the detail page MUST show one state for the emulator. They MUST show the device check of the queue when it failed (not live), for each value of the State. They MUST NOT show it when it is live or has no result.
- **FR-020**: When the device check of the queue shows, its text MUST tell what it means for the queue. Its label MUST NOT be the word "Device" alone.

**Device link (User Story 5)**

- **FR-021**: On the detail page of a running queue, each Device value MUST be a link. It MUST open the Monitor detail page of the emulator session of this queue, on the desktop and on a phone.
- **FR-022**: The link MUST work with the keyboard, and its name for a screen reader MUST tell that it opens the monitor.
- **FR-023**: When the queue has no emulator session, the Device value MUST be plain text.
- **FR-024**: The back arrow of a Monitor detail page that opened from a queue MUST open the detail page of that queue.

**General**

- **FR-025**: The feature MUST keep the phone support levels: Monitor `full`, Queues `reduced`. All changes of this feature MUST work on a phone and MUST follow docs/mobile-ui-principles.md.

### Key Entities

- **Queue status**: The state of a queue that the operator sees: Running, Idle, Paused, Pausing, or Stopped. A running queue runs a sequence or has work due now. An idle queue is started, with no work due now. The operator or the failure policy can pause a queue. "Idle" is new. It comes from the data of the run and is not saved.
- **Up next item**: One future run of a sequence: the sequence, the reason, and the expected time. A run in progress is not an item.
- **Emulator session**: The connection to one emulator. It has a name, a State, the queue that owns it (or none), and the sequence that runs now (or none).
- **Device check of the queue**: The last result of the check that a running queue does on its emulator. The queue holds its work when the result is not live.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Use a test run with "before each run" sequences and at least 10 booked runs. The first item of "Up next" agrees with the next booked sequence that runs, in 100% of the runs.
- **SC-002**: For all tabs, sub-tabs, and Settings entries, a click opens the main view in 100% of the cases, from each opened item.
- **SC-003**: The status column alone tells the operator which queues have work now ("Running"). It also tells which queues wait for their next time ("Idle"), and which queues need a "Resume" ("Paused").
- **SC-004**: The status of a queue changes between "Running" and "Idle" on the screen not more than 10 seconds after the change occurs.
- **SC-005**: The queue name shows exactly one time for each emulator that a queue uses, on the Monitor list and on the Monitor detail page.
- **SC-006**: The operator gets from a running queue to the live picture of its emulator with one click.
- **SC-007**: A click on a tab never removes edits that are not saved without a question, from each editor in FR-012.

## Assumptions

- **"Main view"** is the list of the tab. For Authoring, it is the list of sequences. For Settings, it is the first page of the menu, as it is now. A page with no detail view is its own main view.
- **"Idle" is a display state only**: The start, stop, and pause rules, and the stored status of a queue, do not change.
- **Browser history on the desktop**: The desktop pages do not add steps to the browser history now, and this feature does not add them. The back arrow on the page is the way back there.
- **The two checks stay**: The State and the device check of the queue stay as two checks in the system. Only the display changes.
- **Filters and scroll position**: A click on a tab does not have to keep the filters or the scroll position of the list.

## Out of Scope

- A change of the device check rules, the device recovery, or the run rules of a queue.
- Browser history on the desktop.
- Changes to the pages of other tabs, other than the navigation rule.
