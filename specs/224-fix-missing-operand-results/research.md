# Research: operand results for requireDispatch failure steps, If steps, and Break steps (224)

All findings are from a read of master at 416bd53.

## R-001: Where the trace of a requireDispatch failure step is lost

**Finding**: The runner has the trace. `SequenceRunner.EvaluateStepGuardAsync` calls `result.SetPendingConditionTrace(stepKey, BuildGuardTrace(...))`. For a step whose command dispatched no input, `RecordUndispatchedCommand` calls `result.AddStep(step.CommandId, ..., stepId: step.StepId)`. `SequenceExecutionResult.AddStep` sets `ConditionTrace = TakePendingTrace(stepId, commandId)`. `SequenceExecutionService` writes `["conditionTrace"] = step.ConditionTrace` on the command step detail item (line 641). `ExecutionLogService.BuildSequenceStepOutcomes` reads it back with `TryGetConditionTrace`. Thus the detail endpoint has the trace.

The subtree endpoint uses `ExecutionLogService.BuildTreeNode`. For a step outcome with a `CommandId` that matches a direct child execution entry (the command execution), it builds the node from the child entry (`BuildTreeNode(childEntry, all)`) and then applies `with { Order, Label, Status, Message, AppliedDelayMs, CommandName, DeepLink }`. The child entry of a command execution has no step outcomes with a trace, and `BuildTreeNode` passes `null` for `ConditionTrace`. Thus the node has no trace.

The failure node of the issue has a node `executionId`. Only a node that the projection builds from a child entry has an `executionId` (a step node from `BuildStepNode` has `null`). This confirms the path.

**Decision**: Add `ConditionTrace = step.ConditionTrace ?? childNode.ConditionTrace` to the `with` expression in `BuildTreeNode`.

**Rationale**: One-line fix at the point of loss. It applies to each command step with a child entry (guarded executed steps too), so the subtree and the detail agree.

**Alternatives considered**:
- Write the trace into the child command execution entry. Rejected: the command execution does not own the guard, and it changes the stored data of a different entry.
- Copy also `DetailAttributes`. Rejected (clarify Q1): not requested; it can change the UI of command nodes.

## R-002: Why If nodes have empty operand results

**Finding**: `ExecuteIfStepAsync` calls `EvaluateResolvedConditionAsync` with no `ConditionOperandTraceScope`. `ConditionOperandEntries.Add*` returns at once when `ConditionOperandTraceScope.Current` is null. The If step record has no `ConditionTrace`. `SequenceExecutionService` writes `["conditionTrace"] = step.ConditionTrace` (null) on the If detail item (line 548). The reader then uses `BuildConditionTraceFromAttributes`, which builds a trace with empty lists from `conditionResult`.

**Decision**: In `ExecuteIfStepAsync`, push `ConditionOperandTraceScope.Push(out var operands)` before `ResolveCondition`/`EvaluateResolvedConditionAsync`. Before each `result.AddStep(stepKey, ...)` of the decision (success) and of the evaluation failure, call `result.SetPendingConditionTrace(stepKey, BuildGuardTrace(value, branch, failureReason, operands))`:
- result: `BuildGuardTrace(condResult, condResult ? "true" : "false", null, operands)`;
- failure: `BuildGuardTrace(false, "error", ex.Message, operands)`.

The If `AddStep` uses `stepKey` as `commandId` and no `stepId`. `TakePendingTrace(null, stepKey)` finds the trace by `commandId`.

Dispose the collector before the branch steps run (a branch step guard pushes its own collector, so a nested scope is also safe, but a short scope is clearer). Use a block `using (...) { }` or dispose explicitly after the decision record.

**Rationale**: Same collector and the same trace builder as feature 223. `selectedBranch` stays `"true"`/`"false"`, the same values as the fallback trace. The service needs no change.

**Alternatives considered**: Parse the message text in the log reader. Rejected: fragile, and the data exists in the runner.

## R-003: Why Break nodes have empty operand results

**Finding**: `ExecuteLoopBodyAsync` evaluates a conditional Break step the same way (no collector). The Break `AddStep(brkKey, ...)` uses `brkKey` as `commandId`. The Break record goes through the general command branch of `SequenceExecutionService` (line 641), which writes `conditionTrace`.

**Decision**: Push a collector before `ResolveCondition(step.BreakCondition, ...)`. Set the pending trace with key `brkKey` before each of the three `AddStep` calls of a conditional Break:
- evaluation error: `BuildGuardTrace(false, "error", ex.Message, operands)`;
- break: `BuildGuardTrace(true, "true", null, operands)`;
- no break: `BuildGuardTrace(false, "false", null, operands)`.

The unconditional Break keeps its record with no trace. Dispose the collector before the inter-step delay and before `return`.

**Rationale**: Same as R-002.

## R-004: Can a pending trace go to a wrong record?

**Finding**: `SetPendingConditionTrace` keys by step key; `AddStep` takes and removes the trace with key `stepId` or `commandId`. The If and Break records use the key that the trace uses. A pending trace is set right before its `AddStep` and no other `AddStep` comes between them. A Break step or an If step in a loop sets a new trace for each pass.

**Decision**: Set the pending trace directly before the matching `AddStep`. No change to `SequenceExecutionResult`.

## R-005: `failureReason` for a failed If or Break evaluation

**Finding**: Today the fallback trace gives `failureReason: "condition-evaluation-error"`. The feature 223 contract says that for `"error"`, `failureReason` holds the failure message.

**Decision** (clarify Q3): Use the exception message (`ex.Message`). The step message keeps its text.

## R-006: Loop conditions (while, repeatUntil)

**Finding**: Loop conditions go through `EvaluateLoopConditionAsync` and the loop iteration records, a different record path.

**Decision** (clarify Q4): Out of scope.

## R-007: Tests

**Decision**:
- Runner unit tests in a new class `tests/unit/Sequences/IfBreakConditionTraceTests.cs` (If true/false/error; Break break/no_break/error/unconditional; message unchanged), and one test in `tests/unit/Sequences/SequenceRunnerNotBeforeTests.cs` style for the requireDispatch failure record (the record has the guard trace). Use the helpers of `SequenceRunnerNotBeforeTests` / `GuardConditionTraceTests` (fake condition evaluator, commandOutcome leaves, image leaves with a fake image evaluator).
- Subtree projection unit tests in `tests/unit/ExecutionLogs/ExecutionSubtreeProjectionTests.cs`: a command step with a child entry and a stored trace keeps the trace; with no trace, the node keeps `null`; If and Break step nodes keep the stored `operandResults`.
- Contract test in `tests/contract/ExecutionLogs/ConditionalExecutionLogsContractTests.cs`: the subtree endpoint returns non-empty `conditionTrace.operandResults` for a command step node with a linked child entry (the `require-building` shape) and for an If node.

**Rationale**: FR-013 requires subtree coverage; the 223 gap was a detail-only contract test.
