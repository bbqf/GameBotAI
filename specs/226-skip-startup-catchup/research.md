# Research: Skip Unnecessary Catch-Up Runs After a Service Restart

## R-001: Where the lost state is now

- **Decision**: Save the state of `QueueRunSchedule` and the booking registers of `QueueRunHandle`.
- **Rationale**: The code shows that all of this state is in memory only:
  - `QueueRunSchedule`: `_timeOfDayFiredOn`, `_dailyRetries`, `_relativeFired`, `_oncePerRunDoneThisCycle`, `_ranThisRun`, `_oncePerRunPassDone`, `RunStartedAt`.
  - `QueueRunHandle`: `_pendingTimerFirings`, `PendingOncePerRun`, `PendingNextCycleStart`, `EveryStepInjections`, `PendingLiveSchedules`, `_pendingRunNext`.
  Production queues book each next run with `reschedule-self`. A restart loses these bookings, so the run must run each sequence again to book it again. This is the main cause of the 20 to 30 minutes.
- **Alternatives considered**: Read only the run statistics (Proposal B). Rejected as the main mechanism, because the statistics do not keep the bookings. Kept as the fallback.

## R-002: Key of the saved entry state

- **Decision**: Use the stable entry key of `QueueRunPlan` (the entry ID, or `idx:<position>` for an old template).
- **Rationale**: Feature 171 keys all consumed state by this key, so a live apply can add, remove, or move entries. The same rules apply to a template change during the down time (FR-010).
- **Alternatives considered**: The list index. Rejected, because an entry move would give the state to the wrong entry.

## R-003: Detection of a schedule change of an entry

- **Decision**: Save a schedule signature for each entry: `ScheduleType`, `TimerTimeOfDay`, and `TimerRelativeOffset`, as one string (for example `Timer|08:00|`). At restore, a different signature drops the state of that entry.
- **Rationale**: This is the same "selected schedule change" rule as `SwapPlan(clearedKeys)` in feature 171. It is simple to compare and to test.
- **Alternatives considered**: A hash of the full entry. Rejected, because a parameter change does not change the schedule and must not drop the state.

## R-004: Save of a booking scope

- **Decision**: Do not serialize `ParameterScope`. Save the entry key of the scope (`ParameterScope.EntryKey`) or null. At restore, a booking with an entry key that is in the plan gets the scope of that entry. Other bookings get the queue scope.
- **Rationale**: `ParameterScope` is an immutable chain with private fields and no JSON support. Feature 196 already makes a booked run use the current values of its entry when the entry key is in the plan, so the kept scope is used only for a booking with no entry.
- **Alternatives considered**: A full serialization of the scope chain. Rejected: high cost, and a risk to keep stale values after a template change.
- **Known limit**: A booking whose entry was removed during the down time, and whose scope had entry values, runs with the queue scope. The spec says that a removed entry is ignored (FR-010). So the mapper drops a booking whose entry key is not null and not in the plan.

## R-005: File format and atomic write

- **Decision**: One JSON file for each queue in `<data>/queue-resume-state/<queueId>.json`. Write to `<queueId>.json.tmp`, then `File.Move(tmp, path, overwrite: true)`. `schemaVersion: 1`.
- **Rationale**: The same pattern as `FileSequenceRunStatisticsStore`. One file for each queue keeps a write small and keeps queues independent.
- **Alternatives considered**: One file for all queues (as `queue-run-state.json`). Rejected, because two queues would write the same file at each firing.

## R-006: When to save

- **Decision**: Save after each sequence firing, at the end of each loop iteration, and after each change from outside the loop (API calls, live apply). A dirty flag merges more requests into one write.
- **Rationale**: A sequence firing is the unit of work. The spec accepts one extra run of the sequence that was in progress at a crash. A save inside a step is not necessary.
- **Alternatives considered**: A save only at a clean host stop. Rejected: a crash or a power loss would lose all state, and the service would do the full catch-up.

## R-007: How the run knows that it is a resume

- **Decision**: Add `QueueStartMode { Manual, Resume }` and the overload `StartAsync(string queueId, QueueStartMode mode, CancellationToken ct)`. The existing `StartAsync(queueId, ct)` calls it with `Manual`. `QueueResumeOnStartupService` uses `Resume`.
- **Rationale**: Only the resume pass may read the saved state (FR-007b). An explicit mode is simple to test.
- **Alternatives considered**: Read the file in all starts. Rejected by the clarification (Q2).

## R-008: Fallback window

- **Decision**: `GAMEBOT_QUEUE_RESUME_FALLBACK_WINDOW_MINUTES`, an integer from 0 to 1440, default 60. 0 turns off the once-per-run part of the fallback. The value goes into `AppConfig.QueueResumeFallbackWindowMinutes`.
- **Rationale**: The clarification (Q3) selected one value in the service configuration. The other `GAMEBOT_QUEUE_*` values use the same pattern in `GameBotServiceSetup`.
- **Alternatives considered**: A setting for each queue. Rejected by the clarification.

## R-009: Fallback rule for a time-of-day timer

- **Decision**: Use `SequenceRunStatistics.HasRunInWindow(status, from, to)` for `Success` and for `GoalReached`, with `from = today at the timer time` and `to = now`.
- **Rationale**: The method exists and is tested. It uses `EndedAt`, which is the right point: the sequence completed after the timer time.
- **Known limit**: The statistics are keyed by sequence, not by entry. When two time-of-day entries in one queue use the same sequence, one run after the later time marks both. This is acceptable for the fallback, because the fallback is rare and the result is at most one missed run of a duplicate entry. The data model notes this limit.

## R-010: Event IDs

- **Decision**: Use 7310 to 7316 for the new log lines.
- **Rationale**: 7300 to 7304 are the resume pass lines. 7305 to 7399 are free.
