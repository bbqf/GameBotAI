# Data Model: Keep the queue resume state on a watchdog restart and on a service stop

No stored format changes. The feature changes when the current files are kept, deleted, and read.

## Resume state file (feature 226)

`data/queue-resume-state/<queueId>.json`, one file for each queue. Format and schema version do not change.

### Rules at the start of a run

| Start mode | Delete the file at start | Read the file |
|------------|--------------------------|---------------|
| `Manual` (person, API, managed gamepack update) | Yes | No |
| `Resume` (resume pass after a service start) | No | Yes, with the run-record fallback |
| `WatchdogRestart` (device watchdog) | **No** (was: yes) | **Yes, with the run-record fallback** (was: no) |

### Rules at the end of a run

| End | Last save | Delete the file |
|-----|-----------|-----------------|
| Host stops (any reason) | Yes | No |
| `StoppedByWatchdog` while the host runs | **Yes** (was: no) | **No** (was: yes) |
| `CompletedFullRun`, `Failure`, `StoppedManually`, `StoppedByFailurePolicy` while the host runs | No | Yes |

## Running-queue record (feature 098)

`data/queue-run-state.json`. No change. A watchdog stop clears the record of the queue, and the new start records it again. A host stop keeps it.

## Run handle registry

In memory only. New read operation `Snapshot()`: the list of the run handles that are registered now.

## State transitions of one queue at a watchdog restart

```text
Running (run A) --watchdog marks + cancels--> run A ends with StoppedByWatchdog
   run A: last save of the state file, file stays, running record cleared
--> StartAsync(WatchdogRestart) --> Running (run B)
   run B: running record set, no delete, reads the file, restores the schedule
```

## State transitions of one queue at a service stop

```text
Running --host stopping token cancels the run--> QueueShutdownService waits for the run task
   run: last save, file stays, running record stays, end entry in the run log, session stopped
--> host disposes the services --> process exits
```
