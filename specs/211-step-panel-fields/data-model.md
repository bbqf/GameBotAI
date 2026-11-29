# Data Model: Move the fields of the step side panels to the shared UI

This feature changes no stored data. The types below are view types only.

## StepOption

| Field | Type | Rule |
|-------|------|------|
| value | string | The `stepId` of the step. Not empty. |
| label | string | `Step <row number> · <row title>`, for example `Step 2 · Wait for image: toast`. |

Made by `stepOptionsBefore(steps, editedId, numbers, titleOf)`: the steps before the edited step in display order. The
edited step and its children are not in the list.

## ConditionType

`'imageVisible' | 'commandOutcome' | 'commandStepOutcome' | 'matchedImage' | 'parameter'` (no change).

## Text tables (conditionText.ts)

| Table | Key → text |
|-------|------------|
| CONDITION_TYPE_TEXT | imageVisible → Image shows; commandOutcome → Result of a step; commandStepOutcome → Result of a command step; matchedImage → Image that matched; parameter → Parameter value |
| COMMAND_OUTCOME_TEXT | success → Success; failed → Failed; skipped → Skipped |
| COMMAND_STEP_STATE_TEXT | executed → Ran; skipped_detection_failed → Not found; completed_timeout → Timed out; image_detected → Found |
| OPERATOR_SIGN | equals → =; notEquals → ≠; greaterThan → >; lessThan → < |
| OPERATOR_NAME | equals → equals; notEquals → not equals; greaterThan → greater than; lessThan → less than |
| NEGATE_HELP | if → The block runs when the condition is false.; while → The loop runs while the condition is false.; repeatUntil → The loop stops when the condition is false.; step → The step runs when the condition is false. |

The row summaries use the state texts in lower case (spec clarification 2).

## Break mode

`'always' | 'condition'`: `always` when the break condition is absent. A change to `condition` creates
`{ type: 'imageVisible', imageId: '', minSimilarity: null }`. A change to `always` removes the condition.
