# Research: Keep the queue resume state on a watchdog restart and on a service stop

## R-001. Field evidence

- **Decision**: The two defects of the spec are the causes. No other cause is in scope.
- **Rationale**: The run logs of the bot PC (`data/standard-logs`) show:
  - 2026-12-16 06:46:07: four runs end "stopped manually" (the service stop of the update; version 1.13.12 had no `StoppedByWatchdog`). 06:46:11: four resumed runs start. 06:49:11, 06:59:15, 07:09:18: the four runs stop and start again in the same process. This is the watchdog: 3 failed probes at 60 s after the start, then the 10-minute cooldown. After 06:49, each queue runs all once-per-run sequences again.
  - 2026-12-19 16:40: update to 1.13.13. Only "Farm-2" writes its end entry at 16:40:44. At 16:41:40 the new service marks the three other runs with "The service stopped before the run ended." The resume after this update works (only due sequences run).
  - 2026-12-19 18:07:56: "Exo" is "stopped by the device watchdog" and does the full catch-up.
- **Alternatives considered**: A defect in the resume store or in the update coordinator. Rejected: the state files exist and are current, and the update coordinator calls `StopApplication()` before it stops the queues, as designed.

## R-002. How a watchdog restart reads the state

- **Decision**: Treat `WatchdogRestart` as `Resume` for the resume state: no delete at start, load, restore or fallback.
- **Rationale**: The goal of both modes is "the queue run continues". The restore code of feature 226 already handles all state parts (entry state, bookings, live schedules, run-next requests, daily retries, partial once-per-run pass). One code path gives one set of tests.
- **Alternatives considered**: Keep the old run's schedule object in memory and give it to the new run. Rejected: it needs a new path from the watchdog to the run, and the file path is already tested.

## R-003. Which run ends keep the file

- **Decision**: Keep the file when the host stops or when the reason is `StoppedByWatchdog`. Delete it for each other end while the host runs.
- **Rationale**: The stop reason `StoppedByWatchdog` (feature 235) is set on the handle before the cancel, so the run knows it in its `finally`. `Failure` after all emulator attempts deletes the file, because the queue then stays Stopped and a later start is manual.
- **Alternatives considered**: Never delete at run end, and delete only at a manual start. Rejected: it changes the behavior of feature 226 for a completed or failed run, and a stale file could confuse a later resume.

## R-004. How to wait for the runs at a service stop

- **Decision**: A new `IHostedService` (`QueueShutdownService`), registered last, whose `StopAsync` cancels and awaits the registered runs with the host shutdown token.
- **Rationale**: The host calls `StopAsync` of each hosted service in reverse order of registration, before `WaitForShutdownAsync` returns and before `app.DisposeAsync()`. The token of `StopAsync` cancels at `HostOptions.ShutdownTimeout` (30 s default), which gives the time limit. Registered last, it stops first, so the services that the run end needs (notification worker, alert writer) still run.
- **Alternatives considered**:
  - Wait in `Program.cs` before `DisposeAsync`. Rejected: it runs after the other hosted services stopped, and the integration test host does not run `Program.cs` the same way.
  - Make the queue engine itself a hosted service. Rejected: it would build the whole queue-execution graph at start (FR-009).
  - Use `IHostApplicationLifetime.ApplicationStopping.Register`. Rejected: a callback cannot be awaited by the host.

## R-005. Lazy queue engine at stop

- **Decision**: The shutdown service reads `IQueueRunRegistry.Snapshot()` first, and resolves `IQueueExecutionService` only when a run is registered.
- **Rationale**: The registry has no dependencies. A run can be registered only through `QueueExecutionService`, so an empty registry means that the engine is not needed.

## R-006. A start that is in progress at the stop

- **Decision**: No special handling.
- **Rationale**: `StartAsync` registers the handle before it sets `RunTask` (default `Task.CompletedTask`). A snapshot at that moment sees a completed task and does not wait. The run then starts with a cancelled linked token, ends at once, and keeps the record and the file because the host stops. The worst case is the current behavior (the next start marks the run). The window is a few milliseconds.

## R-007. Update stopper and shutdown wait together

- **Decision**: Keep `UpdateQueueStopper` as it is.
- **Rationale**: `StopAsync` of the engine and `StopAllForShutdownAsync` both cancel the same `Cts` and await the same `RunTask`. `CancelAsync` on a cancelled source does nothing, and a disposed source is caught.

## R-008. The watchdog during the shutdown wait

- **Decision**: No special handling.
- **Rationale**: The watchdog is a `BackgroundService` registered before `QueueShutdownService`, so it stops after it. During the wait it can call `RestartForWatchdogAsync`. The old run ends (the host stops, so the file and the record stay). The new run is linked to the host stopping token, which is already cancelled, so it ends at once and also keeps the file and the record. The next service start resumes the queue.
- **Alternatives considered**: Stop the watchdog first. Rejected: it needs a change of the registration order of the watchdog, and the result is the same.
