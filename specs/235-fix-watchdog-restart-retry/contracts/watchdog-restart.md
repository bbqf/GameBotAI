# Contract: Watchdog restart retry and stop reason (235)

The feature adds no REST endpoint. The external contract is the settings, the run log summary, the service log, and the alert.

## Settings

| Key | Type | Default | Range |
|-----|------|---------|-------|
| `GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_ATTEMPTS` | int | 3 | 1 to 10 (the first attempt included) |
| `GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_RETRY_DELAY_MS` | int (ms) | 60000 | 0 to 600000 |

Both keys are in the config snapshot defaults (`ConfigSnapshotService`) and apply at the next run start after a config apply.

## Run log summary (queue execution log, final entry)

| Stop reason | Final status | Summary |
|-------------|--------------|---------|
| `StoppedByWatchdog` (NEW) | `success` | `Queue '<name>' stopped by the device watchdog after <N> sequence(s) executed[, <F> failed].` |
| `StoppedManually` | `success` | `Queue '<name>' stopped manually after <N> sequence(s) executed[, <F> failed].` (unchanged) |
| `Failure` after the last attempt | `failure` | `Queue '<name>' failed: emulator instance ('<target>') could not be started: <reason>.` (unchanged text) |

## Service log (new events)

| Event ID | Level | Source | Message |
|----------|-------|--------|---------|
| 1147 | Warning | `QueueExecutionService` | `Queue {QueueId}: the emulator start of a watchdog restart failed (attempt {Attempt}/{MaxAttempts}): {Failure}.` |
| 1148 | Information | `QueueExecutionService` | `Queue {QueueId}: the watchdog restart tries the emulator start again in {DelayMs} ms (attempt {NextAttempt}/{MaxAttempts}).` |
| 1149 | Error | `QueueExecutionService` | `Queue {QueueId}: the watchdog restart could not start the emulator after {Attempts} attempt(s). The queue stops. The service sends the "recovery failed" alert.` |
| 7207 | Debug | `QueueDeviceWatchdogService` | `Queue {QueueId} device {Serial}: the run still starts its emulator. The watchdog does not restart it.` |

## Alert

- Kind: `QueueAlertKind.RecoveryFailed` (alert event status `recoveryFailed`).
- Text: `<red> <queue> : device recovery failed after <N> attempts` (current formatter).
- Sent once for each failed watchdog restart, after the last attempt. Not sent on success or on a cancel.

## Internal interface (`IQueueExecutionService`)

```csharp
/// Stops the run of the queue for the device watchdog (stop reason StoppedByWatchdog), waits for it
/// to end, and starts it again in QueueStartMode.WatchdogRestart. Returns the start outcome.
Task<QueueStartOutcome> RestartForWatchdogAsync(string queueId, CancellationToken ct = default);

/// True when the queue has a run that still tries to start its emulator.
bool IsStartingEmulator(string queueId);
```
