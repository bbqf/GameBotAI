# Implementation Plan: Skip Unnecessary Catch-Up Runs After a Service Restart

**Branch**: `226-skip-startup-catchup` | **Date**: 2026-12-07 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/226-skip-startup-catchup/spec.md`

## Summary

When the service starts, `QueueResumeOnStartupService` starts each recorded queue again as a new run with an empty `QueueRunSchedule`. The run then fires each time-of-day timer whose time is earlier today, runs the once-per-run pass again, and loses all bookings of the old run. This costs 20 to 30 minutes of emulator time for each restart.

The fix has three parts:

1. **Save (Proposal A)**: a new store `FileQueueResumeStateStore` keeps one JSON file for each running queue (`<data>/queue-resume-state/<queueId>.json`). The run loop writes the file at each change of its schedule state: after each sequence firing, at each iteration boundary, and after each API change of a booking register. The file holds the run start time, the consumed state of each entry (keyed by the stable entry key of feature 171), the armed daily retries, and all pending bookings.
2. **Restore**: `QueueResumeOnStartupService` calls a new start mode `QueueStartMode.Resume`. In this mode, `RunAsync` loads the saved state after the at-queue-start pass (which always runs, FR-005b) and puts it into the new `QueueRunSchedule` and `QueueRunHandle`. The run then continues with the normal loop: due work fires one time, and work that is not due waits.
3. **Fallback (Proposal B)**: when the saved state is missing, damaged, or not compatible, `ResumeFallbackPlanner` reads the existing run records (`ISequenceRunStatisticsStore`). It marks a time-of-day timer as fired today when its sequence ended today with `success` or `goalReached` at or after the timer time. It marks a once-per-run entry as completed when its sequence ended with `success` or `goalReached` in the last N minutes (`GAMEBOT_QUEUE_RESUME_FALLBACK_WINDOW_MINUTES`, default 60).

A manual start (`QueueStartMode.Manual`, the default) does not read the saved state, and it replaces the file with the state of the new run (FR-007b).

## Technical Context

**Language/Version**: C# 14 on .NET 10 (`src/GameBot.Domain`, `src/GameBot.Service`)
**Primary Dependencies**: ASP.NET Core hosting, `System.Text.Json`, `Microsoft.Extensions.Logging` source-generated `LoggerMessage`, `TimeProvider`
**Storage**: Files under the data root. New folder `<data>/queue-resume-state/`, one `<queueId>.json` for each queue, `schemaVersion: 1`. Existing: `<data>/queue-run-state.json` and `<data>/queue-sequence-stats/<queueId>.json` (read only by this feature).
**Testing**: xUnit unit tests in `tests/unit` (Queues folder), integration tests in `tests/integration` with `FakeTimeProvider`
**Target Platform**: Windows service (the GameBot host)
**Project Type**: Web service with a background queue run loop
**Performance Goals**: The decision uses no emulator time (FR-005). A load of the saved state takes less than 50 ms for a queue with 100 entries and 100 bookings. A save takes less than 20 ms and does not block a sequence firing for more than one file write.
**Constraints**: A write must be safe on a crash (temporary file, then replace). A damaged file must never cause an exception in the run loop and never cause a missed run (FR-006). No change to the web UI.
**Scale/Scope**: Up to approximately 10 queues, each with up to approximately 100 entries and 100 bookings.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature does not change the web UI. The monitor shows the restored state through its existing fields. No phone support level change.

| Gate | Status | Note |
|------|--------|------|
| I. Code quality | PASS | New logic is in small classes: `QueueResumeState` (data), `FileQueueResumeStateStore` (I/O), `QueueResumeStateMapper` (capture and restore), `ResumeFallbackPlanner` (fallback). No method over approximately 50 lines. Method names in CamelCase. |
| II. Testing | PASS | Unit tests for the store (round trip, damaged file, wrong version, atomic write), the mapper (each register, template changes), the fallback planner (each rule and boundary), and the start mode. An integration test restarts a run with `FakeTimeProvider` and checks that done work does not fire again. |
| III. UX consistency | PASS | New log lines use the existing `LoggerMessage` pattern with event IDs 7310 to 7319. The new environment variable follows the `GAMEBOT_QUEUE_*` pattern. No API change. |
| IV. Performance | PASS | Goals are above. The save is on the run-loop thread after a firing, not inside a step. |
| V. Living documentation | PASS | `docs/architecture.md` gets the new persisted folder, the start mode, and the resume rules, with a new "Last reviewed" date. `specs/STATUS.md` gets the 226 line. The spec Status changes to Implemented. |
| VI. STE | PASS | All new text is in STE. |
| Version bump | PASS | Phase 2 bumps `patch` before the push. |

No violations. Complexity Tracking is empty.

## Project Structure

### Documentation (this feature)

```text
specs/226-skip-startup-catchup/
├── plan.md              # This file
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/
│   ├── resume-state-file.md   # The JSON file format
│   └── runtime-contract.md    # Start mode, configuration, log events
└── tasks.md             # Phase 2 output (/speckit-tasks)
```

### Source Code (repository root)

```text
src/GameBot.Domain/
├── Config/AppConfig.cs                         # + QueueResumeFallbackWindowMinutes
└── Queues/
    ├── QueueResumeState.cs                     # NEW: the saved state (records)
    ├── IQueueResumeStateStore.cs               # NEW: Load / Save / Delete
    └── FileQueueResumeStateStore.cs            # NEW: one file for each queue, atomic write

src/GameBot.Service/
├── GameBotServiceSetup.cs                      # + env var, + store registration
├── Hosted/QueueResumeOnStartupService.cs       # calls StartAsync(queueId, QueueStartMode.Resume)
└── Services/QueueExecution/
    ├── IQueueExecutionService.cs               # + QueueStartMode, + StartAsync overload
    ├── QueueStartMode.cs                       # NEW: Manual | Resume
    ├── QueueExecutionService.cs                # restore after the at-start pass; save at change points; delete at end;
    │                                           # + events 7310..7319 in the nested QueueExecutionLog class
    ├── QueueRunSchedule.cs                     # + Capture / Restore members, + Changed signal
    ├── QueueRunHandle.cs                       # + Changed signal on booking register changes
    ├── QueueResumeStateMapper.cs               # NEW: schedule + handle <-> QueueResumeState
    ├── QueueResumeStateWriter.cs               # NEW: merges save requests and writes one file at a time
    └── ResumeFallbackPlanner.cs                # NEW: Proposal B rules from ISequenceRunStatisticsStore

tests/unit/Queues/
├── FileQueueResumeStateStoreTests.cs           # NEW
├── QueueResumeStateMapperTests.cs              # NEW
├── ResumeFallbackPlannerTests.cs               # NEW
└── QueueResumeOnStartupServiceTests.cs         # updated: Resume mode

tests/unit/Queues/
└── QueueExecutionServiceResumeTests.cs         # NEW: end-to-end restart with FakeTimeProvider (uses the harness of QueueExecutionServiceTests)

tests/integration/Queues/
└── QueueDeleteResumeStateTests.cs              # NEW: the queue delete removes the file

docs/architecture.md                            # persistence layout, resume rules
specs/STATUS.md                                 # 226 line
CHANGELOG.md                                    # entry
installer/versioning/version.override.json      # patch bump (phase 2)
```

**Structure Decision**: The feature uses the existing two projects. The data record and the file store are in `GameBot.Domain/Queues`, next to `FileQueueRunStateStore` and `FileSequenceRunStatisticsStore`. The capture, restore, and fallback logic is in `GameBot.Service/Services/QueueExecution`, because `QueueRunSchedule`, `QueueRunHandle`, and `SelfRescheduleEntry` are `internal` to that project.

## Design Notes

### Change points for a save (FR-007a)

The run loop calls `QueueResumeStateWriter.RequestSave()` at these points:

1. After each sequence firing ends (in `FireGroupAsync` and in the daily retry branch), after the schedule marks are set.
2. At the end of each loop iteration, before the idle wait.
3. After a change from outside the loop: `POST .../live-schedule`, `POST .../run-next`, a self-reschedule `Cancel`, and a live apply (`SwapPlan`). `QueueRunHandle.Changed` and `QueueRunSchedule.Changed` raise the request.

A booking that the loop took out of its register and fires now is in `QueueRunHandle.InFlightBooking`. The capture puts it back in its register. Thus a save during the firing keeps the booking, and a crash before the end of the firing runs it again at resume (spec edge case 1).

`RequestSave` sets a dirty flag. The writer captures and writes the state on the run-loop thread at the next of points 1 or 2, and also writes at once for point 3 through a small background task that holds the same gate. Thus at most one write runs at a time, and the file never has a state older than the last completed sequence.

### What the restore does (FR-001 to FR-004, FR-007, FR-007c, FR-010)

1. The at-queue-start pass runs as now (FR-005b). The held at-queue-start entries (`at-queue-start:` IDs) in the saved state are dropped, because the pass ran again.
2. The run anchor `RunStartedAt` is the saved value, not the resume time (FR-007c). In fallback mode, it is the resume time.
3. For each saved entry key: when the key is in the new plan and the saved schedule signature is equal to the signature of the plan entry, the consumed state is restored. When the signature is different, the state of that entry is dropped (FR-010). When the key is not in the plan, the state is dropped.
4. Bookings: Timer firings, once-per-run firings, next-cycle-start firings, every-step injections, live schedules, and run-next requests are put back. A booking with an entry key that is in the plan uses the entry scope at fire time (feature 196 rule). Other bookings use the queue scope. A restored Timer firing has `RunId = null`, as in `RearmTimerFiring`.
5. A booking whose due time is past fires one time on the first iteration, because the normal loop drains all due work (FR-007).
6. Partial pass rule: after the restore or the fallback, when at least one once-per-run entry is marked done in this cycle and at least one is not, the first iteration continues the pass and does not call `BeginCycle` (the same rule as a held pass of feature 106). This rule does not read `OncePerRunPassDone`, because a cycling run sets that flag after its first pass. For a non-cyclic run whose pass is done, the existing loop condition `!schedule.OncePerRunPassDone` stops a new pass.

### Compatibility check (FR-006)

The loader uses the saved state only when all of these are true: the file parses, `schemaVersion` is 1, `queueId` is the same, and `templateId` is the same as the linked template of the queue. If not, the run logs event 7312 and uses the fallback.

### Fallback (FR-005a, FR-006)

`ResumeFallbackPlanner` reads `ISequenceRunStatisticsStore.GetForQueueAsync(queueId)` one time. For each entry:

- Time-of-day timer, time earlier today: done when a kept record of its sequence has status `Success` or `GoalReached` and `EndedAt` today at or after the timer time. Then the planner calls `MarkTimeOfDayFired(index, today)`.
- Once-per-run entry: done when a kept record has status `Success` or `GoalReached` and `EndedAt >= now - N`. Then the planner calls `MarkOncePerRunCompleted(index)`. When all once-per-run entries are done and the queue does not cycle, the planner calls `MarkOncePerRunPassDone()`.
- Relative-offset timers, at-queue-start entries, and every-step entries: no change.

When the run records cannot be read, the run logs event 7314 and does the full catch-up (FR-006). After the fallback, the partial pass rule of "What the restore does" step 6 applies too, so a cycling run does not clear the fallback marks.

Terminology: this text uses "run records" for the data of `ISequenceRunStatisticsStore`, the same term as the spec.

### Manual start

A `Manual` start deletes the resume state file before the at-queue-start pass. Thus a crash before the first save of the new run cannot restore the state of an older run.

### Clock

All times use the local clock of `TimeProvider.GetLocalNow()`, as the run loop does now. A saved `DateTimeOffset` keeps its offset, so a due time compares correctly after a change of the time zone or daylight saving time. A saved `TimeOfDayFiredOn` is a local calendar day.

### Performance note

The PR description must include the measured times of T036 (load and save of a state with 100 entries and 100 bookings) against the goals of the Technical Context.

### End of a run

When a run ends and the host does not stop, the file is deleted (the same rule as `ForgetRunningUnlessShuttingDownAsync`). When the host stops, the writer does one last save, and the file stays for the next start.

## Complexity Tracking

No violations.
