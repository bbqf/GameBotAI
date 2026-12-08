# Feature Specification: Standard and verbose execution logs

**Feature Branch**: `228-verbose-execution-logs`  
**Created**: 2026-12-08  
**Status**: Implemented  
**Input**: User description: "I want to have 2 levels of execution logs. Currently one should be called "verbose" and be available only in actively enabled with a checkbox on the execution logs page in both UIs. Standard logging should show only per queue which sequences ran when and if the were successful or not, not successful should also list the last error message. Standard logging should be visible in both UIs and the desktop UI should show verbose logs in addition, e.g. on a separate tab. Retention policy and all other options should apply exactly the dame to both types of logs"

## Terms

- **Verbose log**: the execution log that GameBot writes today. It has all levels: queue runs, sequence runs, commands, steps, step outcomes, and condition traces.
- **Standard log**: a new, short execution log. For each queue, it shows the sequences that ran, when they ran, and the result of each run. For a failed run, it also shows the last error message.
- **Verbose log setting**: one on/off setting. It controls if GameBot writes the verbose log.
- **Desktop layout** and **phone layout**: the two layouts of the web UI. The user calls them "both UIs".

## Clarifications

### Session 2026-12-08

- Q: Which two UIs does "both UIs" mean? → A: The desktop layout and the phone layout of the web UI. The phone layout shows the standard log and the checkbox. The desktop layout also shows a "Verbose" tab.
- Q: Should the standard log show sequence runs that have no queue? → A: Yes. Direct runs and step-through runs go in a "Direct runs" group.
- Q: In the desktop layout, should a standard log row open the verbose entry for the same run? → A: Yes. If a verbose entry exists, the row has a "Details" link. The link opens the "Verbose" tab and expands that run.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - See which sequences ran and their results (Priority: P1)

An operator opens the Execution logs page. The page shows the standard log. The standard log groups the sequence runs by queue. Each row shows the sequence name, the start time, the end time, and the result. A failed row also shows the last error message of that run. The operator sees quickly which sequences failed and why.

**Why this priority**: This is the main daily view. The operator must know if the bot did its work. The standard log is always available, also when the verbose log setting is off.

**Independent Test**: Run a queue with one sequence that succeeds and one sequence that fails. Open the Execution logs page. Make sure that the standard log shows both runs under the queue name, with the correct times, results, and the error message for the failed run.

**Acceptance Scenarios**:

1. **Given** a queue ran sequence A with success, **When** the operator opens the standard log, **Then** the log shows sequence A under that queue, with start time, end time, and the result "Done".
2. **Given** a queue ran sequence B and sequence B failed, **When** the operator opens the standard log, **Then** the log shows sequence B with the result "Failed" and the last error message of that run.
3. **Given** a sequence run is not complete, **When** the operator opens the standard log, **Then** the log shows that run with the result "Running" and no end time. The row updates when the run is complete.
4. **Given** the verbose log setting is off, **When** a queue runs, **Then** the standard log still shows each sequence run of that queue.

---

### User Story 2 - Turn the verbose log on and off (Priority: P1)

The operator wants the full details only when they look for a problem. The Execution logs page has a "Verbose log" checkbox. When the checkbox is clear, GameBot writes only the standard log. When the operator sets the checkbox, GameBot also writes the verbose log for all new runs. The checkbox is on the Execution logs page in the desktop layout and in the phone layout.

**Why this priority**: The verbose log is large. The user wants it only when they enable it.

**Independent Test**: Clear the checkbox and run a queue. Make sure that no new verbose log entries occur. Set the checkbox and run the queue again. Make sure that new verbose log entries occur.

**Acceptance Scenarios**:

1. **Given** a new installation, **When** the operator opens the Execution logs page, **Then** the "Verbose log" checkbox is clear.
2. **Given** the checkbox is clear, **When** a queue runs, **Then** GameBot writes standard log entries only.
3. **Given** the operator sets the checkbox, **When** a queue runs after that, **Then** GameBot writes standard log entries and verbose log entries.
4. **Given** the operator changes the checkbox in the phone layout, **When** the operator opens the page in the desktop layout, **Then** the checkbox shows the same value.
5. **Given** the operator changes the checkbox, **When** the service restarts, **Then** the checkbox keeps its value.
6. **Given** the operator clears the checkbox, **When** the operator opens the verbose log, **Then** the verbose log entries from before still show until the retention policy removes them.

---

### User Story 3 - See the verbose log in the desktop layout (Priority: P2)

In the desktop layout, the Execution logs page has two tabs: "Standard" and "Verbose". The "Standard" tab shows the standard log. The "Verbose" tab shows the verbose log, with the same tree, filters, and columns as the page shows today.

**Why this priority**: The verbose log is necessary to find the cause of a problem. It is used less frequently than the standard log.

**Independent Test**: Set the verbose log setting, run a queue, and open the "Verbose" tab in the desktop layout. Make sure that the tab shows the queue run with its sequences, commands, and steps.

**Acceptance Scenarios**:

1. **Given** the desktop layout, **When** the operator opens the Execution logs page, **Then** the page shows the "Standard" tab first.
2. **Given** verbose log entries exist, **When** the operator selects the "Verbose" tab, **Then** the tab shows the verbose log with all the details that the page shows today.
3. **Given** no verbose log entries exist and the setting is off, **When** the operator selects the "Verbose" tab, **Then** the tab shows a message. The message tells the operator to set the "Verbose log" checkbox to record details.
4. **Given** a sequence run has a verbose log entry, **When** the operator selects the "Details" link on its standard log row, **Then** the page opens the "Verbose" tab and expands that run.
5. **Given** a sequence run has no verbose log entry, **When** the operator looks at its standard log row, **Then** the row has no "Details" link.

---

### User Story 4 - See the standard log on a phone (Priority: P2)

The operator opens the Execution logs page on a phone. Today, the phone layout shows a "desktop only" notice for this page. After this change, the phone layout shows the standard log and the "Verbose log" checkbox. The phone layout does not show the verbose log.

**Why this priority**: The operator can check the bot results from a phone. The verbose log is too large for a phone screen.

**Independent Test**: Open the Execution logs page in the phone layout. Make sure that the page shows the standard log and the checkbox, and no "Verbose" tab.

**Acceptance Scenarios**:

1. **Given** the phone layout, **When** the operator opens the Execution logs page, **Then** the page shows the standard log and the "Verbose log" checkbox.
2. **Given** the phone layout, **When** the operator opens the Execution logs page, **Then** the page does not show the verbose log or a "Verbose" tab.

---

### User Story 5 - Same retention and options for both logs (Priority: P2)

The operator sets the retention policy one time. GameBot removes old standard log entries and old verbose log entries with the same rules. The filters on the page (name, status, time, and origin) also apply to the two logs in the same way.

**Why this priority**: The user asked for the same options for the two logs. One policy is easier to understand.

**Independent Test**: Set the retention to 1 day. Make old entries in the two logs. Let the cleanup run. Make sure that GameBot removes old entries from the two logs and keeps new entries in the two logs.

**Acceptance Scenarios**:

1. **Given** a retention of N days, **When** the cleanup runs, **Then** GameBot removes standard log entries and verbose log entries that are older than N days.
2. **Given** the retention policy is disabled, **When** the cleanup interval ends, **Then** GameBot removes no entries from the two logs.
3. **Given** the operator sets a status filter "Failed", **When** the operator changes from the "Standard" tab to the "Verbose" tab, **Then** the two tabs use the same filter value.

---

### Edge Cases

- A sequence run fails, but has no error message. The standard log shows "Failed" and the text "No error message".
- A sequence run fails with more than one error. The standard log shows only the last error message.
- The service stops during a sequence run. After the restart, the standard log shows that run as "Failed" with a message that the service stopped. This is the same rule as the verbose log uses today for an incomplete run.
- A queue run continues for more than 24 hours. The verbose log divides it into segments. The standard log shows all sequence runs of that queue in one group, with no segments.
- The operator renames or deletes a queue or a sequence after a run. The standard log shows the name that the queue and the sequence had at the time of the run.
- A sequence runs with no queue (a direct run or a step-through run). The standard log shows it in a group with the name "Direct runs".
- A run is cancelled. The standard log shows the result "Cancelled" and the cancellation reason as the message.
- A queue runs many sequences. The standard log shows the newest runs first and loads more runs on request, as the page does today.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: GameBot MUST write a standard log entry for each sequence run that a queue starts.
- **FR-002**: A standard log entry MUST contain the queue name, the sequence name, the start time, the end time, and the result. The result is one of "Running", "Done", "Failed", or "Cancelled". A "Done" run that reached its goal shows "Goal reached", as in the verbose log.
- **FR-003**: A standard log entry with the result "Failed" MUST also contain the last error message of that run. A standard log entry with the result "Cancelled" MUST contain the cancellation reason.
- **FR-004**: GameBot MUST write standard log entries at all times. The verbose log setting MUST NOT stop the standard log.
- **FR-005**: GameBot MUST write a standard log entry for a sequence run with no queue, in the group "Direct runs". This includes direct runs and step-through runs.
- **FR-006**: GameBot MUST have one verbose log setting for all users. The default value MUST be off.
- **FR-007**: When the verbose log setting is off, GameBot MUST NOT write verbose log entries.
- **FR-008**: When the verbose log setting is on, GameBot MUST write verbose log entries with the same content as the execution log has today.
- **FR-009**: A change to the verbose log setting MUST apply to runs that start after the change. It MUST NOT remove existing verbose log entries.
- **FR-010**: GameBot MUST keep the verbose log setting after a service restart.
- **FR-011**: The Execution logs page MUST show a "Verbose log" checkbox in the desktop layout and in the phone layout. The checkbox MUST show and change the verbose log setting.
- **FR-012**: In the desktop layout, the Execution logs page MUST show two tabs: "Standard" (first, selected at the start) and "Verbose".
- **FR-013**: The "Verbose" tab MUST show the verbose log with the tree, filters, columns, and update behavior that the page has today.
- **FR-014**: In the phone layout, the Execution logs page MUST show the standard log and the checkbox. It MUST NOT show the verbose log.
- **FR-015**: The standard log MUST group entries by queue. In each group, it MUST show the newest runs first.
- **FR-016**: The retention policy (enabled, retention days, and cleanup interval) MUST apply to standard log entries and to verbose log entries in the same way.
- **FR-017**: The page filters (name, status, time, and origin) and the time display option MUST apply to the two logs in the same way. One filter value MUST apply to the two tabs.
- **FR-018**: The standard log MUST show new and updated runs while a run is in progress, at the same update rate as the verbose log today.
- **FR-019**: The standard log MUST show the queue name and the sequence name from the time of the run.
- **FR-020**: The feature changes the web UI. Phone support level: **reduced**. The phone layout shows the standard log and the checkbox, but not the verbose log. The page MUST follow docs/mobile-ui-principles.md.
- **FR-021**: In the desktop layout, a standard log row MUST show a "Details" link when a verbose log entry exists for the same run. The link MUST open the "Verbose" tab and expand that run. A row with no verbose log entry MUST NOT show the link. The phone layout MUST NOT show the link.

### Key Entities

- **Standard log entry**: one sequence run. It holds the queue reference and name (or "Direct runs"), the sequence reference and name, the start time, the end time, the result, the last error message or cancellation reason, and the retention expiry time.
- **Queue run entry**: an internal entry in the standard log store, one for each queue run. It holds the queue, the start time, the end time, the result, and the run summary. Its id does not change during the run, also when the verbose log divides the run into segments. The Monitor page reads the last queue result from it. The Execution logs page does not show it. The retention policy applies to it.
- **Verbose log entry**: the execution log entry that GameBot writes today, with all its levels and details. No change to its content.
- **Verbose log setting**: one on/off value for the service. The default value is off.
- **Retention policy**: the existing policy (enabled, retention days, cleanup interval). It applies to the two logs.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: An operator can find the result and the error message of the last run of a sequence in 15 seconds or less, from the Execution logs page.
- **SC-002**: With the verbose log setting off, GameBot writes 0 verbose log entries and 0 new files in the verbose log store for new runs. This is also true for a queue run that continues for more than 24 hours.
- **SC-003**: For 100% of sequence runs, the standard log shows one entry with the correct queue, sequence, times, and result.
- **SC-004**: For 100% of failed sequence runs, the standard log entry shows the last error message, or the text "No error message".
- **SC-005**: The standard log is usable on a phone screen of 375 pixels width, with no horizontal scroll of the page.
- **SC-006**: After a cleanup, 0 entries older than the retention period remain in either log.

## Assumptions

- "Both UIs" means the desktop layout and the phone layout of the web UI (see Clarifications). The repository has no separate desktop application.
- The verbose log setting is one value for the service, not one value for each browser. GameBot writes the logs on the service, so the setting must be on the service.
- After an upgrade, the verbose log setting is off, as the user asked. Existing log entries stay until the retention policy removes them.
- The standard log has one entry for each sequence run. It does not show commands or steps.
- A sequence run with no queue (a direct run or a step-through run) goes in the "Direct runs" group. If it is not in the standard log, the operator does not see it when the verbose log setting is off.
- The "last error message" is the message of the last step or command that failed in the run. If no step failed, it is the reason for the run failure.
- The retention policy stays in the existing configuration file. This feature adds no new retention form.
- The origin filter "Step-through only" applies to the standard log entries for step-through runs in the "Direct runs" group.
