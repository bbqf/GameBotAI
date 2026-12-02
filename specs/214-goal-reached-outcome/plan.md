# Implementation Plan: Run Outcome "Goal Reached"

**Branch**: `214-goal-reached-outcome` | **Date**: 2026-12-02 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/214-goal-reached-outcome/spec.md`

## Summary

A new inline action step `goal-reached` with a required `message` ends the sequence run at once with a fourth outcome, `GoalReached`. The text gets the existing `{{name}}` and `{{step.<stepRef>.matchedImageId}}` placeholders through `ApplyScope`. The run statistics, the cycle ledger, the execution log, the `lastRun` condition and the queue notifications get the new value. A goal sends a blue message at the levels `failure` and `successAndFailure`, does not change the failure streaks, and is not a failure for the failure policy and the daily retry. The OpenAPI document and the web UI step editor and execution log show it. See [research.md](research.md) for each decision.

## Technical Context

**Language/Version**: C# (LangVersion preview) on .NET 9 (`src/GameBot.Domain`, `src/GameBot.Service`); TypeScript 5 + React 18 (`src/web-ui`)  
**Primary Dependencies**: ASP.NET Core minimal API, Swashbuckle schema filters, `System.Text.Json`; Vite + Vitest + Testing Library; no new dependency  
**Storage**: JSON files: sequences (`<data>\commands\sequences`), run statistics store (`FileSequenceRunStatisticsStore`), execution logs (`<data>\execution-logs`)  
**Testing**: xUnit + FluentAssertions (`tests/unit`, `tests/integration`, `tests/contract`); Vitest (`src/web-ui/src/**/__tests__`)  
**Target Platform**: Windows service (Linux in CI) and the web UI in a desktop or phone browser  
**Project Type**: Web service + web UI  
**Performance Goals**: No new cost on the run path: one string check after the substitution of the step text. The notification worker does one more `switch` branch.  
**Constraints**: Old statistics files and old execution log entries MUST load with no change. The meaning of `success`, `failure` and `cancelled` MUST NOT change. The nine `RecordEntry` call sites in `QueueExecutionService` keep their `bool`.  
**Scale/Scope**: About 20 production files in the backend, about 8 in the web UI, 3 docs, about 12 new or changed test files.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature changes the web UI. Phone support level: **full**. The new text field is in the shared step side panel (feature 211) and the new chip uses the shared `StatusChip`; both follow `docs/mobile-ui-principles.md`.

| Gate | Status | Note |
|------|--------|------|
| I. Code quality | Pass | New logic in small methods (`GoalReachedPayload`, a `RecordGoalReachedStep` method in the runner). No method over 50 lines is made longer than needed: the runner change adds a new method, not lines to `ExecuteSingleStepAsync`. New log messages use `LoggerMessage`. |
| II. Testing | Pass | Unit tests for each changed type; integration tests for the queue run, the statistics, the messages and the streaks; contract tests for the API and OpenAPI; Vitest for the UI. Shard balance is checked with `scripts/ci/measure-shards.ps1` when new test classes are added. |
| III. UX consistency | Pass | The step uses the same side panel field style as `notify` and `WaitForStill`. The chip uses a shared state. Phone level: full. |
| IV. Performance | Pass | See Performance Goals. |
| V. Living documentation | Pass | `docs/architecture.md` (with "Last reviewed"), `docs/parameters.md`, `specs/STATUS.md` line 214, `CHANGELOG.md`. |
| VI. STE | Pass | All new texts (errors, messages, UI hints, OpenAPI) are in the contract in STE. |
| Version bump | Pass | Done in phase 2 before the push. |

Post-design re-check: Pass. No violation.

## Project Structure

### Documentation (this feature)

```text
specs/214-goal-reached-outcome/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/goal-reached-contract.md
├── checklists/requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/GameBot.Domain/
├── Actions/ActionTypes.cs                         # + GoalReached = "goal-reached"
├── Actions/SequenceActionTypes.cs                 # + goal-reached in the supported list
├── Commands/GoalReached/GoalReachedPayload.cs     # new: read and validate the message
├── Commands/FileSequenceRepository.cs             # + goal-reached in the known action types
├── Commands/LastRunConditionRules.cs              # + goalReached status
├── Queues/SequenceRunStatus.cs                    # + GoalReached
├── Queues/SequenceRunStatistics.cs                # + Message, GoalReachedCount, LastGoalReachedAt
├── Services/SequenceRunner.cs                     # goal step, ReachGoal, container status after a goal
├── Services/SequenceStepValidationService.cs       # + goal-reached payload check
└── Services/StepThrough/SequenceStepper.cs        # goal step ends the step-through session

src/GameBot.Service/
├── Services/SequenceExecution/SequenceExecutionService.cs   # status mapping, goalMessage detail
├── Services/ExecutionLog/ExecutionLogService.cs             # goalReached final status, goal_reached step outcome
├── Services/QueueExecution/QueueExecutionService.cs         # GoalReached record, NoteGoalReached, NotificationStatusFor
├── Services/QueueExecution/QueueCycleLedger.cs              # GoalReached entry flag
├── Services/Notifications/NotificationTypes.cs              # GoalReached enums, job Message
├── Services/Notifications/QueueNotificationWorker.cs        # Decide, StatusKey, Format call
├── Services/Notifications/NotificationMessageFormatter.cs   # Blue, goal reached text
├── Services/StepThrough/StepThroughActionPreview.cs         # preview text
├── Contracts/Queues/QueueSequenceStatsResponse.cs           # new fields
├── Contracts/Queues/QueueCyclesResponse.cs                  # status doc
├── Endpoints/QueuesEndpoints.cs                             # StatusText, stats fields, cycle entry status
└── Swagger/PrimitiveActionSchemaFilter.cs, LastRunConditionSchemaFilter.cs, QueueSequenceStatsSchemaFilter.cs

src/web-ui/src/
├── components/sequences/GoalReachedFields.tsx      # new
├── components/sequences/PrimitiveActionFields.tsx  # route goal-reached
├── components/steps/sequenceStepSummary.ts         # title, icon, summary
├── components/ui/StatusChip.tsx (+ css)            # chip state "goal"
├── pages/SequencesPage.tsx                         # add-step entry
├── pages/settingsText.ts                           # goalReached / goal_reached chips
├── pages/ExecutionLogs.tsx                         # status filter option
├── services/executionLogsApi.ts                    # status types
├── components/queues/QueueMonitor.css              # .monitor-outcome-goalReached
└── lib/validation.ts                               # blank text check

tests/unit/        GoalReached*Tests.cs (payload, runner, statistics, lastRun, ledger, formatter, worker)
tests/integration/ GoalReached*Tests.cs (sequence run API, queue run + stats + messages + streak + policy)
tests/contract/    GoalReachedOpenApiTests.cs
src/web-ui/src/**/__tests__/GoalReached*.test.tsx

docs/architecture.md, docs/parameters.md, specs/STATUS.md, CHANGELOG.md
```

**Structure Decision**: The existing backend + web UI layout. No new project.

## Design notes

1. **Runner** (research R-002 to R-005): handle `goal-reached` in a new method that `ExecuteSingleStepAsync` calls after the step condition, the delay and the gate, and before `TryRecordDryRunSkip`. It reads the resolved message, cuts it to 1000 characters, writes the unresolved-placeholder warning, adds the step entry, calls `result.ReachGoal`, and returns `true`. Each early-stop path that records a container entry as `Failed` checks `result.IsGoalReached` first.
2. **Service mapping** (R-007): one helper `RunStatusText(SequenceExecutionResult)` gives `success` / `goalReached` / `failure`, used by the execution log finalize.
3. **Queue** (R-007, R-008): `RunOneSequenceAsync` checks `GoalReached` before the success check and before the feature 170 time-limit branch. It calls `RecordRunAsync(..., SequenceRunStatus.GoalReached, message: res.GoalMessage)`, `trackedHandle?.Cycles.NoteGoalReached(sequenceId)`, and returns `true`.
4. **Notifications** (R-011): `Decide` has a `GoalReached` case before the `default` case. It returns `GoalReached` and does not call `_streaks`.
5. **UI** (R-013): follow the `WaitForStillFields` pattern; the hint text is in the contract.

## Complexity Tracking

No constitution violation. Nothing to justify.
