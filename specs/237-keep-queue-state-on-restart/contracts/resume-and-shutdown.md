# Contract: Resume state on a watchdog restart, and the service stop wait

This feature has no HTTP API change. The contract is the internal interface, the file rules, and the log events.

## Internal interfaces

```csharp
internal interface IQueueRunRegistry {
  // ...current members...

  /// <summary>Gives the run handles that are registered now (feature 237).</summary>
  IReadOnlyList<QueueRunHandle> Snapshot();
}

internal interface IQueueExecutionService {
  // ...current members...

  /// <summary>
  /// Cancels each queue run that is registered now and waits until each run ended, or until <paramref name="ct"/>
  /// cancels (feature 237). Returns the IDs of the queues whose run did not end. Never throws for a run fault.
  /// </summary>
  Task<IReadOnlyList<string>> StopAllForShutdownAsync(CancellationToken ct);
}
```

## File rules

See [data-model.md](../data-model.md), "Rules at the start of a run" and "Rules at the end of a run".

## Log events

### Changed (the start mode is added; the IDs and levels do not change)

| ID | Level | New text |
|----|-------|----------|
| 7310 | Information | `Queue {QueueId} resume ({Mode}): the saved state of {SavedAt:u} is used: {Restored} entry states and {Bookings} bookings restored.` |
| 7311 | Information | `Queue {QueueId} resume ({Mode}): entry {EntryKey} (sequence {SequenceId}) is done ({Reason}); next due {NextDue}.` |
| 7312 | Warning | `Queue {QueueId} resume ({Mode}): the saved state is missing, damaged, or not compatible ({Detail}); the run uses the run records.` |
| 7313 | Information | `Queue {QueueId} resume ({Mode}): the run records mark {Count} entries as done.` |
| 7314 | Warning | `Queue {QueueId} resume ({Mode}): the run records could not be read; the run does the full catch-up.` |
| 7316 | Debug | `Queue {QueueId} resume ({Mode}): dropped {Item} {Id}, because {Reason}.` |

`{Mode}` is `Resume` or `WatchdogRestart`.

### New (`QueueShutdownService`)

| ID | Level | Text |
|----|-------|------|
| 7320 | Information | `Service stop: waiting for {Count} queue run(s) to end.` |
| 7321 | Warning | `Service stop: the run of queue {QueueId} did not end in the shutdown time limit.` |
| 7322 | Warning | `Service stop: the wait for the queue runs failed.` |

## Time limit

The wait ends at the host shutdown time limit (`HostOptions.ShutdownTimeout`, 30 s default). No new setting.
