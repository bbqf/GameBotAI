# Data Model: Retry a failed watchdog restart (235)

No persisted data changes. The changes are in-memory types and service settings.

## QueueStopReason (enum, `GameBot.Domain.Queues`)

| Value | Number | Change |
|-------|--------|--------|
| `CompletedFullRun` | 0 | none |
| `StoppedManually` | 1 | none. Now only a stop by a person or the API. |
| `Failure` | 2 | none |
| `StoppedByFailurePolicy` | 3 | none |
| `StoppedByWatchdog` | 4 | NEW. The device watchdog stopped the run to restart it. |

## QueueStartMode (enum, `GameBot.Service.Services.QueueExecution`)

| Value | Change | Resume state | Emulator start retry |
|-------|--------|--------------|----------------------|
| `Manual` | none | delete at start | no (1 attempt) |
| `Resume` | none | restore | no (1 attempt) |
| `WatchdogRestart` | NEW | delete at start (same as `Manual`) | yes (up to the maximum) |

## QueueRunHandle (in-memory run state)

| Member | Type | Rule |
|--------|------|------|
| `StopRequestedByWatchdog` | bool (read) | True after `MarkStopRequestedByWatchdog()`. Under the policy lock. |
| `MarkStopRequestedByWatchdog()` | method | Set BEFORE the cancel. |
| `IsStartingEmulator` | bool (volatile) | True from the first emulator start attempt to the end of the retry loop (success, failure, or cancel). |

Stop reason of a cancel: `StopRequestedByPolicy` gives `StoppedByFailurePolicy`. Else `StopRequestedByWatchdog` gives `StoppedByWatchdog`. Else `StoppedManually`.

## Watchdog start attempt (transient, in the run)

| Field | Rule |
|-------|------|
| Attempt number | 1 to the maximum |
| Result | Success (the step returns no failure, or a neutral result), or a failure text `emulator instance ('<target>') could not be started: <reasonCode or exception message>` |
| Next step | Success: bind the session. Failure with `instance_not_found`, or last attempt: send the alert and end the run with `Failure`. Else: wait for the delay and try again. |

State flow of a `WatchdogRestart` run:

```text
Running(emulator start, attempt 1)
  -> success -> Running(session bound) -> usual run
  -> failure, retryable, attempt < max -> wait delay -> attempt + 1
  -> failure, not retryable or attempt == max -> alert RecoveryFailed -> Stopped(Failure)
  -> cancel (person, API, delete, shutdown) -> Stopped(StoppedManually), no alert
```

## AppConfig (service settings)

| Property | Env var | Default | Range |
|----------|---------|---------|-------|
| `QueueDeviceWatchdogStartAttempts` | `GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_ATTEMPTS` | 3 | 1 to 10 |
| `QueueDeviceWatchdogStartRetryDelayMs` | `GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_RETRY_DELAY_MS` | 60000 | 0 to 600000 |

Normalize rules: `NormalizeQueueDeviceWatchdogStartAttempts(int?)`: null or < 1 gives 3; > 10 gives 10. `NormalizeQueueDeviceWatchdogStartRetryDelayMs(int?)`: null gives 60000; < 0 gives 0; > 600000 gives 600000.
