# Feature Specification: Move the queue detail and edit pages to the shared UI components

**Feature Branch**: `210-queue-detail-shared-ui`  
**Created**: 2026-11-28  
**Status**: Implemented (iterated by 239)
**Input**: User description: "Move the queue detail and edit pages (desktop and phone) to the shared UI components and to docs/ui-guidelines.md, per proposal 4." The full description is in the pipeline call. On 2026-11-28 the user approved proposal 4 (`docs/ui-guidelines/4-queue-detail.png`, source `docs/ui-guidelines/mockups/4-queue-detail.html`) and chose: the settings on a separate form page; the entry edit in the side panel; a "Now running" card; desktop and phone in this PR.

## Background

Now a click on a queue in the list opens one long edit page: "← Back to list", an `<h3>Edit Queue</h3>`, the settings form with checkboxes and a Save/Cancel pair in the middle, the game link, then the template row with icon-only buttons and the five scheduling groups with small icon buttons and badges. A running queue adds a "Pause" button, a "Monitor: <name>" heading, and the monitor box above the same form. The phone shows its own detail view with "← Back" text buttons, a schedule list with "›" glyphs, and an entry page with an inline alert dialog.

Proposal 4 splits this into a detail page (what the queue runs and its state, with a read-only summary) and a settings form page, with the same cards in the same order on the desktop and the phone.

## Clarifications

### Session 2026-11-28

- Q: Where do the queue settings go? → A: A separate form page ("Settings", also "New queue"). Rationale: the user chose it.
- Q: How does the author edit one entry? → A: In the 480 px side panel (desktop); the phone keeps its entry page. Rationale: the user chose it.
- Q: What does a running queue show? → A: A "Now running" card on top. Rationale: the user chose it.
- Q: Which layouts change? → A: Desktop and phone in this PR. Rationale: the user chose it.

The other answers are from the pipeline with no manual review. Each is the most reasonable option, chosen from the guideline, proposal 4, and the code.

- Q: The mockup shows a screenshot and a step progress bar in "Now running". Does the card show them? → A: No. The queue monitor gives no screenshot and no step progress. The card shows the current sequence and its reason, the run start time, the device, the last outcome, and the "Up next" list. Rationale: use only the data that the API gives now.
- Q: Does the phone get the "Settings" page, drag, add, or remove? → A: No. The phone support level of Queues stays "reduced": the phone shows the cards, starts, pauses, and stops the queue, and opens the entry page (as now). The gear icon of mockup frame 4 is not part of this feature. Rationale: a change of the phone level is out of scope.
- Q: How does the author save schedule changes of a stopped queue? → A: As now: with "Save to template" in the Template card. The entry side panel Apply changes the page state, as the inline edits do now. Rationale: keep the current save model; no API change.
- Q: Does the settings page ask before it closes with unsaved changes? → A: It uses the shared unsaved-changes prompt of the Authoring pages (`useUnsavedChangesPrompt`) for the back arrow and Cancel when a field changed. Rationale: a form page with a footer bar follows the form pattern of features 206 and 207; the old inline form had no separate page to leave.
- Q: What do the phone schedule rows show for on/off? → A: The detail line ends with " · Off" for an entry that is off, and the row text is muted (as now); the phone has no toggle. Rationale: the phone does not change the enabled state now.
- Q: Where does the "Pause when idle" text come from when the feature is off? → A: "Off"; when on: "After <n> s". Rationale: the summary card shows the effect, not the field names.
- Q: Which icon does "Settings" use? → A: `settings` (the gear of the shared set). Rationale: the same gear as the Settings area tab.
- Q: What happens with "Back to editor" of the run-ended state? → A: It reloads the queue and shows the detail page of the stopped queue (as now it shows the editor). Rationale: the detail page replaces the editor.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - See a stopped queue on its detail page (Priority: P1)

The operator selects a stopped queue. The detail page shows the header (back arrow, name, status chip, Settings, Start, "⋮"), the Sequences card with the five groups, and in a 320 px column the Queue summary and the Template card.

**Why this priority**: The detail page is the entry to each queue.

**Independent Test**: Open a stopped queue with 5 entries in 3 groups, a template, and a game at 1280 px.

**Acceptance Scenarios**:

1. **Given** a stopped queue, **When** its detail page opens, **Then** the header shows a back arrow, the name, the chip "Stopped", "Settings", and the primary "Start", and "More actions for <name>".
2. **Given** the page, **When** it shows, **Then** the left column has the card "Sequences" with the group titles in this order: Start of execution, Once per run, Before each run, After every step, Scheduled; an empty group shows "Drop a sequence here."; each entry row is 56 px (±1).
3. **Given** an entry with a timer at 14:00, **When** its row shows, **Then** the detail line shows the schedule summary; an entry with parameter overrides adds " · parameters set"; an entry that is off adds " · Off" and its toggle is off.
4. **Given** the right column, **When** it shows, **Then** it is 320 px (±1) with the card "Queue" (Emulator, Game, Cycle, Pause when idle, Smart scheduling, Resume after restart, Device recovery) and the card "Template" (Linked to, "Save to template", "Load…").
5. **Given** "⋮" of the header, **When** it opens, **Then** it has Duplicate, Reload from template (with a template), Unlink game (with a game), and Delete (red, last).
6. **Given** "Start", **When** the operator selects it, **Then** the queue starts as now and the page shows it as running.

---

### User Story 2 - Edit an entry in the side panel (Priority: P1)

The operator selects "Edit <name>" on an entry row. The side panel opens with the schedule and the parameter values. Apply changes the entry; Cancel drops the changes.

**Why this priority**: The entry schedule is the main work on a queue.

**Independent Test**: Change the schedule of an entry to a timer and Apply; change a parameter value and Cancel.

**Acceptance Scenarios**:

1. **Given** an entry row, **When** the operator selects "Edit <name>", **Then** a 480 px panel opens at the right with the title "Edit <name>", the schedule fields, the parameter values, Cancel, and Apply (last); the row has the selected style.
2. **Given** the panel, **When** the operator sets "Timer" at 14:00 and selects Apply, **Then** the panel closes, the entry moves to the group "Scheduled", and its detail line shows the timer.
3. **Given** the panel with changes, **When** the operator selects Cancel, the close icon, or Escape, **Then** the entry does not change.
4. **Given** a stopped queue after Apply, **When** the operator selects "Save to template", **Then** the template save sends the same data as an inline edit did before.
5. **Given** a row "⋮", **When** the operator selects "Move to Scheduled" (or another group), **Then** the entry moves as a drag to that group does now; "Remove" asks "Remove <name> from this queue?" and removes the entry as now.

---

### User Story 3 - Change the queue settings on the settings page (Priority: P1)

The operator selects "Settings". The form page shows the cards General, Run, and Emulator instance and recovery with toggles, and the footer bar with Cancel and Save. "Create queue" in the list opens the same page as "New queue".

**Why this priority**: The settings and the create of a queue use this page.

**Independent Test**: Change the idle threshold and save; create a new queue.

**Acceptance Scenarios**:

1. **Given** the detail page, **When** the operator selects "Settings", **Then** the page shows a back arrow, "Settings · <name>", the 720 px card form with the cards General, Run, Emulator instance and recovery, and the footer bar with Cancel and Save (last).
2. **Given** the Run card, **When** "Pause game when idle" is on, **Then** the field "Idle threshold (seconds)" shows; when it is off, the field does not show. The same for "Smart scheduling" and "Window (minutes)", and for "Reboot the instance when the device is not live" and its 3 fields.
3. **Given** a valid change, **When** the operator selects Save, **Then** the update call sends the same members as now, the detail page shows, and the message area shows "Queue updated.".
4. **Given** the list, **When** the operator selects "Create queue", **Then** the page shows "New queue" with an editable Emulator and no Game field; Save creates the queue with the same members as now and opens its detail page with "Queue created.".
5. **Given** an empty name, **When** the operator selects Save, **Then** the name field shows the current error with a red border, and no call is sent.
6. **Given** a running queue, **When** the settings page shows, **Then** the footer left area shows "Settings apply at the next start. Smart scheduling applies to the next booking. Device recovery applies within 1 minute.".
7. **Given** the Game select (edit mode), **When** the operator links a game, **Then** the current link call runs; "Unlink game" in the detail "⋮" runs the current unlink call.

---

### User Story 4 - See and control a running queue (Priority: P2)

The operator opens a running queue. The header shows the chip "Running" (or "Paused"), "Settings", "Pause" (or "Resume"), "Stop", and "⋮". The card "Now running" is on top. The entry rows show their run state and Run next is on.

**Why this priority**: The monitor data and the run controls move into the new layout.

**Independent Test**: Open a running queue with a current entry, an entry that waits, and a scheduled entry.

**Acceptance Scenarios**:

1. **Given** a running queue, **When** the page opens, **Then** the header shows "Pause" (secondary) and "Stop" (danger outline); the card "Now running" shows the current sequence and its reason, "Up next", and the run start time.
2. **Given** the current entry, **When** its row shows, **Then** it has the selected style with a success line and the detail line ends with "Running"; other rows show "Queued", "Scheduled", or "Waiting" from the entry states.
3. **Given** an idle entry, **When** the operator selects Run next, **Then** the current run-next call runs and the message shows as now.
4. **Given** "Pause", **When** the operator selects it, **Then** the current pause call runs and the button becomes "Resume" (the current texts and the "Pausing" state).
5. **Given** the run ends, **When** the monitor shows the run-ended state, **Then** the card shows the ended text, "Back to editor" (now: back to the detail page of the stopped queue), and the Execution logs link.
6. **Given** a running queue with no template, **When** the Template card shows, **Then** it shows "Link a template to edit this queue while it runs." with the template select and the link button (as now).

---

### User Story 5 - The same cards on the phone (Priority: P2)

The operator opens a queue on the phone. The app bar shows the back arrow and the queue name. The page shows the status chip, the "Now running" card (when running), the Sequences card with 64 px rows, the Queue card, and a footer bar with Start (or Pause/Resume and Stop). A tap on a row opens the entry page with its own footer bar.

**Why this priority**: One design on both layouts.

**Independent Test**: Open a stopped queue at 360 x 640, open an entry, change a value, go back.

**Acceptance Scenarios**:

1. **Given** the phone, **When** a queue opens, **Then** the app bar shows a back arrow and the queue name; no "← Back" text button shows.
2. **Given** the detail, **When** it shows, **Then** the Sequences card has the group titles, each row is 64 px (±1) with the name, the detail line, and the `open` icon; the footer bar shows "Start" (at least 44 px high).
3. **Given** a running queue, **When** the detail shows, **Then** the footer bar shows "Pause" (or "Resume") and "Stop", and the "Now running" card shows on top.
4. **Given** a row, **When** the operator taps it, **Then** the entry page opens with the back arrow and the entry name in the app bar, the card "Schedule", the parameter values, and a footer bar with Cancel and Save.
5. **Given** unsaved changes on the entry page, **When** the operator taps back, **Then** the shared dialog asks "Drop your changes?" with "Keep editing" and "Drop changes" (as the inline prompt now).
6. **Given** 320, 360, and 390 px, **When** the detail and the entry page show, **Then** no sideways scroll occurs.

### Edge Cases

- A queue name of 200 characters: the header title ends with "…"; the phone app bar title ends with "…".
- A queue with no entries: each group shows its drop zone; the add row shows.
- A stale entry (its sequence is gone): the row shows the current stale text in the detail line.
- The connection is lost: the start, pause, stop, and run next buttons are off (as now).
- A queue with 40 entries: the page has no sideways scroll; the rows keep 56 px.
- The template is out of date: the upgrade notice shows in the Template card (as now).
- The run starts while the settings page is open: the footer hint shows when the page loads the new status (as now with the running state).
- The window is 1024 px wide: no sideways scroll; with the entry panel open the rows stay visible at the left of the panel.

## Requirements *(mandatory)*

### Functional Requirements

**Desktop detail page**

- **FR-001**: A click on a queue in the list MUST open the detail page with `PageHeader`: back arrow (to the list), the name, the status chip ("Stopped", "Running", "Pausing", "Paused"), and the actions per state: stopped: "Settings" (secondary, icon `settings`) and "Start" (primary, icon `play`); running: "Settings", "Pause" / "Resume" (secondary, the current pause behavior and texts), and "Stop" (danger outline, icon `stop`).
- **FR-002**: The header MUST have the menu "More actions for <name>" with Duplicate, Reload from template (only with a linked template), Unlink game (only with a linked game), and Delete (red, last), with the current behavior of each.
- **FR-003**: The body MUST be a 2-column grid: left flexible, right 320 px; one column below 900 px.
- **FR-004**: The left column MUST hold, when running, the card "Now running" on top, and then the card "Sequences".
- **FR-005**: The Sequences card MUST show the five groups in this order as titled sections of one list: Start of execution, Once per run, Before each run, After every step, Scheduled. An empty group MUST show a 40 px drop zone "Drop a sequence here.".
- **FR-006**: Each entry row MUST be 56 px with: drag handle (icon `drag`), the on/off toggle ("Enable <name>" / "Disable <name>"), the name, one detail line, Run next (`runNext`, the current rules and texts of feature 184), Edit (`edit`, "Edit <name>"), and "⋮" ("More actions for <name>": "Move to <group>" for each other group, and Remove (red, last)).
- **FR-007**: The detail line MUST be the schedule summary, then " · parameters set" when the entry has parameter overrides, " · Off" when it is off, the current stale text when it is stale, and, while the queue runs, the entry state ("Running", "Queued", "Scheduled", "Waiting" for idle).
- **FR-008**: The row of the running entry MUST have the selected style with a success color line.
- **FR-009**: Remove MUST ask "Remove <name> from this queue?" ("The entry goes away from this queue.", danger "Remove") and then call the current remove.
- **FR-010**: Drag and drop inside and between the groups MUST work as now.
- **FR-011**: The add row MUST be under the groups: the current sequence search select and "Add" (secondary, icon `add`) with the current add call.
- **FR-012**: The right column MUST hold the card "Queue" (read-only key-value rows: Emulator; Device (running only: "Live" or the "Not live" mark); Game (name or "—"); Cycle ("On"/"Off"); Pause when idle ("After <n> s"/"Off"); Smart scheduling ("On, <n> min window"/"Off"); Resume after restart ("On"/"Off"); Device recovery ("Off" or the current summary); Running since (running only)) and the card "Template".
- **FR-013**: The Template card MUST show "Linked to" (the name or "—"), the upgrade notice, and, for a stopped queue, the secondary buttons "Save to template" and "Load…" with the current behavior; the overwrite and load confirmations MUST use the shared `ConfirmDialog`. For a running queue the card MUST show the current running editor behavior (link a template when none; the save of the live edits and its message) and the hint "Changes to the sequences apply to the next run.".
- **FR-014**: "← Back to list", "Edit Queue", "Monitor: <name>", the inline `QueueForm` on the detail page, the gear buttons, the inline entry panel, and the badges of the old entry cards MUST go away.

**Now running card**

- **FR-015**: The card "Now running" MUST show the current monitor data: the current sequence and its reason (or the idle and waiting texts as now), the run start time, the device, the last outcome, and the "Up next" list (or "Nothing up next." / "Nothing scheduled."), with the current polling. The run-ended state MUST show the ended text, "Back to editor" (to the detail page of the stopped queue), and the Execution logs link. No screenshot and no progress bar.

**Entry side panel**

- **FR-016**: Edit MUST open the shared `SidePanel` (480 px) "Edit <name>" with the current entry settings fields (schedule type, timer mode, time of day, relative offset, parameter values with the ad hoc value form) bound to a draft, and a footer with Cancel and Apply (last).
- **FR-017**: Apply MUST write the draft into the page state with the same effect as the inline edits now (stopped queue: the schedule state of the page; running queue: the running editor state). Cancel, the close icon, and Escape MUST drop the draft.
- **FR-018**: While the panel is open, the edited row MUST have the selected style and the rows MUST stay visible at the left of the panel (at 1100 px or wider the detail grid moves left by the panel width).

**Settings form page**

- **FR-019**: "Settings" (detail page) and "Create queue" (list) MUST open one form page: back arrow, title "Settings · <name>" or "New queue", the 720 px card form, and a footer bar with Cancel and Save (last).
- **FR-020**: The cards MUST be: "General" (Name *; Emulator * (read-only in edit mode); Game (edit mode only; the current game select and link)), "Run" (toggles with a help line: Cycle execution; Pause game when idle + Idle threshold (seconds) when on; Smart scheduling + Window (minutes) when on; Resume after service restart), "Emulator instance and recovery" (Instance name and Instance index in 2 columns; the toggle "Reboot the instance when the device is not live" + its 3 fields when on).
- **FR-021**: Save MUST send the same create and update members as now, with the current validation and field errors (red border, text under the field). Success: create → the detail page of the new queue with "Queue created."; update → the detail page with "Queue updated.".
- **FR-022**: For a running queue the footer left area MUST show "Settings apply at the next start. Smart scheduling applies to the next booking. Device recovery applies within 1 minute.".
- **FR-023**: The back arrow and Cancel MUST use the shared unsaved-changes prompt when a field changed.
- **FR-024**: `FormActions`, the `btn` classes, and the inline Save/Cancel of `QueueForm` MUST go away; the checkboxes of the form MUST become the shared `Toggle`.

**Phone**

- **FR-025**: The phone queue detail MUST use the app bar back arrow and the queue name as the title; the "← Back" text buttons MUST go away.
- **FR-026**: The phone detail MUST show the status chip line (with the Not live mark), the "Now running" card when running, the card "Sequences" (the same groups; 64 px rows with the name, the detail line, and the `open` icon; a tap opens the entry page), the card "Queue" (Emulator, Game, Device), and a `FooterBar`: stopped: "Start" (full width); running: "Pause"/"Resume" and "Stop". The "›" glyph MUST go away.
- **FR-027**: The phone entry page MUST use the app bar back arrow and the entry name as the title, a key-value card "Schedule", the parameter values card with the shared buttons, a `FooterBar` with Cancel and Save, and the shared `ConfirmDialog` "Drop your changes?" ("Keep editing", danger "Drop changes") instead of the inline alert dialog.
- **FR-028**: The phone MUST NOT get the settings page, drag, add, or remove. The phone support level stays "reduced".

**Behavior that stays**

- **FR-029**: All behavior and API calls and payloads MUST stay: start, stop, pause/resume, run next, add/remove/replace entries, reorder and reassign, entry schedule and parameter values, template save/load/reload/upgrade notice, link template while running, game link/unlink, duplicate, delete, the polling (list, monitor, entry states), the reset signal, the phone history and leave guard, and the initial queue and entry from the phone address.

**Cleanup, documents, tests**

- **FR-030**: CSS MUST use tokens only, with hover rules inside `@media (hover: hover)`. Unused old rules MUST go away after a search. The changed files MUST have no `btn`, `btn-secondary`, or `btn-primary` classes and no text glyph icons.
- **FR-031**: `docs/ui-guidelines.md` MUST describe the queue detail pattern (detail page with a read-only summary card and a separate settings form page; groups as titled sections of one list; entry edit in the side panel), add `4-queue-detail.png` to the image table, update section 13, and name feature 210 in "Last reviewed". The mockup files `docs/ui-guidelines/4-queue-detail.png` and `docs/ui-guidelines/mockups/4-queue-detail.html` MUST be in the repository.
- **FR-032**: The unit tests and browser tests of the queue pages MUST change only for the layout, the flow (open "Settings"; "Edit <name>" and Apply), and the names. No behavior check may be removed. New tests MUST cover the points of the contract.

### Key Entities

- **Queue** (settings, status, template link, game link, device recovery), **queue entry** (sequence, schedule, enabled, parameter values), **monitor snapshot** (current, up next, last outcome, entry states). No change.
- **Entry draft**: a copy of one entry's schedule and parameter values while the side panel is open.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% of the entry rows are 56 px (desktop) and 64 px (phone) high (±1).
- **SC-002**: The queue pages have 0 `btn` classes, 0 text glyph icons, 0 inline alert dialogs, and 0 checkboxes for on/off settings.
- **SC-003**: The operator sees all entries of a 10-entry queue and the Queue summary on one 1280 x 800 screen with at most 1 screen of scroll (the old page needed more than 2).
- **SC-004**: All API payloads (create, update, template save, entry calls) are the same as before for the same input (checked by tests).
- **SC-005**: All behavior checks of the current queue tests pass (changed only for the flow, names, and layout).

## Assumptions

- No backend or API change is needed.
- The Queues list (feature 202) does not change, except that "Create queue" opens the form page.
- The queue template pages and Execution logs do not change.
