# Tasks: The condition trace shows operand results for requireDispatch failure steps, If steps, and Break steps

**Input**: Design documents from `specs/224-fix-missing-operand-results/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/condition-trace-operand-results.md, quickstart.md

**Tests**: Required. This is a bug fix (Constitution Principle II), and FR-013 requires tests of the subtree endpoint. Write the tests of a story first and make sure that they fail before the fix.

**Format**: `- [ ] [ID] [P?] [Story] Description`. [P] = can run in parallel (different files, no open dependency).

## Phase 1: Setup

- [X] T001 Build the solution once to get a green start: `dotnet build "C:\src\GameBot\GameBot.sln" -c Release`. Record any failure that exists on master and fix it in this branch (repo rule: fix each build problem).

---

## Phase 2: Foundational

No foundational task. The stories use existing types (`ConditionOperandTraceScope`, `BuildGuardTrace`, `SetPendingConditionTrace`, `ExecutionTreeNodeProjection`).

---

## Phase 3: User Story 1 - A requireDispatch failure node shows the operand results of its guard (Priority: P1) MVP

**Goal**: In the subtree, a command step node with a linked child command entry has the `conditionTrace` of the step outcome (FR-001 to FR-003, FR-010).

**Independent Test**: `ExecutionLogService.BuildSubtree` on a sequence entry whose step outcome (outcome `not_executed`, `CommandId` = the child entry `ObjectRef.ObjectId`) has a trace with three `imageVisible` operand results returns a command node with the same trace.

### Tests for User Story 1

- [X] T002 [P] [US1] In `tests/unit/Sequences/SequenceRunnerNotBeforeTests.cs`, add a test (if that class has no command dispatcher fake, add a small one in the test class): a `requireDispatch` step whose guard is `all` of three negated `imageVisible` leaves (fake image evaluator gives false for each) and whose command dispatcher returns `Dispatched = false` with reason `detection_failed_after_3_retries`. Assert: the run fails, `result.Steps[^1].ActionOutcome == "not_executed"`, the message is unchanged (`step '<id>' requires dispatch but detection_failed_after_3_retries`), and `ConditionTrace.OperandResults` has 3 entries with `operandType` `imageVisible`, `negate` true, `rawResult` false, `result` true. Add a second case with the same step in a loop body (two iterations): each failure record has its own trace. This test is expected to pass on master (the runner keeps the trace; research R-001); it guards the domain part.
- [X] T003 [P] [US1] In `tests/unit/ExecutionLogs/ExecutionSubtreeProjectionTests.cs`, add tests for `ExecutionLogService.BuildSubtree`:
  (a) a sequence entry with one step outcome (`StepType` `command`, outcome `not_executed`, `CommandId` `cmd-a`, a `ConditionTrace` with 3 `imageVisible` operand results) and a child entry (`ExecutionType` `command`, `ObjectRef.ObjectId` `cmd-a`, `Hierarchy.ParentExecutionId` = root id). The command node has `ExecutionId` = child id and `ConditionTrace` equal to the step trace (3 operand results with `targetRef`, `threshold`, `negate`, `rawResult`, `result`, `score`, `captureId`, `frameAgeMs`);
  (b) the same with no trace on the step outcome: the node `ConditionTrace` is null;
  (c) an If step outcome (`StepType` `if`) and a Break step outcome (`StepType` `command`, outcome `no_break`, no child entry) with stored operand results: the nodes keep the operand results.
  Case (a) must fail before T005.
- [X] T004 [P] [US1] In `tests/contract/ExecutionLogs/ConditionalExecutionLogsContractTests.cs`, add `SubtreeEndpointReturnsTheGuardTraceOfACommandNodeWithAChildEntry`: store a root sequence entry with the step outcome of T003 (a) and the linked child command entry through `IExecutionLogRepository`; call `GET /api/execution-logs/{rootId}/subtree`; find the child node with `executionId` = child id at each depth; assert `conditionTrace.operandResults` has 3 entries and each has the keys `operandType`, `targetRef`, `threshold`, `negate`, `rawResult`, `result`, `score`, `captureId`, `frameAgeMs`. Also assert that `GET /api/execution-logs/{rootId}` returns the same 3 entries for the step (SC-005). Must fail before T005.

### Implementation for User Story 1

- [X] T005 [US1] In `src/GameBot.Service/Services/ExecutionLog/ExecutionLogService.cs`, `BuildTreeNode`: in the `childNode with { ... }` expression, add `ConditionTrace = step.ConditionTrace ?? childNode.ConditionTrace`. Add a short STE comment that names feature 224 (the guard belongs to the step of the parent sequence, so the subtree shows the same trace as the detail). Do not copy other fields. Run T002 to T004 and make them pass.

**Checkpoint**: The `requireDispatch` failure node and each guarded command node in the subtree have the guard trace.

---

## Phase 4: User Story 2 - An If node shows the operand results of its condition (Priority: P2)

**Goal**: The If step record has a `ConditionTrace` with operand results (FR-004, FR-005, FR-009).

**Independent Test**: Run a sequence with an If step on an `imageVisible` leaf through `SequenceRunner`; the If record has `ConditionTrace.OperandResults` with one entry, and the message is unchanged.

### Tests for User Story 2

- [X] T006 [P] [US2] Create `tests/unit/Sequences/IfBreakConditionTraceTests.cs` (namespace and helpers as in `tests/unit/Sequences/SequenceRunnerNotBeforeTests.cs` and `GuardConditionTraceTests.cs`). Add If tests:
  (a) If on `imageVisible X` (fake evaluator true): the If record (`ActionOutcome` `then` or `none`) has `ConditionTrace.FinalResult == true`, `SelectedBranch == "true"`, `FailureReason == null`, and one operand result with `operandType` `imageVisible`, `targetRef` X, `negate`, `rawResult`, `result`;
  (b) the same with false: `FinalResult == false`, `SelectedBranch == "false"`, one entry;
  (c) If on `any(commandOutcome a, imageVisible X)`: one entry for each reached leaf, in order; a leaf after the short-circuit has no entry;
  (d) If whose evaluation throws (for example an `imageVisible` leaf with no evaluator, or an unresolved `{{name}}` placeholder): the failed record has `SelectedBranch == "error"`, `FinalResult == false`, `FailureReason` equal to the exception message, and the entries made before the throw;
  (e) the message text of each If record is the same as the text that the runner gave before the change (assert the exact text, for example `If 'if-1': imageVisible(...) evaluated to true → then branch`);
  (f) a guarded command step in the then branch keeps its own guard trace (the If trace does not go to it, and its trace does not go to the If record).
  Tests (a) to (d) must fail before T007.

### Implementation for User Story 2

- [X] T007 [US2] In `src/GameBot.Domain/Services/SequenceRunner.cs`, `ExecuteIfStepAsync`: push `ConditionOperandTraceScope.Push(out var operands)` before `ResolveCondition(step.If.Condition, ...)`. In the `catch`, before the failed `AddStep`, call `result.SetPendingConditionTrace(stepKey, BuildGuardTrace(false, "error", ex.Message, operands))`. After a successful evaluation, before the decision `AddStep`, call `result.SetPendingConditionTrace(stepKey, BuildGuardTrace(condResult, condResult ? "true" : "false", null, operands))`. Dispose the collector scope before `ExecuteLoopBodyAsync` runs the branch: use a `using (ConditionOperandTraceScope.Push(out var operands)) { ... }` block that holds only the evaluation and the two records, or call `Dispose()` directly after the decision record. Do not change any message. Update the XML summary of `BuildGuardTrace` to name step guards, If conditions, and Break conditions. Run T006 (a) to (f) and make them pass.

**Checkpoint**: If nodes have operand results in the detail and in the subtree (the subtree uses `BuildStepNode`, which passes the stored trace).

---

## Phase 5: User Story 3 - A Break node shows the operand results of its condition (Priority: P2)

**Goal**: The record of a conditional Break step has a `ConditionTrace` with operand results (FR-006 to FR-009).

**Independent Test**: Run a loop with a conditional Break on `imageVisible X`; each Break record has one operand result; an unconditional Break has no trace.

### Tests for User Story 3

- [X] T008 [US3] In `tests/unit/Sequences/IfBreakConditionTraceTests.cs`, add Break tests (count loop with 2 iterations and a Break step in the body):
  (a) condition true: the Break record (`ActionOutcome` `break`) has `FinalResult == true`, `SelectedBranch == "true"`, one operand result;
  (b) condition false: each of the 2 records (`no_break`) has `FinalResult == false`, `SelectedBranch == "false"`, and its own operand result (two records, two traces);
  (c) evaluation throws: the record (`no_break`, `ConditionResult` `error`) has `SelectedBranch == "error"`, `FailureReason` equal to the exception message, and the entries made before the throw; the loop continues and the run does not fail;
  (d) unconditional Break: the record has `ConditionTrace == null`;
  (e) the message texts (`Break triggered: ...`, `No break: ... evaluated to false`, `No break: ... could not be evaluated (...)`) are unchanged;
  (f) a Break inside an If branch inside a loop: the Break record has its own trace and the If record has its own trace.
  Tests (a) to (c) must fail before T009.

### Implementation for User Story 3

- [X] T009 [US3] In `src/GameBot.Domain/Services/SequenceRunner.cs`, `ExecuteLoopBodyAsync`, Break branch: after the `step.BreakCondition is null` block, push `ConditionOperandTraceScope.Push(out var operands)` before `ResolveCondition(step.BreakCondition, ...)`. Before each of the three conditional `AddStep(brkKey, ...)` calls, call `result.SetPendingConditionTrace(brkKey, BuildGuardTrace(...))`: error → `(false, "error", ex.Message, operands)`; break → `(true, "true", null, operands)`; no break → `(false, "false", null, operands)`. Dispose the scope before the inter-step delay, `continue`, and `return`: use a `using (ConditionOperandTraceScope.Push(out var operands)) { ... }` block that holds only the evaluation and the three records, or call `Dispose()` directly after the records (a `using var` in the Break block would live until after the delay). If the method gets too large for the analyzers, move the Break evaluation and records into a small private helper. Do not change any message. Run T008 and make it pass.
- [X] T010 [US3] In `src/GameBot.Domain/Services/ConditionOperandTraceScope.cs`, update the class comment: with no scope, the evaluator adds nothing, thus triggers and while-Loop and repeatUntil conditions do not change; If and Break conditions push their own scope (feature 224).

### End-to-end log test for User Stories 2 and 3

- [X] T011 [US3] (covers US2 and US3) Create `tests/integration/Sequences/IfBreakOperandResultsLogTests.cs` (helpers as in `tests/integration/Sequences/SequenceCancelledRunStepLogTests.cs`: `WebApplicationFactory<Program>`, create the sequence through the API, run it, read the log entry). Use `parameter` leaves (no screen read), for example `{ type = "parameter", name = "batch", operator = "equals", value = 1 }` with a `number` parameter `batch` default `"1"`. The sequence has an If step `check` on this leaf (then branch: one short wait step) and a count loop (2 iterations) whose body has a conditional Break step `brk` on `{ name = "batch", operator = "equals", value = 2 }` (false, so 2 `no_break` records). Assert for both `GET /api/execution-logs/{id}` (detail, `stepOutcomes[]`) and `GET /api/execution-logs/{id}/subtree` (nodes at each depth): the If item has `conditionTrace.operandResults` with one entry (`operandType` `parameter`, `targetRef` `batch`, `result` true) and `selectedBranch` `"true"`; each Break item has one entry with `result` false and `selectedBranch` `"false"`; the messages are the same texts as before the change. This test proves that the service writes the trace of If and Break records (FR-010). On master (before T007 and T009) the `operandResults` lists are empty, so the test fails there; after T007 and T009 it passes.

**Checkpoint**: All three stories work.

---

## Phase 6: Polish and cross-cutting

- [X] T012 [P] Update `docs/architecture.md`: in the "Guard operand results (feature 223)" paragraph, add that If conditions and conditional Break conditions also collect operand results (feature 224), and that the subtree command node with a linked child entry shows the trace of the step. Update "Last reviewed".
- [X] T013 [P] Update `specs/STATUS.md`: add row 224 (Implemented); change row 223 to "Implemented (iterated by 224)". Change the `Status` line of `specs/223-fix-stale-condition-frame/spec.md` the same way. Set `**Status**: Implemented` in `specs/224-fix-missing-operand-results/spec.md`.
- [X] T014 [P] Add a `CHANGELOG.md` entry for issue #453 (reopen) in STE: the subtree command node keeps the guard trace (requireDispatch failure nodes), If and Break nodes have operand results, messages do not change.
- [X] T015 Run the full build with zero warnings and all test projects: `dotnet build "C:\src\GameBot\GameBot.sln" -c Release` and `dotnet test` for `tests/unit`, `tests/contract`, `tests/integration`. Fix each failure, also in older tests that assert an If or Break trace with empty `operandResults` or `failureReason` `condition-evaluation-error` from a live run (update them to the new contract).
- [X] T016 Before the push, bump the version (constitution, "Version bump"): run `git fetch origin master`, compare `installer/versioning/version.override.json` with `origin/master`; if `minor` or `major` changed set `patch` to `"0"`, else set `patch` to the `origin/master` patch plus 1; set `updatedBy` and `updatedAtUtc`; add the version line to the `CHANGELOG.md` entry of T014.
- [X] T017 Run the quickstart (`specs/224-fix-missing-operand-results/quickstart.md`) test filters and confirm the expected results.

---

## Dependencies and execution order

- Phase 1 -> US1 (Phase 3) -> US2 (Phase 4) -> US3 (Phase 5) -> Phase 6.
- US1 changes only `ExecutionLogService.cs`; US2 and US3 both change `SequenceRunner.cs`. Do US2 before US3 to avoid edit conflicts. US1 can run in parallel with US2/US3.
- T006 and T008 are in the same file: write T006 first.
- Tests of a story come before its implementation and must fail first. For US1, T003 and T004 are the failing reproduction tests (constitution II); T002 is a regression guard of the domain part and passes on master. T011 is an end-to-end test of US2 and US3; it fails on master.

## Parallel examples

- US1 tests: T002, T003, T004 in parallel.
- US1 (T005) in parallel with US2 tests (T006).
- Polish: T012, T013, T014 in parallel.

## Implementation strategy

- MVP: Phase 1 and US1. This fixes the highest-priority case of the issue (the `requireDispatch` failure node) and all guarded command nodes in the subtree.
- Then US2 (If), then US3 (Break). Each story ends with its tests green, so each story is a safe stop point.
