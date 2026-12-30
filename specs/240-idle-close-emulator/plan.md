# Implementation Plan: Close the emulator during a long idle time

**Branch**: `240-idle-close-emulator` | **Date**: 2026-12-30 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/240-idle-close-emulator/spec.md`

## Summary

A queue with "pause when idle" on closes its emulator when the next task is more than 20 minutes away. It starts the
emulator again when a task is due.

- **Run loop**: the idle part of the loop gets a second hold, the idle close. A mark on the run handle tells all other
  parts that GameBot closed the emulator. The liveness gate of the loop starts the emulator before the first due task.
- **Device monitoring**: the liveness watch and the device watchdog do nothing while the mark is set.
- **Setting**: one stored value for the service, with `GET` and `PUT /api/emulators/idle-close`. It is not a service
  parameter, so the Configuration page does not show it.

## Technical Context

**Language/Version**: C# on .NET 9
**Primary Dependencies**: ASP.NET Core minimal API, Swashbuckle. No new dependency
**Storage**: One JSON file, `<data>\emulators\idle-close.json`, written with `AtomicFileWriter`
**Testing**: xUnit with FluentAssertions (unit, integration, contract), with `FakeTimeProvider` and `FakeEmulatorProvider`
**Target Platform**: Windows service with LDPlayer
**Project Type**: Web application (service and web UI). The web UI does not change
**Performance Goals**: The emulator is closed in less than 1 minute after the queue goes idle (SC-001). The idle close
polls each 250 ms, as the idle pause does now, and does no ADB call. The setting is read one time for each idle pause
**Constraints**: No change for queues with "pause when idle" off. No change of the task order. API changes only add
fields and routes
**Scale/Scope**: About 10 queues and 10 emulators; about 18 source files

No NEEDS CLARIFICATION item is open.

## Constitution Check

*GATE: Passed before Phase 0. Checked again after Phase 1: passed.*

| Principle | Result |
|---|---|
| I. Code quality | Pass. The decision and the close are in the new class `QueueIdleEmulatorCloser`. The shared start code of the watchdog restart is reused, not copied. Functions stay under 50 lines. Public members get XML comments |
| II. Tests | Pass. Unit tests cover the decision, the hold, the start, the failed start, and the store. Contract tests cover the route. Coverage of the touched areas stays at 80% of the lines and 70% of the branches or more. Test names have no underscores |
| III. UX consistency | Pass. The web UI does not change, so no phone support level applies. The error of the API tells the permitted range |
| IV. Performance | Pass. See the goals above. The run loop is not a hot path |
| V. Living documentation | Pass. `docs/architecture.md` (with a new "Last reviewed" date), `CHANGELOG.md`, `specs/STATUS.md`, and the Status lines of the specs 073 and 106 are tasks |
| VI. Simplified Technical English | Pass. All artifacts, log messages, and API texts use STE |
| Shard balance, version bump | Tasks in the last phase |

If `build` or a required `test` run fails, the work stops until the failure is fixed.

## Design

The IDs R-001 to R-014 refer to [research.md](research.md).

### D1: Setting (domain and API)

- `IIdleCloseSettingsStore` with `ReadMinutes()` and `SaveMinutes(int)`. `FileIdleCloseSettingsStore` follows
  `FileRecommendedSettingsStore`: one lock, an atomic write, and the default for a missing or damaged file (R-008).
- `IdleCloseSettings` holds the constants: default 20, minimum 0, maximum 1440.
- `GET` and `PUT /api/emulators/idle-close` in `EmulatorEndpoints`. The new class `IdleCloseSettingsService` checks the
  value, saves it, and writes the change to the service log. The body member is a `JsonElement`, so that a text or a
  fraction also gets the answer with the range (contracts/api.md).

### D2: Mark on the run handle

`QueueRunHandle` gets the idle close register (data-model, section 2) with `EnterIdleClose`, `ClearIdleClose`,
`IsEmulatorIdleClosed`, `IdleCloseGap`, `ScheduleNextIdleStart`, `NextIdleStartAt`, and `TryClaimIdleStartAlert`. One lock protects it.
The end of the run clears it.

### D3: Decision and close

`QueueIdleEmulatorCloser` has two functions:

- `CanClose(queue, handle, gap)` applies the rules of R-003 and gives the target, or null.
- `CloseAsync(target, ct)` calls `IEmulatorProvider.StopAsync`. It gives true when the instance is stopped. An error of
  the provider gives false. A cancel is not caught.

The class is an optional last parameter of the `QueueExecutionService` constructor. Without it, the queue does only the
usual idle pause. Thus the test harnesses stay valid.

### D4: Idle part of the run loop

The loop makes these checks in this order after an iteration with no due task:

1. The mark is set and a next task exists: do the idle close hold again, with no new close. The checks of the threshold
   and of the session do not apply, because there is no session.
2. The current conditions of the idle pause apply: ask `CanClose`. When it gives a target, close the emulator (steps
   below). When it gives null, or the close fails, do the usual idle pause.
3. All other cases: wait one poll interval, as now.

The close does these steps:

1. Show the idle pause (`EnterIdlePause`), and set the mark.
2. Stop the instance. On a failure, clear the mark, write event 1181, and do the usual idle pause. An emulator that
   closes later can then cause a run restart. The spec accepts this risk.
3. Stop the capture and the session, and set `handle.SessionId` to null, under `SessionBindLock` (R-004).
4. Reset the fault episode with an `unknown` report, and write event 1180.

The hold waits as the idle pause does. It sends no HOME key and does not bring the game to the front. It ends when a
task is due, on a pause request, on a waiting template change, or on a stop. The mark stays set in all these cases.

### D5: Start before a due task

`HoldIfNotLiveAsync` is the one gate that each firing group passes. It gets a new first step: when the mark is set, call
`TryReopenEmulatorAsync`. When the result is false, hold the firing (`held = true`, `holdReport = NoSessionReport`) and
return true. This writes no execution log entry (FR-018). The current rules for a held iteration then keep all tasks due.

`TryReopenEmulatorAsync` does these steps:

1. When the next group of tries is not due yet, return false.
2. Do one group of tries. One try is the emulator start step plus the bind of a new session.
3. On success: clear the mark, write event 1182, start the game, wait until it is in front (R-013), and return true.
4. On a failure: observe `NoSessionReport`, send the "recovery failed" alert one time, set the next group to 10 minutes
   later, write event 1183, and return false.

`EnsureEmulatorForWatchdogAsync` is split. The loop of tries becomes `RunEmulatorStartGroupAsync`, which gets the action
of one try. The watchdog restart and the idle close both use it. Each caller sends its own alert and
writes its own log messages. The group checks the stop request after each try, because the start handler returns
"timed out" on a cancel (R-006).

`IsStartingEmulator` is true during the group.

**End of the run**: the cleanup stops the capture and the session of `handle.SessionId`, or of the local `sessionId` when
the handle has none. Now, it does nothing when the local value is null. A stop request that comes just after the bind of
the new session would then leave this session open.

### D6: Device monitoring

- `QueueLivenessWatch.CheckOnceAsync` returns false at once while the mark is set. `StartRecoveryIfDue` checks the mark
  again, so that a check that started before the close cannot start a recovery.
- `IQueueExecutionService` gets `IsEmulatorIdleClosed(string queueId)`. `QueueDeviceWatchdogService.SweepAsync` skips such
  a queue and removes its strikes. It checks one more time before it restarts the run.
- `DeviceLivenessReader.Project` does not evaluate the session while the mark is set. It gives the stored snapshot.

### D7: API and logs

- `QueueHealthResponse` gets `EmulatorClosed` (FR-017). `paused`, `pauseKind`, and `pauseReason` do not change.
- After a failed start, no idle pause is set. `health.deviceLiveness.state` is `not_live` with the reason
  `transport_not_ready` (FR-012c).
- The queue monitor gets the field `deviceLiveness` (R-014). It continues to show the idle pause during the hold.
- Swagger gets the description and the example of the new route, and the descriptions of
  `emulatorClosed` and of the monitor field.
- Log events 1180 to 1184 (data-model, section 4).

## Project Structure

### Documentation (this feature)

```text
specs/240-idle-close-emulator/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/api.md
├── checklists/requirements.md
└── tasks.md                         # made by /speckit-tasks
```

### Source Code (repository root)

```text
src/GameBot.Domain/Emulators/
├── IdleCloseSettings.cs             # new
├── IIdleCloseSettingsStore.cs       # new
└── FileIdleCloseSettingsStore.cs    # new

src/GameBot.Service/
├── ApiRoutes.cs
├── GameBotServiceSetup.cs
├── Contracts/Queues/                # QueueHealthResponse.cs, QueueMonitorResponse.cs
├── Endpoints/                       # EmulatorEndpoints.cs, QueuesEndpoints.cs
├── Hosted/QueueDeviceWatchdogService.cs
├── Services/Emulators/              # IdleCloseSettingsService.cs (new), EmulatorModels.cs, EmulatorRegistration.cs
├── Services/QueueExecution/
│   ├── QueueIdleEmulatorCloser.cs   # new
│   ├── QueueExecutionService.cs
│   ├── IQueueExecutionService.cs
│   ├── QueueRunHandle.cs
│   ├── QueueLivenessWatch.cs
│   ├── QueueMonitorService.cs
│   ├── QueueMonitorSnapshot.cs
│   └── DeviceLivenessReader.cs
└── Swagger/SwaggerConfig.cs

tests/unit/Emulators/, tests/unit/Queues/, tests/integration/Queues/, tests/contract/
docs/architecture.md, CHANGELOG.md, specs/STATUS.md
```

**Structure Decision**: The current structure of the service stays. New code goes beside the code that it extends.

## Complexity Tracking

No violation of the constitution.
