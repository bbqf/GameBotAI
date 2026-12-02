# Contract: "goal reached" (214)

## Step payload

```json
{
  "stepId": "found-quest",
  "stepType": "Action",
  "action": {
    "type": "goal-reached",
    "parameters": { "message": "Found {{step.wait-quest.matchedImageId}} for {{account}}" }
  }
}
```

- `message`: string, required, not blank, at most 1000 characters.
- Placeholders: `{{<parameterName>}}` (a parameter of the run) and `{{step.<stepRef>.matchedImageId}}` (an earlier step of the sequence).
- Save errors (HTTP 400): blank or absent `message`; `message` longer than 1000 characters; an unknown field in `parameters`; an unknown parameter name; a `stepRef` that is not an earlier step.
- The step can have a step condition. It can be at the top level, in a loop body, and in an `if` branch.

## Run behavior

- When the step runs: the run ends at once. No later step runs.
- Run result: `status = "GoalReached"`, `goalMessage = "<resolved text>"`.
- Step entry: `status = "Succeeded"`, `actionOutcome = "goal_reached"`, `message = "<resolved text>"`.
- A placeholder that has no value at run time stays as written. The service writes one warning. The run still ends with `GoalReached`.
- Dry run: the same end and text; no message is sent.
- Step-through: the step entry has the outcome `goal_reached` and the text; the session is finished (a later `run-next` runs no step); the session result status is `GoalReached`; no message is sent.
- Web UI: the run result `GoalReached` shows the blue chip "Goal reached".

## Queue sequence statistics (`GET /api/queues/{id}` → `sequenceStats`)

```json
{
  "lastRunStatus": "goalReached",
  "successCount": 12, "failureCount": 1, "cancelledCount": 0,
  "goalReachedCount": 3,
  "lastGoalReachedAt": "2026-12-02T13:25:10+01:00",
  "lastGoalMessage": "Found quest-b for main"
}
```

- `lastGoalMessage` is kept on the statistics. It stays after the goal record leaves the 100 kept records.

## Queue cycles (`GET /api/queues/{id}/cycles`)

- Entry `status`: `success`, `failure`, or `goalReached`.
- Cycle `status`: `failure` only when an entry failed.

## `lastRun` condition

```json
{ "type": "lastRun", "sequence": "self", "status": "goalReached", "within": "24:00:00" }
```

- `status`: `success`, `failure`, `cancelled`, or `goalReached` (not case-sensitive).
- Error text: `lastRun status must be one of success|failure|cancelled|goalReached.`
- `status: "success"` does not match a `goalReached` run.

## Queue message

| Level | Message for a `goalReached` run |
|-------|---------------------------------|
| `none` | none |
| `failure` | `<queue> : <sequence> : 🔵 goal reached : <text>` |
| `successAndFailure` | `<queue> : <sequence> : 🔵 goal reached : <text>` |

- The marker is U+1F535 (blue circle).
- The "exclude from success notifications" option does not stop it.
- The repeated-failure filter does not apply to it.
- Streaks: no change. No "recovered" message.

## Execution log

- `finalStatus` of the sequence entry: `goalReached`. The list filter `filterStatus=goalReached` finds it.
- Step outcome of the `goal-reached` step: `goal_reached`, reason text = the resolved text.

## OpenAPI

- The `goal-reached` action type is in the list of supported action types, with the text above.
- The `lastRun` `status` text: "The status of the run to look for: success, failure, cancelled or goalReached (not case-sensitive)."
- The queue sequence statistics schema lists `goalReachedCount`, `lastGoalReachedAt`, `lastGoalMessage`, and the value `goalReached` for `lastRunStatus`.
