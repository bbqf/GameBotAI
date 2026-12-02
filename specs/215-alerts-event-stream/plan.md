# Implementation Plan: Alerts event stream

**Branch**: `215-alerts-event-stream` | **Date**: 2026-12-02 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/215-alerts-event-stream/spec.md`

## Summary

The notification worker records each message that it decides to send as an `AlertEvent`: run messages, device alerts,
and notify texts. It records also when no target exists. A repeated failure is not recorded, the same as for a Telegram
target. A new store keeps the events in memory and in one JSON Lines file for each UTC day under
`<data>\alert-events`. The execution log cleanup cycle removes old events with the same retention policy. A new
endpoint `GET /api/alerts/events` gives the events with server-side sort, filter, and pages of 25 rows. The top tab
"Alerts" opens a new page with the event table, which polls every 5 seconds. The current Alerts page moves under
Settings as "Alert settings" and keeps its address `/notifications`. See [research.md](research.md) for each decision.

## Technical Context

**Language/Version**: C# (LangVersion preview) on .NET 9 (`src/GameBot.Domain`, `src/GameBot.Service`); TypeScript 5 + React 18 (`src/web-ui`)
**Primary Dependencies**: ASP.NET Core minimal API, `System.Threading.Channels`, `System.Text.Json`, Swashbuckle; Vite + Vitest + Testing Library; no new dependency
**Storage**: JSON Lines files `<data>\alert-events\alert-events-YYYYMMDD.jsonl` (new); the current execution log retention policy file (read only)
**Testing**: xUnit + FluentAssertions (`tests/unit`, `tests/integration`, `tests/contract`); Vitest (`src/web-ui/src/**/__tests__`); Playwright navigation specs (`src/web-ui/tests/e2e`)
**Target Platform**: Windows service (Linux in CI) and the web UI in a desktop or phone browser
**Project Type**: Web service + web UI
**Performance Goals**: The record adds less than 0.1 ms to the worker for each message (memory append and channel write). A query over 10,000 events in memory ends in less than 50 ms on the server. Thus the page shows in 2 seconds or less (SC-004). A unit test checks the query time with 10,000 events. The poll every 5 seconds reads one page of 25 rows. The PR has a performance note for the notification worker, because the worker is a hot path.
**Memory risk**: When the retention policy is off, the store keeps all events in memory with no limit (spec FR-009). One event needs about 300 bytes, so 100,000 events need about 30 MB. The plan accepts this risk. The PR performance note gives the measured memory for 10,000 events.
**Constraints**: A store failure MUST NOT stop, delay, or change a send (FR-007). The send behaviour, the streak state, and the last-sent state of the real targets MUST NOT change. Old links to `/notifications` MUST open "Alert settings".
**Scale/Scope**: Up to about 10,000 events in the retention period. About 10 new or changed backend files, about 10 web UI files, 4 docs, about 12 new or changed test files.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature changes the web UI. Phone support level of the new Alerts page: **reduced** (two-line rows, one filter for all columns, no column sort). The "Alert settings" page stays **full**. Both follow `docs/mobile-ui-principles.md`; the table of support levels in that document gets the new row.

| Gate | Status | Note |
|------|--------|------|
| I. Code quality | Pass | Small new types (`AlertEvent`, `FileAlertEventStore`, `AlertEventWriter`, `AlertEventQuery`). The worker gets one private method `Record(...)` for each record point, not longer methods. New log messages use `LoggerMessage`. |
| II. Testing | Pass | Unit tests for the store, the query, the worker record rules, and the cleanup; integration tests for the record with no target and with a fake Telegram target; contract tests for the endpoint and OpenAPI; Vitest for the page, the sort headers, and the navigation. Shard balance is checked with `scripts/ci/measure-shards.ps1`. |
| III. UX consistency | Pass | The page uses `PageHeader`, the filter bar classes, `ListView`, `StatusChip`, and the shared list states (rules H3, L1 to L14). The sort header goes into the shared `ListView`, not into the page. There are 3 documented exceptions to the UI guidelines: S3 (status texts with 2 words), L13, and ST1 (text fields in the filter bar). The spec Assumptions give the reasons, and T038 records them in `docs/ui-guidelines.md`. |
| IV. Performance | Pass | See Performance Goals. The worker hot path gets only a memory append. |
| V. Living documentation | Pass | `docs/architecture.md` (API, persistence, UI areas, "Last reviewed"), `docs/ui-guidelines.md` (N1 to N5 and a new rule for the Alerts page), `docs/mobile-ui-principles.md` (support level table), `specs/STATUS.md` line 215, `CHANGELOG.md`. |
| VI. STE | Pass | All new texts (UI, log messages, OpenAPI, errors) are in the contract in STE. |
| Version bump | Pass | Done before the push. |

Post-design re-check: Pass. No violation. The exceptions to rules S3, L13, and ST1 are in the spec Assumptions, and `docs/ui-guidelines.md` records them.

## Project Structure

### Documentation (this feature)

```text
specs/215-alerts-event-stream/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/alert-events-contract.md
├── checklists/requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/GameBot.Domain/
└── Alerts/
    ├── AlertEvent.cs                 # new: the record and the status keys
    ├── IAlertEventStore.cs           # new: Append, Query, DeleteOlderThanAsync
    ├── FileAlertEventStore.cs        # new: memory list + day files, load, cleanup
    └── AlertEventQuery.cs            # new: sort, filter, page, time text

src/GameBot.Service/
├── ApiRoutes.cs                                          # + AlertEvents = Base + "/alerts/events"
├── Endpoints/AlertEventsEndpoints.cs                     # new: GET /api/alerts/events
├── Contracts/Alerts/AlertEventListResponse.cs            # new: DTOs
├── Hosted/AlertEventWriter.cs                            # new: channel reader, file append
├── Hosted/ExecutionLogRetentionCleanupService.cs         # + alert event cleanup in the same cycle
├── Services/Notifications/QueueNotificationWorker.cs     # + record points, virtual last-sent rule
├── Services/Notifications/NotificationMessageFormatter.cs # + AlertExtraText (the text after the status)
├── Swagger/AlertEventsSchemaFilter.cs                    # new: status enum and descriptions
└── GameBotServiceSetup.cs                                # DI: store, writer, endpoint map

src/web-ui/src/
├── types/navigation.ts                       # new area `alerts`; `notifications` → settings "Alert settings"
├── App.tsx                                   # area parse, render of the new page
├── components/phone/MorePage.tsx             # row "Alert settings"
├── components/ui/ListView.tsx (+ types.ts, ui.css)  # optional sort headers
├── pages/AlertsPage.tsx (+ AlertsPage.css)   # new: filter bar, table, phone rows, poll
├── pages/NotificationsPage.tsx               # title "Alert settings"
├── services/alertEventsApi.ts                # new: query client
└── pages/alertEventText.ts                   # new: status key → chip state

tests/unit/Alerts/            FileAlertEventStoreTests.cs, AlertEventWriterTests.cs, AlertEventQueryTests.cs,
                              AlertEventQueryPerformanceTests.cs, AlertEventRetentionTests.cs
tests/unit/Notifications/     QueueNotificationWorkerAlertEventTests.cs
tests/integration/Alerts/     AlertEventRecordIntegrationTests.cs
tests/contract/Alerts/        AlertEventsContractTests.cs, AlertEventsOpenApiTests.cs
src/web-ui/src/pages/__tests__/AlertsPage.test.tsx
src/web-ui/src/components/ui/__tests__/ListView.sort.test.tsx
src/web-ui/src/types/__tests__/navigation.test.ts, src/web-ui/src/__tests__/navigation.spec.tsx (updated)
src/web-ui/tests/e2e/navigation-layout*.spec.ts (updated)

docs/architecture.md, docs/ui-guidelines.md, docs/mobile-ui-principles.md, specs/STATUS.md, CHANGELOG.md
```

**Structure Decision**: The current backend + web UI layout. No new project. The store is in `GameBot.Domain\Alerts`,
next to `GameBot.Domain\Logging`, because it is a persistence type with no ASP.NET dependency.

## Design notes

1. **Record points** (R-001, R-002): `StartSend` calls `RecordRun(job, status, queue name, sequence name, message)`
   after the cap check. The call must come before the target list read, so a target list failure does not stop the
   record. `HandleAlertAsync` calls `RecordAlert(alert, queueName)` before the target list read. `HandleTextAsync`
   calls `RecordText(send, queueName, sequenceName)` after the label. Each record method catches all exceptions.
   `StartSend` gets the names from `HandleJobAsync` through new parameters.
2. **Virtual target** (R-002): the worker field `_lastRecorded` (a `LastSentMessage?`) is used only on the worker
   thread. A failure with the same `LastSentMessage` value is skipped.
3. **Store** (R-003, R-004): `FileAlertEventStore` holds `ImmutableArray<AlertEvent>` sorted by time. `Append` swaps
   the array under a lock and writes to the channel. `Query` reads a snapshot, so a read never waits for a write.
   `AlertEventWriter` (hosted) appends lines with `FileShare.Read`. The cleanup and the writer use one `SemaphoreSlim`
   for the files.
4. **Query** (R-006, R-009): `AlertEventQuery.Run(snapshot, request)` applies the filters (ordinal ignore case
   `Contains`), the `q` filter (any of the five texts), the sort (stable), and the page. It gives
   `total`. The sort uses time, newest first, as the second key. The texts are the same texts that the UI shows: time
   text, status text, queue label, sequence label, and extra text, with "" for an empty value.
5. **Cleanup** (R-005): `ExecutionLogRetentionCleanupService` calls the alert cleanup inside its own `try`, after the
   execution log cleanup. A new log message reports the count of removed events.
6. **UI** (R-007, R-011 to R-013): `AlertsPage` keeps the query state (filters, sort, page) and calls
   `usePolling(load, { intervalMs: 5000, enabled: true })`. A filter change resets the page to 1 and uses a 300 ms
   debounce. The poll keeps the page number. When the total shrinks below the current page, the page goes to the last
   page.

## Complexity Tracking

No constitution violation. Nothing to justify.
