# Contract: `GET /api/execution-logs/{id}/subtree` for a run that ended early

No schema change. No new endpoint. This contract states the content that the current schema must have for a sequence
run that ended early (time-limit cancel, stop, or exception).

## Own subtree of the run (`{id}` = sequence run id)

```json
{
  "rootExecutionId": "<runId>",
  "status": "failure",
  "root": {
    "nodeKind": "sequence",
    "executionId": "<runId>",
    "label": "<sequence name>",
    "status": "failure",
    "message": "Sequence '<name>' exceeded its time limit of 900000 ms and was cancelled before it finished.",
    "cancellationReason": "sequence_time_limit",
    "timeLimitMs": 900000,
    "children": [
      { "nodeKind": "step", "order": 1, "label": "book-retry", "message": "Self-reschedule 'book-retry' scheduled: ..." },
      { "nodeKind": "wait", "order": 2, "label": "guard-settle", "message": "Step 'guard-settle' ...: ..." },
      { "nodeKind": "command", "order": 3, "label": "<CommandName>", "message": "Step '<step label>' ran command '<CommandName>' with outcome 'executed'." },
      { "nodeKind": "loop", "order": 40, "label": "<loop label>", "status": "failure", "message": "Loop '<stepKey>' stopped during pass 37 because the run ended early." }
    ]
  }
}
```

The node kinds, labels, and messages are the ones that `BuildStepNode` already gives for a normal run. The values
above are examples.

Rules:

1. `root.message`, `root.status`, `root.cancellationReason`, and `root.timeLimitMs` are the same as before the fix.
2. `root.children` has one node for each step that ended before the early end, in step order, and one node for each
   condition trace. Each node has the same `stepId`, label, message form, and `conditionTrace` as in a normal run.
3. A `Loop` step that was in progress has a node with the status `failure` and the early-end message.
4. A step that was in progress (not a loop) has no node.

## Queue run segment subtree (`{id}` = queue segment id)

1. The `sequence` node of the run has the same `children` as in its own subtree.
2. A command entry of a step that ended is matched to its step node. The node takes the step-level message
   "Step '<step label>' ran command '<CommandName>' with outcome '...'".
3. The command entry of a command step that was in progress at the early end has no step. It stays as an extra node
   at the end of the children with its own summary.

## Runs that end normally

No change to any field of any node.
