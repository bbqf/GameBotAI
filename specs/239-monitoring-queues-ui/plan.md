# Implementation Plan: Clearer Monitor and Queues pages, and tabs that always open their main view

**Branch**: `239-monitoring-queues-ui` | **Date**: 2026-12-23 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/239-monitoring-queues-ui/spec.md`

## Summary

The Monitor and Queues pages must show correct and short information, and each tab must open its main view.

- **Service**: The run loop publishes the firing group that it handles now. The monitor projection uses it to show the due bookings in run order, and to leave out only the run in progress. Three new API fields give the due-work flag, the session, and the failure-policy pause.
- **Web UI**: One set of functions gives the status, the filter, and the activity text. The Monitor page uses the same activity text. One function handles all navigation controls, and one leave guard asks about unsaved edits. The Device values of a running queue become links.

## Technical Context

**Language/Version**: C# on .NET 9 (service), TypeScript 5.6 with React 18 (web UI)
**Primary Dependencies**: ASP.NET Core minimal API, Swashbuckle; Vite 8. No new dependency
**Storage**: None. The new data is in memory or in the address of the page
**Testing**: xUnit with FluentAssertions (unit, integration, contract), Jest 30 with Testing Library, Playwright (e2e)
**Target Platform**: Windows service; desktop and phone browsers
**Project Type**: Web application (service and web UI)
**Performance Goals**: The monitor projection stays one pass over the entries and the bookings, with one sort: less than 5 ms for 100 entries and 100 bookings. The Monitor page does not poll more than the Queues list (one list call and one call for each running queue, each 5 s). A status change shows in 10 s or less (SC-004)
**Constraints**: No change of the run rules (FR-006). The marker does not raise `Changed`. API changes only add fields
**Scale/Scope**: About 10 queues and 10 emulators; about 25 source files

## Constitution Check

*GATE: Passed before Phase 0. Checked again after Phase 1: passed.*

| Principle | Result |
|---|---|
| I. Code quality | Pass. The projection moves to its own class `QueueUpcomingBuilder` with functions under 50 lines. The reset signals and the old phone guard are removed, not kept beside the new code. Public members get XML or TSDoc comments |
| II. Tests | Pass. Each defect gets a failing test first. Coverage of the touched areas stays at 80% of the lines and 70% of the branches or more. Test names have no underscores |
| III. UX consistency | Pass. **Phone support level: Monitor `full`, Queues `reduced` (no change).** The changes follow docs/mobile-ui-principles.md: the state is text on the row and not a tooltip, touch targets are 44 px or more, and unsaved values are not lost without a question. docs/ui-guidelines.md gets the new status and the new tab rules |
| IV. Performance | Pass. See the goals above |
| V. Living documentation | Pass. `docs/architecture.md` (with a new "Last reviewed" date), `docs/ui-guidelines.md`, `docs/mobile-ui-principles.md`, `CHANGELOG.md`, `specs/STATUS.md`, and the Status lines of the changed specs are tasks |
| VI. Simplified Technical English | Pass. All artifacts and UI texts use STE |
| Shard balance, version bump | Tasks in the last phase |

If `build` or a required `test` run fails, the work stops until the failure is fixed.

## Design

### D1: Marker of the firing group (service)

New file `QueueFiring.cs` with `QueueFiring`, `QueueLoopStep`, and `QueueFiringState` (data-model, sections 1 and 2). `QueueRunHandle` gets `Firing`, `BeginFiring`, `MarkFiringRunning`, `CompleteFiring`, `ClearFiring`, and `IsInFlightCancelled(string id)`.

`FireGroupAsync` gets the parameter `QueueFiring firing` in place of `sequenceId` (it reads `firing.SequenceId`). `DrainRunNextAsync` gets the parameter `QueueLoopStep step` (`RunNext` or `RunNextInPass`). The plan keys come from `plan.Keys[index]`. The daily-retry path calls the marker members itself. No condition, no order, and no wait of the loop changes.

### D2: Projection (service)

`QueueUpcomingBuilder.Build(...)` returns the ordered items and `HasDueWork`. It gets the handle, the schedule, the names, the time, and the cycle flag. `QueueMonitorService` keeps the current item, the entry states, and the last outcome. `QueueRunSchedule` gets `SnapshotDailyRetries()` (index, due time, attempt; only entries of the plan; no change of data). The rules are P-1 to P-10.

`QueueEntryStateReader` does not change, because the run-next call uses it (FR-006).

### D3: API fields (service)

`QueueMonitorSnapshot` gets `HasDueWork` and `SessionId` at the end, with defaults. `QueueMonitorResponse` gets the two fields. The endpoint `GetQueueMonitor` checks the session with `ISessionManager`. `QueueResponse` gets `FailurePolicyPaused` with `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]`. The Swagger example changes.

### D4: Status, filter, and activity (web UI)

- `queueStatus.ts`: `queueChipState(queue, monitor)`, `isQueueIdle(monitor)`, `queueStatusInput(detail, health)`.
- `queueFilter.ts`: the option `idle`, and `filterQueues(queues, name, status, monitors)`.
- `queueActivity.ts`: the new rules of `buildQueueActivity`.
- New `services/queueOverview.ts`: `loadQueueOverview()` returns `{ queues, monitors }`. `QueuesPage`, `PhoneQueuesView`, and `MonitoringPage` use it in place of two copies of the same code.
- `StatusChip` gets the state `idle`; `ui.css` and the token file get the new look.
- `QueuePauseControls` and `useQueuePauseCalls` handle the failure-policy pause as "paused".

### D5: Monitor page (web UI)

`sessionView.ts` gets `sessionActivity` and `queueNameLine`. `SessionList` gets the new columns. `MonitoringPage` reads the overview in the same poll. A failed overview call keeps the old data and does not hide the sessions. `NotLiveBadge` gets the optional props `text` and `testId`.

### D6: Navigation (web UI)

`App.tsx` gets `navigateTo(area, tab?)`:

1. `requestLeave(() => …)` runs the steps below, or asks first.
2. Phone: `pushScreen({ area, queueId: null })`. Then on both layouts: remove the item parameters from the current entry with `replaceState`.
3. Set `linkedItem` to null, the area, the tab, and the phone queue and entry to null.
4. Raise `navKey`.

The area content is in `<React.Fragment key={navKey}>`. A layout change does not change the key, thus the content stays. The address sync removes `session` and `fromQueue` when the area is not `monitoring`, and `gameId` and `instanceIndex` when the area is not `game-install` or `account-backups`.

`navResetSignal`, `useResetSignal`, `authoringResetSignal`, and `queuesResetSignal` are removed.

### D7: Leave guard (web UI)

New `lib/leaveGuard.ts`: `registerLeaveGuard(guard)` (returns the function that removes it), `requestLeave(proceed)`, and `shouldBlockLeave()`. Before `requestLeave` calls `proceed` after a question, it removes the guard, so that the next step is not asked again. A hook `useLeaveGuard(blocking, ask)` registers a guard while a page is mounted and `blocking` is true.

- `useUnsavedChangesPrompt` registers a guard with `window.confirm`. `confirmNavigate` and `beforeunload` do not change.
- `QueuesPage` registers a guard for the states `error` and `saving` with its current dialog. `openSettings` sets the save state to `idle`, so that a later click does not ask about the old state.
- `PhoneEntryPage` registers a guard with its dialog. It keeps the pending action and runs it after "Drop changes".
- The phone popstate handler steps forward and then calls `requestLeave(() => window.history.back())`.

`lib/phoneLeaveGuard.ts` and the prop `leaveRequest` are removed.

### D8: Device link (web UI)

New `components/queues/DeviceMonitorLink.tsx`. `NowRunningCard` and `QueueSummaryCard` get `onOpenMonitor?: (sessionId: string) => void`, the queue ID, and the session ID. `App.tsx` gets `handleOpenMonitor(sessionId, queueId)`: it asks the guard, writes the address (phone: `pushScreen` with `sessionId`), adds `fromQueue`, and opens the area. `MonitoringPage` gets `onOpenQueue?: (queueId: string) => void` for the back arrow. `QueuesPage` gets `openQueueId` and opens this queue one time at its mount.

## Project Structure

### Documentation (this feature)

```text
specs/239-monitoring-queues-ui/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── api.md
│   └── ui.md
├── checklists/requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/GameBot.Service/
├── Services/QueueExecution/
│   ├── QueueFiring.cs               # new
│   ├── QueueUpcomingBuilder.cs      # new
│   ├── QueueRunHandle.cs
│   ├── QueueRunSchedule.cs
│   ├── QueueExecutionService.cs
│   ├── QueueMonitorService.cs
│   └── QueueMonitorSnapshot.cs
├── Contracts/Queues/                # QueueMonitorResponse.cs, QueueResponse.cs
├── Endpoints/QueuesEndpoints.cs
└── Swagger/SwaggerConfig.cs

src/web-ui/src/
├── App.tsx
├── lib/                             # leaveGuard.ts (new), phoneHistory.ts, navigation.ts
├── hooks/                           # useLeaveGuard.ts (new), useUnsavedChangesPrompt.ts
├── types/navigation.ts
├── services/                        # queueOverview.ts (new), queues.ts
├── components/queues/               # DeviceMonitorLink.tsx (new) and the status, activity, and detail files
├── components/monitoring/           # SessionList.tsx, sessionView.ts
├── components/ui/                   # StatusChip.tsx, ui.css
└── pages/                           # MonitoringPage, QueuesPage, CommandsPage, GamesPage, SequencesPage, images/

tests/unit/Queues/, tests/integration/Queues/, tests/contract/Queues/
src/web-ui/src/**/__tests__/, src/web-ui/tests/e2e/
```

**Structure Decision**: The current structure of the service and the web UI stays. New code goes beside the code that it extends.

## Complexity Tracking

No violation of the constitution.
