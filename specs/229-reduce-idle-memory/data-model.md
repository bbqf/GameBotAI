# Data Model: Reduce the idle memory of the service

**Feature**: 229-reduce-idle-memory

The files on disk do not change (FR-009). This feature adds in-memory types only.

## ExecutionLogSummary (new, in memory)

One summary for each execution log file. The execution log store keeps all summaries in a dictionary with the key `Id` (comparer `OrdinalIgnoreCase`).

| Field | Type | Source in `ExecutionLogEntry` | Used by |
|---|---|---|---|
| `Id` | `string` | `Id` | key, page read, file name |
| `TimestampUtc` | `DateTimeOffset` | `TimestampUtc` | time filter, time sort, retention age, start sweep |
| `FinalStatus` | `string` | `FinalStatus` | status filter and sort, retention ("running" is kept), start sweep |
| `ObjectType` | `string` | `ObjectRef.ObjectType` | object type filter |
| `ObjectId` | `string` | `ObjectRef.ObjectId` | object id filter |
| `DisplayNameSnapshot` | `string` | `ObjectRef.DisplayNameSnapshot` | object name filter and sort |
| `RootExecutionId` | `string` | `Hierarchy.RootExecutionId` | subtree search |
| `ParentExecutionId` | `string?` | `Hierarchy.ParentExecutionId` | "roots only" filter |
| `Origin` | `string?` | `Origin` | origin filter |

**Rules**:

- `ExecutionLogSummary.From(ExecutionLogEntry)` makes a summary from a full entry. `AddAsync`, `UpsertAsync`, and `CloseAbandonedRunningAsync` use it.
- The store puts the repeated values (`FinalStatus`, `ObjectType`, `ObjectId`, `DisplayNameSnapshot`, `Origin`, `RootExecutionId`) through a string pool. Equal values then use one string instance.
- A summary has no `Details`, `StepOutcomes`, `Summary` text, or `Navigation`.

**State transitions**: A summary follows its file.

- A write of a file (`AddAsync`, `UpsertAsync`) sets the summary.
- The start sweep changes `FinalStatus` from `running` to `failure` for an abandoned run.
- A delete of a file (retention) removes the summary.
- A page read or a subtree read that finds no file, or a damaged file, removes the summary.

## ExecutionLogSummaryFile (new, for start load only)

A JSON read type with the same property names as the stored file. It has only the properties of `ExecutionLogSummary`, plus the nested `objectRef` and `hierarchy` objects. `System.Text.Json` skips all other properties of the file. The store converts it to an `ExecutionLogSummary` at once and does not keep it.

A file with no `id`, no `objectRef`, or no `hierarchy` is not valid. The store skips it, the same as a file with a JSON error now.

## StandardLogEntry store (changed)

The type `StandardLogEntry` does not change. The store keeps the entries in a `Dictionary<string, StandardLogEntry>` with the key `Id` in place of an `ImmutableArray`. An upsert sets one item. `GetAsync` is a dictionary look-up.

## SessionCaptureLoop state (changed)

| Field | Type | Meaning |
|---|---|---|
| `_lastRequestTicks` | `long` | The time of the last frame request (`Environment.TickCount64`). `Touch()` sets it. |
| `_activityLeases` | `int` | The number of open activity leases. The loop does not pause while it is more than 0. |
| `_paused` | `int` (0 or 1) | 1 while the loop waits for a signal. |
| `_wake` | `SemaphoreSlim(0, 1)` | The signal that ends a pause. |
| `_idleStopMs` | `int` | The idle time before a pause. 0 means "never pause". |

**State transitions**:

```text
Running --(no request and no lease for idleStopMs)--> Paused
  on enter Paused: release frame, dispose bitmap, tracker.LoopStopped, log "paused"
Paused --(Touch() or AcquireActivity())--> Running
  on enter Running: tracker.LoopStarted, log "resumed", capture at once
Running/Paused --(StopCapture or Dispose)--> Stopped
```

## AppConfig (changed)

| Property | Type | Default | Environment variable | Rule |
|---|---|---|---|---|
| `CaptureIdleStopSeconds` | `int` | 60 | `GAMEBOT_CAPTURE_IDLE_STOP_SECONDS` | 0 turns off the pause. A negative value or a value that is not a number gives 60. |

## MemoryMetrics (new, API response)

See `contracts/memory-metrics.md`.
