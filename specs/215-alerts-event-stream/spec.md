# Feature Specification: Alerts event stream

**Feature Branch**: `215-alerts-event-stream`
**Created**: 2026-12-02
**Status**: Implemented
**Input**: User description: "as an operator, I want the current Alerts tab in both UIs to be moved under settings, as it reflects the settings of the alerts. The Alerts tab has to implement the same alert stream that's being sent via current alerting mechanism. The tab should display a stream of events, as they appear in Telegram if configured. We'll need to store the events somewhere, keeping the same retention period as is in use for the execution logs. The alerts tab should show a table according to the current UI guidelines, showing the time, status - color+text, source queue, sequence and extended text if any. The table should be sorted descending by time by default, but should support filtering (partial string)/sorting on any column"

## Terms

- **Alert event**: one message that the alert mechanism decides to send. It is the same message that a Telegram
  target gets when a target is configured.
- **Alert settings page**: the page that the top tab "Alerts" shows now. It shows the alert targets (for example
  Telegram) and lets the operator add, edit, test, and delete them.
- **Alerts page**: the new page of the top tab "Alerts". It shows the stream of alert events.
- **Extra text**: the text that a Telegram message adds after the status. The API field and the table column for it
  have the name "Text". The user request calls it "extended text".
- **Retention policy**: the policy of the execution logs (on or off, and a count of days) that removes old entries.

## Clarifications

### Session 2026-12-02

- Q: Which message types must the Alerts table show? → A: All sent messages: run results, device alerts, and
  notify-step texts.
- Q: What happens to the alert events when the retention policy is off? → A: The same as the execution logs: the
  system keeps all events. There is no count cap.
- Q: How much of the Alerts event table must work on the phone? → A: Reduced: two-line rows, one filter for all
  columns, no column sort.
- Q: Must the table show if Telegram got each message? → A: No. The table shows what was sent. There is no delivery
  column.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - See the alert events in the Alerts tab (Priority: P1)

The operator opens the Alerts tab. The tab shows a table of the alert events, with the newest event at the top. Each row
shows the time, the status (a color and a text), the source queue, the sequence, and the extra text of the event. The
operator can see what happened without Telegram, and also when no Telegram target is configured.

**Why this priority**: This is the main value of the feature. Today an operator who does not use Telegram, or who
missed a message, cannot see the alerts at all.

**Independent Test**: Run a queue so that it sends a failure alert and a success alert. Open the Alerts tab. Make sure
that 2 rows show, the newest first, with the same status, queue, sequence, and text as the Telegram messages.

**Acceptance Scenarios**:

1. **Given** a queue with the alert level "Success and failure". **When** a sequence of the queue fails. **Then** the
   Alerts table shows a new row. The row has the time of the event, a red "Failure" status, the queue name, and the
   sequence name.
2. **Given** a goal-reached step with a message ends a run. **When** the operator opens the Alerts tab. **Then** the row
   shows a blue "Goal reached" status. The text column shows the message of the step.
3. **Given** a device of a queue stays not live for longer than the alert time. **When** the alert occurs. **Then** the
   row shows a red "Not live" status and the queue name. The sequence column shows "—". The text column shows the
   liveness reason.
4. **Given** a sequence runs a notify step. **When** the step sends its text. **Then** the row shows the status
   "Message", the queue name, the sequence name, and the text of the step.
5. **Given** no alert target is configured. **When** an event occurs that the alert mechanism would send. **Then** the
   Alerts table still shows the event.
6. **Given** the queue level or the failure streak rules drop a message, for example a repeated failure. **When** the
   operator opens the Alerts tab. **Then** no row shows for the dropped message, the same as in Telegram.
7. **Given** the Alerts tab is open with the default order. **When** a new event occurs. **Then** the new row shows at
   the top of the table in 5 seconds or less. The operator does not have to reload the page.

---

### User Story 2 - Filter and sort the alert events (Priority: P2)

The operator types a part of a text into a filter to find events, for example all events of one queue or all failures.
The operator clicks a column header to sort the table by that column.

**Why this priority**: The table can have many events. Without filters and sort, the operator cannot find a specific
event quickly.

**Independent Test**: Create events for 2 queues. Type a part of the name of one queue into the queue filter. Make sure
that only the rows of that queue show. Click the "Queue" header and make sure that the order changes.

**Acceptance Scenarios**:

1. **Given** the table shows events of the queues "Farm A" and "Farm B". **When** the operator types "rm b" into the
   queue filter. **Then** only the events of "Farm B" show.
2. **Given** a filter value with upper-case and lower-case letters. **When** the filter applies. **Then** the match
   ignores the case.
3. **Given** filters on 2 columns. **When** both have a value. **Then** a row shows only if it matches both filters.
4. **Given** the default order (time, newest first). **When** the operator clicks the "Status" header. **Then** the
   table sorts by status text from A to Z. **When** the operator clicks the same header again. **Then** the order
   changes to Z to A.
5. **Given** a filter that matches no event. **When** the filter applies. **Then** the table shows the empty state "No
   items.". The filter bar stays visible.

---

### User Story 3 - Find the alert targets under Settings (Priority: P2)

The operator opens Settings and selects the page "Alert settings" to add, edit, test, or delete alert targets. On the
phone, the operator opens More and selects "Alert settings".

**Why this priority**: The targets are settings. The move frees the Alerts tab for the event stream (story 1). All
functions of the current page must stay available.

**Independent Test**: On the desktop, open Settings, then "Alert settings". Add a Telegram target and send a test
message. On the phone, open More, then "Alert settings", and do the same.

**Acceptance Scenarios**:

1. **Given** the desktop UI. **When** the operator opens the Settings tab. **Then** the second row of tabs has the
   sub-tab "Alert settings".
2. **Given** the operator opens "Alert settings". **When** the page loads. **Then** it has all the functions of the
   current Alerts page with no change: list, add, edit, test, and delete of targets.
3. **Given** the phone UI. **When** the operator opens More. **Then** a menu row "Alert settings" opens the page. The
   page has a back arrow to More.
4. **Given** an old link or bookmark to the current Alerts page address. **When** the operator opens it. **Then** the UI
   shows the "Alert settings" page.

---

### User Story 4 - Old events go away with the execution logs (Priority: P3)

The stored alert events use the retention policy of the execution logs. When the operator changes the retention days
of the execution logs, the alert events use the new value. The operator does not have to set a second policy.

**Why this priority**: The storage must not grow without a limit. The operator expects one policy for all history data.

**Independent Test**: Set the retention of the execution logs to 1 day. Make an event that is older than 1 day (for
example with a test clock). Wait for one cleanup cycle. Make sure that the event is not in the Alerts table, and that a
new event stays.

**Acceptance Scenarios**:

1. **Given** the retention policy is on with N days. **When** a cleanup cycle runs. **Then** the system removes the
   alert events that are older than N days. It keeps all newer events.
2. **Given** the retention policy is off. **When** a cleanup cycle runs. **Then** the system removes no alert event, the
   same as for the execution logs.
3. **Given** the service restarts. **When** the operator opens the Alerts tab. **Then** the events from before the
   restart still show.

---

### Edge Cases

- A queue or a sequence is renamed or deleted after an event: the row keeps the names that the event had when it
  occurred. If a name was not available at that time, the row shows the ID, the same as the Telegram text.
- An event has no sequence (device alerts): the sequence cell shows "—".
- A notify step runs outside a queue (for example from the Execution page): the event has no queue. The queue cell
  shows "—".
- An event has no extra text: the text cell shows "—".
- A long text or a text with many lines: the cell shows one line that ends with "…". The full text shows in the
  tooltip.
- A send to Telegram fails or times out: the event still shows in the table. The table shows what the mechanism sent,
  not the result of the delivery.
- The send cap drops a run message (too many sends run at the same time): the event is not in the table, because it was
  not sent.
- The test message of a target is not an alert event. It does not show in the table.
- The storage of an event fails: the alert mechanism still sends the message to the targets. The failure is written to
  the service log.
- Many events: the table uses pages of 25 rows. A new event does not move the operator away from the page they look at
  (the page numbers update).
- A filter on the time column matches the displayed time text (for example "2026-12-02" or "14:3").

## Requirements *(mandatory)*

### Functional Requirements

**Record the events**

- **FR-001**: The system MUST store one alert event each time the alert mechanism decides to send a message. This
  includes run messages (success, failure, cancelled, recovered, goal reached), device alerts (not live, live again,
  recovery failed), and notify-step texts.
- **FR-002**: The system MUST store an event also when no alert target is configured, or when all sends fail.
- **FR-003**: The system MUST NOT store an event for a message that the alert rules drop. These rules are the queue
  level, the failure streak, the "exclude success" option, and the send cap. The system MUST NOT store the test message
  of a target.
- **FR-004**: Each event MUST have: the time, the status, the queue ID and name (if any), the sequence ID and name (if
  any), and the extra text (if any). The time is the time when the system decides to send the message. The names are
  the names at that time.
- **FR-005**: The extra text MUST be the text that the Telegram message adds after the status: the goal-reached message,
  the liveness reason of a not-live alert, the attempt count of a failed recovery, or the text of a notify step.
- **FR-006**: The status MUST use the same color as the circle of the Telegram message: green for Success, Recovered,
  and Live again; red for Failure, Not live, and Recovery failed; yellow for Cancelled; blue for Goal reached. A
  notify-step text has no circle in Telegram and MUST use the neutral color with the text "Message".
- **FR-007**: A failure to store an event MUST NOT stop, delay, or change the send to the targets.
- **FR-008**: The stored events MUST stay after a restart of the service.

**Retention**

- **FR-009**: The system MUST remove the alert events with the retention policy of the execution logs: the same on or
  off state and the same count of days. There is no second policy and no second setting. When the policy is off,
  the system MUST keep all events. There is no count cap.
- **FR-010**: A change of the execution log retention policy MUST apply to the alert events from the next cleanup cycle.

**Alerts page**

- **FR-011**: The top tab "Alerts" (desktop) and the bottom tab "Alerts" (phone) MUST open the Alerts page with the
  event table.
- **FR-012**: The desktop table MUST have the columns Time, Status, Queue, Sequence, and Text, in this order. It MUST
  follow the list rules of docs/ui-guidelines.md. These rules include one list component, fixed columns, fixed rows,
  "—" for an empty value, and times in monospace. They also include pages of 25 rows and the shared states for load,
  empty, and error. The Text column gets the width that is left. The table MUST NOT show a delivery result for each
  target.
- **FR-013**: The status MUST show as the shared status chip with the color of FR-006 and the status text.
- **FR-014**: The default order MUST be by time, newest first.
- **FR-015**: A click on a column header MUST sort the table by that column. A second click on the same header MUST
  change the direction. The header MUST show the active column and direction.
- **FR-016**: The page MUST have a filter bar under the page header with one text filter for each column. Each filter
  MUST match a part of the displayed cell text and MUST ignore the case. The filters MUST combine with AND. An empty
  filter matches all rows. The filters and the sort MUST apply to all stored events, not only to the current page.
- **FR-017**: A new event MUST show in the open table in 5 seconds or less, with no page reload, in the current order
  and filters.
- **FR-018**: The table MUST read the events from the stored events, so that it shows the events from before the page
  opened, within the retention period.

**Alert settings page**

- **FR-019**: The current Alerts page MUST move under Settings with the name "Alert settings". Its functions MUST not
  change.
- **FR-020**: On the desktop, "Alert settings" MUST be a sub-tab of Settings, after "Execution logs". docs/ui-guidelines.md
  rule N4 MUST list it.
- **FR-021**: On the phone, the More page MUST have the menu row "Alert settings", and the page MUST have a back arrow to
  More. docs/ui-guidelines.md rule N5 MUST list it.
- **FR-022**: The current address of the Alerts page MUST open the "Alert settings" page, so that old links continue to
  work. The Alerts page with the events MUST have its own address.

**Phone support**

- **FR-023**: The feature MUST state its phone support level and follow docs/mobile-ui-principles.md. The Alerts page
  is `reduced` on the phone: it shows the events as two-line rows (line 1: the queue and the sequence; line 2: the status
  chip and the time), newest first, with one text filter that matches any column. Column sort is desktop only. A tap on
  a row shows the full text. The "Alert settings" page stays `full` on the phone.

### Key Entities

- **Alert event**: one sent alert message. Its attributes are the time, the kind (run message, device alert, or notify
  text), and the status. It also has the queue ID and name, the sequence ID and name, and the extra text (each
  optional). It is read-only after it is stored. Only the retention policy removes it.
- **Retention policy** (exists): the policy of the execution logs. The alert events use it with no change.
- **Alert target** (exists): a configured receiver, for example a Telegram chat. It does not change in this feature.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Each message that Telegram gets in a test run has one row in the Alerts table (100%). The row has the
  same time (to the minute), status, queue, sequence, and text.
- **SC-002**: With no alert target configured, 100% of the events that the rules would send show in the Alerts table.
- **SC-003**: A new event shows in the open Alerts table in 5 seconds or less.
- **SC-004**: With 10,000 stored events, the Alerts page shows its first page, and the result of a filter or a sort,
  in 2 seconds or less.
- **SC-005**: An operator finds all events of one queue in a list of 500 events in 15 seconds or less, with the filters.
- **SC-006**: After a cleanup cycle, 0 alert events older than the retention days stay, and 0 newer events are removed.
- **SC-007**: All functions of the current Alerts page work from "Alert settings" on the desktop and on the phone, and
  the old address opens "Alert settings".

## Assumptions

- "Both UIs" means the desktop UI and the phone UI of the web app.
- The new name of the moved page is "Alert settings". The top tab and the bottom tab keep the name "Alerts" and the
  same icon, so the main navigation does not change (rule N1).
- A delivery column is out of scope (see FR-012). Delivery failures stay in the service log.
- The status texts are the status words of the Telegram messages, with a capital first letter. Some have 2 words
  ("Goal reached", "Not live", "Live again", "Recovery failed"). This is an exception to rule S3 (one word), because the
  text must agree with Telegram. The chip keeps its fixed width; a long text ends with "…" and has a tooltip.
- The filter bar has text fields, one for each column. This is an exception to rule L13 (filters are chips) and to rule
  ST1 (the controls in a filter bar are selects). The user asked for a filter on a part of the text of each column, and
  chips or selects cannot do this. docs/ui-guidelines.md records the exception.
- The time shows in the local time of the browser, in the fixed form `yyyy-MM-dd HH:mm:ss`. The time filter matches
  this text (plan research R-006).
- Events are recorded from the start of this feature. No old events are made from history.
- The alert events are not part of a backup or a restore. Only the execution log retention policy applies to them.
- Access to the Alerts page uses the same sign-in as the other pages. There are no new roles.
