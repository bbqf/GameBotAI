# Quickstart: Step panel fields

1. `npm --prefix C:\src\GameBot\src\web-ui run dev`, open Authoring > Sequences, and open a sequence with an If block,
   a count loop, a while loop with a break, and a command step.
2. Open "Edit if". Check: the heading "Condition", the readable option texts, the NOT switch with its help, the image
   field like a select, the full-width "Minimum similarity". Select "Result of a step": the "Step" list shows
   "Step <n> · <title>" for the earlier steps. Select "Failed" and Apply: the row title changes.
3. Open "Edit loop" for the count loop: "Repeat count". For the while loop: "Condition", "Limit", "Maximum repeats",
   "Continue at the maximum".
4. Open the break panel: "Stop the loop" with Always / When a condition is true.
5. Open "Edit step" for a command step and a wait step: the sentence-case labels.
6. Tests: `npm --prefix C:\src\GameBot\src\web-ui test -- sequences steps images SegmentedControl SequencesPage` and
   `npx playwright test tests/e2e/step-panel-fields.spec.ts tests/e2e/authoring-step-editor.spec.ts --project=chromium --trace off`
   (run from `src/web-ui`).
