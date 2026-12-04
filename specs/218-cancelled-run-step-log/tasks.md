# Tasks: Keep the step log of a sequence run that is cancelled at its time limit

**Input**: Design documents from `specs/218-cancelled-run-step-log/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/execution-log-subtree-cancelled-run.md, quickstart.md

**Tests**: Required. The constitution (Principle II) requires a failing test that reproduces the defect before the fix.

**Format**: `[ID] [P?] [Story] Description`. [P] means that the task can run in parallel (different files, no open dependency).

## Phase 1: Setup

- [X] T001 Build the solution with `dotnet build "C:\src\GameBot\GameBot.sln" -c Debug` and run the current tests `dotnet test "C:\src\GameBot\tests\integration\GameBot.IntegrationTests.csproj" --filter "FullyQualifiedName~SequenceTimeLimit"`. Record that they pass before any change.

---

## Phase 2: Foundational (runner keeps the partial result)

**Purpose**: The runner gives its result object to the caller at run start and records a `Loop` step that is in progress at an early end. US1 and US2 need this.

- [X] T002 [P] Write failing unit tests in tests/unit/Sequences/SequenceRunnerEarlyEndTests.cs (namespace `GameBot.UnitTests.Sequences`). Use the setup of the current `SequenceRunner` unit tests (search `new SequenceRunner(` in tests/unit for an in-memory `ISequenceRepository` setup). Tests: (a) `ResultObserverGetsResultBeforeFirstStep`: the observer gets a non-null result with the sequence id; (b) `ResultObserverResultKeepsStepsThatEndedBeforeCancel`: a sequence with two command steps, the dispatcher of the second step cancels the token and throws `OperationCanceledException`; `ExecuteAsync` throws, and the observed result has the record of the first step; (c) `CancelInCountLoopAddsFailedLoopRecordWithPassesStarted`: a count loop (Count 10) with one command body step; the dispatcher cancels in pass 3; the observed result has exactly 2 body records (the body step of pass 3 throws, so it has no record) and one loop record with `Status` "Failed", `LoopIterations.Count` 3, and `Message` "Loop '<stepKey>' stopped during pass 3 because the run ended early."; (d) `CancelInNestedLoopsClosesInnerLoopBeforeOuterLoop`: the inner loop record comes before the outer loop record in `Steps`; (e) `LoopThatEndsNormallyHasNoExtraRecord`: a count loop that ends normally gives exactly one loop record, the same as before; (f) `ExceptionOtherThanCancelAlsoClosesOpenLoop`: the dispatcher throws `InvalidOperationException` in pass 2; the loop record has status "Failed" and 2 iterations. Run the tests and confirm that they fail (they do not compile, or they fail on the assertions).
- [X] T003 Add the open-loop state to `SequenceExecutionResult` in src/GameBot.Domain/Services/SequenceRunner.cs: a private list of open loops (`StepKey`, `PassesStarted`), and the internal methods `OpenLoop`, `NoteLoopPassStarted`, `IsLoopOpen`, `CloseLoopOnEarlyEnd`, `DiscardOpenLoop` as in data-model.md. Change `AddLoopStep` so that it also removes the last open record with the same key. `CloseLoopOnEarlyEnd` adds a loop step with status "Failed", one `LoopIterResult` (`IterationIndex` 1..N) for each pass that started, and the message "Loop '<stepKey>' stopped during pass <N> because the run ended early." (N = 0: "Loop '<stepKey>' stopped before its first pass because the run ended early."). Write XML comments in STE.
- [X] T004 In src/GameBot.Domain/Services/SequenceRunner.cs, add the optional parameter `Action<SequenceExecutionResult>? resultObserver = null` as the last parameter of `SequenceRunner.ExecuteAsync` (after `ct`, so current positional and named calls compile). Call `resultObserver?.Invoke(result)` once, right after `var result = SequenceExecutionResult.Start(sequenceId);`. Do not call it for the `NotFound` result. Update the XML doc of the method.
- [X] T005 In src/GameBot.Domain/Services/SequenceRunner.cs, in `ExecuteLoopStepAsync`, call `result.OpenLoop(stepKey)` before the `switch`. Wrap the `switch` in `try { ... } catch (Exception) when (result.IsLoopOpen(stepKey)) { result.CloseLoopOnEarlyEnd(stepKey); throw; }`. In the `default` branch, call `result.DiscardOpenLoop(stepKey)` before `AddStep`. In `ExecuteCountLoopAsync`, `ExecuteWhileLoopAsync`, and `ExecuteRepeatUntilLoopAsync`, call `result.NoteLoopPassStarted(stepKey)` at the start of each pass, after the `ct.ThrowIfCancellationRequested()` of the pass and before the body runs. `ExecuteGuardedLoopStepAsync` calls `ExecuteLoopStepAsync` after a true guard, so the wrapper covers guarded loops. Its skip path calls `AddLoopStep` with no open record: `AddLoopStep` must do nothing to the open list when no record with the key exists.
- [X] T006 Run the tests of T002 and all `SequenceRunner` unit tests: `dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~SequenceRunner|FullyQualifiedName~Loop"`. All must pass.

**Checkpoint**: The runner keeps the partial result, and an open loop has a record after an early end.

---

## Phase 3: User Story 1 - Read the step log of a run that hit its time limit (Priority: P1) MVP

**Goal**: `GET /api/execution-logs/{id}/subtree` of a cancelled run returns the root node and the step nodes of all steps that ended before the cancel.

**Independent Test**: Run a sequence with a time limit that cancels it during a step. Read its subtree. The tree has the step nodes and the root keeps its time-limit message.

### Tests for User Story 1

- [X] T007 [US1] Write failing integration tests in tests/integration/Sequences/SequenceCancelledRunStepLogTests.cs (namespace `GameBot.IntegrationTests.Sequences`, `[Collection("ConfigIsolation")]`). Copy the fixture setup (environment variables, `TestEnvironment.PrepareCleanDataDir()`, `CreateClient`, `SequenceEntryAsync`) from tests/integration/Sequences/SequenceTimeLimitLogIntegrationTests.cs. Build the sequence in code with `ISequenceRepository.CreateAsync`: step 1 `quick-1` = `WaitForImage` with `TimeoutMs = 0` (no target, ends at once); step 2 `quick-2` = the same; step 3 `slow` = `WaitForImage` with `TimeoutMs = 60_000`. Run it as in `FiringCutOffByItsTimeBoundIsRecordedAsATimeLimitCancellation` (scope with a 500 ms time limit, `timer.CancelAfter(500 ms)`). Tests: (a) `CancelledRunSubtreeHasStepNodesOfStepsThatEnded`: the subtree root has children whose `deepLink.stepId` is "quick-1" and "quick-2", in that order, and no child whose `deepLink.stepId` is "slow" (the node kind field is `nodeKind`); (b) `CancelledRunRootKeepsTimeLimitMessage`: root `message` is "Sequence '<name>' exceeded its time limit of 500 ms and was cancelled before it finished.", status "failure", `cancellationReason` "sequence_time_limit", `timeLimitMs` 500; (c) `CancelledRunInLoopHasLoopNodeWithPasses`: a sequence with a count `Loop` (Count 1000) whose body is one `WaitForImage` with `TimeoutMs` 50; time limit 500 ms; the subtree has body nodes and one `loop` node with status "failure" and the message that starts with "Loop '" and contains "because the run ended early."; (d) `CancelledRunWithConditionHasConditionTrace`: a sequence with a declared number parameter `batch` (default 1) and an `If` step `check` with the condition `{ type = "parameter", name = "batch", operator = "equals", value = 1 }` and an empty body, then the slow wait. Copy the step shape from `AnIfStepOnAChoiceParameterSelectsTheBranch` in tests/integration/Sequences/ParameterConditionRunTests.cs, and create the sequence through `POST /api/sequences` as that file does. The subtree has a node with `nodeKind` "if" and `deepLink.stepId` "check", and its `conditionTrace` is equal to the `conditionTrace` of the same node in a run of the same sequence with no time limit. Run the tests and confirm that (a), (c), and (d) fail before T008 to T010.

### Implementation for User Story 1

- [X] T008 [US1] In src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs, add `SequenceExecutionResult? PartialResult` and `string? SelfRescheduleOriginActionId` to the private class `OpenSequenceEntry`. In `ExecuteCoreAsync`, pass `resultObserver: r => opened.PartialResult = r` to `_runner.ExecuteAsync`, and set `opened.SelfRescheduleOriginActionId`.
- [X] T009 [US1] In src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs, move the step part of the normal finalize into a new private method `BuildStepDetailItemsAsync(string sequenceId, SequenceExecutionResult res, CancellationToken ct)` that returns `(string SequenceName, List<ExecutionDetailItem> StepItems, int CommandStepCount)`. The method contains the code from `var sequence = await _sequenceRepository.GetAsync(sequenceId)` to the end of the `foreach (var trace in res.ConditionTraces)` loop, with `stepOrder` from 1. The normal path builds the header item ("Executed commands: ...") and the self-reschedule note item as today, then appends `StepItems`. Keep the order and content of all detail items of a normal run the same (FR-007). If the method gets longer than about 50 lines, split it into private helpers (one for each step kind), to obey Principle I.
- [X] T010 [US1] In src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs, change `FinalizeAbandonedAsync`: keep the summary, status, `CancellationReason`, and `TimeLimitMs` logic as today. Build the list `details` with the current header item. When `opened.PartialResult` is not null, call `BuildStepDetailItemsAsync(opened.SequenceId ?? string.Empty, opened.PartialResult, CancellationToken.None)` in a `try`, and append the step items. On an exception, write a new log message (T011) and keep the header item only. Pass `details` to `LogSequenceFinalizeAsync`. Update the XML comment of the method in STE.
- [X] T011 [US1] Add a source-generated log message `PartialStepLogFailed(ILogger, string executionId, Exception)` with the text "Could not write the step log of the sequence entry {ExecutionId} that ended early; the entry keeps its summary only." to the class that holds `SequenceExecutionLog.AbandonedFinalizeFailed` (find it with a search for `AbandonedFinalizeFailed`). Use the next free event id of that class. Search `EventId =` in src to make sure that the id is not used.
- [X] T012 [US1] Add two tests to tests/integration/Sequences/SequenceCancelledRunStepLogTests.cs (analyze results C2 and C3). (a) `StoppedRunKeepsStepNodes` (FR-006): run the sequence of T007 (a) with no `SequenceTimeLimitScope` and cancel a plain `CancellationTokenSource` after 500 ms, as `UserStopIsNotRecordedAsATimeLimitCancellation` in SequenceTimeLimitLogIntegrationTests.cs does. The subtree has the nodes "quick-1" and "quick-2", the root summary is "Sequence '<name>' was cancelled before it finished.", and the root has no `cancellationReason`. (b) `StepLogBuildFailureKeepsRootClosed` (FR-009): use `app.WithWebHostBuilder(b => b.ConfigureTestServices(...))` to replace `ISequenceRepository` with a wrapper around the real repository. The wrapper counts the `GetAsync` calls for the test sequence id and throws `InvalidOperationException` from the call that `BuildStepDetailItemsAsync` makes (read `ExecuteCoreAsync` and `SequenceRunner.ExecuteAsync` to find the number of the call; today it is the third call). After the time-limit cancel, the entry has `FinalStatus` "failure", the time-limit summary, exactly one detail item (the `sequence` header), and the call to `ExecuteAsync` throws `OperationCanceledException` (not `InvalidOperationException`).
- [X] T013 [US1] Run the tests of T007 and T012 and the time-limit tests: `dotnet test "C:\src\GameBot\tests\integration\GameBot.IntegrationTests.csproj" --filter "FullyQualifiedName~SequenceCancelledRunStepLog|FullyQualifiedName~SequenceTimeLimit"`. All must pass.

**Checkpoint**: The own subtree of a cancelled run has its step nodes.

---

## Phase 4: User Story 2 - Read the cancelled run in the queue run segment (Priority: P2)

**Goal**: The queue segment subtree shows the same step-level nodes for the cancelled run, and command nodes use the step-level message.

**Independent Test**: Run a cancelled sequence with a parent queue segment context. Read the segment subtree.

- [X] T014 [P] [US2] Write unit tests in tests/unit/ExecutionLogs/CancelledRunSubtreeTests.cs (namespace `GameBot.UnitTests.ExecutionLogs`) for `ExecutionLogService.BuildSubtree` (internal static; copy the entry setup from tests/unit/ExecutionLogs/ExecutionSubtreeProjectionTests.cs). Build in memory: a queue segment entry; a sequence entry under it with the summary "Sequence 'S' exceeded its time limit of 500 ms and was cancelled before it finished.", `CancellationReason` "sequence_time_limit", and two step outcomes of type `command` with `CommandId` "cmd-a" and the reason text "Step 'a1' ran command 'A' with outcome 'executed'." and "Step 'a2' ran command 'A' with outcome 'executed'."; three command entries with `ObjectRef.ObjectId` "cmd-a" whose parent is the sequence entry and whose summary is "Command 'A' failure with 1 tracked step outcomes.". Assert for the segment subtree (analyze result C1, FR-003, SC-002): the first two command nodes under the sequence node have the step-level messages; the third command entry (the command in progress) is the only node with the "tracked step outcomes" summary, and it is the last child.
- [X] T015 [US2] Add tests to tests/integration/Sequences/SequenceCancelledRunStepLogTests.cs: (a) `QueueSegmentSubtreeShowsStepNodesOfCancelledRun`: create a parent entry with `IExecutionLogService.LogQueueStartAsync("q-218", "Queue 218")`; run the sequence of T007 (a) with `parentContext = new ExecutionLogContext { ParentExecutionId = segmentId, RootExecutionId = segmentId, Depth = 1, OriginatingQueueId = "q-218" }` (examine how `QueueExecutionService` builds this context and use the same fields); read `GET /api/execution-logs/{segmentId}/subtree`; the `sequence` child node has the same step nodes as the own subtree of the run. (b) `QueueSegmentCommandNodesOfCancelledRunUseStepMessage`: build the sequence with two command steps (use `CreateFailingSequenceAsync` style from SequenceTimeLimitLogIntegrationTests.cs, or a command with a step that ends at once with no device) followed by a slow `WaitForImage`; after the cancel, each command node of the ended steps has a message that starts with "Step '" and contains "ran command '"; no node of an ended step has a message that matches "tracked step outcomes". If a command step cannot end with no device, use a session from `POST /api/sessions` as `CreateFailingSequenceAsync` does. T014 covers the same rule in a unit test, so (b) is an extra end-to-end check. Then run the tests of T014 and T015. If a test fails, fix the cause in src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs, or in the code of `BuildTreeNode` in src/GameBot.Service/Services/ExecutionLog/ExecutionLogService.cs that finds the step of a command entry. Do not change the output for a normal run.

**Checkpoint**: The queue segment view of a cancelled run has step-level nodes.

---

## Phase 5: User Story 3 - Runs that end normally keep their log (Priority: P3)

**Goal**: No change to the log of a run that ends normally.

**Independent Test**: The current execution-log tests pass, and a new test compares the detail items of a normal run.

- [X] T016 [US3] Add a test `NormalRunLogIsUnchanged` to tests/integration/Sequences/SequenceCancelledRunStepLogTests.cs: run the sequence of T007 (a) without the slow step and without a time limit. The entry has `FinalStatus` "success", the summary "Sequence '<name>' success with 2 steps executed.", one `sequence` header item whose message starts with "Executed commands:", and two `step` items with `stepOrder` 1 and 2. No step node has a message that contains "because the run ended early".
- [X] T017 [US3] Run all unit and integration tests of the execution log and sequences: `dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~ExecutionLog|FullyQualifiedName~Sequence"` and `dotnet test "C:\src\GameBot\tests\integration\GameBot.IntegrationTests.csproj" --filter "FullyQualifiedName~ExecutionLog|FullyQualifiedName~Sequence"`. All must pass.

**Checkpoint**: Normal runs keep their log.

---

## Phase 6: Polish and cross-cutting concerns

- [X] T018 [P] Update docs/architecture.md: in the "Execution Log" part of the domain model section, add one paragraph in STE: "A sequence run that ends early (time limit, stop, or exception) keeps the step records of the steps that ended before the end. A `Loop` step that was in progress gets a `Failed` record with the passes that started (feature 218, issue 440)." Add a feature 218 item at the start of the "_Last reviewed:" line and set the date to the implementation date.
- [X] T019 [P] Add a `### Fixed` entry to the `## [Unreleased]` part of CHANGELOG.md, in STE, in the form of the other entries: title "Step log of a sequence run that ends early (218-cancelled-run-step-log)"; **Change**: the run keeps the step nodes, step ids, and condition traces up to the cancel, in its own subtree and in the queue segment; a loop in progress shows the passes that started; **Not changed**: the root message, the time limit, and the log of runs that end normally. Phase 2 of the pipeline adds the **Version** line.
- [X] T020 [P] Add the row `| 218 | Keep the step log of a sequence run that ends early (time limit, stop, or exception) | Implemented |` to specs/STATUS.md after the row of 217, and set `**Status**: Implemented` in specs/218-cancelled-run-step-log/spec.md.
- [X] T021 Run `dotnet build "C:\src\GameBot\GameBot.sln" -c Release` and make sure that there are 0 warnings as errors and 0 analyzer errors in the changed files. Then run the full unit test project and the integration tests of T017 again.
- [X] T022 Check all new and changed text (comments, log message, loop message, docs, changelog) against Principle VI (STE): short sentences, active voice, no "-ing" forms except technical names.

---

## Dependencies and execution order

- Phase 1 → Phase 2 → Phase 3 (US1) → Phase 4 (US2) → Phase 5 (US3) → Phase 6.
- T002 can be written in parallel with T001. T003 → T004 → T005 → T006 (same file).
- T008 → T009 → T010 → T011 → T012 → T013 (T008 to T010 change the same file; T007 and T012 change the same test file).
- US2 depends on US1 (it uses the same fix; it adds tests only, and a fix only if a test fails).
- US3 can be written after T009 and run at any time after T010.
- T018, T019, T020 can run in parallel.

## Parallel example

```text
T002 (unit tests file) in parallel with T001 (baseline build)
T014 (unit test file) in parallel with T015 (integration test file) when T010 is done
T018, T019, T020 (docs) in parallel
```

## Implementation strategy

- **MVP**: Phase 2 and Phase 3 (US1). After T013, the own subtree of a cancelled run has its step log.
- **Then**: US2 confirms the queue segment view (the plan expects no extra code for it), and US3 guards the normal log.
- Commit only after the build and the tests pass (constitution, Release blocker).
