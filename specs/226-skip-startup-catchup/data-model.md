# Data Model: Skip Unnecessary Catch-Up Runs After a Service Restart

## QueueResumeState (new, `GameBot.Domain.Queues`)

The saved state of one queue run. One file for each queue. See `contracts/resume-state-file.md` for the JSON form.

| Field | Type | Rule |
|-------|------|------|
| `SchemaVersion` | int | Always 1. A different value makes the file not compatible. |
| `QueueId` | string | Must be the same as the queue ID of the file name. |
| `TemplateId` | string | The linked template of the run. A different template at restore makes the file not compatible. |
| `SavedAt` | DateTimeOffset | The local time of the save. The run uses it only in log lines. |
| `RunStartedAt` | DateTimeOffset | The anchor of relative-offset timers (FR-007c). |
| `OncePerRunPassDone` | bool | From `QueueRunSchedule.OncePerRunPassDone`. |
| `Entries` | list of `ResumeEntryState` | One item for each entry key that has consumed state. |
| `TimerFirings` | list of `ResumeBooking` | Pending self-reschedule Timer firings. |
| `OncePerRunFirings` | list of `ResumeBooking` | `PendingOncePerRun`, in order. |
| `NextCycleStartFirings` | list of `ResumeBooking` | `PendingNextCycleStart`, in order. Items with the `at-queue-start:` ID prefix are not saved. |
| `EveryStepInjections` | list of `ResumeBooking` | `EveryStepInjections` values. |
| `LiveSchedules` | list of `ResumeLiveSchedule` | `PendingLiveSchedules`. |
| `RunNextRequests` | list of `ResumeRunNext` | The run-next register, in order. |

## ResumeEntryState

| Field | Type | Rule |
|-------|------|------|
| `Key` | string | The stable entry key of `QueueRunPlan`. |
| `ScheduleSignature` | string | `<ScheduleType>|<TimerTimeOfDay HH:mm:ss or empty>|<TimerRelativeOffset c-format or empty>`. |
| `TimeOfDayFiredOn` | DateOnly? | The day the time-of-day timer last fired. |
| `DailyRetryDueAt` | DateTimeOffset? | Set together with `DailyRetryAttempt`, or both are null. |
| `DailyRetryAttempt` | int? | 0 or more. |
| `RelativeFired` | bool | The relative-offset timer fired in this run. |
| `OncePerRunDoneThisCycle` | bool | The once-per-run entry ran in the current cycle. |
| `RanThisRun` | bool | The entry ran outside the once-per-run pass (feature 184). Not restored for at-queue-start entries, because they run again. |

## ResumeBooking

| Field | Type | Rule |
|-------|------|------|
| `Id` | string | The booking ID. |
| `SequenceId` | string | Required. |
| `Option` | string | A `SelfRescheduleOption` name. |
| `FireAt` | DateTimeOffset? | Required for a Timer firing. |
| `EntryKey` | string? | `ParameterScope.EntryKey` of the booking scope, or null for the queue scope. |
| `Postponement` | object? | `RequestedAt`, `TargetSequenceId`, `TargetKind` of a smart postponement (feature 189), or null. |

`RunId` is not saved. A restored Timer firing has `RunId = null` (the rule of `RearmTimerFiring`).

## ResumeLiveSchedule

| Field | Type | Rule |
|-------|------|------|
| `SequenceId` | string | Required. |
| `FireAt` | DateTimeOffset | Required. |

## ResumeRunNext

| Field | Type | Rule |
|-------|------|------|
| `EntryId` | string | Required. Dropped at restore when the entry is not in the plan. |
| `SequenceId` | string | Required. |
| `RequestedAt` | DateTimeOffset | Required. |

## Restore rules

| Saved item | Condition at restore | Result |
|------------|----------------------|--------|
| `ResumeEntryState` | Key in the plan, same signature | Consumed state restored |
| `ResumeEntryState` | Key in the plan, other signature | Dropped (entry starts with no state) |
| `ResumeEntryState` | Key not in the plan | Dropped |
| `ResumeBooking` | `EntryKey` null | Restored, queue scope |
| `ResumeBooking` | `EntryKey` in the plan | Restored, scope of the entry |
| `ResumeBooking` | `EntryKey` not null and not in the plan | Dropped |
| `ResumeRunNext` | `EntryId` in the plan | Restored, scope of the entry |
| `ResumeRunNext` | `EntryId` not in the plan | Dropped |
| `ResumeLiveSchedule` | Always | Restored, queue scope |
| `RunStartedAt` | Always | Used as the run anchor |

Each dropped item writes one debug log line. Each skipped entry writes one information line (event 7311) with the next due time (FR-008).

## Skip decision (in memory, not saved)

For each entry at resume, one of: `RunNow` (due now or past), `WaitUntil(time)`, or `SkipDone(nextDue)`. Reason text: `saved state`, `run record (fallback)`, or `full catch-up`. The run uses it only for the log lines of event 7311.

## Lifecycle of the file

```text
Manual start ──> file deleted at start ──> new file at first save
Resume start ──> file read ──(valid)──> restore ──> file replaced at first save
                            └(not valid)──> fallback ──> file replaced at first save
Run ends, host runs ──> file deleted
Host stops ──> last save, file kept
Queue deleted ──> file deleted
```

## Changed existing types

- `AppConfig`: new `QueueResumeFallbackWindowMinutes` (int, 0 to 1440, default 60).
- `QueueRunSchedule`: new `CaptureEntryStates()`, `RestoreEntryState(...)`, `RestoreRunStartedAt` (through the constructor), and the event `Changed`.
- `QueueRunHandle`: new event `Changed`, raised by `AddTimerFiring`, `RearmTimerFiring`, `DrainDueTimerFirings`, `RemovePendingBookings`, `TryAddRunNext`, `TryTakeRunNext`, and the live schedule endpoint.
- `QueueRunHandle`: new property `InFlightBooking` (the booking that the loop took out of its register and fires now, or null). The capture adds it back to its register.
- `IQueueExecutionService`: new overload `StartAsync(string queueId, QueueStartMode mode, CancellationToken ct = default)`.
