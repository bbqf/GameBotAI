# Feature Specification: Move the fields of the step side panels to the shared UI

**Feature Branch**: `211-step-panel-fields`  
**Created**: 2026-11-29  
**Status**: Draft  
**Input**: User description: "Move the fields of the step side panels (Sequences page and command form) to docs/ui-guidelines.md rules F1, F5, F6 and to the shared UI components, per proposal 5." The full description is in the pipeline call. On 2026-11-29 the user approved proposal 5 (`docs/ui-guidelines/5-step-panels.png`, source `docs/ui-guidelines/mockups/5-step-panels.html`) and chose: NOT is a switch; the "Step" of a step-result condition is a select of steps; the rest as in the mockup.

## Background

Feature 208 moved the steps of a sequence into 56 px rows and a 480 px side panel. The fields inside the panel kept their old form:

- The "Edit if" and "Edit loop" panels show an "If" or "Count" badge, a bare "NOT" checkbox, a select with the raw values `imageVisible`, `commandOutcome`, `commandStepOutcome`, `matchedImage`, and `parameter`, and fields without a label. The similarity field is 90 px wide and cuts its placeholder.
- A count loop shows "× [3]" with a 60 px field. A while loop shows "Max: [∞]" and a "Give up at Max" checkbox.
- The break panel has its own copy of the condition fields, a "Break" badge, and an "Always break" checkbox.
- The command step panel uses Title Case labels ("Condition Type", "Image Id", "Min Similarity", "Step Ref", "Expected State") and raw values (`success`, `executed`, `equals`).
- The image field is a centered, bold button. It does not look like the other fields.

Proposal 5 gives each field a label above it, readable texts, a switch for on/off values, and a segmented control for 2 to 4 values (rules F1 and F6).

This is PR 10 of the UI consistency work. The step editor is desktop only.

## Clarifications

### Session 2026-11-29

The pipeline answered these questions itself (no manual review).

- Q: Which steps does the "Step" select list for a step inside a block (for example a break inside a loop)? → A: All steps before the edited step in the row order, also the earlier children of the same block, but not the edited step and not its own children. Rationale: a condition can refer only to a step that ran before; the row order is the run order.
- Q: Which readable names do the row details use for the raw state values (FR-021)? → A: The segment names in lower case: success → "success", failed → "failed", skipped → "skipped", executed → "ran", skipped_detection_failed → "not found", completed_timeout → "timed out", image_detected → "found". Operators already show as signs. Rationale: the row and the panel then use the same words.
- Q: Does the command form (Commands page) change its step panel fields? → A: Only through the shared image field (FR-019). Its panel has action fields, not condition fields. Rationale: the scope names the Sequences condition fields; the command form has none of them.
- Q: Does the "Step" select in the command step panel of the Sequences page also list steps inside blocks? → A: It keeps its current list (the top-level steps before the step) and changes only the option text to "Step <row number> · <row title>". Rationale: the description says it keeps its current select; a larger list is a behavior change.
- Q: Which steps does the "Step" select of a child action step (a command step inside a loop or an if) list? → A: The same list as the shared condition fields (FR-010): all steps before it in the row order. Rationale: the current child panel has no step list of its own; the shared list is the only correct one for a child.
- Q: What happens to a "Command step" number field with an invalid value? → A: The current rules stay: an empty or non-number value stores 0, and the current validation reports it. Rationale: no behavior change (FR-020).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Edit the condition of an If block (Priority: P1)

An operator opens "Edit if" for an If block. The panel shows the section heading "Condition", the select "Condition" with readable names, the switch "Invert the condition (NOT)" with a help text, and the fields of the selected condition type. Each field has a label above it and is full width. For a step result, the operator selects the step from a list of the earlier steps.

**Why this priority**: Conditions are the most frequent edit in the panel, and the raw values are the main defect.

**Independent Test**: Open "Edit if" on a sequence with an If block. Change the condition to "Result of a step", select a step, select "Failed", turn on the NOT switch, and click Apply. The row title shows the new condition.

**Acceptance Scenarios**:

1. **Given** an If block with an image condition, **When** the operator opens "Edit if", **Then** the panel shows "Condition" = "Image shows", the switch "Invert the condition (NOT)" off, the field "Image" with the image name, and the field "Minimum similarity" at full width with the placeholder "0.85" and the help text "A value from 0 to 1. Empty means 0.85."
2. **Given** the "Edit if" panel, **When** the operator opens the "Condition" select, **Then** the options are "Image shows", "Result of a step", "Result of a command step", "Image that matched", and "Parameter value". No option text is a raw value.
3. **Given** "Result of a step" is selected, **When** the operator opens the "Step" select, **Then** the first option is "Select a step" and each other option has the form "Step <row number> · <row title>" for a step before the If block.
4. **Given** a stored step reference that is not a step before the block, **When** the panel opens, **Then** the "Step" select shows the stored value as an extra option and keeps it selected. The stored data does not change.
5. **Given** "Result of a step" is selected, **When** the operator selects "Failed" in the segmented control "Expected result" and clicks Apply, **Then** the stored condition has the expected state `failed`.
6. **Given** the operator turns on the NOT switch and clicks Apply, **Then** the stored condition has `negate: true` and the row title shows "If … not …" as now.
7. **Given** "Parameter value" is selected, **Then** the panel shows "Parameter" (select), "Operator" (segmented control =, ≠, >, <), and "Value".

---

### User Story 2 - Edit a loop (Priority: P1)

An operator opens "Edit loop". A count loop shows the field "Repeat count". A while or repeat-until loop shows the condition fields of story 1, then the section heading "Limit", the field "Maximum repeats", and the switch "Continue at the maximum".

**Why this priority**: The loop panel has the most loose texts ("×", "Max:", "∞", "Give up at Max").

**Independent Test**: Open "Edit loop" on a count loop, set "Repeat count" to 6, and click Apply: the row shows "Repeat 6 times". Open a while loop, set "Maximum repeats" to 10, turn on "Continue at the maximum", and click Apply: the stored loop has maxIterations 10 and exitOnMaxIterations true.

**Acceptance Scenarios**:

1. **Given** a count loop, **When** the panel opens, **Then** it shows the field "Repeat count" at full width with the help text "The loop runs its steps this number of times." and no "×" text.
2. **Given** a while loop, **When** the panel opens, **Then** it shows the section "Condition" with the help text "The loop runs while the condition is false." under the NOT switch, the section "Limit", the field "Maximum repeats" with the placeholder "No maximum", and the switch "Continue at the maximum" with the help text "The loop stops and the sequence continues. When off, the step fails."
3. **Given** a repeat-until loop, **Then** the help text under the NOT switch is "The loop stops when the condition is false."
4. **Given** "Maximum repeats" is empty, **When** the operator clicks Apply, **Then** the loop has no maximum, as now.

---

### User Story 3 - Edit a break step (Priority: P2)

An operator opens the panel of a break step. The segmented control "Stop the loop" has "Always" and "When a condition is true". With a condition, the panel shows the same condition fields as story 1, with the 3 types that a break supports.

**Why this priority**: Break steps are less frequent, but the panel has duplicated, inconsistent fields.

**Independent Test**: Add a break to a loop, open its panel, select "When a condition is true", select "Result of a command step", fill the fields, and click Apply. The row detail shows the condition.

**Acceptance Scenarios**:

1. **Given** a break with no condition, **When** the panel opens, **Then** "Stop the loop" = "Always" and no condition fields show.
2. **Given** "Always", **When** the operator selects "When a condition is true", **Then** the panel shows "Condition" = "Image shows" (the default condition as now) and its fields.
3. **Given** a break condition, **When** the operator opens the "Condition" select, **Then** the options are only "Image shows", "Result of a step", and "Result of a command step".
4. **Given** "Result of a command step", **Then** the panel shows "Step" and "Command step" in 2 columns, and "Expected result" as a segmented control with "Ran", "Not found", "Timed out", and "Found".

---

### User Story 4 - Edit a command step and a wait step (Priority: P2)

An operator opens "Edit step" for a command step or a wait step on the Sequences page. The labels are in sentence case, the condition select has the same readable names plus "None", NOT is the same switch, and results and operators are segmented controls.

**Why this priority**: The labels must be the same in all panels.

**Independent Test**: Open "Edit step" on a command step. The labels are "Condition", "Image", "Minimum similarity", "Step", and "Expected result". Open a wait step: the labels are "Image", "Minimum similarity", "Timeout (ms)", and "Wait until".

**Acceptance Scenarios**:

1. **Given** a command step, **When** the panel opens, **Then** the field "Condition" shows "None" and the help text "The step runs only when the condition is true."
2. **Given** "Image shows" is selected, **Then** the switch "Invert the condition (NOT)" with the help text "The step runs when the condition is false.", the field "Image", and the field "Minimum similarity" show.
3. **Given** "Result of a step" or "Image that matched" is selected, **Then** the "Step" select lists the earlier steps as "Step <row number> · <row title>".
4. **Given** a wait step, **Then** the labels are "Image", "Minimum similarity", and "Timeout (ms)".

---

### User Story 5 - Select an image in a field that looks like a select (Priority: P3)

The image field in all forms looks like a select: 40 px high, left aligned, a 24 px thumbnail, the image name in normal weight, and an arrow on the right. With no image, it shows "Select image…" in the muted color.

**Why this priority**: It is a visual fix of a shared component. All behavior stays.

**Independent Test**: Open any panel with an image field. Measure the trigger: 40 px high, the text starts at the left. Open the list, search, select an image, and clear it.

**Acceptance Scenarios**:

1. **Given** an image is selected, **Then** the trigger shows the 24 px thumbnail and the name on the left and an arrow on the right.
2. **Given** no image, **Then** the trigger shows "Select image…" in the muted color.
3. **Given** an image that is not in the library, **Then** the stale warning shows as now.

### Edge Cases

- A stored condition type that the select does not know: the select keeps the current behavior of the component (no new type).
- A stored step reference to a step that is now after the block, or deleted: the select shows the raw value as an extra option (story 1, scenario 4).
- A sequence with no steps before the block: the "Step" select has only "Select a step" (and a stored value, if there is one).
- A command step result with an empty expected state: no segment is selected, and the current validation still reports the empty state.
- A parameter condition with a parameter name that is not declared: the select keeps the stored name as an extra option, as now.
- The similarity field keeps the typing rules of SimilarityInput: an empty field means the default, and values outside 0 to 1 are not accepted.
- A count loop with 0: the field accepts 0, as now.

## Requirements *(mandatory)*

### Functional Requirements

**Condition fields (If, while, repeat-until, break)**

- **FR-001**: Each field in the step panels MUST have a visible label above it (F1) and MUST be full width, except "Step" and "Command step" of a command step result, which are 2 columns.
- **FR-002**: In the "Edit if" and "Edit loop" panels, a muted section heading "Condition" MUST replace the "If", "While", and "Repeat-Until" badges. The panel title already names the step type.
- **FR-003**: The condition type select MUST have the label "Condition" and the option texts "Image shows" (imageVisible), "Result of a step" (commandOutcome), "Result of a command step" (commandStepOutcome), "Image that matched" (matchedImage), and "Parameter value" (parameter). The option values and the stored data MUST NOT change.
- **FR-004**: NOT MUST be the shared switch "Invert the condition (NOT)" with a help text under it: "The block runs when the condition is false." (If), "The loop runs while the condition is false." (while), "The loop stops when the condition is false." (repeat-until), "The step runs when the condition is false." (command step). The break panel shows the switch with no help text.
- **FR-005**: "Image shows" MUST show the fields "Image" and "Minimum similarity". "Minimum similarity" MUST be full width, with the placeholder "0.85" and the help text "A value from 0 to 1. Empty means 0.85.", and MUST keep the current typing rules.
- **FR-006**: "Result of a step" MUST show the "Step" select (FR-010) and the segmented control "Expected result" with "Success", "Failed", and "Skipped" (values success, failed, skipped).
- **FR-007**: "Result of a command step" MUST show the "Step" select, the number field "Command step" (the command step order), and the segmented control "Expected result" with "Ran" (executed), "Not found" (skipped_detection_failed), "Timed out" (completed_timeout), and "Found" (image_detected). With an empty expected state, no segment is selected.
- **FR-008**: "Image that matched" MUST show the "Step" select and the field "Image".
- **FR-009**: "Parameter value" MUST show the "Parameter" select (with "Select parameter" and a stored unknown name as now), the segmented control "Operator" with the signs =, ≠, >, < (accessible names "equals", "not equals", "greater than", "less than"), and the field "Value".

**Step select**

- **FR-010**: The step reference of a condition MUST be a select with the label "Step", the first option "Select a step" (empty value), and one option per step before the edited step in the row order, with the text "Step <row number> · <row title>" (the same number and title as the step row) and the stepId as value.
- **FR-011**: A stored step reference that is not in the list MUST show as an extra option with its raw value, and stay selected. No stored data is lost.
- **FR-012**: The command step panel of the Sequences page MUST use the same option text format for its step selects.

**Loop panel**

- **FR-013**: A count loop MUST show the number field "Repeat count" (full width, help text "The loop runs its steps this number of times.") instead of "×" and a 60 px field. The count rules stay.
- **FR-014**: A while or repeat-until loop MUST show, under the condition fields, the section heading "Limit", the number field "Maximum repeats" (placeholder "No maximum"; empty means no maximum; the current minimum of 1), and the switch "Continue at the maximum" (the current exitOnMaxIterations; help text "The loop stops and the sequence continues. When off, the step fails."). The texts "Max:", "∞", and "Give up at Max" MUST go away.

**Break panel**

- **FR-015**: The break panel MUST show the segmented control "Stop the loop" with "Always" (no break condition) and "When a condition is true" (creates the default image condition, as the checkbox does now). The "Break" badge MUST go away.
- **FR-016**: With a break condition, the break panel MUST use the same shared condition fields as FR-003 to FR-010, with only the types "Image shows", "Result of a step", and "Result of a command step". The duplicated field code MUST go away.

**Command step and wait step panels**

- **FR-017**: The command step panel of the Sequences page MUST use the labels "Condition" (options "None" plus the FR-003 texts, help text "The step runs only when the condition is true."), "Image", "Minimum similarity" (FR-005), "Step", "Expected result" (segmented control as FR-006 and FR-007), "Parameter", "Operator" (segmented control as FR-009), and "Value", and the NOT switch of FR-004.
- **FR-018**: The wait step panel MUST use the labels "Image", "Minimum similarity", "Timeout (ms)", and "Wait until".

**Image field**

- **FR-019**: The trigger of the shared image field MUST look like a select: 40 px high, left aligned, a 24 px thumbnail and the name in normal weight, "Select image…" in the muted color with no image, and an arrow on the right. All its behavior (search, clear, stale warning, error, required, test ids) MUST stay. All pages that use it MUST stay correct.

**Behavior, style, and documents**

- **FR-020**: All stored data and behavior MUST stay: condition objects, negate, similarity parsing, loop count, maximum and continue rules, break conditions, the draft, Apply, and Cancel rules of the panel, and the step rows.
- **FR-021**: The row details MUST show readable names where they now show raw state values (for example "success", "executed"). The row titles otherwise stay as now.
- **FR-022**: The CSS MUST use the design tokens only, with hover rules inside `@media (hover: hover)`. The old rules that are not used after the change MUST be removed.
- **FR-023**: docs/ui-guidelines.md MUST have a short subsection for the step panel fields (condition fields, readable names, NOT switch, step select), the new mockup in the image table, and a new "Last reviewed" line. The mockup MUST be in `docs/ui-guidelines/mockups/5-step-panels.html` with the relative CSS link and without the "Now" column, and its image in `docs/ui-guidelines/5-step-panels.png`.
- **FR-024**: The unit tests and the browser tests of the changed panels MUST be updated with no weaker behavior checks, and new tests MUST cover FR-003, FR-004, FR-006, FR-007, FR-009 to FR-011, FR-013 to FR-016, and FR-019.

### Key Entities

- **Condition**: The stored condition of a step (type, negate, and the fields of the type). This feature changes only how the panel shows it.
- **Step option**: One entry of the "Step" select: the stepId (value) and the text "Step <row number> · <row title>".

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: In the panels "Edit if", "Edit loop" (count and while), "Edit break", and "Edit step", 100% of the input fields have a visible label above them.
- **SC-002**: No option or segment text in these panels is equal to a raw stored value (for example "imageVisible", "commandOutcome", "executed", "equals").
- **SC-003**: At a 1280 px wide window, the "Minimum similarity" field is at least 400 px wide.
- **SC-004**: The image field trigger is 40 px high (±1 px), and its text starts at the left side.
- **SC-005**: An operator can set a step-result condition with no typing: the step, the expected result, and NOT are each one selection.
- **SC-006**: All existing sequences open and save with the same stored data as before (no data change in a round trip).

## Assumptions

- The step editor is desktop only (feature 208). The phone does not show these panels.
- The command form step panel holds action fields (tap, swipe, wait for an image), not condition fields. It gets only the shared image field change (FR-019) and the sentence-case labels where it shares the Sequences fields.
- "Steps before the edited step" means the steps that come earlier in the row order (the order of the row numbers), also inside earlier blocks. The edited block and its children are not in the list.
- The shared SegmentedControl and Toggle components of `components/ui` are used. No new shared component is necessary.
- The condition summaries in the rows ("If image popup is visible") stay as now (feature 208).
