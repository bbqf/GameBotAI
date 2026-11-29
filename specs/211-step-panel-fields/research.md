# Research: Move the fields of the step side panels to the shared UI

## R1. Where the panel fields come from

- Decision: Change the components in place: `ConditionFields` (If, while, repeat-until), `LoopBlockHeader`,
  `IfBlockHeader`, `BreakConditionFields`, and the step condition editor and wait fields in `SequencesPage.tsx`
  (`renderActionStepFields`, lines about 1320–1760). `SequencesPage.renderEditFields` renders them inside
  `StepEditorPanel`.
- Rationale: The panel and its draft rules (feature 208) stay. Only the fields change.
- Alternatives considered: A new set of panel components. Rejected: more change, the same result.

## R2. The empty expected state and the operator signs in a SegmentedControl

- Decision: Extend the shared `SegmentedControl`: an option can have `ariaLabel`, and a `value` that no option has
  means that no option is selected.
- Rationale: A command step result can be stored with an empty state, and the current validation reports it (FR-007).
  The signs "=", "≠", ">", "<" need accessible names.
- Alternatives considered: A select for these values. Rejected: rule F6 asks for a segmented control for 2 to 4 values.

## R3. The step list of the "Step" select

- Decision: A pure function `stepOptionsBefore(steps, editedId, numbers, titleOf)` walks the tree in display order
  and stops at the edited step. The sequence editor gives the result through `ConditionStepsContext`, as it gives
  the parameters through `ConditionParametersContext`.
- Rationale: The panel of a child step does not know the full tree. A context needs no prop at each level.
  The display order is the run order, so a step before the edited step ran before it (spec clarification 1).
- Alternatives considered: A prop through `IfBlockHeader`, `LoopBlockHeader`, and `BreakConditionFields`. Rejected:
  three more props for one value.

## R4. A stored step reference that is not in the list

- Decision: Add one extra option with the raw value, after the list, as the parameter select does now.
- Rationale: No data loss (FR-011). The operator sees the value and can change it.

## R5. The test ids

- Decision: Keep each test id where the control type stays. Where the control type changes (checkbox → switch, input
  → select, select → segmented control), keep the id on the new control or its wrapper and update the tests. The
  break panel uses the ids of `ConditionFields` with the prefix `break` (plan note 6).
- Rationale: FR-020 and the description ask to rename a test id only when the control type changes.

## R6. The image field trigger

- Decision: Change the CSS and the markup of the trigger of `ImageSelectorDropdown` only: 40 px, left aligned,
  24 px thumbnail, normal weight, muted placeholder, arrow on the right. The list, the search, the clear button, the
  stale warning, and the error stay.
- Rationale: One shared field for all pages (FR-019). Its users: the Sequences step fields, the break and condition
  fields, the Commands form step panel, and the wait step.

## R7. Readable state names in the rows

- Decision: `sequenceStepSummary.describeCondition` uses the lower-case state names of `conditionText.ts` (spec
  clarification 2). The row titles otherwise stay.
- Rationale: The row and the panel use the same words.

## R8. Tests to update

- Unit: `components/sequences/__tests__/` (`ParameterConditionFields`, `CommandStepOutcomeFields`, `IfBlock`,
  `LoopBlock`, and the break tests), `components/images/__tests__/ImageSelectorDropdown*`,
  `components/ui/__tests__/SegmentedControl*`, `components/steps/__tests__/sequenceStepSummary*`, and the
  `pages/__tests__/SequencesPage.*` specs that use the old labels ("Condition Type", "Image Id", "Min Similarity",
  "Step Ref", "Expected State", "Wait image ID", "Wait confidence (0-1)", "Wait timeout (ms)").
- Browser: `authoring-step-editor.spec.ts` (the label "Wait timeout (ms)" becomes "Timeout (ms)"),
  `sequences-loop-steps.spec.ts`, `commands.steps.spec.ts`, and any spec that finds the old texts (search for them).
