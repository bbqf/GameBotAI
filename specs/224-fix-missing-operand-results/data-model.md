# Data Model: operand results for requireDispatch failure steps, If steps, and Break steps (224)

No new entity, no new field, and no new stored attribute. The feature fills existing fields in more cases.

## ConditionEvaluationTrace (existing, `GameBot.Domain`)

| Field | Type | Change |
|-------|------|--------|
| `FinalResult` | bool | None. |
| `SelectedBranch` | string | None. `"true"`, `"false"`, or `"error"`. |
| `FailureReason` | string? | For a failed If or Break evaluation: the failure message (before: `condition-evaluation-error` from the fallback trace). |
| `OperandResults` | list of dictionary | Now filled for If steps, conditional Break steps, and, in the subtree, command step nodes with a linked child entry. Entry format: feature 223 contract. |
| `OperatorSteps` | list of dictionary | None (empty). |

## StepResult (existing, `SequenceRunner.cs`)

| Field | Change |
|-------|--------|
| `ConditionTrace` | Now set for If step records (decision and evaluation failure) and for conditional Break step records (`break`, `no_break`, `no_break` from an error). Stays null for an unconditional Break and for an If step with missing configuration. |

## Step detail item attribute `conditionTrace` (existing, execution log store)

No change to the writer. `SequenceExecutionService` already writes `step.ConditionTrace` for If items (`stepType: if`) and for command items (Break steps use this path). Now the value is not null for these steps.

## ExecutionTreeNodeProjection (existing, `ExecutionLogService.cs`)

| Field | Change |
|-------|--------|
| `ConditionTrace` | For a command step node that the projection builds from a linked child command entry: the trace of the step outcome when it has one, else the trace of the child node (before: always the trace of the child node, which is null). |

## State and lifecycle

- The pending trace of an If or Break step lives from its condition evaluation to the next `AddStep` with the same key (directly after). `AddStep` takes and removes it.
- The operand collector of an If or Break evaluation lives only for the evaluation and the record of the decision.
