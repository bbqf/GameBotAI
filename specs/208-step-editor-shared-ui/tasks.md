# Tasks: The new step editor for Sequences and the command form

**Input**: Design documents from `specs/208-step-editor-shared-ui/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/step-editor.md, quickstart.md

**Tests**: The spec asks for tests (FR-030, FR-031).

**Paths**: Source paths are relative to `src/web-ui/` unless they start with `docs/` or `specs/`.

**Rules for each task**: Use only theme tokens in new CSS. Put each hover rule inside `@media (hover: hover)`. Write all comments and UI text in STE. Do not remove a behavior check from a test; change only the way the test reaches the fields (open the panel, Apply), names, selectors, and layout checks. Edit UTF-8 files with the Edit or Write tool, not with PowerShell `Set-Content`. The step data and the save payloads must not change: after each phase, the payload tests must pass.

## Format: `[ID] [P?] [Story] Description`

---

## Phase 1: Setup

- [X] T001 Run `npm --prefix "C:\src\GameBot\src\web-ui" test`, `npm --prefix "C:\src\GameBot\src\web-ui" run lint`, and `npm --prefix "C:\src\GameBot\src\web-ui" run build` before any change. Record the results in the implementation notes.
- [X] T002 List in the implementation notes each test file that uses an inline step editor or a step row button (search `src/` for `loop-remove`, `if-remove`, `Remove Loop`, `Remove If`, `if-add-else`, `if-remove-else`, `loop-body-command-select`, `if-then-command-select`, `if-else-command-select`, `reorderable-list`, `sortable-step-item`, `Drag to reorder`, `sequence-step-condition`, `name: 'Delete'`, `name: 'Edit'`, `window.confirm` in the Sequences and Commands tests, and the field labels of `renderStepConditionEditor`, `LoopBlockHeader`, `IfBlockHeader`, `BreakStepRow`). T019, T026, and T031 use this list.
- [X] T003 Read `toLinearPayloadSteps`, `bodyEntryToPayloadStep`, `validatePerStepConditions`, and the uses of `stepId` and `outcomeStepRef` in `src/pages/SequencesPage.tsx` and `src/lib/`. Decide the `stepId` rule of Duplicate (research.md R6) and write it in the implementation notes.

---

## Phase 2: Foundational

- [X] T004 Add the block color tokens of data-model.md to `src/theme/tokens.ts` and `src/theme/global.css`. Add the icons `loop`, `branch`, `tap`, `timer`, `image` to `src/components/ui/icons.ts` (full `d` values from the mockup file per plan.md). Update an icon test that has a fixed list.
- [X] T005 Create `src/components/steps/stepTree.ts` per plan.md ("Tree helper") and data-model.md (numbering, find with scope, replace, remove, move, duplicate with new ids and the T003 `stepId` rule).
- [X] T006 [P] Create `src/components/steps/__tests__/stepTree.test.ts`: numbering for top steps, loop children, then and else children, an if inside a loop; `findStep` scope and index; `moveStep` up and down and no move at the ends; `duplicateStep` deep with new ids for all children and the original unchanged; `removeStep` of a child and of a block; `replaceStep` of a nested step.
- [X] T007 Create `src/components/steps/sequenceStepSummary.ts` per plan.md ("Summaries") and the icon table of data-model.md.
- [X] T008 [P] Create `src/components/steps/__tests__/sequenceStepSummary.test.ts`: each condition type with and without negation; each step kind (command with and without a condition, unresolved command, wait for image, wait until gone, reschedule option label, inline action, quiz lookup, quiz learn, wait for still, loop count / while / repeat-until with and without max., if with and without else, break with and without condition) → title, detail, icon.
- [X] T009 Create `src/components/steps/StepRow.tsx`, `StepBlock.tsx`, `steps.css`, and the menu helper per plan.md ("`StepRow`", "`StepBlock`").
- [X] T010 [P] Create `src/components/steps/__tests__/StepRow.test.tsx` and `StepBlock.test.tsx`: the row shows the number, the icon box with the kind class, title and detail with the full text as `title`; the 3 buttons with their names; Edit and Duplicate call their callbacks; the menu has Move up, Move down, Delete last (red), and the off states; `selected` adds `step-row--selected`; the block has the kind class, the children container, the add row label and buttons.
- [X] T011 Change `src/components/SortableStepItem.tsx` per plan.md (icon handle, no glyph, no inline style, the handle passed to the row). Update its tests.
- [X] T012 Create `src/components/steps/StepEditorPanel.tsx` per plan.md ("Draft panel") and a test: the panel title, the children, Cancel and Apply (last) call their callbacks; Escape and the close icon call `onCancel`.
- [X] T013 Add `src/test-utils/stepEditor.ts` with `openStepEditor(title)`, `applyStepEditor()`, and `cancelStepEditor()` (Testing Library helpers that click "Edit <title>", then Apply or Cancel in the panel). Check where other test helpers live (for example `src/test-utils` or `src/__tests__/helpers`) and use that place.
- [X] T014 Run the unit tests and lint.

---

## Phase 3: User Story 1 - Read a sequence as one list of step rows (Priority: P1)

**Goal**: The sequence steps show as rows and blocks.

**Independent Test**: contract E-01 to E-04.

- [X] T015 [US1] Change `src/components/SortableSequenceStepList.tsx` to render a `StepRow` (or a `StepBlock` with its header row) for each top step, with the numbers, the summaries, and the selected id; keep the drop indicator and the empty text. Replace the `ReorderableListItem` type import with a step item type in `src/components/steps/`.
- [X] T016 [US1] Change `src/components/sequences/LoopBlock.tsx` and `IfBlock.tsx` per plan.md ("Blocks and lists in the page"): `StepBlock`, child `StepRow`s, the add rows with the current add handlers and data-testids, the "Then" and "Else" labels, the kept data-testids and empty texts (FR-009). Remove the inline header fields, the remove buttons, the inline child editors, the inline `style` props, and `window.confirm`.
- [X] T017 [US1] In `src/pages/SequencesPage.tsx`: build the step items from `sequenceStepSummary` (remove the old `label` and `details` build of `stepItems`), pass the numbers, the selected id, and the row callbacks (Edit, Duplicate, Move, Delete; for the if row also Add else / Remove else).
- [X] T018 [US1] Change `src/components/sequences/BreakStepRow.tsx` to the condition fields only (`BreakConditionFields`, same inputs and test ids, no remove button) for the panel.
- [X] T019 [P] [US1] Update `src/components/sequences/__tests__/LoopBlock.test.tsx`, `IfBlock.test.tsx`, the `BreakStepRow` tests, and `src/components/__tests__/SortableSequenceStepList.test.tsx` for the rows (from the T002 list). Add tests: loop row title "Repeat 5 times" and detail "3 steps"; the if block labels and add rows; numbers in the blocks.

---

## Phase 4: User Story 2 - Edit a step in the side panel (Priority: P1)

**Goal**: Edit opens the draft panel; Apply and Cancel work for each kind.

**Independent Test**: contract E-05 to E-07, E-13.

- [X] T020 [US2] Refactor `renderStepConditionEditor(step, index)` in `src/pages/SequencesPage.tsx` to `renderActionStepFields(step, update)` per plan.md ("Draft panel", fields). Each inner write goes through `update`. Keep every field, label, id, and test id.
- [X] T021 [US2] Add the edit state, the `StepEditorPanel`, Apply (block merge per FR-014), Cancel, the drop-changes dialog (FR-016), the message area hint (FR-017), and the closing of the step-through panel (FR-018) to `src/pages/SequencesPage.tsx`. The panel content per kind: action step fields, `LoopBlockHeader`, `IfBlockHeader`, `BreakConditionFields`, child command select or `PrimitiveActionFields`.
- [X] T022 [US2] Add the form modifier `ui-form--with-panel` to `src/components/ui/ui.css` per plan.md and set it on the Sequences form wrapper while the panel is open.
- [X] T023 [P] [US2] Add unit tests (new file `src/pages/__tests__/SequencesPage.stepEditor.spec.tsx`): Edit opens "Edit step" with the fields; Apply changes the step and the row summary and sets the unsaved state; Cancel, Escape, and the close icon keep the step; loop Apply keeps the children; Edit on another row with a changed draft shows "Drop the changes to this step?" (Drop changes / Cancel); the hint shows while the draft differs; opening the step panel closes the step-through panel; the page back arrow with the panel open shows the unsaved-changes prompt as now and, when the page closes, the draft is gone (the panel does not show on the list page); the save payload after an Apply equals the payload of the same edit before (compare with an existing payload test).

---

## Phase 5: User Story 3 - Duplicate, move, and delete steps (Priority: P2)

**Goal**: The row actions.

**Independent Test**: contract E-08 to E-11.

- [X] T024 [US3] Connect Duplicate, Move up, Move down, Delete (with the dialog texts of FR-021), Add else, and Remove else (with the dialog when the else branch has steps) in `src/pages/SequencesPage.tsx` through `stepTree` and one `ConfirmDialog`.
- [X] T025 [P] [US3] Add unit tests: Duplicate of a loop adds a copy with new ids (edit of the copy does not change the original); Move up off at the first step; Move down changes the order and the payload order; Delete asks and removes; block Delete text names the child count; Remove else with steps asks; drag and drop tests still pass.
- [X] T026 [US3] Update all Sequences unit tests from the T002 list to the panel flow with the T013 helpers (open with "Edit <title>", change the fields, Apply). Keep each assertion on the saved payload and the shown errors.

---

## Phase 6: User Story 4 - The same rows and panel in the command form (Priority: P2)

**Goal**: The command form uses `StepRow` and opens its panels in the side panel.

**Independent Test**: contract E-12.

- [X] T027 [US4] Change the step list of `src/components/commands/CommandForm.tsx` per plan.md ("Command form"): `StepRow` with numbers, icons, Edit, Duplicate, and the menu (Move up, Move down, Delete with the dialog).
- [X] T028 [US4] Move the step panels into the `SidePanel` per plan.md; keep their confirm and cancel buttons; a choice in "Action type" opens the panel; feature 169 opens the panel of the step with the error. Set the class `command-form--panel-open` on the form root while the panel is open, and add `.ui-form:has(.command-form--panel-open)` to the selector of the `ui-form--with-panel` rules in `ui.css` (plan.md).
- [X] T029 [P] [US4] Update the CommandForm and Commands page tests (T002 list) for the rows and the panel. Add tests: the rows; Edit opens the tap panel in the side panel; confirm changes the step; cancel and the close icon keep it; a new swipe step from "Action type"; Duplicate; Move; Delete with the dialog; feature 169 opens the panel.

---

## Phase 7: Browser tests

- [X] T030 Extend `tests/e2e/helpers/authoringMock.ts` with one sequence that has a command step, a wait step, a loop with 2 child steps, and an if with an else branch, and one command with a tap step and a wait step. Create `tests/e2e/authoring-step-editor.spec.ts` (project `chromium`, 1280 px) for contract E-01 to E-14 (E-14 sets the viewport to 1024 x 768).

---

## Phase 8: Polish

- [X] T031 Remove unused CSS and code per plan.md ("CSS removal"). Search each class first; keep what the Triggers page uses. Search again for the T002 list and record the hits that stay and why.
- [X] T032 [P] Update `docs/ui-guidelines.md`: section 10 (the implementation of E1–E6: `StepRow`, blocks, numbering, the add rows, the panel with Apply), section 13 (`StepRow`, `StepBlock`, `StepEditorPanel`, the block color tokens, the new icons), and the "Last reviewed" line (feature 208). Add the line for 208 to `specs/STATUS.md`.
- [X] T033 Run `npm --prefix "C:\src\GameBot\src\web-ui" run lint`, `npm --prefix "C:\src\GameBot\src\web-ui" run build`, and `npm --prefix "C:\src\GameBot\src\web-ui" test` (the full suite, with the coverage limits). All must pass.
- [X] T034 Run all Playwright tests per quickstart.md step 3 (both projects, all files). All must pass. If a test fails only with a page-load timeout, run it again once and record it.
- [X] T035 Visual check (do not skip): with the preview server and the mock of T030, take screenshots at 1280 x 800 of the Sequences Steps card (with the loop and the if blocks), the open panel for an action step and for a loop, the delete dialog, and the command form steps with the open tap panel, to `C:\Users\anton\AppData\Local\Temp\gb-ui-mock\se-*.png`. Open each screenshot and compare it with section C of `docs/ui-guidelines/2-form-detail-editor-logs.png` and the side panel of `docs/ui-guidelines/3-settings-images-backup-panel.png`: 56 px rows, numbers, colored type boxes, block borders and indent, no text buttons in rows, the panel at the right with the rows visible and the edited row marked, Apply last. Fix each defect and repeat. Record the result.
- [X] T036 (Result, 2026-11-28, preview build with the e2e mock: 60 steps render in 115 ms median (107–125); "Edit <title>" to the panel heading 51 ms median (43–59); 20 step rows are 1,120 px high = 1.4 screen heights at 1280 x 800. All goals met.) Measure: the render time of a sequence with 60 steps (Playwright, from the row click in the list to the last step row visible) and the time from "Edit <title>" to the panel heading (5 runs each). Record the medians; goals: less than 200 ms and less than 100 ms. Also measure the height of the Steps card with 20 steps at 1280 x 800 and record it in screen heights (spec SC-004: at most 2 × 800 px for the step rows).

---

## Dependencies & Execution Order

- Phase 1 → Phase 2 → Phase 3 → Phase 4 → Phase 5 → Phase 6 → Phase 7 → Phase 8.
- T005 and T007 come before T015 to T017. T011 comes before T015 and T016. T020 comes before T021. T012 comes before T021 and T028.
- T015, T016, T017, T020, T021, T024 change the Sequences editor; do them in order and run the Sequences tests after each.

## Parallel Example

- Phase 2: T006, T008, T010 (tests) in parallel with the next helper.
- T019, T023, T025, T029 can run in parallel with the next implementation task of another file.

## Implementation Strategy

1. Pure helpers and shared components with tests (Phase 2).
2. Rows (US1), then the panel (US2), then the row actions (US3), then the command form (US4).
3. Browser tests, cleanup, documents, visual check, measurement.
