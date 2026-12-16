# Research: Retry a failed watchdog restart (235)

## R-001 Where the retry occurs

- **Decision**: The retry occurs in the new run, around the emulator start step (`EnsureEmulatorBeforeSessionAsync`), only when the run started in the new mode `QueueStartMode.WatchdogRestart`.
- **Rationale**: `StartAsync` returns `Started` at once, and the emulator start fails about 5 min later inside `RunAsync`. A retry in the watchdog would need to follow the run to its end and start again, and the queue would go to Stopped between attempts. In the run, the queue stays Running, the device claim stays, and a stop by a person cancels the wait through the current run token.
- **Alternatives considered**:
  - Retry in `QueueDeviceWatchdogService`: it does not see the failure (the start is asynchronous), and the queue goes to Stopped between attempts. Rejected.
  - Retry in `EnsureEmulatorRunningActionHandler`: that handler is also the `ensure-emulator-running` sequence step, and the issue does not ask to change it. Rejected.

## R-002 What one attempt does

- **Decision**: One attempt is one call of the current emulator start step.
- **Rationale**: The handler launches a stopped instance and reboots an instance that runs but does not answer (`EnsureEmulatorRunningActionHandler`, lines 37 to 49). A second call is the correct retry. The manual start at 15:22 used the same step and booted each instance in about 30 s.

## R-003 Which failures to retry

- **Decision**: Retry `recovery_timed_out` and an unexpected exception. Do not retry `instance_not_found`. `platform_unsupported` and `control_unavailable` are neutral and do not fail the run (current behavior).
- **Rationale**: An instance that does not exist is a configuration fault. A wait does not repair it, but the operator must know, so the alert still goes out.

## R-004 Attempt count and delay

- **Decision**: Two new service settings: `GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_ATTEMPTS` (default 3, range 1 to 10) and `GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_RETRY_DELAY_MS` (default 60000, range 0 to 600000).
- **Rationale**: The watchdog settings are service settings (`GAMEBOT_QUEUE_DEVICE_WATCHDOG_*`), not queue settings. The per-queue `deviceRecovery` settings of feature 121 are often `none`, and they control a different action (a reboot while the run is live). With the defaults, the alert comes at most 17 min after the restart. In the incident, the queues stayed Stopped for 47 min.
- **Alternatives considered**: Use `deviceRecovery.maxAttempts` and `cooldownMs` of the queue. Rejected: a queue with `none` would get no retry, and the issue asks for a retry for each watchdog restart.

## R-005 The "recovery failed" alert

- **Decision**: Send `QueueAlertKind.RecoveryFailed` through `INotificationDispatcher.SendAlert`, with the count of attempts made, and record the delivery on the run handle (`handle.RecordNotification`), the same as `QueueDeviceRecoveryRunner`.
- **Rationale**: The issue names this alert. The text "device recovery failed after N attempts" already exists. The alert event writer and Telegram already know this kind.

## R-006 The watchdog stop reason

- **Decision**: Append `StoppedByWatchdog` to `QueueStopReason`. Add a marker on `QueueRunHandle`, set before the cancel, the same pattern as `StopRequestedByPolicy` (feature 087).
- **Rationale**: The cancel carries no cause. The marker is the current way to tell the causes apart. Append at the end so the current numbers do not change.

## R-007 The watchdog must not restart a run that is still in its emulator start

- **Decision**: Add `IsStartingEmulator` on the run handle and on `IQueueExecutionService`. The watchdog skips such a queue and clears its strikes.
- **Rationale**: With 3 attempts of up to 300 s each, the retries can take about 17 min. The watchdog cooldown is 10 min. Without the skip, the watchdog could stop the run during its retries and start a new run, which resets the attempt count. The flag is set for each start mode, so the watchdog also does not restart a manual start that still boots its emulator. That run fails on its own if the boot does not complete.

## R-008 Resume state

- **Decision**: `WatchdogRestart` acts as `Manual` for the resume state (delete at the start, no restore).
- **Rationale**: The watchdog uses `Manual` today. The fix must not change the resume behavior.

## R-009 Log event IDs

- **Decision**: `QueueExecutionLog` 1147 (attempt failed, Warning), 1148 (wait before the next attempt, Information), 1149 (all attempts failed, Error). `QueueDeviceWatchdogService` 7207 (skipped while the run starts its emulator, Debug).
- **Rationale**: These IDs are free in their ranges.
