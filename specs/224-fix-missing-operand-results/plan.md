# Implementation Plan: The condition trace shows operand results for requireDispatch failure steps, If steps, and Break steps

**Branch**: `224-fix-missing-operand-results` | **Date**: 2026-12-06 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/224-fix-missing-operand-results/spec.md`

## Summary

Issue #453 (B-050, reopened after 1.12.61): feature 223 added `conditionTrace.operandResults` for step guards, but three kinds of node still have no operand results. Research (R-001 to R-003) confirmed three causes on master 416bd53:

1. **Subtree projection drops the trace.** `ExecutionLogService.BuildTreeNode` builds a command step node with a linked child command entry from the child node and does not copy `step.ConditionTrace`. Fix: add `ConditionTrace = step.ConditionTrace ?? childNode.ConditionTrace` to the `with` expression. This fixes the `requireDispatch` failure node and each guarded command node in the subtree.
2. **If step has no collector.** `SequenceRunner.ExecuteIfStepAsync` evaluates with no `ConditionOperandTraceScope` and sets no pending trace. Fix: push a collector around the evaluation and call `result.SetPendingConditionTrace(stepKey, BuildGuardTrace(...))` before the decision record and before the failure record.
3. **Break step has no collector.** `SequenceRunner.ExecuteLoopBodyAsync` does the same for a conditional Break. Fix: same as 2, with key `brkKey`, for the outcomes `break`, `no_break`, and `no_break` from an error.

The service already writes `step.ConditionTrace` for If and Break records, so no service change is necessary. Messages do not change.

## Technical Context

**Language/Version**: C# (`LangVersion` preview, from `Directory.Build.props`) / .NET 9 (`GameBot.Domain`, `GameBot.Service`)  
**Primary Dependencies**: None new.  
**Storage**: Execution log files (existing store). No new attribute; the existing `conditionTrace` attribute is now not null for If and conditional Break steps.  
**Testing**: xUnit + FluentAssertions (`tests/unit`, `tests/contract`). Helpers of `tests/unit/Sequences/SequenceRunnerNotBeforeTests.cs` and `GuardConditionTraceTests.cs`.  
**Target Platform**: Windows service (GameBot.Service); tests also run on CI runners  
**Project Type**: Web service with a domain library  
**Performance Goals**: One small dictionary for each evaluated leaf of an If or Break condition (same cost as a step guard). No extra screen read and no extra wait.  
**Constraints**: No change to step messages, frame rules (feature 223), entry keys, web UI, loop conditions, or `SequenceStepper`. Zero analyzer warnings (`TreatWarningsAsErrors`). Keep `ExecuteLoopBodyAsync` and `ExecuteIfStepAsync` within analyzer size limits: if a method grows too large, move the trace code into a small private helper.  
**Scale/Scope**: Domain: `SequenceRunner.cs` (`ExecuteIfStepAsync`, Break branch of `ExecuteLoopBodyAsync`). Service: `ExecutionLogService.cs` (`BuildTreeNode`). Tests and docs.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature does not change the web UI. Phone support level: not applicable.

| Gate | Status | Note |
|------|--------|------|
| I. Code quality | PASS | Small changes in existing methods; reuse of `ConditionOperandTraceScope`, `BuildGuardTrace`, and `SetPendingConditionTrace`. Comments name feature 224. |
| II. Testing | PASS | Bug fix: the failing tests come first (subtree node trace, If trace, Break trace). Unit tests for the runner and the projection; a contract test for the subtree endpoint (FR-013). |
| III. UX consistency | PASS | Messages do not change. |
| IV. Performance | PASS | See Performance Goals. |
| V. Living documentation | PASS | `docs/architecture.md` (guard operand results paragraph of feature 223), `specs/STATUS.md` (new row 224; row 223 "Implemented (iterated by 224)"), spec 223 `Status` line, `CHANGELOG.md`. |
| VI. STE | PASS | All new text in STE. |
| Version bump | PASS (phase 2) | `installer/versioning/version.override.json` patch = master patch + 1 before the push. |
| Shard balance | PASS (phase 2) | One new unit test class in an existing folder; other tests go into existing classes. If CI reports a shard above the limit, split it in the same change. |

Post-design re-check: PASS. No violations.

## Project Structure

### Documentation (this feature)

```text
specs/224-fix-missing-operand-results/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   └── condition-trace-operand-results.md
├── checklists/
│   └── requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/GameBot.Domain/Services/
└── SequenceRunner.cs            # ExecuteIfStepAsync: collector + pending trace (true/false/error);
                                 # ExecuteLoopBodyAsync Break branch: collector + pending trace (break/no_break/error)

src/GameBot.Service/Services/ExecutionLog/
└── ExecutionLogService.cs       # BuildTreeNode: ConditionTrace = step.ConditionTrace ?? childNode.ConditionTrace

tests/unit/Sequences/IfBreakConditionTraceTests.cs                  # NEW: If and Break step records have the trace
tests/integration/Sequences/IfBreakOperandResultsLogTests.cs        # NEW: detail and subtree of a real run show If and Break operand results
tests/unit/Sequences/SequenceRunnerNotBeforeTests.cs                # + requireDispatch failure record has the guard trace
tests/unit/ExecutionLogs/ExecutionSubtreeProjectionTests.cs         # + command node with a child entry keeps the step trace
tests/contract/ExecutionLogs/ConditionalExecutionLogsContractTests.cs # + subtree endpoint returns operandResults

docs/architecture.md, specs/STATUS.md, specs/223-fix-stale-condition-frame/spec.md, CHANGELOG.md
```

**Structure Decision**: The fix stays in the two methods of the runner that evaluate If and Break conditions and in the one projection method that loses the trace. No new class in `src`.

## Implementation notes

- If step: wrap the evaluation and the decision record in one collector scope. In the `catch`, call `SetPendingConditionTrace(stepKey, BuildGuardTrace(false, "error", ex.Message, operands))` before `AddStep`. After the evaluation, call `SetPendingConditionTrace(stepKey, BuildGuardTrace(condResult, condResult ? "true" : "false", null, operands))` before the decision `AddStep`. Dispose the scope before `ExecuteLoopBodyAsync` runs the branch.
- Break step: push the collector after the `BreakCondition is null` check. Set the pending trace with `brkKey` before each of the three `AddStep` calls. Dispose the scope before the inter-step delay, the `continue`, and the `return`.
- `BuildGuardTrace` is `private static` in `SequenceRunner`; it can be used from both methods. Its XML summary names step guards; extend it to name If and Break conditions.
- Update the class comment of `ConditionOperandTraceScope` ("Thus triggers and the conditions of If, while-Loop, and Break steps do not change") so that it names only triggers and while-Loop conditions.
- Subtree: change only the `with` expression in `BuildTreeNode`.

## Complexity Tracking

No violations.
