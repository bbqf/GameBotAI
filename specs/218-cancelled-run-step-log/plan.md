# Implementation Plan: Keep the step log of a sequence run that is cancelled at its time limit

**Branch**: `218-cancelled-run-step-log` | **Date**: 2026-12-04 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/218-cancelled-run-step-log/spec.md`

## Summary

When a sequence run ends early (time-limit cancel, stop, or exception), `SequenceRunner.ExecuteAsync` throws, and the
run result with the step records is lost. `SequenceExecutionService.FinalizeAbandonedAsync` then closes the root entry
with one `sequence` detail item only. So the entry has no step outcomes, and the subtree builder shows the root alone
(own subtree) or the raw command entries with their aggregate summary (queue segment subtree).

The fix keeps the run result when the run ends early. The runner gives the result object to the service at the start
of the run through a new optional callback. A `Loop` step that is in progress when an exception goes through it adds
its own `Failed` loop record with the number of passes that started. The service moves the step-detail builder of the
normal finalize into one shared method. The abandoned finalize calls the same method on the partial result, so the
step records have the same form as for a normal run. The root summary, status, cancellation reason, and time limit
stay as today.

## Technical Context

**Language/Version**: C# 13 / .NET 9
**Primary Dependencies**: ASP.NET Core minimal APIs, `Microsoft.Extensions.Logging` (source-generated log messages)
**Storage**: Unchanged. File-based execution log repository. No new field.
**Testing**: xUnit + FluentAssertions (`tests/unit`, `tests/integration`)
**Target Platform**: Windows service
**Project Type**: Web service (no web UI change)
**Performance Goals**: The abandoned finalize does the same work as a normal finalize: one sequence read and one
command read for each distinct command id. No change on the hot path of a run that ends normally, except one extra
callback call at run start and one counter increment for each loop pass.
**Constraints**: A run that ends normally keeps its log with no change (FR-007). A failure of the partial log write must
not replace the original exception (FR-009). The abandoned finalize uses `CancellationToken.None`, because the run
token is cancelled.
**Scale/Scope**: Runs with up to some hundreds of steps (the reported run had 161 command steps).

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked
until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart,
tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature does not change the web UI. No phone support statement is
necessary.

| Gate | Result |
|---|---|
| I. Code quality | Pass. The step-detail builder moves into one method that both finalize paths use, so no code is copied. The new runner members are small. Method names use CamelCase. |
| II. Testing | Pass. A failing test first reproduces the defect (a cancelled run has a subtree with the root only). Unit tests cover the loop record and the result callback. Integration tests cover the own subtree, the queue segment subtree, the root message, and an unchanged normal run. |
| III. UX consistency | Pass. The step nodes of a cancelled run use the same messages as a normal run. The root messages do not change. |
| IV. Performance | Pass. Goals above. No new work on the normal path. |
| V. Living docs | Pass with tasks: `docs/architecture.md` ("Execution Log" section, Last reviewed date), `CHANGELOG.md`, `specs/STATUS.md`, and the Status line of this spec. |
| VI. STE | Pass with a task: all new comments, log texts, the loop message, and docs in STE. |

Post-design re-check: Pass. No violation needs a justification.

## Project Structure

### Documentation (this feature)

```text
specs/218-cancelled-run-step-log/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   └── execution-log-subtree-cancelled-run.md
├── checklists/
│   └── requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/GameBot.Domain/Services/
└── SequenceRunner.cs
    # ExecuteAsync: new optional parameter `resultObserver` (Action<SequenceExecutionResult>?), called once
    #   right after SequenceExecutionResult.Start.
    # ExecuteLoopStepAsync: open a loop record before the switch; on an exception that leaves the loop with the
    #   record still open, add a Failed loop record (passes that started, message), then rethrow.
    # ExecuteCountLoopAsync / ExecuteWhileLoopAsync / ExecuteRepeatUntilLoopAsync: call
    #   result.NoteLoopPassStarted(stepKey) at the start of each pass.
    # SequenceExecutionResult: OpenLoop, NoteLoopPassStarted, CloseLoopOnEarlyEnd (internal); AddLoopStep
    #   removes the open record of the same key.

src/GameBot.Service/Services/SequenceExecution/
└── SequenceExecutionService.cs
    # ExecuteCoreAsync: pass resultObserver = r => opened.PartialResult = r; keep
    #   opened.SelfRescheduleOriginActionId.
    # New private method BuildStepDetailItemsAsync(sequenceId, res, ct) → (sequenceName, stepItems, commandStepCount):
    #   the code that is now in lines ~452-773 (step loop and condition traces). The normal finalize keeps its
    #   header item ("Executed commands: ...") and note item, then appends stepItems.
    # FinalizeAbandonedAsync: header item stays the same; when opened.PartialResult is not null, append the
    #   stepItems from BuildStepDetailItemsAsync(..., CancellationToken.None). A failure in the builder writes a
    #   log line and falls back to the header item only.
    # OpenSequenceEntry: + PartialResult.

src/GameBot.Service/Services/SequenceExecution/SequenceExecutionLog.cs (or the file that holds
    SequenceExecutionLog.AbandonedFinalizeFailed)
    # + one log message for a failure of the partial step log build (next free event id; check with
    #   `grep "EventId ="`).

tests/unit/Sequences/
└── SequenceRunnerEarlyEndTests.cs              # NEW: result observer, open-loop record on cancel
tests/unit/ExecutionLogs/
└── CancelledRunSubtreeTests.cs                 # NEW: BuildSubtree of a cancelled run in a queue segment
tests/integration/Sequences/
└── SequenceCancelledRunStepLogTests.cs         # NEW: own subtree, queue segment subtree, root message, stop,
                                                #      build failure, normal run

docs/architecture.md, CHANGELOG.md, specs/STATUS.md
```

**Structure Decision**: Use the current layout. Add two test files. Do not add a project or a production file
(except an optional log message in the current log class).

## Design notes for implementation

1. **Runner observer** (research R-001). Add `Action<SequenceExecutionResult>? resultObserver = null` as the last
   optional parameter of `SequenceRunner.ExecuteAsync`, so all current callers compile with no change. Call it once,
   right after `var result = SequenceExecutionResult.Start(sequenceId);`. Do not call it for `NotFound`.
2. **Open loop record** (research R-002). `SequenceExecutionResult` keeps a private list of open loops
   (`StepKey`, `PassesStarted`). `OpenLoop(stepKey)` adds a record. `NoteLoopPassStarted(stepKey)` increments the
   count of the last open record with that key. `AddLoopStep(stepKey, ...)` removes the last open record with that
   key. `CloseLoopOnEarlyEnd(stepKey)` adds a loop step with status `Failed`, `LoopIterations` with one
   `LoopIterResult` for each pass that started (`IterationIndex` 1..N, `StepCount` 0, `BreakTriggered` false), and the
   message `Loop '<stepKey>' stopped during pass <N> because the run ended early.` (or `... before its first pass ...`
   when N is 0), then removes the record.
3. **Runner loop wrapper**. In `ExecuteLoopStepAsync`, call `result.OpenLoop(stepKey)` before the switch. Wrap the
   switch in `try { ... } catch (Exception) when (result.IsLoopOpen(stepKey)) { result.CloseLoopOnEarlyEnd(stepKey); throw; }`.
   A loop that returns normally has already removed its record through `AddLoopStep`. The default branch (unknown
   configuration) uses `AddStep`, so it must also remove the record: call `result.DiscardOpenLoop(stepKey)` there.
   Nested loops close from the inner one to the outer one, because each exception goes through the inner wrapper
   first. This gives the same order as a normal run (the inner loop record comes before the outer loop record).
4. **Shared step-detail builder**. Move the code from `var sequence = await _sequenceRepository.GetAsync(...)` to the
   end of the condition-trace loop into `BuildStepDetailItemsAsync`. It returns the sequence name, the step items
   (with `stepOrder` from 1), and the count of command steps (`res.Steps.Where(s => s.LoopIterations is null)`). The
   normal finalize builds the header item with the count and the first 10 command ids, which it computes from
   `res.Steps` as today, adds the note item as today,
   and then appends the step items. The output of a normal run must be the same as before (FR-007): the order and the
   content of the detail items do not change.
5. **Abandoned finalize**. In `FinalizeAbandonedAsync`, after the summary text is known, build
   `details = [header]`. If `opened.PartialResult` is not null, call
   `BuildStepDetailItemsAsync(opened.SequenceId, opened.PartialResult, CancellationToken.None)` in a `try`. On success,
   append the step items. On an exception, write the new log message and keep the header only. Then call
   `LogSequenceFinalizeAsync` as today. The summary, status, `CancellationReason`, and `TimeLimitMs` do not change.
6. **Thread safety**. The runner does not write to the result after the exception leaves `ExecuteAsync`, so the
   service reads a stable result. Background tasks of a step (for example a `WaitForStill` probe) do not write to the
   result.
7. **Queue segment**. No queue code changes. The segment subtree uses the step outcomes of the sequence entry, which
   `LogSequenceFinalizeAsync` derives from the step items. The command entries of steps that ended match their step
   by command id, so they take the step-level message.

## Complexity Tracking

No constitution violation. No entry.
