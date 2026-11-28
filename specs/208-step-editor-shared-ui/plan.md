# Implementation Plan: The new step editor for Sequences and the command form

**Branch**: `208-step-editor-shared-ui` | **Date**: 2026-11-28 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/208-step-editor-shared-ui/spec.md`

## Summary

Replace the inline step editors with summary rows (`StepRow`, 56 px) and blocks (`StepBlock`) and move the fields of
one step into the shared `SidePanel` with a draft and Apply/Cancel. One tree helper module gives numbering, find,
replace, move, duplicate, and delete by id for the sequence step tree. The command form uses the same rows and opens
its existing step panels in the side panel. The step data and the payloads do not change.

## Technical Context

**Language/Version**: TypeScript 5.6, React 18.3  
**Primary Dependencies**: Vite 8; `@dnd-kit/core` and `@dnd-kit/sortable` (no change); shared components in `src/web-ui/src/components/ui/` (`SidePanel`, `IconButton`, `RowActionMenu`, `ConfirmDialog`, `Button`); no new dependency  
**Storage**: N/A  
**Testing**: Jest 29 + Testing Library (all `SequencesPage*` tests, `SequencesPageWaitFor*`, `CommandsAndSequencesPrimitiveAuthoring.spec.tsx`, `CommandsPage*`, `CommandForm.*`, `LoopBlock.test.tsx`, `IfBlock.test.tsx`, `BreakStepRow` tests, `SortableSequenceStepList.test.tsx`); Playwright 1.49 (project `chromium`, 1280 px)  
**Target Platform**: Current desktop browsers (Authoring is desktop-only on the phone)  
**Project Type**: Web application (frontend only: `src/web-ui`)  
**Performance Goals**: A sequence of 60 steps renders its rows in less than 200 ms; Edit opens the panel in less than 100 ms; drag stays smooth (no change of the dnd-kit setup).  
**Constraints**: The step data and the save payloads do not change (FR-027). Tokens only in CSS; hover rules only inside `@media (hover: hover)`. No backend change.  
**Scale/Scope**: 2 new shared components (`StepRow`, `StepBlock`), 1 tree helper module, 1 summary module, 1 draft panel component, changed `SortableSequenceStepList`, `LoopBlock`, `IfBlock`, `BreakStepRow`, `SequencesPage`, `CommandForm`; about 25 changed test files; 1 new browser test file.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: Authoring keeps the phone support level `desktop-only`. The phone does not render these editors.

| Gate | Status | Note |
|------|--------|------|
| I. Code quality | Pass | Shared row and block components; one tree helper instead of index logic in each block; no inline color styles; no `window.confirm`. |
| II. Testing | Pass | New unit tests for the row, the tree helper, the summaries, the panel; changed editor tests with shared helpers; one new browser test file. |
| III. UX consistency | Pass | Rules E1–E6 and D2. Phone level stated. |
| IV. Performance | Pass | Goals above; summary rows are lighter than the inline editors. |
| V. Living documentation | Pass | `docs/ui-guidelines.md` sections 10 and 13 and "Last reviewed"; `specs/STATUS.md` line 208. |
| VI. STE | Pass | New UI text: "Edit step", "Edit loop", "Edit if", "Edit break", "Apply", "Add step to loop", "Move up", "Move down", "Drop the changes to this step?", "Drop changes", "Delete <title>?", the summaries, "The open step has changes that are not applied.". |
| Version bump | Pass | Done in phase 2 before the push. |

## Project Structure

### Documentation (this feature)

```text
specs/208-step-editor-shared-ui/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/step-editor.md
└── tasks.md
```

### Source Code

```text
docs/ui-guidelines.md                                   # sections 10, 13, Last reviewed

src/web-ui/src/
├── theme/tokens.ts, theme/global.css                   # block colors: loop, loopSoft, if, ifSoft
├── components/ui/icons.ts                              # loop, branch, tap, timer, image
├── components/steps/StepRow.tsx                        # new
├── components/steps/StepBlock.tsx                      # new: border, children, add row
├── components/steps/StepEditorPanel.tsx                # new: SidePanel + draft + Cancel/Apply
├── components/steps/stepTree.ts                        # new: number, find, replace, move, duplicate, remove
├── components/steps/sequenceStepSummary.ts             # new: title and detail per kind, condition summary
├── components/steps/steps.css                          # new (imported by StepRow)
├── components/steps/__tests__/*.test.ts(x)             # new
├── components/SortableSequenceStepList.tsx             # renders StepRow / blocks
├── components/SortableStepItem.tsx                     # passes the drag listeners to the handle
├── components/sequences/LoopBlock.tsx, IfBlock.tsx     # StepBlock, child StepRows, add rows; no inline editors
├── components/sequences/BreakStepRow.tsx               # the break condition fields only (panel content)
├── components/commands/CommandForm.tsx                 # StepRow list; step panels in SidePanel
├── pages/SequencesPage.tsx                             # rows, draft panel, row actions
└── test helpers: src/test-utils/stepEditor.ts          # openStepEditor, applyStepEditor, cancelStepEditor
src/web-ui/tests/e2e/
└── authoring-step-editor.spec.ts                       # new (chromium)
```

## Design

### Tokens and icons

- `tokens.ts` and `global.css`: `--gb-color-block-loop: #7c3aed`, `--gb-color-block-loop-soft: #efe7ff`,
  `--gb-color-block-loop-bg: #faf7ff`, `--gb-color-block-if: #0891b2`, `--gb-color-block-if-soft: #dff4f9`,
  `--gb-color-block-if-bg: #f3fbfd` (values of the mockup).
- `icons.ts`: `loop`, `branch` (mockup `ifs`), `tap`, `timer`, `image` (mockup `img`). Copy each full `d` value from
  `docs/ui-guidelines/mockups/2-form-detail-editor-logs.html` (the `tap` symbol is long; copy all of it).

### `StepRow`

```ts
type StepKind = 'action' | 'loop' | 'if' | 'break';
type StepRowProps = {
  id: string; number: string; kind: StepKind; icon: IconName; title: string; detail?: string;
  selected?: boolean; disabled?: boolean;
  dragHandle?: React.ReactNode;           // the handle element with the dnd-kit listeners
  onEdit: () => void; onDuplicate: () => void;
  menu: RowAction[];                      // Move up, Move down, (Add else / Remove else), Delete
  testId?: string;
};
```

- Layout (flex, height 56 px, gap 8 px, padding 0 4 px, bottom border): handle (28 px, the `dragHandle` node from
  `SortableStepItem`; `drag` icon, muted), number (24 px, right, 12 px muted, tabular), type box (28 x 28, radius 6, soft
  background of the kind, icon 18 px in the kind color), text (flex 1, min-width 0: `<b>` title 14 px 600 and `<span>`
  detail 12 px muted, each one line with ellipsis, `title` attribute with the full text), actions: `IconButton edit`
  ("Edit <title>"), `IconButton duplicate` ("Duplicate <title>"), `RowActionMenu` ("More actions for <title>").
- `selected`: class `step-row--selected` (primary-soft background, inset 3 px primary line on the left).
- Menu builder helper `stepMenu({ canUp, canDown, onUp, onDown, onDelete, extra })` → `[Move up, Move down, ...extra, Delete(danger)]`.

### `StepBlock`

- Props: `kind: 'loop' | 'if'`, `header: React.ReactNode` (the block `StepRow`), `children`, `testId`.
- Class `step-block step-block--loop|if`: border-left 4 px kind color, background kind bg. Child lists:
  `step-block__children` with padding-left 28 px. Add row: `step-block__add` (min-height 40 px, flex, gap 8 px, label
  "Add step to loop" 12 px muted, then small secondary `Button`s with icon `add`).
- The if block: `step-block__label` "Then" / "Else" (12 px 600 muted) before each branch list.

### Tree helper (`stepTree.ts`)

Sequence steps are a top list of `SequenceStep` (with `loopEntry` / `ifEntry`) whose blocks hold `StepEntry` children
(loop `body`; if `body` and `elseBody`; an if inside a loop has its own branches). All ids are unique (`makeId`).

- `numberSteps(steps)` → `Map<id, string>` per FR-002.
- `findStep(steps, id)` → `{ entry, scope: { ownerId: string | 'root'; branch: 'root' | 'body' | 'then' | 'else'; index; length } }`.
- `replaceStep(steps, id, next)`, `removeStep(steps, id)`, `moveStep(steps, id, delta: -1 | 1)`,
  `duplicateStep(steps, id, makeId)` (deep copy with new `id` for the step and each child; `stepId` keeps the same
  text with the suffix `-copy` only when the original code requires a unique `stepId` — check `toLinearPayloadSteps`
  and the validation: if `stepId` must be unique, give the copy a new generated `stepId` with the same generator the
  page uses (`nextGeneratedStepId` at the top level, `body-step-<n>` style in blocks), and record the decision).
- Pure functions with unit tests. `SequencesPage` uses them through one `applyTree(fn)` that calls `setForm` and
  `setDirty(true)`.

### Summaries (`sequenceStepSummary.ts`)

- `summarizeCondition(cond)` → "No condition" | "If image <id> is visible" | "If image <id> is not visible" |
  "If step <ref> is <state>" | "If command step <n> is <state>" | "If matched image <…>" | "If <name> <operator> <value>"
  (negation: "is not" / "If not …" as fits the type). Use the existing condition shapes (`conditionFieldsFrom`,
  `SequenceStepCondition`).
- `summarizeSequenceStep(step, commandLookup)` and `summarizeEntry(entry, commandLookup)` → `{ kind, icon, title, detail }`
  per the description and the icon table of the spec clarifications. Use `getDisplayCommandLabel` for command titles
  and `summarizePrimitiveAction` for inline actions.

### Draft panel (`StepEditorPanel.tsx`)

- Props: `open`, `title`, `draftChanged: boolean`, `onApply`, `onCancel`, `children` (the fields bound to the draft).
- Renders `SidePanel` (480 px) with the children and a footer row (`ui-side-panel__footer` or a `FooterBar` inside the
  panel) with Cancel (secondary) and Apply (primary, last). Escape and the close icon call `onCancel`.
- `SequencesPage` state: `editing: { id: string; draft: SequenceStep | StepEntry; original: … } | null`.
  `draftChanged` = deep compare (JSON) of `draft` and `original`.
  - Open: `findStep` → set `editing` with a deep copy. If `editing` exists and `draftChanged`, show the
    `ConfirmDialog` "Drop the changes to this step?" / "The changes in the panel are not applied." / "Drop changes"
    (danger) first.
  - Apply: for an action / break step → `replaceStep(id, draft)`; for a loop / if → `replaceStep(id, { ...current,
    ...headerFieldsOf(draft) })` with the current children (FR-014). Then close and set dirty.
  - Message area hint when `draftChanged` (FR-017). Opening the step panel closes the step-through panel and the
    reverse (FR-018).
- The fields:
  - Refactor `renderStepConditionEditor(step, index)` to `renderActionStepFields(step, update)` where
    `update: (fn: (s: SequenceStep) => SequenceStep) => void`. Replace each inner `setForm(prev => … candidate.id ===
    step.id …)` and `setDirty(true)` with `update((s) => ({ ...s, … }))`. In the panel, `update` changes the draft.
  - Loop: `LoopBlockHeader` with the draft values. If: `IfBlockHeader`. Break: the condition fields of
    `BreakStepRow` (rename or split into `BreakConditionFields` with the same inputs and test ids; no remove button).
    Child action step: the command select (`data-testid` kept: `loop-body-command-select` /
    `if-<branch>-command-select`) or `PrimitiveActionFields`.
  - `disabled` = `submitting || loading`.
- The form modifier while the panel is open: `ui-form--with-panel` on the `ui-form` wrapper: at widths of 1100 px or
  more: `margin-left: 0; margin-right: 504px; max-width: min(880px, calc(100% - 504px));` below 1100 px: no margin
  change (the panel covers the right part; the rows keep handle, number, icon, and title visible because the panel
  is 480 px and the form starts at the left).

### Blocks and lists in the page

- `SortableSequenceStepList` renders for each top step: an action → `StepRow` inside `SortableStepItem`; a loop / if →
  `StepBlock` with its header `StepRow` (inside `SortableStepItem` for the drag) and the children from
  `LoopBlock` / `IfBlock`.
- `LoopBlock` and `IfBlock` become render components for the children: `SortableContext` per scope (as now), a
  `StepRow` for each child (the drag handle from `SortableStepItem`), the empty texts, and the add rows with the
  current add handlers. They get callbacks `onEditChild(id)`, `onDuplicateChild(id)`, `onMoveChild(id, delta)`,
  `onDeleteChild(id)`, the number map, and the selected id. The inline header fields and the remove buttons go away
  from the blocks (the fields go to the panel; remove is in the menu).
- `SortableStepItem` already puts the drag listeners only on its handle `span` (with the text glyph "⠿" and inline
  styles). Change it: the handle shows `<Icon name="drag" />` with the class `step-row__handle` (no inline style,
  no glyph), keeps `aria-label="Drag to reorder"` and the listeners, and is passed to the row: `children` becomes a
  render function `(handle: React.ReactNode) => React.ReactNode` (or a `handlePlacement` prop), so `StepRow` puts the
  handle in its first column. Keep the `scopeId` data, the transform, and the opacity while dragging. Update the
  tests of `SortableStepItem` if they look for the glyph.
- Delete dialog: one `ConfirmDialog` in the page for step deletes and "Remove else".

### Command form

- `toStepItems` stays for the title and the detail. Add `iconForCommandStep(type)`: `PrimitiveTap` → `tap`,
  `WaitForImage` → `image`, others → `runNext`; the command step (`Command`) → `play`.
- The list: `SortableSequenceStepList` (or a small flat variant) with `StepRow` (kind `action`), numbers "1"…"n",
  Edit (`handleEditStep`), Duplicate (copy with a new id after the step), menu (Move up, Move down, Delete with the
  dialog).
- The step panels: render the current `{pendingActionType === … && <XxxPanel … />}` block inside
  `<SidePanel open={pendingActionType !== ''} title={editingStepId ? 'Edit step' : 'New step'} onClose={handlePanelCancel}>`.
  The panels keep their own confirm and cancel buttons (no extra Apply footer). The "Action type" select stays above
  the list; a choice opens the panel.
- Feature 169 effect stays (it sets `editingStepId` and `pendingActionType`, so the panel opens).
- The form modifier also applies while this panel is open: `CommandForm` adds the class `command-form--panel-open`
  to its root `<form>` while a step panel is open, and `ui.css` gives `.ui-form:has(.command-form--panel-open)` the
  same rules as `.ui-form--with-panel` (one selector list for both).

### CSS removal

- Remove the inline `style` props of `LoopBlock` and `IfBlock`; remove CSS of `reorderable-list__controls`,
  `reorderable-list__details`, `loop-block__header-row`, `loop-block__body-step-controls`, `loop-block__add-buttons`,
  `if-block__add-else`, and other old classes that no code uses after the change (search first; the Triggers page
  still uses `ReorderableList` and its classes).

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| A large change of the Sequences editor and its tests in one PR | The rows, the panel, and the blocks depend on each other; a half change would show two editor designs at the same time | Smaller PRs (rows first, panel later) would ship a step list with no way to edit the fields |
