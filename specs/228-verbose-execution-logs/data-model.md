# Data Model: Standard and verbose execution logs

**Feature**: 228-verbose-execution-logs | **Date**: 2026-12-08

## StandardLogEntry (new, `GameBot.Domain.Logging`)

One file `<storageRoot>/standard-logs/<Id>.json` for each entry. JSON uses the web defaults (camelCase).

| Field | Type | Rule |
|---|---|---|
| `Id` | string | For kind `sequence`: the sequence execution id from `LogSequenceStartAsync`. For kind `queue`: the run id, which is the first root id that `LogQueueStartAsync` returns for the run. It does not change when the verbose log rotates the run to a new segment (research R4). Unique. |
| `Kind` | string | `sequence` or `queue` (`StandardLogKinds`). |
| `QueueId` | string? | Id of the queue. Null for a direct run or a step-through run. |
| `QueueName` | string? | Queue name at the time of the run (spec FR-019). Null when `QueueId` is null. |
| `SequenceId` | string? | Id of the sequence. Null for kind `queue`. |
| `SequenceName` | string? | Sequence name at the time of the run. Null for kind `queue`. |
| `StartedAtUtc` | DateTimeOffset | Time of the start call. The retention age comes from this field. |
| `EndedAtUtc` | DateTimeOffset? | Time of the finalize call. Null while the result is `running`. |
| `Result` | string | `running`, `success`, `failure`, or `cancelled` (`StandardLogResults`). |
| `GoalReached` | bool | True when the run reached its goal. Only with `success`. |
| `Message` | string? | Kind `sequence`: for `failure`, the last error message; for `cancelled`, the cancellation text; else null. Kind `queue`: the queue run summary of `LogQueueFinalizeAsync` for all final results; null while `running`. Not more than 500 characters. |
| `Origin` | string? | `step-through` or null, as `ExecutionLogEntry.Origin`. |
| `HasVerboseEntry` | bool | True when a verbose entry with the same `Id` exists for this run. |
| `VerboseRootId` | string? | The id of the verbose root entry that contains this run (the queue root, or `Id` for a direct run). Null when `HasVerboseEntry` is false. |
| `RetentionExpiresUtc` | DateTimeOffset | Same formula as the verbose entry. Informative only; the cleanup uses the age. |

### State transitions

```text
(start call) ──► running ──► success | failure | cancelled   (finalize call)
                    │
                    └──► failure  (start sweep after a service restart;
                                   Message "The service stopped before the run ended.";
                                   EndedAtUtc = StartedAtUtc)
```

A one-call write (`LogSequenceExecutionAsync`) writes the final state directly, with `EndedAtUtc = StartedAtUtc`.

### Result rules for kind `sequence` (research R6)

For kind `queue`, the result is the finalize status (`success` or `failure`), and the message is the run summary.

| Input at finalize | Result | Message |
|---|---|---|
| status `success` | `success` | null |
| status `failure` and `CancellationReason` set | `cancelled` | run summary |
| status `failure` and context `Stopped` | `cancelled` | run summary |
| status `failure`, other | `failure` | `ReasonText` of the last step outcome with status `failure`; else the run summary; else null |

### Validation

- `Kind` is one of the two values. `Result` is one of the four values.
- `Kind = sequence` requires `SequenceId` and `SequenceName`.
- `QueueId` and `QueueName` are both null or both set.
- A broken JSON file is skipped at load, as in `FileExecutionLogRepository`.

## StandardLogQuery and StandardLogPage (new)

| Field | Type | Rule |
|---|---|---|
| `Kind` | string? | Default `sequence`. The API always uses `sequence`. `QueueMonitorService` uses `queue`. |
| `QueueId` | string? | Exact match. Used by `QueueMonitorService`. |
| `FilterObjectName` | string? | Contains match (no case) on `SequenceName` or `QueueName`. |
| `FilterStatus` | string? | `running`, `success`, `failure` (matches `failure` and `cancelled`), or `goalReached`. |
| `FilterTimestamp` | string? | Contains match on the local text of `StartedAtUtc`, as the verbose filter. |
| `Origin` | string? | Exact match (no case). |
| `PageSize` | int | Default 50, from 1 to 200. |
| `Cursor` | string? | Start index, as the verbose list. |

Sort: always `StartedAtUtc` descending, then `Id` descending. `StandardLogPage(Items, NextCursor)`.

## IStandardLogRepository (new)

```csharp
Task UpsertAsync(StandardLogEntry entry, CancellationToken ct = default);
Task<StandardLogEntry?> GetAsync(string id, CancellationToken ct = default);
Task<StandardLogPage> QueryAsync(StandardLogQuery query, CancellationToken ct = default);
Task<ExecutionLogCleanupResult> DeleteExpiredAsync(DateTimeOffset nowUtc, TimeSpan retention, CancellationToken ct = default);
Task<int> CloseAbandonedRunningAsync(DateTimeOffset processStartUtc, CancellationToken ct = default);
```

## ExecutionLogSettings (new)

File `<storageRoot>/config/execution-log-settings.json`.

| Field | Type | Rule |
|---|---|---|
| `VerboseEnabled` | bool | When the file does not exist or cannot be read: the configuration value `Service:ExecutionLogs:VerboseDefault` (default `false`). |
| `UpdatedAtUtc` | DateTimeOffset? | Set on each write. |

`IExecutionLogSettingsRepository`: `GetAsync` (cached after the first read) and `SaveAsync` (file write, then cache).

## ExecutionLogContext (changed)

| New field | Type | Set by |
|---|---|---|
| `OriginatingQueueName` | string? | `QueueExecutionService` (two firing contexts); copied by `SequenceExecutionService` to the child context. |
| `Stopped` | bool | `SequenceExecutionService.FinalizeAbandonedAsync` when the run was cancelled with no time limit. |
| `GoalReached` | bool | `SequenceExecutionService` finalize, from `res.IsGoalReached`. |

## Unchanged

- `ExecutionLogEntry` (the verbose entry) and its file format.
- `ExecutionLogRetentionPolicy` and `execution-log-policy.json`. One policy applies to the two stores.
