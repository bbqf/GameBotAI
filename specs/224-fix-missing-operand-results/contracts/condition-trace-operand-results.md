# Contract: operand results of If steps, Break steps, and command step nodes in the subtree (feature 224)

This contract extends `specs/223-fix-stale-condition-frame/contracts/condition-trace-operand-results.md`, section 2. The entry format of an operand result does not change.

## 1. Endpoints

- `GET /api/execution-logs/{id}` (detail): `stepOutcomes[].conditionTrace`
- `GET /api/execution-logs/{id}/subtree` (subtree): `conditionTrace` of each node, at each depth

Both endpoints MUST return the same `conditionTrace` for the same step.

## 2. Command step node with a linked child command entry (subtree)

A node with `nodeKind: "command"` and an `executionId` that the subtree builds for a step of the parent sequence:

- If the step outcome has a `conditionTrace`, the node has this trace.
- If not, the node has the trace of the child node (normally none, so the field is null).

Example: the failure node of a `requireDispatch` step whose guard is `all(NOT imageVisible a, NOT imageVisible b, NOT imageVisible c)`:

```json
{
  "nodeKind": "command",
  "executionId": "0f40...",
  "status": "...",
  "message": "step 'require-building' requires dispatch but detection_failed_after_3_retries",
  "conditionTrace": {
    "finalResult": true,
    "selectedBranch": "true",
    "failureReason": null,
    "operandResults": [
      { "operandType": "imageVisible", "targetRef": "a", "expectedState": "visible", "threshold": 0.7,
        "negate": true, "rawResult": false, "result": true, "score": 0.41, "captureId": "...", "frameAgeMs": 90 },
      { "operandType": "imageVisible", "targetRef": "b", "...": "..." },
      { "operandType": "imageVisible", "targetRef": "c", "...": "..." }
    ],
    "operatorSteps": []
  }
}
```

## 3. If step (`nodeKind: "if"`, detail `stepType: "if"`)

| Case | `finalResult` | `selectedBranch` | `failureReason` | `operandResults` |
|------|---------------|------------------|-----------------|------------------|
| Condition true | `true` | `"true"` | null | one entry for each reached leaf |
| Condition false | `false` | `"false"` | null | one entry for each reached leaf |
| Evaluation fails | `false` | `"error"` | the failure message | the entries made before the failure |

## 4. Break step (outcome `break` or `no_break`)

| Case | Outcome | `finalResult` | `selectedBranch` | `failureReason` | `operandResults` |
|------|---------|---------------|------------------|-----------------|------------------|
| Condition true | `break` | `true` | `"true"` | null | one entry for each reached leaf |
| Condition false | `no_break` | `false` | `"false"` | null | one entry for each reached leaf |
| Evaluation fails | `no_break` | `false` | `"error"` | the failure message | the entries made before the failure |
| Unconditional | `break` | `true` | `"true"` | null | `[]` (fallback trace from `conditionResult`, unchanged) |

## 5. Unchanged

- The `message` of each step and node.
- The entry keys and the frame rules of feature 223.
- A log entry stored before this feature: the reader builds the fallback trace from `conditionResult` with empty lists.
- While-loop and repeatUntil conditions, and the step-through debugger.
