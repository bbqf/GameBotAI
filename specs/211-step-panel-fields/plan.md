# Implementation Plan: Move the fields of the step side panels to the shared UI

**Branch**: `211-step-panel-fields` | **Date**: 2026-11-29 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/211-step-panel-fields/spec.md`

## Summary

Give the fields of the step side panels (Edit if, Edit loop, Edit break, Edit step on the Sequences page) a label above
each field, readable option texts, the shared Toggle for on/off values, and the shared SegmentedControl for 2 to 4
values (proposal 5). The break panel reuses the shared condition fields. The step reference becomes a select of the
earlier steps, given through a React context. The shared image field gets a select-like trigger. No API change and no
change of the stored data.

## Technical Context

**Language/Version**: TypeScript 5.6, React 18.3  
**Primary Dependencies**: Vite 8; shared components in `src/web-ui/src/components/ui/` (`Toggle`, `SegmentedControl`, `Icon`, the `field`/`form-hint` classes); `components/steps` (feature 208: `stepTree.numberSteps`, `sequenceStepSummary`, `StepEditorPanel`); no new dependency  
**Storage**: N/A  
**Testing**: Jest 29 + Testing Library; Playwright 1.49 (project `chromium`, 1280 px)  
**Target Platform**: Current desktop browsers (the step editor is desktop only)  
**Project Type**: Web application (frontend only: `src/web-ui`)  
**Performance Goals**: The panel opens in less than 100 ms, as now. The step option list is computed once per render of the panel (a walk of the step tree; less than 1 ms for 200 steps).  
**Constraints**: Stored data and behavior stay (FR-020). Tokens only in CSS; hover rules only inside `@media (hover: hover)`. No backend change.  
**Scale/Scope**: 5 changed components (`ConditionFields`, `IfBlockHeader`, `LoopBlockHeader`, `BreakConditionFields`, `ImageSelectorDropdown`), 1 changed shared component (`SegmentedControl`: optional empty value and per-option accessible name), 1 new module (`components/sequences/conditionText.ts`), 1 new context (`ConditionStepsContext`), the step condition editor and wait fields of `SequencesPage.tsx`, `sequenceStepSummary.ts` (readable state names), CSS in `styles.css`, `components/steps/steps.css`, and `ImageSelectorDropdown.css`; about 12 changed test files and 1 new browser test file.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The step editor is desktop only (Authoring has the phone level "desktop only"). The shared image field is also used on desktop-only pages. No phone change.

| Gate | Status | Note |
|------|--------|------|
| I. Code quality | Pass | The break panel uses the shared condition fields; the duplicated code and the old CSS go away; ESLint `jsx-a11y`. |
| II. Testing | Pass | Changed tests (labels and control types only); new unit tests per contract; 1 new browser test file. |
| III. UX consistency | Pass | Proposal 5 approved by the user; rules F1, F5, F6. |
| IV. Performance | Pass | Goals above; no new call. |
| V. Living documentation | Pass | `docs/ui-guidelines.md` (step panel fields subsection, image table, section 13 for the SegmentedControl change, Last reviewed), the mockup files, `specs/STATUS.md` line 211, `CHANGELOG.md`. |
| VI. STE | Pass | New UI text: "Condition", "Image shows", "Result of a step", "Result of a command step", "Image that matched", "Parameter value", "Invert the condition (NOT)", the help texts of FR-004, FR-005, FR-013, FR-014, FR-017, "Select a step", "Step <n> · <title>", "Expected result", "Success", "Failed", "Skipped", "Ran", "Not found", "Timed out", "Found", "Operator", "Repeat count", "Limit", "Maximum repeats", "No maximum", "Continue at the maximum", "Stop the loop", "Always", "When a condition is true", "Minimum similarity", "Timeout (ms)", "Command step". |
| Version bump | Pass | Done in phase 2 before the push. |

## Project Structure

### Documentation (this feature)

```text
specs/211-step-panel-fields/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/step-panel-fields.md
└── tasks.md
docs/ui-guidelines/5-step-panels.png                   # mockup image (in the design commit)
docs/ui-guidelines/mockups/5-step-panels.html          # mockup source (in the design commit)
```

### Source Code

```text
src/web-ui/src/
├── components/ui/SegmentedControl.tsx                 # value may be '' (no option selected); option ariaLabel
├── components/sequences/conditionText.ts              # new: option texts, state names, operator signs, help texts
├── components/sequences/ConditionFields.tsx           # labels, Toggle, segmented controls, step select, allowedTypes, negateHelp
├── components/sequences/conditionSteps.ts             # new: ConditionStepsContext + stepOptionsBefore()
├── components/sequences/IfBlockHeader.tsx             # section heading "Condition", no badge
├── components/sequences/LoopBlockHeader.tsx           # Repeat count; Condition + Limit sections; Toggle
├── components/sequences/BreakConditionFields.tsx      # SegmentedControl "Stop the loop" + ConditionFields (3 types)
├── components/sequences/SimilarityInput.tsx           # placeholder "0.85"; id and aria-describedby props
├── components/images/ImageSelectorDropdown.tsx/.css   # select-like trigger
├── components/steps/sequenceStepSummary.ts            # readable state names in the row texts
├── components/steps/steps.css                         # remove the overrides that are not used
├── pages/SequencesPage.tsx                            # provider of ConditionStepsContext; command step and wait fields
└── styles.css                                         # remove loop-block-header__*, break-step-row__*, condition-field sizes
src/web-ui/tests/e2e/step-panel-fields.spec.ts         # new
```

**Structure Decision**: Frontend only. The shared condition fields stay in `components/sequences`. The text tables are
one pure module, so that the panel and the row summary use the same words.

## Phase 0: Research

See [research.md](research.md). All questions are resolved; no NEEDS CLARIFICATION is left.

## Phase 1: Design

- [data-model.md](data-model.md): the view types (`StepOption`, `ConditionTypeOption`) and the text tables.
- [contracts/step-panel-fields.md](contracts/step-panel-fields.md): the UI contract (labels, roles, accessible names,
  test ids) that the unit tests and the browser test check.
- [quickstart.md](quickstart.md): how to check the feature by hand and with the tests.

## Implementation notes

1. **SegmentedControl** (`components/ui/SegmentedControl.tsx`): add `ariaLabel?: string` to `SegmentedOption` (used as
   `aria-label` of the radio; the visible text stays `label`), and allow `value` to be a value that is not in the
   options (for example `''`): then no radio is checked, and the first radio gets `tabIndex=0`. Keep the arrow key
   behavior. Add an optional `testId` prop to `SegmentedControl` (on the radiogroup) and to `Toggle` (on the switch
   button), so that the test ids of the contract can stay. Add unit tests.
2. **conditionText.ts**: `CONDITION_TYPE_TEXT`, `COMMAND_OUTCOME_TEXT` (success → Success, failed → Failed, skipped →
   Skipped), `COMMAND_STEP_STATE_TEXT` (executed → Ran, skipped_detection_failed → Not found, completed_timeout → Timed
   out, image_detected → Found), `OPERATOR_SIGN` (= ≠ > <) and `OPERATOR_NAME` ("equals", "not equals", "greater than",
   "less than"), `NEGATE_HELP` per context (`if`, `while`, `repeatUntil`, `step`, `break` = none).
   `sequenceStepSummary.ts` imports the state names (lower case) for its row texts (spec clarification 2).
3. **conditionSteps.ts**: `ConditionStepsContext = React.createContext<StepOption[] | undefined>(undefined)` and
   `stepOptionsBefore(steps, editedId, numbers, titleOf)`: walk the tree in display order (`collectTreeIds` order),
   stop at the edited step, and skip nothing before it; each node gives `{ value: node.stepId, label: \`Step ${number} ·
   ${title}\` }`. A node with an empty stepId is skipped. `titleOf` is `summarizeSequenceStep(...).title` for a top step
   and `summarizeEntry(...).title` for a child.
4. **ConditionFields.tsx**: new props `allowedTypes?: ConditionType[]` (default all 5), `negateHelp?: string`,
   `idPrefix` for label `htmlFor` ids (derive from `testIdPrefix`), `steps?: StepOption[]` (priority over the context).
   Layout: `.step-fields` column with `.field` blocks (label above). The type select keeps the test id `<prefix>-type`.
   NOT: `Toggle` with `id` `<prefix>-negate` and `describedBy` of the help text; the test id `<prefix>-negate` moves to
   the switch button (the control type changes: update the tests). Step: `<select data-testid="<prefix>-stepRef">`
   (the control type changes from input to select; the test id stays). Expected result and Operator:
   `SegmentedControl` with `ariaLabel` "Expected result" / "Operator"; the old select test ids
   `<prefix>-expectedState` and `<prefix>-operator` go on the radiogroup wrapper. "Command step" keeps
   `<prefix>-commandStepOrder`. "Minimum similarity" uses `SimilarityInput` full width, no inline style.
5. **IfBlockHeader / LoopBlockHeader**: render a `<h3 className="step-fields__section">Condition</h3>` (muted, uppercase,
   13 px) instead of the badge; keep `data-testid="if-block-header"` / `"loop-block-header"` on the wrapper; remove the
   badge test ids `if-type-badge` and `loop-type-badge` and update their tests (the panel title names the type).
   LoopBlockHeader: count → field "Repeat count" (`loop-count-input`); while/repeat-until → ConditionFields
   (`negateHelp` per loop type), section "Limit", field "Maximum repeats" (`loop-max-iterations`, placeholder "No
   maximum"), Toggle "Continue at the maximum" (`loop-exit-on-max` on the switch) with its help text.
6. **BreakConditionFields**: SegmentedControl "Stop the loop" (`always` / `condition`) with test id
   `always-break-toggle` on the wrapper; with a condition, `ConditionFields` with `testIdPrefix="break"`,
   `allowedTypes={['imageVisible','commandOutcome','commandStepOutcome']}` and no negate help. Map the old break test
   ids to the new prefix ids in the tests (`break-condition-type` → `break-type`, `break-negate-toggle` →
   `break-negate`, `break-image-id` → `break-imageId`, `break-min-similarity` → `break-minSimilarity`, `break-step-ref`
   → `break-stepRef`, `break-expected-state` → `break-expectedState`, `break-command-step-order` →
   `break-commandStepOrder`). Keep `break-step-row` and `break-condition-editor` on the wrappers.
7. **SequencesPage.tsx**: wrap the `StepEditorPanel` content in `ConditionStepsContext.Provider` with
   `stepOptionsBefore(form.steps, editing.id, numbers, titleOf)`. In the command step condition editor
   (`renderActionStepFields` and the child action fields): labels of FR-017, the readable option texts, the Toggle,
   the help texts, the SegmentedControls, `SimilarityInput`-like full width field (keep its own parse rules), and the
   option text "Step <number> · <title>" for its top-level step selects (spec clarification 4); a child action step
   uses the `ConditionStepsContext` list (spec clarification 5). Wait fields: "Image",
   "Minimum similarity", "Timeout (ms)".
8. **ImageSelectorDropdown**: trigger as a select (40 px, left aligned, 24 px thumbnail, normal weight, muted
   placeholder "Select image…", `Icon name="expand"` or a CSS arrow on the right, `width: 100%`). Keep all test ids
   and behavior. Check the Commands form and the Images page by a screenshot.
9. **CSS**: new rules `.step-fields`, `.step-fields__section`, `.step-fields__two` in `components/steps/steps.css`;
   remove the overrides for `.sequence-step-condition-*`, `.loop-block-header*` in `steps.css` and the old rules in
   `styles.css` after a search (keep any rule that another file still uses).
10. **Docs**: `docs/ui-guidelines.md` subsection "Step panel fields" (rules SF1–SF4), the image table row for
    `5-step-panels.png`, section 13 (SegmentedControl: empty value and option accessible name), "Last reviewed";
    `specs/STATUS.md` line 211; `CHANGELOG.md`.

## Complexity Tracking

No violation of the constitution.
