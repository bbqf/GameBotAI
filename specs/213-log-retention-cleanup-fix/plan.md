# Implementation Plan: Execution Log Retention Cleanup Fix

**Branch**: `213-log-retention-cleanup-fix` | **Date**: 2026-12-01 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/213-log-retention-cleanup-fix/spec.md`

## Summary

The retention cleanup calculates the age of each execution log entry at cleanup time from `TimestampUtc` and the current `RetentionDays`. It does not use the stored `RetentionExpiresUtc`. It keeps "running" entries. It also deletes old broken `.json` files and old `.tmp` files. When a file delete fails, the entry stays in the list and the hosted service writes one warning for the cycle. The integration test helper deletes old test data folders and the folders of its own process. No API change and no UI change.

## Technical Context

**Language/Version**: C# (LangVersion preview) on .NET 9 (`src/GameBot.Domain`, `src/GameBot.Service`)  
**Primary Dependencies**: ASP.NET Core hosted service, `System.Text.Json`; no new dependency  
**Storage**: JSON files in `<data>\execution-logs\<id>.json`; policy in `<data>\config\execution-log-policy.json`  
**Testing**: xUnit 2.7 + FluentAssertions (`tests/unit/ExecutionLogs`, `tests/integration/ExecutionLogs`)  
**Target Platform**: Windows service (also Linux in CI)  
**Project Type**: Web service (backend only) and test infrastructure  
**Performance Goals**: One cleanup cycle over 10,000 entries finishes in less than 2 s. The cleanup adds one directory scan for each cycle (`*.json` and `*.tmp`). Writes wait on the lock for no longer than the cycle.  
**Constraints**: The JSON format and the API stay the same (FR-007). The cleanup holds the write lock for the full remove step (feature 198). The interval and the policy API stay the same.  
**Scale/Scope**: 4 production files (`IExecutionLogRepository.cs`, `FileExecutionLogRepository.cs`, `ExecutionLogService.cs`, `ExecutionLogRetentionCleanupService.cs`), 1 new record (`ExecutionLogCleanupResult.cs`), 1 test helper (`tests/integration/TestEnvironment.cs`), 4 test fakes with `CleanupExpiredAsync`, 3 changed test files, 4 new test files.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: Not applicable. The feature does not change the web UI.

| Gate | Status | Note |
|------|--------|------|
| I. Code quality | Pass | The empty `catch { }` in `DeleteExpiredAsync` goes away. Methods stay under 50 lines (split stray-file scan into its own method). No method names with underscores. |
| II. Testing | Pass | Bug fix: the new tests fail on the old behavior first (T007, T010, T013), then pass. Unit and integration tests for each FR-010 case. |
| III. UX consistency | Pass | Two new log lines with new event IDs 7104 and 7105 in the same style as 7100 to 7103. |
| IV. Performance | Pass | Goal above; one extra directory scan for each cycle (default each 30 minutes). |
| V. Living documentation | Pass | `docs/architecture.md` Execution Log paragraph and "Last reviewed"; `specs/STATUS.md` line 213; `CHANGELOG.md`. Spec 084 and 198 stay "Implemented": this fix does not supersede them. |
| VI. STE | Pass | New log texts are in the contract. |
| Version bump | Pass | Done in phase 2 before the push. |

## Project Structure

### Documentation (this feature)

```text
specs/213-log-retention-cleanup-fix/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/cleanup-contract.md
└── tasks.md
```

### Source Code (repository root)

```text
src/GameBot.Domain/Logging/
├── IExecutionLogRepository.cs          # DeleteExpiredAsync signature change
├── ExecutionLogCleanupResult.cs        # new record
└── FileExecutionLogRepository.cs       # age rule, stray files, failed delete
src/GameBot.Service/
├── Services/ExecutionLog/ExecutionLogService.cs   # CleanupExpiredAsync passes RetentionDays, returns result
└── Hosted/ExecutionLogRetentionCleanupService.cs  # log lines 7104, 7105
tests/unit/ExecutionLogs/
├── ExecutionLogRetentionAgeTests.cs              # new
├── ExecutionLogRetentionCleanupServiceLogTests.cs  # new
├── ExecutionLogRepositoryCleanupRaceTests.cs     # call change
└── ExecutionLogRepositoryQueryTests.cs           # call change
tests/unit/{Commands/CommandExecutorStepLogTests.cs, Queues/QueueMonitorServiceTests.cs, Queues/RecordingExecutionLog.cs, StepThrough/StepThroughServiceRig.cs}  # fake signature change
tests/integration/
├── TestEnvironment.cs                            # folder cleanup
├── TestEnvironmentCleanupTests.cs                # new
└── ExecutionLogs/
    ├── ExecutionLogRetentionIntegrationTests.cs  # result type change
    ├── ExecutionLogRotationIntegrationTests.cs   # check only
    └── ExecutionLogRetentionAgeIntegrationTests.cs  # new
```

**Structure Decision**: Keep the current layers. The repository decides and deletes. The service gives the current period. The hosted service writes the log lines, because it already owns event IDs 7100 to 7103.

## Complexity Tracking

No violations.
