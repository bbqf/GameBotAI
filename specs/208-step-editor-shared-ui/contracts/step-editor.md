# Contract: Step editor (feature 208)

Desktop, 1280 px. The browser tests and the unit tests check these points.

| ID | Check |
|----|-------|
| E-01 | Each step row (`.step-row`) is 56 px (±1) and holds a handle, a number, a type icon box (28 px), a title, and the buttons "Edit <title>", "Duplicate <title>", "More actions for <title>". No other button in the row. |
| E-02 | Numbers: top steps "1", "2", …; children "2.1", "2.2"; else children continue after the then children. |
| E-03 | A loop block (`[data-testid="loop-block"]`) has a 4 px left border in the loop color; its child rows start 28 px (±1) to the right of the block row. An if block has the if color. |
| E-04 | The last row of a loop block holds "Add step to loop" and the buttons "Add step", "Add break", "Add if". |
| E-05 | "Edit <title>" opens the side panel (`.ui-side-panel`, `role="dialog"`) of 480 px (±1) at the right edge with a heading "Edit step" (or loop / if / break), Cancel, and Apply (last). The row has the class `step-row--selected`. The row's title is visible (not under the panel). |
| E-06 | Apply after a change: the panel closes and the row detail shows the new summary. Cancel after a change: the row does not change. |
| E-07 | Edit on another row with a changed draft: the dialog "Drop the changes to this step?" shows. |
| E-08 | "⋮" of the first step: "Move up" is off; "Move down" moves it to place 2. |
| E-09 | "Duplicate <title>": one more row with the same title after the step. |
| E-10 | "⋮" → Delete: the dialog "Delete <title>?" shows; Delete removes the row. |
| E-11 | If row "⋮" has "Add else" or "Remove else". |
| E-12 | Command form: rows as E-01 and E-02; Edit opens the step panel in the side panel; a choice in "Action type" opens the panel for a new step. |
| E-13 | While a draft differs, the page message area shows "The open step has changes that are not applied.". |
| E-14 | At 1024 x 768 with the panel open: the edited row's handle, number, type icon, and the start of the title are visible (left of the panel); the page has no sideways scroll. |
