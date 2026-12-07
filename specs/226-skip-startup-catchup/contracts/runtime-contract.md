# Contract: Start Mode, Configuration, and Log Events

## Start mode

```csharp
public enum QueueStartMode { Manual, Resume }

Task<QueueStartOutcome> StartAsync(string queueId, CancellationToken ct = default);           // = Manual
Task<QueueStartOutcome> StartAsync(string queueId, QueueStartMode mode, CancellationToken ct = default);
```

- `Manual`: the run does not read the resume state file. It deletes the file at start, and the first save writes a new file. The behavior is the same as before this feature (FR-007b, FR-011).
- `Resume`: only `QueueResumeOnStartupService` uses it. The run reads the file after the at-queue-start pass, and restores it or uses the fallback.
- The REST start endpoint (`POST /api/queues/{id}/start`) always uses `Manual`. The REST API does not change.

## Configuration

| Name | Type | Range | Default | Meaning |
|------|------|-------|---------|---------|
| `GAMEBOT_QUEUE_RESUME_FALLBACK_WINDOW_MINUTES` | int | 0 to 1440 | 60 | In the fallback, a once-per-run entry whose sequence ended with `success` or `goalReached` in this window is done. 0 turns off this rule. A value out of range or not a number uses the default. |

## Log events

All events use the category `GameBot.Service.Services.QueueExecution.QueueExecutionService`.

| ID | Level | Message |
|----|-------|---------|
| 7310 | Information | `Queue {QueueId} resumed from the saved state of {SavedAt}: {Restored} entry states and {Bookings} bookings restored.` |
| 7311 | Information | `Queue {QueueId} resume: entry {EntryKey} (sequence {SequenceId}) is done ({Reason}); next due {NextDue}.` |
| 7312 | Warning | `Queue {QueueId} resume: the saved state is missing, damaged, or not compatible ({Detail}); the run uses the run records.` |
| 7313 | Information | `Queue {QueueId} resume: the run records mark {Count} entries as done.` |
| 7314 | Warning | `Queue {QueueId} resume: the run records could not be read; the run does the full catch-up.` |
| 7315 | Warning | `Queue {QueueId}: the resume state could not be saved.` (with the exception) |
| 7316 | Debug | `Queue {QueueId} resume: dropped {Item} {Id}, because {Reason}.` |

`{Reason}` of 7311 is `saved state` or `run record`. `{NextDue}` is the next due time from `QueueRunSchedule` (the same value as the monitor), or `none` when the entry has no next due time in this run.

## Monitor

No contract change. The monitor reads `QueueRunSchedule` and the handle registers, so it shows the restored next due times (FR-009).
