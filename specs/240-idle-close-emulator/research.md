# Research: Close the emulator during a long idle time

**Date**: 2026-12-30 | **Spec**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md)

All facts come from the code of the branch. No external source was necessary.

## R-001: Where does the queue close the emulator?

**Decision**: In the idle part of the run loop, at the place that calls `IdlePauseHoldAsync` now.

**Rationale**: This place already knows the next due time (`ComputeNextDue`), and it applies "pause when idle" and
the idle threshold. It also obeys a pause request and a waiting template change. The spec ties the close to this pause.

**Alternatives considered**: A background service that looks for idle queues. It needs a second calculation of the gap,
and it can close an emulator while the loop starts a task.

## R-002: How do the other parts know that the close is intended?

**Decision**: A register on `QueueRunHandle`. It is set before the stop of the emulator, and it is cleared after the
bind of the new session.

**Rationale**: The run loop, the liveness watch, the device watchdog, and the API projections already share the handle.
The register must live longer than one hold, because a pause or a template change ends the hold while the emulator stays
closed (FR-011).

**Alternatives considered**: `IsIdlePaused`. It is also true for a usual idle pause, where the device monitoring must
continue. It also ends with the hold.

## R-003: When is a close permitted?

**Decision**: All of these conditions must be true:

1. The close limit is not 0, and the gap is more than the close limit.
2. The queue has an emulator instance name or index, and the emulator start handler exists.
3. The default provider is available and has the capabilities `Start` and `Stop`.
4. No other session runs on the device: no session with the status `Running`, the same `DeviceSerial`, and a different
   `OwnerQueueId`.
5. No emulator job waits or runs for the instance (`EmulatorUsage.JobBusyBy`).
6. No device recovery attempt runs for the queue.

**Rationale**: A running queue holds the device claim. Thus an account backup, a game install, and the management of an
emulator cannot take the device at the same time. Only a waiting emulator job and a session of the operator remain, and
the conditions 4 and 5 find them. A recovery attempt reboots the instance, so a stop at the same time gives an unknown
result. The spec did not name this case. FR-005 now does.

**Alternatives considered**: `EmulatorUsage.BusyBy`. It gives the claim of the queue itself, so it is always busy here.

## R-004: What happens to the session?

**Decision**: Stop the emulator first. After the stop is successful, stop the capture and the session, and set
`handle.SessionId` to null. When the emulator is open again, `BindQueueSession` makes a new session.

**Rationale**: When the stop of the emulator fails, the session is still valid, and the usual idle pause can continue
(FR-007). A session that stays during the gap keeps a capture loop that fails for hours. Feature 201 already made "no
session" a valid state of a run. The loop reads `handle.SessionId` before each firing.

**Alternatives considered**: Stop the session first. A failed close then needs a new bind, and a failed bind can end the
run.

## R-005: Where does the queue start the emulator again?

**Decision**: At the start of `HoldIfNotLiveAsync`, before the liveness check.

**Rationale**: Each firing group passes this gate: timers, relative timers, live schedules, run-next requests,
self-rescheduled tasks, daily retries, and the every-step pass. The loop calls it only when a task is due, and after the
operator gate. Thus a pause, a resume, or a template change does not start the emulator (FR-011). A `true` result keeps
the task due with the current rules of feature 106, so no new list of waiting tasks is necessary (FR-012a).

**Alternatives considered**: At the end of the idle hold. A pause request ends the hold too, and a second place would
then be necessary after the resume. `FireGroupAsync` is also not sufficient, because the daily retry does not use it.

## R-006: How does the queue try again after a failed start?

**Decision**: Use the loop of the watchdog restart (feature 235) with its two settings: 3 tries and 60 seconds by
default. After a failed group, store the time of the next group: now plus 10 minutes. The 10 minutes are a constant.

**Rationale**: FR-012 asks for the same number of tries and the same wait time. The wait between two groups is not a
blocking wait. The loop holds the tasks and continues, so a pause, a stop, and a template change work.

Two facts of the current code are important:

- `EnsureEmulatorRunningActionHandler` returns `RecoveryTimedOut` when a stop request cancels its wait. The group must
  check the stop request after each try. If it does not, a stop of the queue sends a false alert.
- A successful start does not mean that ADB lists the device for the session. Thus the bind is a part of the try.

**Alternatives considered**: `QueueDeviceRecoveryRunner`. It operates only when the queue has device recovery on, and it
reboots an instance that must be started.

## R-007: What does the monitoring do while the emulator is closed?

**Decision**: The liveness watch and the device watchdog skip the queue while the mark is set. At the close, the fault
episode gets an `unknown` report. After a failed group, it gets `NoSessionReport`.

**Rationale**: The watchdog restarts a run after 3 failed probes with 1 minute between them. The liveness watch calls
the bind for a lost session, sends "device not live", and starts a recovery. All these actions are wrong here (FR-014).
The `unknown` report closes an open episode with no message. If an old episode stays open, its start time is hours old,
and the first bad check after the start sends an alert immediately. After a failed group, `NoSessionReport` makes the
API and the web UI show the device fault with no UI change (FR-012c).

**Alternatives considered**: Stop the watch and start it again. The watch also reads the changed recovery settings, and
its end sends open messages.

## R-008: Where is the close limit stored, and which route does it have?

**Decision**: The file `<data>\emulators\idle-close.json`, and the route `/api/emulators/idle-close`.

**Rationale**: `/api/config` gives all `GAMEBOT_` parameters, and the Configuration page of the web UI shows each of
them. FR-023 forbids this. The Configuration page also shows a fixed list of two files, and the new file is not in it.
The UI rework puts the value on the Emulators page, so the emulator routes are the correct place. The pattern is the
same as for the recommended settings.

**Alternatives considered**: A `GAMEBOT_` parameter with a filter in the API or in the UI. The filter is a special case
that the UI rework must remove again.

## R-009: Which instance does the queue stop?

**Decision**: The reference has only the name when the queue has a name. It has only the index when the queue has no
name.

**Rationale**: `EmulatorInstanceRef` says that the name wins when both are set, and the start obeys this rule. But
`LdPlayerEmulatorProvider.StopAsync` uses the index first. With both values and an old index, the queue would stop a
different emulator than it starts. This would violate FR-006.

**Alternatives considered**: A change of `StopAsync`. The emulator management uses it only by index, so the change is
not necessary for this feature.

## R-010: How does the API show the idle close?

**Decision**: A new field `health.emulatorClosed` in the queue detail. The current pause fields do not change.

**Rationale**: `health` already has the pause of the run (feature 096). A new value of `pauseKind` can break a client
that knows only the current values.

**Alternatives considered**: A new text in `pauseReason`. The text has a documented format.

## R-011: Which log does the feature use?

**Decision**: The service log only (`ILogger`), with the events 1180 to 1184. These numbers are free.

**Rationale**: `EmulatorChangeLog.WriteDoneAsync` also writes to the standard log, which the Execution logs page shows.
FR-018 forbids entries there. An idle close can occur many times each day.

## R-012: What happens when the service restarts during an idle close?

**Decision**: Nothing new. The register is not stored.

**Rationale**: The resumed run starts the emulator before it binds its session, as now. The run then goes idle and
applies the close limit again. The spec accepts this start.

## R-013: How does the queue wait for the game?

**Decision**: Call `IEnsureGameRunningActionHandler.ExecuteAsync` each 5 seconds until the result is `GameRunning`, for a
maximum of 60 seconds. Only the result `GameNotRunning` continues the wait. Each other result ends it. An exception of one
call counts as `GameNotRunning`. The task then runs in all cases (FR-008a). Both times are constants.

**Rationale**: `ExecuteAsync` checks which app is in front. When it is not the game, the method sends the launch command
and returns immediately. After a usual idle pause, the game is still in memory, so one call is sufficient. After an idle
close, the game must load. A new call also repairs a launch command that failed just after the start of Android.

"In front" does not mean that the game is loaded. GameBot has no general check for this. The sequences of the user must
handle the loading screen.

**Alternatives considered**: `RestartAsync`, which has a wait. It also stops the game first, and this is not necessary. A
failed start of the game as a failed try: a game that never starts would then block the queue.

## R-014: How does the queue monitor show the missing device?

**Decision**: A new field `deviceLiveness` in the monitor answer, with the value of `QueueLivenessSnapshot.MarkState`:
`live`, `not_live`, or null.

**Rationale**: FR-012c names the monitor and the health. The queue list already has a field with this name and these
values (feature 199), so a client needs no new rule. `MarkState` is null for `unknown`, so an idle close shows no fault.

**Alternatives considered**: The full object of the queue health. The monitor is read often, and a client that needs the
reason can read the queue detail.
