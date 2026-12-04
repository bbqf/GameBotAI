# Data Model: Keep the step log of a sequence run that is cancelled at its time limit

No stored data changes. No new field in `ExecutionLogEntry`, `ExecutionDetailItem`, or `ExecutionStepOutcome`. The
changes are in memory only.

## SequenceExecutionResult (Domain, in memory)

New private state and members:

| Member | Kind | Purpose |
|---|---|---|
| `_openLoops` | private list of (`StepKey`, `PassesStarted`) | Loops that started and did not add their loop record yet. |
| `OpenLoop(string stepKey)` | internal method | Adds an open loop record with `PassesStarted` = 0. |
| `NoteLoopPassStarted(string stepKey)` | internal method | Adds 1 to `PassesStarted` of the last open record with the key. |
| `IsLoopOpen(string stepKey)` | internal method | True when an open record with the key exists. |
| `CloseLoopOnEarlyEnd(string stepKey)` | internal method | Adds a loop step with status `Failed`, one `LoopIterResult` for each pass that started, and the early-end message. Removes the open record. |
| `DiscardOpenLoop(string stepKey)` | internal method | Removes the open record with no loop step (unknown loop configuration). |
| `AddLoopStep(...)` | public method (changed) | Also removes the last open record with the same key. |

Rules:

- A run that ends normally has no open loop at the end. Its `Steps` list is the same as before.
- The early-end message: `Loop '<stepKey>' stopped during pass <N> because the run ended early.` When N is 0:
  `Loop '<stepKey>' stopped before its first pass because the run ended early.`
- The `LoopIterResult` items of a closed loop have `IterationIndex` 1..N. `StepCount` and `BreakTriggered` are 0 and
  false, because the count of body steps for each pass is not known for the pass in progress. The body steps have their
  own records.

## SequenceRunner.ExecuteAsync (Domain)

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `resultObserver` | `Action<SequenceExecutionResult>?` | `null` | Gets the result object once, right after the run creates it. |

## OpenSequenceEntry (Service, private)

| Member | Type | Purpose |
|---|---|---|
| `PartialResult` | `SequenceExecutionResult?` | The result object of the run. Set by the observer. Read by `FinalizeAbandonedAsync`. |

## Execution log entry of a run that ended early (stored, unchanged schema)

| Field | Value |
|---|---|
| `FinalStatus` | Same as today (`failure`, or `success` for an end at the time limit by choice). |
| `Summary` | Same as today, for example "Sequence '<name>' exceeded its time limit of <N> ms and was cancelled before it finished." |
| `CancellationReason`, `TimeLimitMs` | Same as today. |
| `Details` | The header `sequence` item (same as today), then one `step` item for each step record of the partial result, then one `step` item for each condition trace. Same attributes as a normal run. |
| `StepOutcomes` | Derived from the `step` items by `LogSequenceFinalizeAsync`, as for a normal run. |
