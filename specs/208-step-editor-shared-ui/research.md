# Research: The new step editor for Sequences and the command form

## R1. Draft and Apply instead of live edit

- **Decision**: The panel edits a deep copy; Apply writes it into the form.
- **Rationale**: Rule D2 asks for Cancel and Apply. A live edit could not be cancelled, and a half-typed value would show in the row summary.
- **Alternatives**: Live edit with an undo snapshot. Rejected: more state, the same result.

## R2. Tree helper by id

- **Decision**: Pure functions (`stepTree.ts`) that find, replace, move, duplicate, and remove a step by id in the whole tree.
- **Rationale**: All step ids are unique (`makeId`). Now each block has its own index logic; one helper removes the copies and makes the panel independent of the place of the step.

## R3. Refactor of the action step editor

- **Decision**: `renderStepConditionEditor(step, index)` becomes `renderActionStepFields(step, update)`; each inner write goes through `update`.
- **Rationale**: The same fields must write to the draft in the panel. The function holds many features (078, 122, 167, 170, 175, 189, 193); a change of the write path only keeps their logic.

## R4. Block Apply keeps the children

- **Decision**: Apply on a loop or an if merges only its own fields into the current entry.
- **Rationale**: The children can change through their own rows while the block panel is open (for example a drag); the draft copy of the children is old.

## R5. Drag handle

- **Decision**: `SortableStepItem` keeps the listeners on the handle and passes the handle node to `StepRow`.
- **Rationale**: The dnd-kit setup and its tests stay; the row buttons get normal clicks; the glyph "⠿" goes away (rule B3).

## R6. Duplicate and `stepId`

- **Decision**: The copy gets new `id` values; for `stepId`, the implementer checks if the payload or the validation needs unique values and, if so, uses the page generators. The decision goes into the implementation notes.
- **Rationale**: `stepId` is part of the payload (and of conditions that refer to a step, for example `outcomeStepRef`). A copy must not make a condition refer to two steps.
