# Tasks: Move the fields of the step side panels to the shared UI

**Input**: Design documents from `specs/211-step-panel-fields/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/step-panel-fields.md, quickstart.md

**Tests**: The spec asks for tests (FR-024). Paths are relative to `src/web-ui/` unless they start with `docs/` or `specs/`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependency on an open task)
- **[Story]**: The user story of the task (US1 to US5)

## Phase 1: Setup

- [X] T001 Read `specs/211-step-panel-fields/plan.md` (implementation notes 1–10), `contracts/step-panel-fields.md`, and `docs/ui-guidelines/5-step-panels.png`. Search `src/` and `tests/e2e/` for the old texts "Condition Type", "Image Id", "Matched Image Id", "Min Similarity", "Step Ref", "Expected State", "Wait image ID", "Wait confidence (0-1)", "Wait timeout (ms)", "Give up at Max", "Always break", "if-type-badge", "loop-type-badge", and the old break test ids (plan note 6), and keep the list of files for the test tasks T010, T012, T014, T018, and T025.

## Phase 2: Foundational (blocks all stories)

- [X] T002 [P] Extend `src/components/ui/SegmentedControl.tsx`: optional `ariaLabel` per option (the `aria-label` of the radio; the visible text stays `label`); a `value` that no option has means no radio is checked, and then the first radio has `tabIndex=0`. Keep the arrow key behavior. Add an optional `testId` prop (the `data-testid` of the radiogroup) to `SegmentedControl`, and an optional `testId` prop (the `data-testid` of the switch button) to `src/components/ui/Toggle.tsx`. Add the tests in `src/components/ui/__tests__/SegmentedControl.test.tsx` and the Toggle tests (empty value: no `aria-checked="true"`; an option `ariaLabel` is the accessible name; the `testId` props).
- [X] T003 [P] Create `src/components/sequences/conditionText.ts` with the tables of data-model.md (`CONDITION_TYPE_TEXT`, `COMMAND_OUTCOME_TEXT`, `COMMAND_STEP_STATE_TEXT`, `OPERATOR_SIGN`, `OPERATOR_NAME`, `NEGATE_HELP`) and the help texts of FR-005, FR-013, FR-014, and FR-017. Add `src/components/sequences/__tests__/conditionText.test.ts` (each condition type and state has a text; no text equals its key).
- [X] T004 [P] Create `src/components/sequences/conditionSteps.ts`: `StepOption` type, `ConditionStepsContext` (default `undefined`), and `stepOptionsBefore(steps, editedId, numbers, titleOf)` per plan note 3 (display order of `collectTreeIds`, stop at the edited step, skip an empty stepId, label `Step <number> · <title>`). Add `src/components/sequences/__tests__/conditionSteps.test.ts` (top steps, children of an earlier block, an else branch, the edited step and its children are not in the list, an empty stepId is skipped).
- [X] T005 Add the panel field CSS to `src/components/steps/steps.css`: `.step-fields` (column, gap `--gb-space-4`), `.step-fields__section` (13 px, uppercase, muted, weight 700), `.step-fields__two` (2 equal columns), `.step-fields .field` label above the control, full-width inputs and selects (40 px, tokens only). Hover rules only inside `@media (hover: hover)`.
- [X] T006 Change `src/components/sequences/SimilarityInput.tsx`: placeholder "0.85"; accept `id` and `aria-describedby` props; no inline width from its callers. Keep the typing rules. Update its tests if they check the old placeholder.

**Checkpoint**: The shared parts exist; the panels do not use them yet.

## Phase 3: User Story 1 - Edit the condition of an If block (Priority: P1) 🎯 MVP

**Goal**: The shared condition fields have labels, readable texts, the NOT switch, segmented controls, and the step select.

**Independent Test**: Open "Edit if", select "Result of a step", a step, "Failed", turn on NOT, Apply: the row title changes.

- [X] T007 [US1] Rewrite `src/components/sequences/ConditionFields.tsx` per plan note 4 and contract C1: props `allowedTypes`, `negateHelp`, `steps` (priority over `ConditionStepsContext`); `.step-fields` layout; labeled select "Condition" with CONDITION_TYPE_TEXT; `Toggle` "Invert the condition (NOT)" with the help text; "Image" (`ImageSelectorDropdown` with `label` and an `id` derived from the prefix, so that the label names the trigger), "Minimum similarity" with the help text; "Step" select ("Select a step", the options, the stored unknown value); "Command step" in `.step-fields__two` with "Step"; "Expected result" and "Operator" as `SegmentedControl` with the texts of conditionText.ts; "Parameter" and "Value" labeled. Keep the test ids of contract C1 and the value conversion `toParameterConditionValue`.
- [X] T008 [US1] Change `src/components/sequences/IfBlockHeader.tsx`: the section heading "Condition" instead of the "If" badge; pass `negateHelp={NEGATE_HELP.if}`.
- [X] T009 [US1] In `src/pages/SequencesPage.tsx`, wrap the content of `StepEditorPanel` in `ConditionStepsContext.Provider` with `stepOptionsBefore(form.steps, editing.id, numbers, titleOf)` (`titleOf` from `summarizeSequenceStep` / `summarizeEntry`, as the rows use).
- [X] T010 [P] [US1] Update `src/components/sequences/__tests__/IfBlock.test.tsx`, `ParameterConditionFields.test.tsx`, and `CommandStepOutcomeFields.test.tsx` for the new labels and control types (switch, select, radiogroup) with no weaker checks, and add tests: the option texts (C1.1), the NOT switch sets `negate`, the step select (C1.4: list, label format, unknown stored value), the result segmented control for both result types (C1.5 empty value), and the operator segmented control (accessible names, stored values).

**Checkpoint**: "Edit if" matches proposal 5 panel A.

## Phase 4: User Story 2 - Edit a loop (Priority: P1)

**Goal**: The loop panel has "Repeat count", or the condition fields, "Limit", "Maximum repeats", and "Continue at the maximum".

**Independent Test**: Count loop: "Repeat count" 6, Apply, the row shows "Repeat 6 times". While loop: maximum 10 and the switch on, Apply.

- [X] T011 [US2] Rewrite `src/components/sequences/LoopBlockHeader.tsx` per plan note 5 and contract C2: count → labeled number field "Repeat count" with help; while/repeat-until → heading "Condition", `ConditionFields` with `negateHelp` per loop type, heading "Limit", field "Maximum repeats" (placeholder "No maximum", the current parse and minimum rules), `Toggle` "Continue at the maximum" with help. No inline widths, no "×", "Max:", "∞", "Give up at Max".
- [X] T012 [P] [US2] Update `src/components/sequences/__tests__/LoopBlock.test.tsx` for the new labels and the switch, and add tests: count field label and help, the help text per loop type, "Maximum repeats" empty → undefined, the switch sets exitOnMaxIterations, no old texts.

**Checkpoint**: "Edit loop" matches proposal 5 panels B and C.

## Phase 5: User Story 3 - Edit a break step (Priority: P2)

**Goal**: The break panel uses "Stop the loop" and the shared condition fields.

**Independent Test**: Add a break, select "When a condition is true", "Result of a command step", fill, Apply: the row detail shows the condition.

- [X] T013 [US3] Rewrite `src/components/sequences/BreakConditionFields.tsx` per plan note 6 and contract C3: `SegmentedControl` "Stop the loop" (Always / When a condition is true; the same `onChange` values as now); with a condition, `ConditionFields` with `testIdPrefix="break"` and the 3 allowed types; remove the badge and the duplicated fields.
- [X] T014 [P] [US3] Update the break tests (in `src/components/sequences/__tests__/LoopBlock.test.tsx` and any other file found in T001) to the new ids of plan note 6, and add tests: "Always" ↔ no condition, the other value creates the default image condition, only 3 type options.

**Checkpoint**: The break panel matches proposal 5 panel D.

## Phase 6: User Story 4 - Edit a command step and a wait step (Priority: P2)

**Goal**: The command step and wait step panels use the sentence-case labels and the same controls.

**Independent Test**: Open "Edit step" on a command step and a wait step and check the labels of contract C1 and C4.

- [X] T015 [US4] In `src/pages/SequencesPage.tsx` (step condition editor in `renderActionStepFields` and the child action fields), apply FR-017: "Condition" with "None" and the readable texts and the help "The step runs only when the condition is true."; the NOT `Toggle` with help "The step runs when the condition is false." (keep the test id `step-condition-negate-<id>` on the switch); "Image" for both image fields; "Minimum similarity" full width with help (keep its parse rules); "Step" selects with the option text "Step <row number> · <row title>" (spec clarification 4: a top step keeps its current list of earlier top steps; spec clarification 5: a child action step uses the `ConditionStepsContext` list); "Expected result" and "Operator" as `SegmentedControl`; the `.step-fields` layout.
- [X] T016 [US4] In `src/pages/SequencesPage.tsx`, rename the wait fields: "Wait image ID" → "Image", "Wait confidence (0-1)" → "Minimum similarity", "Wait timeout (ms)" → "Timeout (ms)" (FR-018).
- [X] T017 [US4] In `src/components/steps/sequenceStepSummary.ts`, use the lower-case state names of `conditionText.ts` for the row texts (FR-021, spec clarification 2). Update `src/components/steps/__tests__/` summary tests for the changed texts.
- [X] T018 [P] [US4] Update the `src/pages/__tests__/SequencesPage.*` specs (the files of T001: `stepEditor`, `conditionalEdit`, `conditionalSteps`, `inlineActions`, `spec`, and others) for the new labels and control types with no weaker checks.
- [X] T019 [US4] Add a round-trip test to `src/pages/__tests__/SequencesPage.stepEditor.spec.tsx` (SC-006, FR-020): load a sequence with an If (image condition with minSimilarity and negate), a while loop (maxIterations, exitOnMaxIterations, a commandStepOutcome condition), a break with a commandOutcome condition, a parameter condition, and an unknown stepRef; open each panel, click Apply with no change, Save; the saved payload equals the loaded steps.

**Checkpoint**: "Edit step" matches proposal 5 panel E.

## Phase 7: User Story 5 - Select an image in a field that looks like a select (Priority: P3)

**Goal**: The image field trigger is select-like on all pages.

**Independent Test**: The trigger is 40 px high and left aligned; open, search, select, clear.

- [X] T020 [US5] Change the trigger markup and `src/components/images/ImageSelectorDropdown.css` per plan note 8 and contract C5 (40 px, left aligned, 24 px thumbnail, normal weight, muted "Select image…", arrow on the right, full width). Keep the behavior and the test ids.
- [X] T021 [P] [US5] Update `src/components/images/__tests__/ImageSelectorDropdown*` for any changed markup, and add a test for the placeholder text and the class of the muted placeholder.
- [X] T022 [US5] Check the other users of the image field (Commands form step panel, the Images page if it uses it, the wait step) with a temporary Playwright screenshot spec `tests/e2e/zz-tmp-*.spec.ts`; fix any layout defect; delete the temporary spec.

## Phase 8: Polish & Cross-Cutting

- [X] T023 Remove the CSS that is not used after the change: `loop-block-header*`, `break-step-row*`, and the `.sequence-step-condition-*` size rules in `src/styles.css`, and the overrides in `src/components/steps/steps.css` (search each class in `src/` first; keep a rule that a file still uses).
- [X] T024 Create `tests/e2e/step-panel-fields.spec.ts` per contract C6 and the spec (desktop 1280, `helpers/authoringMock` with `stepEditorSequence`): for Edit if, Edit loop (count and while; add a while loop to the mock sequence or a second mock sequence if it has none), Edit break (add a break with "Add break"), and Edit step: each labeled control is under its label; no option or radio text equals a raw value (`imageVisible`, `commandOutcome`, `commandStepOutcome`, `matchedImage`, `parameter`, `success`, `executed`, `equals`); "Minimum similarity" ≥ 400 px wide; the image trigger 40 px (±1) high with the text left aligned; the segmented controls and switches show; Apply changes the row detail or title.
- [X] T025 [P] Update `tests/e2e/authoring-step-editor.spec.ts` ("Wait timeout (ms)" → "Timeout (ms)"), `tests/e2e/sequences-loop-steps.spec.ts`, `tests/e2e/commands.steps.spec.ts`, and the other e2e files of T001 for the new labels and controls.
- [X] T026 The mockup files `docs/ui-guidelines/mockups/5-step-panels.html` and `docs/ui-guidelines/5-step-panels.png` are already in the design commit (FR-023); do not change them. Update `docs/ui-guidelines.md`: a subsection "Step panel fields" (feature 211) with rules SF1 (labels above, sections "Condition" and "Limit"), SF2 (readable names, never raw values), SF3 (NOT switch with help text; segmented controls for results, operators, and "Stop the loop"), SF4 (the "Step" select of earlier steps, "Step <n> · <title>", a stored unknown value stays); the image table row for `5-step-panels.png` and its mockup; section 13 (SegmentedControl: empty value and option accessible name; the select-like image field); the "Last reviewed" line.
- [X] T027 Add the line for feature 211 to `specs/STATUS.md`, and an entry to `CHANGELOG.md`.
- [X] T028 Run `npx tsc --noEmit`, `npm run lint` (if present), the full Jest run, and the Playwright `chromium` project for `step-panel-fields`, `authoring-step-editor`, `sequences-loop-steps`, `commands.steps`, and `authoring-sequences-layout` (from `src/web-ui`, with `--trace off`). Fix all failures, also old ones.
- [X] T029 Take screenshots of the 5 panels at 1280 px (temporary spec), compare them with `docs/ui-guidelines/5-step-panels.png`, fix the differences, and delete the temporary spec. In the same spec, measure the time from the Edit click to the visible panel heading for "Edit if" (goal: less than 100 ms, plan Performance Goals) and report it.

## Dependencies & Execution Order

- Phase 1 → Phase 2 → stories. T007 blocks T008, T011, T013, and T015 (they use ConditionFields or its layout).
- US1 (T007–T010) before US2 (T011–T012) and US3 (T013–T014). US4 (T015–T019) needs T002–T006. US5 (T020–T022) needs only Phase 2.
- Phase 8 after all stories.

## Parallel Example

- T002, T003, T004 together (different files).
- After T007: T010, T012, T014 together (different test files).

## Implementation Strategy

MVP is US1 (the shared condition fields in "Edit if"). Then US2 and US3 (they reuse ConditionFields), US4, US5, and the polish phase. Commit once at the end of phase 2 of the pipeline.
