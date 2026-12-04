# Research: Keep the step log of a sequence run that is cancelled at its time limit

## R-000: Root cause

- **Result**: `SequenceExecutionService.ExecuteCoreAsync` builds all step detail items from the
  `SequenceExecutionResult` that `SequenceRunner.ExecuteAsync` returns. When the run token is cancelled (time limit,
  stop) or a step throws, `ExecuteAsync` throws, and the result object is lost. `ExecuteAsync` (outer) catches the
  exception and calls `FinalizeAbandonedAsync`. That method writes one `sequence` detail item with the summary and no
  `step` items.
- **Effect on the own subtree**: `LogSequenceFinalizeAsync` derives the step outcomes from the `step` items. With no
  step items, the entry has no step outcomes. The command entries of the run have `RootExecutionId` = the queue
  segment id (or the run id for an ad-hoc run), so `GetSubtreeAsync(runId)` of a queue run does not find them. The
  subtree has the root node only.
- **Effect on the queue segment subtree**: `BuildTreeNode` shows the direct children of an entry with no step outcomes
  as raw entries. The command entries keep their own summary "Command '<name>' failure with N tracked step outcomes".
- **Decision**: keep the run result when the run ends early, and build the step items from it with the same code as
  the normal finalize.

## R-001: How the service gets the partial result

- **Decision**: a new optional parameter `Action<SequenceExecutionResult>? resultObserver` on
  `SequenceRunner.ExecuteAsync`. The runner calls it once, right after it creates the result. The service keeps the
  reference in `OpenSequenceEntry.PartialResult`.
- **Rationale**: it works for each kind of early end (cancel and other exceptions), it does not change the type of an
  exception that callers catch, and current callers compile with no change.
- **Alternatives considered**:
  - A new exception type `SequenceRunCancelledException : OperationCanceledException` with the partial result.
    Rejected: it covers cancels only (FR-006 also covers exceptions), and a wrap of other exceptions changes the
    exception type that callers and tests see.
  - An ambient (AsyncLocal) holder. Rejected: hidden state, and a nested sequence run would need its own slot.
  - Catch the exception in the runner and return a result with the status `Cancelled`. Rejected: the queue engine and
    the time-limit logic depend on the exception to stop the run.

## R-002: A Loop step that is in progress

- **Result**: the runner adds a loop record (`AddLoopStep`) only when the loop ends. Body steps go into the result
  during each pass. So a cancel during a loop keeps the body steps but loses the loop record.
- **Decision**: the result keeps a list of open loops with the count of passes that started.
  `ExecuteLoopStepAsync` opens the record and, when an exception leaves the loop with an open record, adds a `Failed`
  loop record with one iteration entry for each pass that started and the message
  "Loop '<stepKey>' stopped during pass <N> because the run ended early.". Then it rethrows.
- **Rationale**: the issue asks to see which loop repeated and how often. One wrapper covers the count, while, and
  repeat-until loops. Nested loops close from the inner one to the outer one, which is the order of a normal run.
- **Alternatives considered**: close open loops in the service after the exception. Rejected: the service does not
  know the order of nested loops, and the iteration lists are local to the loop methods.

## R-003: Shared step-detail builder

- **Decision**: move the step part of the normal finalize (step loop and condition traces) into
  `BuildStepDetailItemsAsync`. Both finalize paths call it. The header item and the self-reschedule note stay in the
  normal path. The abandoned path keeps its current header item with the cancel summary.
- **Rationale**: one builder gives the same form for both paths (FR-001, FR-003) and keeps the normal output the same
  (FR-007).
- **Cancellation token**: the abandoned path passes `CancellationToken.None` to the builder, because the run token is
  cancelled and the repository reads would throw.

## R-004: Write failure of the partial log

- **Decision**: a failure inside the builder writes a new log message and the finalize continues with the header item
  only. A failure of `LogSequenceFinalizeAsync` keeps the current behaviour (log line `AbandonedFinalizeFailed`, the
  original exception goes up).
- **Rationale**: FR-009. The root entry must be closed in all cases.

## R-005: Other run paths

- **Legacy flow graph** (`ExecuteFlowGraphAsync`): uses the same result object, so the observer covers it with no
  extra change.
- **Nested sequences**: each nested run goes through its own `SequenceExecutionService.ExecuteAsync` and its own
  `FinalizeAbandonedAsync`, so each level keeps its own steps.
- **Step-through** (`IStepThroughWiring`): does not use `FinalizeAbandonedAsync` for its own log. No change.
- **Dry-run**: uses the same path. A cancelled dry-run also keeps its step log.
