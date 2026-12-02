# Data Model: Run Outcome "Goal Reached" (214)

## GoalReachedPayload (new, `GameBot.Domain.Commands.GoalReached`)

The payload of an `Action` step with `type = "goal-reached"`. Read from `SequenceActionPayload.Parameters`.

| Field | Type | Rules |
|-------|------|-------|
| `message` | string | Required. Not blank. 1 to 1000 characters (`MaxMessageLength = 1000`). Can hold `{{name}}` and `{{step.<stepRef>.matchedImageId}}` placeholders. |

- No other payload field is accepted. An unknown field is a save error (same rule as the other inline actions).
- At run time, a resolved text longer than 1000 characters is cut to 1000 characters.

## SequenceExecutionResult (changed, `GameBot.Domain.Services`)

| Member | Change |
|--------|--------|
| `Status` | New value `"GoalReached"` next to `"Succeeded"` and `"Failed"`. |
| `GoalMessage` (string?) | New. The resolved text. Null when the status is not `GoalReached`. |
| `IsGoalReached` (bool) | New. True when `Status == "GoalReached"`. |
| `ReachGoal(string message)` | New. Sets the status, the message and `EndedAt`. |
| `Complete()` | Changed. Keeps `GoalReached` (and `Failed`). |

State changes: `Succeeded` (start) → `GoalReached` (a `goal-reached` step ran) or `Failed`. `GoalReached` and `Failed` are final for one run.

## StepResult (per-step entry, unchanged shape)

- The `goal-reached` step entry: `Status = "Succeeded"`, `ActionOutcome = "goal_reached"`, `Message = <resolved text>`.
- A loop or `if` entry that holds the step: `Status = "Succeeded"` (not `Failed`) when the early stop came from the goal.

## SequenceRunStatus (changed, `GameBot.Domain.Queues`)

`Success`, `Failure`, `Cancelled`, **`GoalReached`** (JSON `goalReached`).

## SequenceRunRecord (changed)

| Field | Type | Rules |
|-------|------|-------|
| `message` | string? | New. Only for `goalReached`. Omitted from JSON when null. |

## SequenceRunStatistics (changed)

| Field | Type | Rules |
|-------|------|-------|
| `goalReachedCount` | long | New. +1 for each `goalReached` record. 0 in an old file. |
| `lastGoalReachedAt` | DateTimeOffset? | New. End of the newest `goalReached` record. Null in an old file. |
| `lastGoalMessage` | string? | New. The `message` of the newest `goalReached` record. It stays when that record is removed from the 100 kept records. Null in an old file. |

- `Apply`: a `goalReached` record sets `lastGoalReachedAt` and `lastGoalMessage`. It does not change `successCount`, `failureCount`, `cancelledCount` or `lastSuccessAt`.
- `Clone` copies the new fields.

## QueueSequenceStatsResponse (changed, API)

| Field | Type | Rules |
|-------|------|-------|
| `lastRunStatus` | string? | Can be `goalReached`. |
| `goalReachedCount` | long | New. |
| `lastGoalReachedAt` | DateTimeOffset? | New. |
| `lastGoalMessage` | string? | New. Read from `SequenceRunStatistics.LastGoalMessage`. |

## QueueCycleEntryOutcome / QueueCycleEntryResponse (changed)

- `QueueCycleEntryOutcome(string SequenceId, bool Succeeded, bool GoalReached = false)`.
- Response `status`: `success`, `failure`, or **`goalReached`**.
- `QueueCycleLedger.NoteGoalReached(string sequenceId)`: keeps a pending goal id. `RecordEntry` consumes it.
- A cycle with `goalReached` entries and no failed entry: `Succeeded = true`; `ConsecutiveFailedCycles` goes to 0.

## Notification types (changed, `GameBot.Service.Services.Notifications`)

- `NotificationRunStatus.GoalReached`, `NotificationMessageStatus.GoalReached`.
- `QueueNotificationJob(QueueId, SequenceId, Status, RaisedAt, string? Message = null)`.
- Streak state: no change for `GoalReached`.

## Execution log entry (changed values only)

- `FinalStatus` of a sequence entry: `running`, `success`, `failure`, **`goalReached`**.
- Step outcome: **`goal_reached`** for the `goal-reached` step.
- Sequence detail attribute `goalMessage` (string) when the status is `goalReached`.

## Step-through session (changed behavior)

- The `goal-reached` step entry has the outcome `goal_reached` and the resolved text (not `previewed`).
- After this step, the session is finished: `run-next` runs no step.
- The session result status is `GoalReached`.

## LastRunStepCondition (changed rule)

- `status` accepts `success`, `failure`, `cancelled`, **`goalReached`** (not case-sensitive).
