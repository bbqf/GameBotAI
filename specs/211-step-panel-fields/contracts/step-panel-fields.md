# UI Contract: Step panel fields

The unit tests and `tests/e2e/step-panel-fields.spec.ts` check these items. "Label" means a visible `<label>` above the
control, linked to it (`getByLabel` finds the control), or the visible heading of a radiogroup with the same
accessible name.

## C1. Condition fields (Edit if, Edit loop while/repeat-until, Edit break, Edit step)

| Item | Control | Accessible name | Test id |
|------|---------|-----------------|---------|
| Section heading | heading | "Condition" | — |
| Condition type | select | "Condition" | `<prefix>-type` |
| NOT | switch | "Invert the condition (NOT)" | `<prefix>-negate` |
| Image | image field trigger | "Image" | `<prefix>-imageId` |
| Minimum similarity | text input | "Minimum similarity" (placeholder "0.85") | `<prefix>-minSimilarity` |
| Step | select | "Step" | `<prefix>-stepRef` |
| Command step | number input | "Command step" | `<prefix>-commandStepOrder` |
| Expected result | radiogroup | "Expected result" | `<prefix>-expectedState` |
| Parameter | select | "Parameter" | `<prefix>-parameterName` |
| Operator | radiogroup, radios "equals", "not equals", "greater than", "less than" | "Operator" | `<prefix>-operator` |
| Value | text input | "Value" | `<prefix>-value` |

Prefixes: `if-condition` (If), `loop-condition` (loops), `break` (break). The command step panel of the Sequences page
keeps its current ids (`step-condition-type-<id>` and the others) and gets the same labels.

- C1.1 The type options have the texts of CONDITION_TYPE_TEXT; no option text equals its value.
- C1.2 The break panel lists only "Image shows", "Result of a step", "Result of a command step".
- C1.3 The command step panel lists "None" first.
- C1.4 The step select: first option "Select a step" (value ""); then the StepOption list; then the stored unknown
  value, if any.
- C1.5 An empty expected state: no radio is checked.

## C2. Loop panel

| Item | Control | Accessible name | Test id |
|------|---------|-----------------|---------|
| Repeat count (count) | number input | "Repeat count" | `loop-count-input` |
| Section heading (while/repeat-until) | heading | "Limit" | — |
| Maximum repeats | number input | "Maximum repeats" (placeholder "No maximum") | `loop-max-iterations` |
| Continue at the maximum | switch | "Continue at the maximum" | `loop-exit-on-max` |

No text "×", "Max:", "∞", or "Give up at Max" shows.

## C3. Break panel

| Item | Control | Accessible name | Test id |
|------|---------|-----------------|---------|
| Stop the loop | radiogroup, radios "Always", "When a condition is true" | "Stop the loop" | `always-break-toggle` |
| Condition fields | C1 with prefix `break` | — | wrapper `break-condition-editor` |

No "Break" badge shows.

## C4. Wait step fields

Labels: "Image", "Minimum similarity", "Timeout (ms)", "Wait until".

## C5. Image field trigger

- Height 40 px (±1), the text left aligned, the thumbnail 24 px, normal font weight, an arrow on the right.
- No image: the text "Select image…" in the muted color.

## C6. Layout (desktop 1280 px, the panel open)

- Each labeled control is under its label (label bottom ≤ control top).
- "Minimum similarity" is at least 400 px wide.
- "Step" and "Command step" are side by side.
