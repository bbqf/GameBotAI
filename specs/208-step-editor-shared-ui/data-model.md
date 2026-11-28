# Data Model: The new step editor for Sequences and the command form

No backend data changes. `SequenceStep`, `StepEntry` (`types/stepEntry.ts`), the command `StepEntry`, and the payloads do not change.

## UI types (new)

| Name | Fields | Note |
|------|--------|------|
| StepKind | `'action' \| 'loop' \| 'if' \| 'break'` | Row color and icon box. |
| StepSummary | `kind`, `icon: IconName`, `title`, `detail?` | From `sequenceStepSummary.ts` or `toStepItems`. |
| StepScope | `ownerId: string \| 'root'`, `branch: 'root' \| 'body' \| 'then' \| 'else'`, `index`, `length` | From `findStep`. Move up is off at `index 0`, Move down at `length - 1`. |
| StepEditState | `id`, `draft`, `original` | The open panel. `draftChanged` = JSON of `draft` differs from JSON of `original`. |

## Numbering

| Place | Number |
|-------|--------|
| Top step n | "n" |
| Child k of a loop with number p | "p.k" |
| Then child k of an if with number p | "p.k" |
| Else child k of an if with number p and t then-steps | "p.(t + k)" |
| Nested if inside a loop child p.k | "p.k.j" by the same rules |

## Icons

| Step | Icon |
|------|------|
| Sequence command step | `play` |
| Tap (inline or command `PrimitiveTap`) | `tap` |
| Wait for image / wait until gone | `image` |
| Wait for still | `timer` |
| Reschedule | `reload` |
| Quiz lookup / learn | `search` |
| Other inline actions and other command step types | `runNext` |
| Loop | `loop` |
| If | `branch` |
| Break | `stop` |

## Colors (tokens)

| Token | Value |
|-------|-------|
| `--gb-color-block-loop` | `#7c3aed` |
| `--gb-color-block-loop-soft` | `#efe7ff` |
| `--gb-color-block-loop-bg` | `#faf7ff` |
| `--gb-color-block-if` | `#0891b2` |
| `--gb-color-block-if-soft` | `#dff4f9` |
| `--gb-color-block-if-bg` | `#f3fbfd` |
