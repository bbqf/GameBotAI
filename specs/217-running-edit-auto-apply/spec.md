# Feature Specification: Running queue edits save at once and apply automatically

**Feature Branch**: `217-running-edit-auto-apply`
**Created**: 2026-12-02
**Status**: Implemented
**Input**: User description: "Running queue edits on the desktop: save at once and apply automatically. The phone saves each edit of a running queue to the linked template at once and shows the review notice. The desktop keeps the edits in the page only, until the operator clicks 'Save to template'. It shows no unsaved mark, no review request, and the edits do not get to the running or paused queue. Make the two UIs work the same, and make the pause / apply / resume automatic."

## Background

A running queue has a linked template (features 171 and 173). The operator edits the template while the queue runs. The
queue does not change until the changes are applied. Today the apply is manual: the operator opens "Review changes",
pauses the queue, selects the changes, clicks Apply, and resumes the queue.

The two UIs do not work the same:

- **Phone**: each edit (the enable switch of an entry, the parameter values of an entry) saves to the template at once.
  Then the notice "N changes wait in the template" shows, with the "Review changes" button.
- **Desktop**: the edits stay in the page only. They go to the template only when the operator clicks "Save to template"
  on the Template card. The page shows no mark for unsaved edits. Thus the operator sees no notice, the queue does not
  change, and the edits are lost when the operator leaves the page.

This feature removes the difference, and it makes the apply automatic.

## Clarifications

### Session 2026-12-02

- Q: When the operator leaves the page with an edit that is not saved yet, what occurs? → A: The page sends the waiting
  save at once (no wait for the typing delay). It warns the operator only when a save failed or still runs. (Rationale:
  no lost edit and no extra dialog in the normal case.)
- Q: What occurs with an edit that is not valid (for example, an empty required parameter or a wrong time)? → A: The
  editor does not save it. It shows the field error and keeps the value. The other edits still save. (Rationale: the
  template must stay valid, so the automatic apply does not fail.)
- Q: What occurs when two clients edit the same template at the same time? → A: The last save wins. After each save the
  desktop editor shows the template that the server saved. (Rationale: same as the phone today; a merge is out of
  scope.)
- Q: How long does the notice show the result of an automatic apply? → A: 10 seconds, or until the next change waits.
  (Rationale: long enough to read at the 5-second notice read interval.)
- Q: When no sequence runs (the queue waits for a timer or for the next cycle), when does the apply occur? → A: At once:
  within 5 seconds after the save. Only a running sequence makes the apply wait. (Rationale: the wait between
  sequences is already a point between two sequences.)

## User Scenarios & Testing *(mandatory)*

### User Story 1 - A desktop edit of a running queue saves at once (Priority: P1)

The operator opens a running queue on the desktop. The operator disables a sequence, or changes its parameter values,
its timer, the order, or adds or removes an entry. The edit saves to the linked template with no other click. The page
shows the save state.

**Why this priority**: This is the defect. Today the desktop edit does not get to the template, so it never gets to the
queue, and it is lost when the operator leaves the page.

**Independent Test**: Open a running queue with a linked template on the desktop. Disable one entry. Without other
clicks, read the template again (for example, reload the page). The entry is disabled in the template.

**Acceptance Scenarios**:

1. **Given** a running queue with a linked template on the desktop, **When** the operator toggles the enable switch of
   an entry, **Then** the template saves within 2 seconds and the page shows "Saved".
2. **Given** the same page, **When** the operator types in a parameter value or a timer time, **Then** the save starts
   after the operator stops typing for a short time (not at each key), and the page shows "Saving…" and then "Saved".
3. **Given** a save that fails, **When** the error comes back, **Then** the page shows the error text and keeps the
   edit, and the operator can try the save again.
4. **Given** an edit that waits for the typing delay, **When** the operator leaves the page, **Then** the page sends
   the save at once. **Given** a save that failed or still runs, **When** the operator leaves the page, **Then** the
   page warns the operator.
5. **Given** an edit that is not valid, **When** the operator makes it, **Then** the editor shows the field error,
   keeps the value, and does not save it.
6. **Given** a running queue, **When** the desktop page shows, **Then** it does not show the "Save to template" button
   for the running editor, because all edits save at once.

---

### User Story 2 - Saved changes apply to the running queue automatically (Priority: P1)

The operator edits a running queue (on the desktop or on the phone). The edit saves to the template. The system then
applies the change to the queue between two sequences, with no review and no pause or resume clicks. The current
sequence is not interrupted. The queue then continues the same run.

**Why this priority**: The operator wants the edit to get to the queue. The manual pause, review, apply, and resume
steps are extra work for a change that the operator already made on purpose.

**Independent Test**: Start a queue with a linked template. While a sequence runs, disable a different entry. When the
current sequence ends, the queue has the entry disabled, the queue was not paused by the operator, and the run
continues.

**Acceptance Scenarios**:

1. **Given** a running queue that is not paused, **When** a template change is saved, **Then** the system applies all
   waiting changes at the next point between two sequences, and the queue continues the same run.
2. **Given** a running queue that the operator paused (or that pauses at the operator's request), **When** a template
   change is saved, **Then** the system applies the waiting changes, and the queue stays paused until the operator
   resumes it.
3. **Given** a waiting change that is a schedule change (a timer, a schedule type), **When** it was saved from the
   running editor, **Then** the automatic apply includes it.
4. **Given** the system closes the page or the operator leaves the page after the save, **When** the next point between
   two sequences comes, **Then** the apply still occurs.
5. **Given** a template that is linked to more than one running queue, **When** a change is saved, **Then** each of
   these queues gets the change at its own next point between two sequences.
6. **Given** a sequence that runs during the apply request, **When** the request comes, **Then** that sequence and its
   helper sequences finish as usual before the apply.

---

### User Story 3 - The operator sees the apply progress and the result (Priority: P2)

The notice on the queue detail (desktop and phone) tells the operator what occurs: changes wait for the end of the
current sequence, changes are applied, or the automatic apply could not complete and why.

**Why this priority**: The operator must know that the edit got to the queue, and when.

**Independent Test**: Save a change while a sequence runs. The notice shows "Changes apply after the current sequence".
After the sequence ends, the notice shows the number of applied changes, and then it goes away.

**Acceptance Scenarios**:

1. **Given** waiting changes and a sequence that runs, **When** the notice shows, **Then** it says that the changes
   apply after the current sequence. **Given** waiting changes and no sequence that runs, **Then** it says "Changes
   apply now.".
2. **Given** an automatic apply that completed, **When** the notice reads the state, **Then** it shows how many
   changes were applied, for 10 seconds or until the next change waits.
3. **Given** a template that needs an upgrade, **When** the change is saved, **Then** the system does not apply it, and
   the notice shows the current upgrade message and the review.
4. **Given** an automatic apply that failed (for example, a change that is not valid), **When** the notice reads the
   state, **Then** it shows the error text and a "Review changes" button for a manual review.

---

### Edge Cases

- The operator makes many edits in a short time: each save is a new template version. The system applies the latest
  saved template at the next point between two sequences, one time. It does not apply each version one by one.
- A new save comes while an apply runs: the apply that runs completes. The new changes apply at the next point between
  two sequences.
- Another client saves the template between the read of the differences and the apply: the system reads the
  differences again and applies the latest version. It does not stop with "template changed".
- The queue stops before the point between two sequences: no apply occurs. The next start uses the template as usual.
- The queue has no linked template: no automatic apply. The desktop shows the current "Link a template" view.
- The connection of the page is lost: the page does not send saves, and it shows the current connection state. The
  apply of saves that the server already has still occurs.
- The operator asks for a pause while an automatic apply waits: the automatic apply occurs first, at the same point
  where the pause takes effect. Then the manual review has nothing left to apply.
- A manual apply holds the apply lock when the automatic apply starts: the automatic apply waits for the next point
  between two firing groups.
- A failure-policy pause is in force: the system applies the changes at that pause, and it does not end the
  failure-policy pause.
- A stopped queue (not running): the desktop editor works as today (it edits the queue entries, and "Save to template"
  stays a manual action). This feature changes the running editor only.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The desktop editor of a running queue MUST save each edit of the entries (enable, parameter values,
  timer, schedule, order, add, remove) to the linked template with no other operator action.
- **FR-002**: The desktop editor MUST wait until the operator stops typing for a short time (default 800 ms) before it
  saves a text, number, or time field. It MUST save a switch, an order change, an add, or a remove at once.
- **FR-003**: The desktop editor MUST show the save state: "Saving…", "Saved", or the error text. On an error it MUST
  keep the edit and let the operator save again.
- **FR-004**: When the operator leaves the page, the desktop editor MUST send a save that waits for the typing delay
  at once. It MUST warn the operator when a save failed or still runs. When the operator closes the browser tab, the
  page MUST also warn while a save waits for the typing delay, because the page cannot send it.
- **FR-004a**: The desktop editor MUST NOT save an edit that is not valid. It MUST show the field error and keep the
  value. The other valid edits MUST still save. For a changed row that is not valid, the save sends the last saved
  version of that row. A new row that is not valid stays out of the save until it is valid.
- **FR-004c**: While the connection is lost, the desktop editor MUST keep the edits and send no save. It MUST send the
  latest edits when the connection comes back.
- **FR-004b**: The last save of the template wins. After each save the desktop editor MUST show the template that the
  server saved.
- **FR-005**: The desktop editor of a running queue MUST NOT show the "Save to template" button. The stopped-queue
  editor keeps its current "Save to template" and "Load template" actions.
- **Term**: A "firing group" is one sequence plus its helper sequences. "The point between two sequences" in this spec
  means the point between two firing groups, where the operator pause of feature 171 takes effect.
- **FR-006**: The system MUST apply the waiting changes of the linked template to each running queue automatically at
  the next point between two sequences, after each template save. It MUST NOT interrupt the running sequence or its
  helper sequences.
- **FR-006a**: When no sequence runs (the queue waits for a timer or the next cycle), the automatic apply MUST occur
  within 5 seconds after the save.
- **FR-007**: The automatic apply MUST apply all waiting differences, schedule differences included.
- **FR-008**: The automatic apply MUST keep the run, its cycle position, and the schedules of entries that did not
  change, as the manual apply of feature 171 does.
- **FR-009**: After an automatic apply, the queue MUST continue with no operator action if it was not paused before.
  A queue that the operator paused, or that waits for the operator's pause, MUST stay in that pause state. A
  failure-policy pause MUST stay in force.
- **FR-010**: The automatic apply MUST occur on the server, so that it occurs also when no page is open.
- **FR-011**: The system MUST NOT apply automatically when the template needs an upgrade. The current upgrade notice
  and review stay.
- **FR-012**: When the automatic apply fails, the system MUST keep the queue as it was (all changes go in, or none),
  MUST record the error, and MUST show the error and the manual review on the queue detail.
- **FR-013**: When more saves occur before the next point between two sequences, the system MUST apply the latest
  saved template one time.
- **FR-014**: The queue detail notice (desktop and phone) MUST show: changes that wait for the end of the current
  sequence ("Changes apply after the current sequence."); changes that wait while no sequence runs ("Changes apply
  now."); the number of changes applied by the last automatic apply (for 10 seconds, or until the next change
  waits); or the error of a failed automatic apply.
- **FR-015**: The manual review MUST stay available for the cases where the automatic apply cannot apply (needs
  upgrade, apply error). In these cases the review keeps its current behavior.
- **FR-016**: The system MUST write a log line for each automatic apply: the queue, the number of applied changes, and
  the result.
- **FR-017**: The hint under the Template card of a running queue MUST say that the changes apply after the current
  sequence (not "to the next run").
- **FR-018**: The phone keeps full support. The phone edits already save at once. The phone notice MUST show the same
  states as the desktop notice (FR-014). The feature follows docs/mobile-ui-principles.md.
- **FR-019**: The docs that describe the running-queue edit flow MUST describe the automatic apply.

### Key Entities

- **Linked template**: the template that a queue is linked to. Each save makes a new version.
- **Waiting changes**: the differences between the running queue and its linked template.
- **Automatic apply request**: a mark on a running queue that says "apply the waiting changes at the next point between
  two sequences". A template save sets it. The apply clears it.
- **Automatic apply result**: the time, the number of applied changes, and the result (applied, skipped because of an
  upgrade, failed with an error text) of the last automatic apply of a queue.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% of desktop edits of a running queue are in the template within 2 seconds after the operator's last
  input, with no extra click.
- **SC-002**: A saved change gets to the running queue at the first point between two sequences after the save, in
  100% of tests where the template does not need an upgrade.
- **SC-003**: The operator needs 0 clicks after the edit for the change to get to the queue (today: at least 4 —
  review, pause, apply, resume).
- **SC-004**: No running sequence is interrupted by an automatic apply, in 100% of tests.
- **SC-005**: The desktop and the phone show the same notice text for the same queue state, in 100% of tests.

## Assumptions

- The manual pause, review, and apply of feature 171 stay as they are. The automatic apply uses the same apply rules
  (all or none, run and cycle position kept).
- "The point between two sequences" is the same point where the operator pause of feature 171 takes effect.
- The automatic apply has no on/off setting. The operator asked for the edit, so the edit applies.
- The stopped-queue desktop editor does not change.
