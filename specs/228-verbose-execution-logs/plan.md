# Implementation Plan: Standard and verbose execution logs

**Branch**: `228-verbose-execution-logs` | **Date**: 2026-12-08 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/228-verbose-execution-logs/spec.md`

## Summary

Today GameBot writes one detailed execution log. This feature makes that log the **verbose log**. A new setting turns
it on and off. The default value is off. A new **standard log** is always on. It has one short entry for each
sequence run: queue, sequence, start time, end time, result, and the last error message.

The standard log is a new file store (`standard-logs/`). `ExecutionLogService` writes it in the existing sequence
calls, so no caller changes, except for a new queue name in the context. The same service reads the verbose log
setting before each write of a verbose entry. One retention policy cleans the two stores.

The Execution logs page gets a "Verbose log" checkbox. In the desktop layout, it has a "Standard" tab and a "Verbose"
tab. The phone layout shows the standard log and the checkbox. A "Details" link on a standard row opens the verbose
entry of the same run.

## Technical Context

**Language/Version**: C# (`LangVersion` preview) / .NET 9; TypeScript 5 / React 18 (web UI)
**Primary Dependencies**: ASP.NET Core minimal APIs, System.Text.Json, Swashbuckle; React, Vite, Jest, Testing Library
**Storage**: Files. New: `<storageRoot>/standard-logs/<id>.json` and `<storageRoot>/config/execution-log-settings.json`.
Unchanged: `execution-logs/` and `config/execution-log-policy.json`.
**Testing**: xUnit + FluentAssertions (`tests/unit`, `tests/integration`, `tests/contract`); Jest (`src/web-ui`)
**Target Platform**: Windows service; web UI in desktop and phone browsers
**Project Type**: Web service + web UI
**Performance Goals**: Two more small file writes (start and finalize, less than 1 KB each) for each sequence run.
`GET /api/execution-logs/standard` answers in less than 200 ms for 10 000 entries (in-memory filter, as the verbose
list). With the verbose log off, GameBot writes 0 new files to the verbose log store (spec SC-002).
**Constraints**: The verbose entry content does not change (spec FR-008). A run keeps the setting that applied at its
start (spec FR-009). No orphan verbose child entries.
**Scale/Scope**: About 12 service files, 6 web UI files, docs, and about 15 test files.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked
until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart,
tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature changes the web UI. Phone support level: **reduced**. The
phone layout shows the standard log as cards and the "Verbose log" checkbox, with no verbose log. The page follows
docs/mobile-ui-principles.md (no horizontal scroll, touch targets of 44 px, back arrow to More). The level table in
that doc changes from `desktop-only` to `reduced`.

| Gate | Result |
|---|---|
| I. Code quality | Pass. One new repository class with the existing pattern. The verbose check is in one class. The grid moves to its own component; the page file gets smaller. |
| II. Testing | Pass with tasks. Unit tests: standard store (add, finalize, query, filters, cleanup, start sweep), result and message rules, verbose gate (off, on, change during a run, missing queue root), settings repository. Integration tests: a queue run with the setting off and on, retention for the two stores, Monitor last outcome with the setting off. Contract tests: `/standard` and `/settings` shapes and OpenAPI text. Jest: tabs, checkbox, phone layout, shared filters, "Details" link. |
| III. UX consistency | Pass. Same filters, same status chips, same time display option on the two tabs. Phone level stated. |
| IV. Performance | Pass. Goals above. A test checks the list time for 10 000 standard entries, as `ExecutionLogsPerformanceIntegrationTests` does for the verbose list. |
| V. Living docs | Pass with tasks: `docs/architecture.md` (execution log section, top summary line, "Last reviewed" date), `docs/mobile-ui-principles.md` (level table), `CHANGELOG.md`, `specs/STATUS.md` (new row 228), and the Status line of this spec. |
| Workflow: shard balance | Pass with a task: measure the unit, integration, and contract shards after the new tests (`scripts/ci/measure-shards.ps1`). |
| Workflow: version bump | Pass with a task: tasks.md T055 bumps `installer/versioning/version.override.json` before the push. |
| VI. STE | Pass with a task: all new comments, OpenAPI text, UI text, and docs in STE. |

Post-design re-check: Pass. No violation needs a justification.

## Project Structure

### Documentation (this feature)

```text
specs/228-verbose-execution-logs/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── execution-logs-api.md
│   └── execution-logs-ui.md
├── checklists/requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/GameBot.Domain/Logging/
├── StandardLogModels.cs                 # NEW: StandardLogEntry, StandardLogKinds, StandardLogResults, StandardLogQuery, StandardLogPage
├── IStandardLogRepository.cs            # NEW
├── FileStandardLogRepository.cs         # NEW: standard-logs/<id>.json, cache, query, DeleteExpiredAsync, CloseAbandonedRunningAsync
├── ExecutionLogSettings.cs              # NEW: VerboseEnabled, UpdatedAtUtc
└── ExecutionLogSettingsRepository.cs    # NEW: config/execution-log-settings.json, cached

src/GameBot.Service/
├── Services/ExecutionLog/ExecutionLogContext.cs     # + OriginatingQueueName, Stopped, GoalReached
├── Services/ExecutionLog/ExecutionLogService.cs     # + standard writes, verbose gate, EnsureQueueRoot, cleanup of two stores, settings, standard query
├── Services/ExecutionLog/StandardLogWriter.cs       # NEW: builds standard entries (result and message rules), used by ExecutionLogService
├── Services/SequenceExecution/SequenceExecutionService.cs  # copy OriginatingQueueName to child context; set Stopped and GoalReached on finalize
├── Services/QueueExecution/QueueExecutionService.cs        # set OriginatingQueueName in the two firing contexts
├── Services/QueueExecution/QueueMonitorService.cs          # last outcome: standard store first, verbose store second
├── Hosted/ExecutionLogRetentionCleanupService.cs           # start sweep of the two stores
├── Endpoints/ExecutionLogsEndpoints.cs                     # + GET /standard, GET and PUT /settings
├── Models/ExecutionLogs.cs                                 # + StandardLogEntryDto, StandardLogListResponseDto, ExecutionLogSettingsDto, ExecutionLogSettingsPatchDto
└── GameBotServiceSetup.cs                                  # register the two new repositories

src/web-ui/src/
├── pages/ExecutionLogs.tsx              # shared filter state, checkbox, tabs (desktop), phone layout
├── pages/VerboseLogGrid.tsx             # NEW: the existing grid, moved; + focus target for the "Details" link
├── pages/StandardLogView.tsx            # NEW: groups by queue; table (desktop) and cards (phone)
├── pages/standardLogGroups.ts           # NEW: pure grouping and row text
├── pages/SettingsPages.css              # tab, group, and card styles
├── services/executionLogsApi.ts         # + listStandardLogs, getExecutionLogSettings, setExecutionLogSettings
└── types/navigation.ts                  # execution-logs: phone 'reduced'; MORE_ROWS / MORE_DESKTOP_ONLY_ROWS

tests/unit/ExecutionLogs/
├── FileStandardLogRepositoryTests.cs           # NEW
├── StandardLogWriterTests.cs                   # NEW: result and message rules
├── ExecutionLogVerboseGateTests.cs             # NEW
└── ExecutionLogSettingsRepositoryTests.cs      # NEW
tests/unit/Queues/QueueMonitorLastOutcomeTests.cs   # NEW or extended
tests/integration/ExecutionLogs/
├── StandardLogIntegrationTests.cs              # NEW: queue run, direct run, step-through, verbose off and on
├── StandardLogRetentionIntegrationTests.cs     # NEW: same policy for two stores
└── StandardLogPerformanceIntegrationTests.cs   # NEW
tests/integration/VerboseLogDefault.cs          # NEW: [ModuleInitializer] sets Service__ExecutionLogs__VerboseDefault=true
tests/contract/VerboseLogDefault.cs             # NEW: same
tests/contract/ExecutionLogs/
├── StandardLogApiContractTests.cs              # NEW
└── ExecutionLogsApiDescriptionTests.cs         # + new endpoints
src/web-ui/src/pages/__tests__/
├── ExecutionLogs.levels.test.tsx               # NEW: tabs, checkbox, shared filters, Details link
├── ExecutionLogsResponsive.test.tsx            # phone: standard log, no Verbose tab
└── standardLogGroups.test.ts                   # NEW
```

**Structure Decision**: Existing single-solution layout. The domain project gets the stores. The service project
gets the writes, the gate, and the endpoints. The web UI page splits into a page, a verbose grid, and a standard view.

## Design notes

- **Data**: see [data-model.md](data-model.md). **API**: see [contracts/execution-logs-api.md](contracts/execution-logs-api.md).
  **UI**: see [contracts/execution-logs-ui.md](contracts/execution-logs-ui.md). **Decisions**: see [research.md](research.md).
- **Verbose gate** (spec FR-006 to FR-010, research R3): a private method `IsVerboseAsync()` in `ExecutionLogService`
  reads the cached setting. When the settings repository is null (unit tests), it returns `true`.
  - Opener calls (queue start, sequence start, single step, standalone command, one-call sequence, device fault) skip
    the verbose write when it returns `false`.
  - A command with a parent id is written only when the parent verbose entry exists (`_repository.GetAsync`).
  - A finalize updates a verbose entry when it exists, and writes nothing when it does not exist, whatever the setting is.
  - With the setting off, `LogQueueRotateAsync` closes the old segment and opens no new root (research R3).
  - Before a verbose sequence start with a parent root id, `EnsureQueueRootAsync` writes the queue root entry if it
    does not exist.
- **Standard writes** (spec FR-001 to FR-005, research R2 and R6): `StandardLogWriter` builds the entries. A standard
  write failure is caught and logged with a new `LoggerMessage` (event id 7106). It does not stop the run, and it
  does not stop the verbose write.
- **Queue-kind standard entries** (research R4): `LogQueueStartAsync` and `LogQueueFinalizeAsync` also write a
  standard entry of kind `queue`. Its id is the run id (the first root id), which the 24-hour rotation does not change.
  `LogQueueFinalizeAsync` gets the new optional parameter `runId`. The entry `Message` holds the run summary. The
  standard list does not return these entries. `QueueMonitorService` reads them.
- **Cleanup** (spec FR-016, research R7): `CleanupExpiredAsync` cleans the two stores and returns the sum. The start
  sweep closes `running` entries in the two stores.
- **Grouping** (spec FR-015): the API returns a flat list, newest first. The UI groups the loaded rows by queue id
  (`null` = "Direct runs"). The group order is the order of the newest run of each group. A "Load more" button loads
  the next page and adds its rows to the groups.
- **Shared filters** (spec FR-017): one filter state in `ExecutionLogs.tsx`. The standard list maps the status filter:
  `running` to `running`; `success` to `success`; `failure` to `failure` and `cancelled`; `goalReached` to entries
  with `goalReached: true`. The sort buttons apply to the verbose tab only. The standard log is always newest first.
- **Updates** (spec FR-018): the standard view polls every 2 s while any loaded standard entry is `running`, as the
  verbose grid does.
- **"Details" link** (spec FR-021): shown when `hasVerboseEntry` is true, in the desktop layout only.

## Complexity Tracking

No violations.
