# Feature Specification: The new step editor for Sequences and the command form

**Feature Branch**: `208-step-editor-shared-ui`  
**Created**: 2026-11-28  
**Status**: Draft  
**Input**: User description: "The new step editor for Sequences and for the command form (rules E1-E6 and D2)." The full description is in the pipeline call. This is PR 7 of the UI consistency work, part 2b of Authoring. The user chose the split 2a / 2b on 2026-11-28 and approved mockup C ("Step editor") and the 480 px side panel for step edit earlier.

## Background

Now each step of a sequence shows its full editor under its label: selects, inputs, and text buttons ("Delete", "Remove Loop", "Remove If", "Add step", "Add break", "If", "Add else", "Remove else"). Loop and if blocks have inline styles with direct colors (`#4a90d9`, `#7a5cc7`). Rows have different heights. The command form shows a label and a description for each step with "Edit" and "Delete" text buttons, and opens the step panels above the list.

Rules E1 to E6 and D2 of the guideline and mockup C give one design: one 56 px row for each step with a drag handle, a number, a type icon, a title, one detail line, and icon actions (Edit, Duplicate, "⋮"); blocks with a colored left border and indented children; and the edit of a step in a 480 px side panel with Cancel and Apply.

## Clarifications

### Session 2026-11-28

The pipeline runs with no manual review. Each answer is the most reasonable option, chosen from the guideline, the mockups, and the code.

- Q: What happens when the author selects Edit on another row while the panel has unapplied changes? → A: The page asks "Drop the changes to this step?" with the shared confirmation dialog (Cancel, and the danger button "Drop changes"). Drop opens the other step; Cancel keeps the current panel. With no changes, the other step opens at once. Rationale: one panel at a time; the author must not lose changes with no warning, and the browser prompt is not the shared dialog.
- Q: Does a new step open the panel at once? → A: Sequences: no; the new step shows as a row and the author selects Edit (as now, the step is added with defaults). Command form: yes; the choice in "Action type" opens the panel for the new step, as the inline panel opens now. Rationale: keep the current flows; the command form has no step until the panel confirms.
- Q: What does Cancel do for a new command step? → A: It closes the panel and adds no step (as the current panel Cancel). Rationale: current behavior.
- Q: Does Delete of a step ask for confirmation? → A: Yes, with the shared dialog (rule B5: Delete always asks). Rationale: guideline rule B5.
- Q: What happens with the unsaved state? → A: Apply, Duplicate, Move, Delete, and the add buttons set the unsaved state of the page (as each edit does now). Opening and closing the panel with no Apply does not. Rationale: only a change of the form data is an unsaved change.
- Q: What does the page do on Save while the panel is open with unapplied changes? → A: Save stays on and saves the form data; the unapplied draft is not part of it. While the draft differs from the step, the message area of the page shows "The open step has changes that are not applied.". Rationale: Save keeps its current rules, and the author can see that the draft is not saved.
- Q: Where does the number of a step inside an if branch count from? → A: The if row has its number (for example "2"); then-steps are "2.1", "2.2"; else-steps continue the count after the then-steps ("2.3", …). Rationale: one number for each row; the "Then" and "Else" labels show the branch.
- Q: Which icon does each type use? → A: Command step: `play`; tap: `tap`; wait for image and wait until gone: `image`; wait for still: `timer`; reschedule: `reload`; quiz lookup and quiz learn: `search`; other inline actions and other command step types: `runNext`; loop: `loop`; if: `branch`; break: `stop`. Rationale: one icon for each kind, from the shared set.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Read a sequence as one list of step rows (Priority: P1)

The author opens a sequence. The Steps card shows one 56 px row for each step: drag handle, number, type icon, title, one detail line, Edit, Duplicate, and "⋮". Loops and ifs are blocks with a colored left border; their child steps are indented.

**Why this priority**: The rows are the base of the new editor; without them the author cannot see the sequence at a glance.

**Independent Test**: Open a sequence with a command step, a wait step, a loop with 2 child steps and an if with an else branch. Measure and read the rows.

**Acceptance Scenarios**:

1. **Given** the sequence, **When** the Steps card shows, **Then** each step row is 56 px high (±1), shows the number ("1", "2", "2.1", …), a type icon, a title, and a detail line, and has the buttons "Edit <title>", "Duplicate <title>", and "More actions for <title>". No row has a text button.
2. **Given** a loop with 2 child steps, **When** it shows, **Then** the block has a 4 px purple left border, the child rows are indented by 28 px (±1), and the last row of the block is "Add step to loop" with "Add step", "Add break", and "Add if".
3. **Given** an if with an else branch, **When** it shows, **Then** the block has a 4 px teal left border, the labels "Then" and "Else", the child rows, and the rows "Add step to then" and "Add step to else".
4. **Given** a command step with an image condition, **When** the row shows, **Then** the title is the command name and the detail is "If image <id> is visible".
5. **Given** a loop of 5 counts with 3 steps, **When** the row shows, **Then** the title is "Repeat 5 times" and the detail is "3 steps".

---

### User Story 2 - Edit a step in the side panel (Priority: P1)

The author selects Edit on a row. A 480 px side panel opens at the right with the fields of the step. The step list stays visible and the row is marked. Apply changes the step; Cancel drops the changes.

**Why this priority**: Edit is the main work of the step editor.

**Independent Test**: Edit a command step condition and Apply; edit a loop count and Cancel; edit a break condition inside a loop.

**Acceptance Scenarios**:

1. **Given** a step row, **When** the author selects "Edit <title>", **Then** a panel of 480 px (±1) opens at the right edge with the title "Edit step" (or "Edit loop", "Edit if", "Edit break"), the fields of the step, Cancel, and Apply (last); the row has the selected style; the step rows are still visible on the left of the panel.
2. **Given** the panel, **When** the author changes the condition to "image visible" with an image and selects Apply, **Then** the panel closes, the row detail shows "If image <id> is visible", and the page has unsaved changes.
3. **Given** the panel with changes, **When** the author selects Cancel, the close icon, or Escape, **Then** the panel closes and the step does not change.
4. **Given** a loop with child steps, **When** the author changes the count in the panel and selects Apply, **Then** the loop has the new count and the same child steps.
5. **Given** the panel with changes, **When** the author selects Edit on another row, **Then** the page asks "Drop the changes to this step?"; "Drop changes" opens the other step, Cancel keeps the current panel.
6. **Given** the edited step, **When** the author saves the sequence, **Then** the save payload has the applied values, the same as an edit in the old inline editor.

---

### User Story 3 - Duplicate, move, and delete steps (Priority: P2)

The author duplicates a step with the Duplicate icon, moves it with "Move up" or "Move down" in "⋮" (or drags it), and deletes it with "Delete" in "⋮" after a confirmation.

**Why this priority**: These actions replace the text buttons and add Duplicate and the keyboard move.

**Independent Test**: Duplicate a loop, move a step down, delete a step.

**Acceptance Scenarios**:

1. **Given** a loop with 2 child steps, **When** the author selects "Duplicate <title>", **Then** a copy of the loop with 2 child steps shows after it, and the copy and its children have new ids (an edit of the copy does not change the original).
2. **Given** the first step of a scope, **When** the author opens "⋮", **Then** "Move up" is off and "Move down" is on; "Move down" moves the step one place down in the same scope.
3. **Given** a step, **When** the author selects Delete in "⋮", **Then** the dialog "Delete <title>?" shows; Delete removes the step; Cancel keeps it. For a block the message names the number of child steps.
4. **Given** an if row, **When** the author opens "⋮", **Then** it has "Add else" (no else branch) or "Remove else" (with an else branch); "Remove else" with else steps asks first with the shared dialog.
5. **Given** drag and drop, **When** the author drags a step in its scope, **Then** the order changes as now; a drop that is not allowed is marked as now.

---

### User Story 4 - The same rows and panel in the command form (Priority: P2)

The command form shows its steps with the same rows and opens its step panels in the side panel.

**Why this priority**: One step editor design for both editors.

**Independent Test**: Open a command with a tap step and a wait step; edit the tap; add a new swipe step.

**Acceptance Scenarios**:

1. **Given** a command with steps, **When** the form shows, **Then** each step is a 56 px row with the number, the type icon, the current label as title and the current description as detail, Edit, Duplicate, and "⋮" (Move up, Move down, Delete).
2. **Given** a tap step, **When** the author selects "Edit <title>", **Then** the tap panel opens in the side panel; its confirm button changes the step; its cancel button or the close icon closes the panel with no change.
3. **Given** "Action type", **When** the author chooses "Swipe", **Then** the swipe panel opens in the side panel for a new step; confirm adds the step at the end; cancel adds no step.
4. **Given** a save that returns a field error of step 2 (feature 169), **When** the page shows the error, **Then** step 2 opens in the side panel with the error at its field.

### Edge Cases

- A step title of 200 characters: the row stays 56 px; title and detail end with "…".
- A loop inside a loop: not allowed (as now); the add row of a loop has no "Add loop".
- An if inside a loop has "Add break" in its branches; an if at the top level has no "Add break" (as now).
- An unresolved command: the title is the current unresolved label (as now).
- Duplicate of a step with parameter bindings: the copy has the same bindings.
- The window is 1024 px wide with the panel open: the step rows show at least the handle, the number, the icon, and the start of the title; no sideways scroll of the page.
- The panel is open and the author selects the back arrow of the page: the unsaved-changes prompt of the page shows as now; the draft is dropped when the page closes.
- The step-through panel and the step side panel: only one shows at a time; opening one closes the other.

## Requirements *(mandatory)*

### Functional Requirements

**Step rows**

- **FR-001**: A shared `StepRow` MUST show one step in one row of 56 px: drag handle (icon `drag`), number (12 px, muted, tabular digits), type icon in a 28 px box with the soft color of its kind, title (14 px, 600, one line with "…"), one detail line (12 px, muted, one line with "…"), and the actions Edit (`IconButton`, "Edit <title>"), Duplicate (`IconButton`, "Duplicate <title>"), and "⋮" ("More actions for <title>") with Move up, Move down, and Delete (red, last).
- **FR-002**: The numbers MUST be "1", "2", … at the top level and "<parent>.<n>" in a block; in an if block, the then-steps come first and the else-steps continue the count.
- **FR-003**: The kind colors MUST be tokens: action = primary; loop = `--gb-color-block-loop` (`#7c3aed`) and its soft color; if = `--gb-color-block-if` (`#0891b2`) and its soft color; break = idle. The type icons MUST follow the clarification table. The new icons `loop`, `branch`, `tap`, `timer`, and `image` MUST be in the shared icon set (paths from the mockup symbols).
- **FR-004**: The edited row MUST have the selected style (primary-soft background and a 3 px primary line on the left).
- **FR-005**: The rows MUST NOT have text buttons. "Remove Loop", "Remove If", and the row "Delete" buttons MUST go away.

**Blocks**

- **FR-006**: A loop and an if MUST show as a block: a 4 px left border in the kind color, a light background, the block row (a `StepRow`), the child rows indented by 28 px, and at the end of each child list an add row of 40 px ("Add step to loop", "Add step to then", "Add step to else") with small secondary buttons with the icon `add`.
- **FR-007**: The loop add row MUST have "Add step" (`add-body-step`), "Add break" (`add-break-step`), and "Add if" (`add-if-step`). The if add rows MUST have "Add step" (`if-then-add-step`, `if-else-add-step`) and, inside a loop, "Add break" (`if-then-add-break`, `if-else-add-break`).
- **FR-008**: The if block MUST show the labels "Then" and "Else". "Add else" and "Remove else" MUST be in the "⋮" menu of the if row. "Remove else" with else steps MUST ask with the shared dialog ("Remove the else branch and its <n> steps?").
- **FR-009**: The data-testids `loop-block`, `loop-body`, `loop-body-step`, `if-block`, `if-then-branch`, `if-else-branch`, `if-then-body`, `if-else-body` and the empty texts "No body steps yet.", "No then steps yet.", "No else steps yet." MUST stay.
- **FR-010**: Drag and drop MUST work as now (scopes, drop indicator, the invalid drop mark, no loop in a loop).

**Side panel**

- **FR-011**: Edit MUST open the shared `SidePanel` (480 px, right edge) with the title "Edit step", "Edit loop", "Edit if", or "Edit break", the fields of the step, and a panel footer with Cancel (secondary) and Apply (primary, last).
- **FR-012**: The panel MUST edit a draft copy. Apply MUST write the draft into the form and set the unsaved state. Cancel, the close icon, and Escape MUST drop the draft.
- **FR-013**: The panel fields MUST be: top-level sequence action step: all fields of the current inline editor of that step (command parameters, inline action, wait for image, reschedule, quiz, wait for still, and the condition fields); loop: count, condition, max. iterations, exit on max. iterations; if: the condition; break: the break condition; loop or if child action step: the command select or the inline action fields. The inline editors under the rows MUST go away.
- **FR-014**: Apply on a loop or an if MUST change only its own fields and keep the current child steps.
- **FR-015**: While the panel is open on the desktop, the form MUST move left so that the step rows stay visible next to the panel.
- **FR-016**: Edit on another row while the draft has changes MUST ask "Drop the changes to this step?" (Cancel, danger "Drop changes"). With no changes, the other step MUST open at once.
- **FR-017**: While the draft differs from the step, the page MUST show "The open step has changes that are not applied." in the message area. Save MUST save the form data without the draft.
- **FR-018**: Only one of the step panel and the step-through panel MUST show at a time.

**Row actions**

- **FR-019**: Duplicate MUST insert a deep copy after the step in the same scope, with new `id` values for the step and all its child steps. When the payload or the validation needs unique `stepId` values, the copy MUST also get new `stepId` values (from the generators of the page). All other data MUST stay the same.
- **FR-020**: Move up and Move down MUST move the step one place in its scope; Move up MUST be off for the first step and Move down for the last step of a scope.
- **FR-021**: Delete MUST ask with the shared dialog: "Delete <title>?", message "The step goes away from this form. Save to keep the change." (block: "The block and its <n> steps go away from this form. Save to keep the change."), Cancel, danger Delete.
- **FR-022**: Apply, Duplicate, Move, Delete, and the add buttons MUST set the unsaved state.

**Summaries**

- **FR-023**: One tested function MUST give the title and the detail of each sequence step kind, as listed in the description of this feature (command, wait for image, reschedule, inline action, quiz lookup, quiz learn, wait for still, loop, if, break). The condition summary MUST cover each condition type and the negation.

**Command form**

- **FR-024**: The command form step list MUST use `StepRow` (the current label as title and the current description as detail; the type icon per the clarification table) with Edit, Duplicate, and "⋮" (Move up, Move down, Delete with the dialog).
- **FR-025**: The step panels MUST open in the `SidePanel` for Edit and for a new step (after a choice in "Action type"), not above the list. Their own confirm and cancel buttons MUST stay with their texts. The close icon and Escape MUST cancel.
- **FR-026**: Feature 169 (open the first step with a service field error) and "Record steps…" MUST work as now.

**Behavior that stays**

- **FR-027**: The step data, the save payloads of sequences and commands, `validate()`, `validatePerStepConditions`, the parameter scope of the field pickers, the command options and unresolved labels, and the step-through MUST NOT change.

**Cleanup, documents, tests**

- **FR-028**: CSS MUST use tokens only (the block color tokens go into `tokens.ts` and `global.css`), with hover rules inside `@media (hover: hover)`. The inline styles of the loop and if blocks and the unused CSS of the old step rows MUST go away. `ReorderableList` stays (the Triggers page uses it); its type import in the step editors MUST move to a step type.
- **FR-029**: `docs/ui-guidelines.md` sections 10 and 13 MUST describe `StepRow`, the blocks, the step side panel, the block color tokens, and the new icons; the "Last reviewed" line MUST name feature 208.
- **FR-030**: Unit tests that use the inline step editors MUST change to open the panel ("Edit <title>"), change the fields, and Apply, with shared helpers. No behavior check may be removed. New unit tests MUST cover `StepRow`, the summaries, the numbering, Duplicate, Move, Delete, Apply, Cancel, block Apply, the drop-changes dialog, and the unapplied-changes hint.
- **FR-031**: A browser test (desktop 1280 px) MUST check: 56 px step rows with number, type icon, 2 icons and "⋮"; block border 4 px and child indent 28 px; Edit opens a 480 px panel at the right, the row is marked, and the rows stay visible; Apply changes the row summary; Cancel keeps it; Move down changes the order; Duplicate adds a row; Delete asks first; the same row and panel checks on the command form.
- **FR-032**: The phone support level of Authoring stays `desktop-only`.

### Key Entities

- **Step entry** (sequence and command): no change of the data.
- **Step draft**: a copy of one step while the panel is open; it goes into the form only with Apply.
- **Step summary**: title and detail of a row; computed from the step.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% of the step rows of a sequence and of a command are 56 px high (±1), with or without a condition.
- **SC-002**: The step editors have 0 text buttons in rows, 0 inline color styles, and 0 uses of `window.confirm`.
- **SC-003**: The save payload of a sequence and of a command is the same as before for the same edits (checked by the changed tests).
- **SC-004**: The author opens the fields of any step with 1 click (Edit) and sees all steps of a 20-step sequence with no more than 2 screen heights of scroll at 1280 x 800 (the old inline editors needed more than 6).
- **SC-005**: All behavior checks of the current Sequences and Commands tests pass (changed only for the panel flow, names, and layout).

## Assumptions

- No backend or API change is needed.
- The visual step picker ("Record steps…") keeps its internals.
- The phone does not show Authoring (desktop-only), so the phone form of the side panel is not used here.
