# Implementation Plan: Reduce the idle memory of the service

**Branch**: `229-reduce-idle-memory` | **Date**: 2026-12-10 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/229-reduce-idle-memory/spec.md`

## Summary

The idle service uses 4.4 GB private memory. The main cause is the execution log store, which keeps all 100,000 full log entries in memory. Two more causes are the server garbage collector and the background screen capture, which runs while nothing uses it.

The plan has four parts:

1. The execution log store keeps only a small summary for each log and reads the full log from its file on request. The standard log store stops the copy of its full list on each write.
2. The service uses the workstation garbage collector.
3. The capture loop of a session pauses after 60 seconds with no frame request and no sequence run. A frame request or a new sequence run starts it again.
4. A new authenticated endpoint `GET /api/metrics/memory` shows the memory values.

## Technical Context

**Language/Version**: C# 13, .NET 9 (`net9.0`)
**Primary Dependencies**: ASP.NET Core minimal APIs, `System.Text.Json`, `System.Drawing.Common` (GDI+ bitmaps), ADB
**Storage**: JSON files, one file for each log entry, in `%LOCALAPPDATA%\GameBot\data\execution-logs` and `...\standard-logs`. The format does not change.
**Testing**: xUnit 2.7 (`tests/unit`, `tests/integration`, `tests/contract`)
**Target Platform**: Windows 10/11, the service runs as a user process behind a reverse proxy
**Project Type**: Web service with a web UI (the web UI does not change)
**Performance Goals**: The first log page in less than 2 s with 100,000 logs. One log detail in less than 1 s. The first frame after a capture pause in less than one capture time (approximately 1 s).
**Constraints**: Idle private memory less than 500 MB with 100,000 logs. Less than 2,048 bytes of managed memory for each execution log in the store. No change to the file format or the public API of the log list.
**Scale/Scope**: Approximately 14,000 execution logs each day, 7-day retention, approximately 100,000 files. The largest file is 1.6 MB. One to three emulator sessions.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature does not change the web UI. No phone support level is necessary.

| Principle / gate | Status | Note |
|---|---|---|
| I. Code quality | Pass | The changes stay in the existing classes. New types are small. No new packages. |
| II. Testing | Pass | New tests: the memory test (R-007), summary load, page read from disk, missing and damaged files, the capture pause and resume, the activity lease, and the endpoint. The existing log store tests must pass with no change to the expected results (SC-005). |
| III. UX consistency | Pass | The log list API does not change. The new endpoint uses the existing `/api/metrics` group and its naming. |
| IV. Performance | Pass | The plan declares memory and latency goals. The log store and the capture loop are hot paths: the PR must include a perf note with the measurement from `quickstart.md`. |
| V. Living documentation | Pass | `docs/architecture.md` (log persistence, capture pause, new endpoint, new setting, GC mode), `specs/STATUS.md`, and the CHANGELOG change in the same PR. |
| VI. STE | Pass | All artifacts of this plan use STE. |
| Version bump | Pass | Raise the patch number before the PR. |
| Shard balance | Check | The new tests are small. Measure the unit shards with `scripts/ci/measure-shards.ps1` after the change. |

**Post-design re-check**: Pass. The design adds no new project, no new package, and no change to the public API of the log list.

## Project Structure

### Documentation (this feature)

```text
specs/229-reduce-idle-memory/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   └── memory-metrics.md
├── checklists/
│   └── requirements.md
└── tasks.md             # made by /speckit-tasks
```

### Source Code (repository root)

```text
src/GameBot.Domain/Logging/
├── ExecutionLogSummary.cs                 # new: summary record, From(entry), summary file read type
├── FileExecutionLogRepository.cs          # changed: dictionary of summaries, file read on request
├── FileStandardLogRepository.cs           # changed: dictionary in place of ImmutableArray
└── ILogStoreStats.cs                      # new: Count for the two stores

src/GameBot.Domain/Config/AppConfig.cs     # changed: CaptureIdleStopSeconds

src/GameBot.Emulator/Session/
└── BackgroundScreenCaptureService.cs      # changed: Touch, AcquireActivity, pause and resume, counts

src/GameBot.Service/
├── GameBot.Service.csproj                 # changed: ServerGarbageCollection false, ConcurrentGarbageCollection true
├── GameBotServiceSetup.cs                 # changed: register the stats interfaces, pass the idle setting
├── Endpoints/MetricsEndpoints.cs          # changed: GET /api/metrics/memory
├── Services/SequenceExecution/
│   └── SequenceExecutionService.cs        # changed: activity lease for the full run
└── Services/StepThrough/
    └── StepThroughService.cs              # changed: activity lease for an open step-through session

tests/unit/
├── ExecutionLogs/ExecutionLogRepositoryMemoryTests.cs     # new
├── ExecutionLogs/ExecutionLogRepositorySummaryTests.cs    # new: load, page read, missing and damaged files
├── ExecutionLogs/ExecutionLogRepositoryQueryTests.cs      # existing, must pass with no change
├── ExecutionLogs/ExecutionLogRepositoryHierarchyTests.cs  # existing, must pass with no change
├── ExecutionLogs/ExecutionLogRepositoryCleanupRaceTests.cs# existing, must pass with no change
├── ExecutionLogs/FileStandardLogRepositoryTests.cs        # existing, must pass with no change
└── Emulator/BackgroundScreenCaptureIdleTests.cs           # new: pause, resume, lease, liveness calls

tests/integration/MetricsEndpointTests.cs  # changed: memory endpoint, needs sign-in

docs/architecture.md                       # changed
specs/STATUS.md                            # changed
CHANGELOG.md                               # changed
installer/versioning/version.override.json # changed: patch number
```

**Structure Decision**: The feature changes existing classes in `GameBot.Domain`, `GameBot.Emulator`, and `GameBot.Service`. It adds no project.

## Design notes

### Execution log store (FR-001 to FR-005, FR-009)

- See research R-002 and `data-model.md`.
- The mutex rules stay the same. All changes of the dictionary occur while the store holds `_mutex`. `QueryAsync` and `GetSubtreeAsync` select the ids while they hold the mutex, then release it, then read the files.
- A file that a page read or a subtree read cannot find, or cannot parse, removes its summary. The result does not contain it.
- The page cursor stays an index in the sorted, filtered list. A summary that the read removes makes the page one item shorter. The next page does not skip an item, because the cursor is computed before the read.
- The test hooks `RemoveStepHookForTests` and `DeleteFileForTests` stay.

### Standard log store (FR-006)

- See research R-003.

### Garbage collector (FR-007)

- See research R-004. Add a unit test that reads the `runtimeconfig.json` of the service build output and checks that `System.GC.Server` is `false`.

### Capture pause (FR-008)

- See research R-005 and the state diagram in `data-model.md`.
- `GetCachedFrame` calls `Touch()` and returns `null` while the loop is paused.
- The pause check occurs at the top of each loop pass. The time source is `Environment.TickCount64`. The tests use a small idle time (for example 200 ms) through the constructor.
- New log messages: EventId 5007 "Background capture loop paused for session {SessionId} after {IdleSeconds} s with no frame request." and EventId 5008 "Background capture loop resumed for session {SessionId}." Both are Information level.

### Memory report (FR-011)

- See research R-006 and `contracts/memory-metrics.md`.

### Memory test (FR-010)

- See research R-007.

## Risks

| Risk | Mitigation |
|---|---|
| The start load of 100,000 files takes longer than now. | The summary read skips the large properties. It makes fewer objects than now, so it is not slower. The integration test of the start sweep measures it. |
| A subtree of a long queue run has many child logs, so the read of all files is slow. | Log rotation limits the size of a queue run root. The read uses 8 parallel file reads. |
| A caller depends on a frame that is always present. | All callers already accept `null` (research R-005). The new tests cover the first request after a pause. |
| The liveness monitor sees `unknown` while the loop is paused, and something restarts the session. | The pause calls `LoopStopped`, which gives the same state as a session with no loop. A task checks `SessionRestartService` and the queue watchdog for a reaction to `unknown`. |

## Complexity Tracking

No constitution violations.
