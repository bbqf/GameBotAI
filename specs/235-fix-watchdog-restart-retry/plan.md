# Implementation Plan: Retry a failed watchdog restart, and give a watchdog stop its own reason

**Branch**: `235-fix-watchdog-restart-retry` | **Date**: 2026-12-16 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/235-fix-watchdog-restart-retry/spec.md` (issue #474, B-054)

## Summary

The device watchdog stops and starts a queue run when the emulator does not answer ADB. When the emulator start of the new run fails, the run ends and the queue stays Stopped with no alert. Also, the watchdog stop is logged as "stopped manually".

The fix has three parts:

1. A new start mode `QueueStartMode.WatchdogRestart`. In this mode, the run tries the emulator start step (`EnsureEmulatorBeforeSessionAsync`) again after a delay, for a bounded number of attempts. The run stays Running and keeps its device claim during the attempts.
2. When the last attempt fails, the run sends one `QueueAlertKind.RecoveryFailed` alert with the count of attempts, then ends with `Failure`.
3. A new stop reason `QueueStopReason.StoppedByWatchdog`. The watchdog calls a new method `RestartForWatchdogAsync`. This method marks the handle, cancels the run, waits for it to end, and starts the queue in `WatchdogRestart` mode. The run summary says "stopped by the device watchdog".

The watchdog also skips a queue whose run still starts its emulator (`IsStartingEmulator`), so it does not restart a run that does the recovery already.

## Technical Context

**Language/Version**: C# 13 / .NET 9 (`src/GameBot.Service`, `src/GameBot.Domain`)
**Primary Dependencies**: ASP.NET Core hosted services, `Microsoft.Extensions.Logging` source-generated logs, `TimeProvider`
**Storage**: N/A (no new persisted data; two new service settings in the config snapshot)
**Testing**: xUnit + FluentAssertions, `FakeTimeProvider` (`tests/unit`)
**Target Platform**: Windows service host (LDPlayer emulators)
**Project Type**: Web service (backend only; no web UI change)
**Performance Goals**: No change to hot paths. The retry adds only a timed wait between attempts. With the defaults, the alert comes about 17 min after the restart (3 x `EmulatorBootWaitMs` of 300 s + 2 x 60 s, plus the time of the emulator start commands).
**Constraints**: Do not change `EmulatorBootWaitMs`, the ADB probe, or the capture-stall detection. Do not retry a start by a person, the API, or the resume pass.
**Scale/Scope**: One run per queue; 4 to 10 queues for each host.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature does not change the web UI. No phone support level applies.

| Gate | Status | Note |
|------|--------|------|
| I. Code quality | PASS | The retry loop goes into small private methods (each under ~50 lines). New public members get XML docs. No new dependencies. |
| II. Testing | PASS | Tests that fail before the fix come first: a watchdog restart whose first start fails must retry (unit, `QueueExecutionServiceTests`); the watchdog stop must give `StoppedByWatchdog`; the watchdog must call `RestartForWatchdogAsync` and skip a run that starts its emulator. All tests use `FakeTimeProvider`, so no real waits. |
| III. UX consistency | PASS | Log texts and the run summary follow the current style. The alert uses the current "device recovery failed after N attempts" text. |
| IV. Performance | PASS | No hot-path change. Perf note: the only cost is a timed wait. |
| V. Living documentation | PASS | Update `docs/architecture.md` (start modes, stop reasons, watchdog settings) and its "Last reviewed" date. Add the spec to `specs/STATUS.md`. Add a CHANGELOG entry. |
| VI. STE | PASS | All new text in STE. |
| Version bump | PASS | Phase 2 raises `patch` in `installer/versioning/version.override.json` before the push. |

## Project Structure

### Documentation (this feature)

```text
specs/235-fix-watchdog-restart-retry/
├── plan.md              # This file
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/
│   └── watchdog-restart.md   # Settings, stop reason, log and alert contract
├── checklists/
│   └── requirements.md
└── tasks.md             # Phase 2 output (/speckit-tasks)
```

### Source Code (repository root)

```text
src/GameBot.Domain/
├── Queues/QueueStopReason.cs                 # + StoppedByWatchdog (appended)
└── Config/AppConfig.cs                       # + QueueDeviceWatchdogStartAttempts, QueueDeviceWatchdogStartRetryDelayMs, Normalize* helpers

src/GameBot.Service/
├── GameBotServiceSetup.cs                    # bind the two new env vars
├── Services/ConfigSnapshotService.cs         # defaults of the two new keys
├── Services/IConfigApplier.cs                # apply the two new keys
├── Hosted/QueueDeviceWatchdogService.cs      # call RestartForWatchdogAsync; skip IsStartingEmulator; new log 7207
└── Services/QueueExecution/
    ├── QueueStartMode.cs                     # + WatchdogRestart
    ├── IQueueExecutionService.cs             # + RestartForWatchdogAsync, IsStartingEmulator
    ├── QueueRunHandle.cs                     # + StopRequestedByWatchdog / MarkStopRequestedByWatchdog, IsStartingEmulator flag
    └── QueueExecutionService.cs              # retry loop, alert, attribution, summary text, logs 1147-1149

tests/unit/
├── Queues/QueueExecutionServiceTests.cs      # retry, alert, stop reason, manual start unchanged
├── Queues/QueueDeviceWatchdogServiceTests.cs # restart call, skip while the run starts its emulator
├── Queues/QueueResumeOnStartupServiceTests.cs # fake: new interface members
├── Updates/UpdateQueueStopperTests.cs        # fake: new interface members
└── Config/ (or the current AppConfig tests)  # normalize helpers

tests/integration/Updates/UpdateFlowIntegrationTests.cs  # fake: new interface members
tests/contract/Queues/QueueRunNextApiContractTests.cs    # fake: new interface members

docs/architecture.md, specs/STATUS.md, CHANGELOG.md
```

**Structure Decision**: Backend only. The change stays in the queue execution service, the watchdog hosted service, the domain enum, and the app config. No API or UI change.

## Design

### D1. Start mode `WatchdogRestart`

- Append `WatchdogRestart` to `QueueStartMode`. For the resume state it acts the same as `Manual`: the run deletes the old resume file at the start and does not restore it. (The watchdog uses `Manual` today, so this keeps the current resume behavior.) Change the check `mode == QueueStartMode.Manual` at the resume-state delete to `mode != QueueStartMode.Resume`.

### D2. Retry loop in the run

- Replace the single call of `EnsureEmulatorBeforeSessionAsync` in `RunAsync` with `EnsureEmulatorWithRetryAsync(queue, handle, mode, ct)`.
- Set `handle.IsStartingEmulator = true` before the first attempt, and `false` after the loop (in a `finally`). This is for each mode.
- For a mode other than `WatchdogRestart`, make one attempt only, with the current behavior (an exception goes up as today).
- For `WatchdogRestart`:
  - `maxAttempts = AppConfig.NormalizeQueueDeviceWatchdogStartAttempts(_config.QueueDeviceWatchdogStartAttempts)`; `delay = AppConfig.NormalizeQueueDeviceWatchdogStartRetryDelayMs(_config.QueueDeviceWatchdogStartRetryDelayMs)`.
  - Loop `attempt = 1..maxAttempts`: call `EnsureEmulatorBeforeSessionAsync`. A null result is a success: return null. An `OperationCanceledException` goes up (the outer catch gives the stop reason). Another exception is a failed attempt with the text `emulator instance ('<target>') could not be started: <message>`.
  - On a failed attempt, log `WatchdogStartAttemptFailed` (1147) with attempt, max, and the failure text.
  - If the result code is `instance_not_found`, or `attempt == maxAttempts`, stop the loop. Else log `WatchdogStartRetryWait` (1148) and `await Task.Delay(delay, _timeProvider, ct)`.
  - After the loop fails, log `WatchdogStartGaveUp` (1149) and send the alert (D3). Return the last failure text.
- `EnsureEmulatorBeforeSessionAsync` returns a private `readonly record struct EmulatorStartResult(string? Failure, string? ReasonCode)`. `Failure` is null on success or on a neutral result. The loop reads `ReasonCode` to find `instance_not_found`.

### D3. "Recovery failed" alert

- `_notifications?.SendAlert(new QueueAlert(queue.Id, QueueAlertKind.RecoveryFailed, null, _timeProvider.GetLocalNow(), attempts, (at, ok, error) => handle.RecordNotification(at, ok, error)))`.
- `attempts` is the count of attempts made (it is less than the maximum after `instance_not_found`).
- The alert goes out once, at the end of the loop, only on the failure path. A cancel throws before this point, so no alert goes out.
- The alert does not depend on `queue.DeviceRecovery`.

### D4. Stop reason `StoppedByWatchdog`

- Append `StoppedByWatchdog` to `QueueStopReason` (current numbers do not change).
- `QueueRunHandle`: add `StopRequestedByWatchdog` and `MarkStopRequestedByWatchdog()` under the same lock as the policy marker.
- `AttributeCancellation`: policy marker first, then watchdog marker, else `StoppedManually`.
- `BuildSummary`: add `StoppedByWatchdog => "Queue '<name>' stopped by the device watchdog after N sequence(s) executed<failedNote>."`. The final status is `success` (the same as a manual stop).

### D5. Interface and watchdog

- `IQueueExecutionService`:
  - `Task<QueueStartOutcome> RestartForWatchdogAsync(string queueId, CancellationToken ct = default)`: when a run exists, mark it (`MarkStopRequestedByWatchdog`), cancel it, and wait for it to end (the same as `StopAsync`). Then call `StartAsync(queueId, QueueStartMode.WatchdogRestart, ct)` and return its outcome.
  - `bool IsStartingEmulator(string queueId)`: true when a run exists and its handle has `IsStartingEmulator == true`.
- `QueueDeviceWatchdogService.SweepAsync`: after the `IsRunning` check, if `execution.IsStartingEmulator(queue.Id)`, remove the strikes, log `SkippedWhileStarting` (7207, Debug), and continue. Replace the `StopAsync` + `StartAsync` pair with one `RestartForWatchdogAsync` call.
- Update the five test fakes of `IQueueExecutionService` with the two new members.

### D6. Settings

| Key | AppConfig property | Default | Range | Invalid value |
|-----|-------------------|---------|-------|---------------|
| `GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_ATTEMPTS` | `QueueDeviceWatchdogStartAttempts` | 3 | 1 to 10 | not set, not a number, or < 1 gives 3; > 10 gives 10 |
| `GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_RETRY_DELAY_MS` | `QueueDeviceWatchdogStartRetryDelayMs` | 60000 | 0 to 600000 | not set or not a number gives 60000; < 0 gives 0; > 600000 gives 600000 |

- `AppConfig.NormalizeQueueDeviceWatchdogStartAttempts(int?)` and `AppConfig.NormalizeQueueDeviceWatchdogStartRetryDelayMs(int?)` hold the clamp rules. `GameBotServiceSetup`, `IConfigApplier`, and the run use them. `ConfigSnapshotService` gets the two defaults.

## Complexity Tracking

No constitution violations.
