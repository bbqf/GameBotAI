# Tasks: Alerts event stream

**Input**: Design documents from `specs/215-alerts-event-stream/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/alert-events-contract.md, quickstart.md

**Tests**: Required (constitution Principle II). Write each test first and make sure that it fails before the implementation task.

**Organization**: One phase for each user story, in priority order. Stories 2 and 3 have the same priority (P2). Story 2 comes first because it uses the page of story 1.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no open dependency)
- **[Story]**: The user story of the task (US1 to US4)

## Phase 1: Setup

- [X] T001 Run `dotnet build "C:\src\GameBot\GameBot.sln"` and `npm --prefix "C:\src\GameBot\src\web-ui" run build` on the branch before any change. Write down the result. The base line must be green (constitution "build and test gate").

---

## Phase 2: Foundational (blocks all stories)

**Purpose**: The event type, the store, and the writer that all stories use.

- [X] T002 [P] Create `src/GameBot.Domain/Alerts/AlertEvent.cs` with the sealed record `AlertEvent`. It has the fields of data-model.md. Add the static class `AlertEventKinds` (`run`, `device`, `notify`). Add the static class `AlertEventStatuses` with the 9 keys of data-model.md and `TextOf(string key)`, for example "Goal reached". Add the const `MaxTextLength = 4000`. Add the factory `AlertEvent.Create(...)`: it sets a new GUID ("N"), cuts `Text` to 4000 characters with "…", and changes a blank name to null. Write STE doc comments on all public members.
- [X] T003 [P] Create `src/GameBot.Domain/Alerts/IAlertEventStore.cs` with these members: `void Append(AlertEvent e)` (never throws, never blocks); `IReadOnlyList<AlertEvent> Snapshot()` (time order, oldest first); `ChannelReader<AlertEvent> PendingWrites`; `Task WriteAsync(AlertEvent e, CancellationToken ct)`; `Task EnsureLoadedAsync(CancellationToken ct)`; `Task<int> DeleteOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken ct)`. Write STE doc comments with the inputs, the outputs, and the error modes.
- [X] T004 [P] Write unit tests for `FileAlertEventStore` in `tests/unit/Alerts/FileAlertEventStoreTests.cs`. Use a temp folder for each test. Cover these cases: append, then snapshot; `WriteAsync` adds one line to `alert-events-YYYYMMDD.jsonl` of the UTC day; a load from 2 day files gives time order; a broken line is skipped and the other lines load; a file with another name is ignored; `DeleteOlderThanAsync` deletes the old day files, rewrites the boundary day file, removes the events from memory, and returns the count; an `Append` during a delete stays; the file has no null fields.
- [X] T005 Create `src/GameBot.Domain/Alerts/FileAlertEventStore.cs` (research R-003 and R-004, data-model "File layout"). Use the folder `<storageRoot>\alert-events`. Keep an `ImmutableArray<AlertEvent>` in memory and swap it under a lock. Use an unbounded `Channel<AlertEvent>` for `PendingWrites`. Use one `SemaphoreSlim` for the file access of the writer and of the cleanup. Load the files at the first `Snapshot` or `EnsureLoadedAsync`. Use the JSON web defaults with `DefaultIgnoreCondition = WhenWritingNull`. Write the new boundary file to `*.tmp`, then replace the file. Add the callback `Action<string, int>? OnSkippedLines` for the warning about broken lines. Make T004 pass.
- [X] T006 [P] Write unit tests for `AlertEventWriter` in `tests/unit/Alerts/AlertEventWriterTests.cs` with a fake `IAlertEventStore` and a fake logger. Cover these cases: the writer calls `EnsureLoadedAsync` one time at start; each event from `PendingWrites` goes to `WriteAsync` in order; a `WriteAsync` that throws writes log 12051, and the next event is still written; the callback of the store writes log 12052; a stop of the host ends the loop with no error.
- [X] T007 Create `src/GameBot.Service/Hosted/AlertEventWriter.cs` as a `BackgroundService`. It reads `IAlertEventStore.PendingWrites` and calls `WriteAsync` for each event. A failure writes log 12051 (contract "Service log messages"), and the loop continues. At start, it calls `EnsureLoadedAsync` and gives the store a logger callback for log 12052. Use `LoggerMessage`. Make T006 pass.
- [X] T008 Register the store as a singleton in `src/GameBot.Service/GameBotServiceSetup.cs` next to the notification worker (line ~327). Use `new FileAlertEventStore(storageRoot)` with the same `storageRoot` as `ExecutionLogRetentionPolicyRepository`. Add `AddHostedService<AlertEventWriter>()`.

**Checkpoint**: The build is green. The store works, but nothing records an event yet.

---

## Phase 3: User Story 1 - See the alert events in the Alerts tab (Priority: P1) 🎯 MVP

**Goal**: The worker records each message that it decides to send. The API gives the events, newest first. The top tab "Alerts" shows them in a table that updates every 5 seconds. The old targets page moves under Settings in the same step, so that the navigation stays correct.

**Independent Test**: Run a queue so that it sends a failure and a success. Open the Alerts tab. 2 rows show, newest first. They have the same status, queue, sequence, and text as the Telegram messages. This is also true with no target.

### Tests for User Story 1

- [X] T009 [P] [US1] Write unit tests for the record rules in `tests/unit/Notifications/QueueNotificationWorkerAlertEventTests.cs`. Use `NotificationTestSupport` and a fake `IAlertEventStore`. Cover these cases:
  - success, failure, cancelled, recovered, and goal reached are recorded with the queue and sequence names; goal reached has the message in `Text`;
  - a job at level None, a plain success with the exclude option, and a success at level Failure are not recorded;
  - a repeated failure is not recorded; a failure after another recorded message is recorded (research R-002);
  - a job that the send cap drops is not recorded;
  - a run message is recorded with no target, and also when the read of the target list throws;
  - not live (with the reason or "unknown"), live again, and recovery failed ("after 3 attempts") are recorded with no sequence;
  - a notify text is recorded with status `message`, the queue name, the sequence name, and the author text; an adhoc notify text has no queue;
  - a store `Append` that throws does not stop the send to a fake target (FR-007);
  - the test message of a target is not recorded.
- [X] T010 [P] [US1] Write unit tests for the query in `tests/unit/Alerts/AlertEventQueryTests.cs`. Cover these cases: the default order is time, newest first; a label is the name, else the ID, else ""; the time text is `yyyy-MM-dd HH:mm:ss` in the given offset (0, +60, −300); page 2 of 30 events has 5 rows and `Total` 30; a page after the last page is empty and has the correct `Total`.
- [X] T011 [P] [US1] Write a performance test in `tests/unit/Alerts/AlertEventQueryPerformanceTests.cs`. Make 10,000 events. Make sure that one query with the default order ends in less than 50 ms. Make sure that one query with all 5 filters and a sort by queue also ends in less than 50 ms (plan "Performance Goals", SC-004). Use the median of 5 runs after one warm-up run.
- [X] T012 [P] [US1] Write contract tests in `tests/contract/Alerts/AlertEventsContractTests.cs` for `GET /api/alerts/events`. Cover these cases: 401 with no sign-in; 200 with the response shape of the contract (camelCase fields, null fields omitted, `queueLabel` and `sequenceLabel` "" when empty); each 400 case of the contract table gives `error.code` `invalid_query` with the message and hint texts of the contract.
- [X] T013 [P] [US1] Write a contract test in `tests/contract/Alerts/AlertEventsOpenApiTests.cs`. The OpenAPI document must have the operation `ListAlertEvents` with the tag `Alerts`. It must have the 11 query parameters and the `status` enum with the 9 keys.
- [X] T014 [P] [US1] Write an integration test in `tests/integration/Alerts/AlertEventRecordIntegrationTests.cs`. Use the pattern of `tests/integration/Notifications/NotificationIntegrationHelpers.cs`. Cover these cases:
  - with no target, a queue run with a failure and then a success gives 2 rows from `GET /api/alerts/events`, `recovered` first, then `failure`;
  - with a fake Telegram handler, the row texts agree with the sent Telegram texts (SC-001);
  - after a restart of the host on the same data folder, the rows still show (FR-008).
- [X] T015 [P] [US1] Write Vitest tests in `src/web-ui/src/pages/__tests__/AlertsPage.test.tsx` with a mock of `alertEventsApi`. Cover these cases:
  - the desktop table has the columns Time, Status, Queue, Sequence, and Text;
  - each status key shows the chip state and text of research R-008;
  - an empty sequence or text shows "—"; the tooltip has the full text;
  - "Loading…" shows on the first load only; an empty list shows "No items.";
  - a load error shows the error text and **Try again**;
  - a failed poll keeps the rows and shows the error text in `ui-message-area`;
  - the poll every 5 seconds keeps the page number (use fake timers);
  - the phone rows show "<queue> · <sequence>", the chip, and the time text; a tap opens the `InfoDialog` with the full text.
- [X] T016 [P] [US1] Update `src/web-ui/src/types/__tests__/navigation.test.ts`. Cover these cases:
  - `MAIN_TABS` and `PHONE_TABS` have `alerts` in place of `notifications`; `mainTabOf('alerts')` and `phoneTabOf('alerts')` give `alerts`;
  - `SETTINGS_SUB_TABS` is `execution-logs`, `notifications`, `execution`, `configuration`, `gamepacks`, `update`;
  - the `notifications` area has the label "Alert settings", the group `settings`, and the phone level `full`;
  - `mainTabOf('notifications')` gives `settings`; `phoneTabOf('notifications')` gives `more`; `hasMoreBack('notifications')` is true;
  - `MORE_ROWS` starts with `notifications`.
- [X] T016a [P] [US1] Update `src/web-ui/src/__tests__/navigation.spec.tsx`, `src/web-ui/src/components/phone/__tests__/MorePage.test.tsx`, and the Playwright specs `src/web-ui/tests/e2e/navigation-layout.spec.ts`, `src/web-ui/tests/e2e/navigation-layout.mobile.spec.ts`, and `src/web-ui/tests/e2e/navigation.spec.ts`. Cover these cases:
  - the Settings tab shows the sub-tab "Alert settings" in the second place;
  - the top tab "Alerts" and the bottom tab "Alerts" open the event table;
  - `?area=notifications` and the path `/notifications` open the targets page, and the Settings tab is active;
  - the More page has "Alert settings" as the first menu row, and the page shows the back arrow to More.

### Implementation for User Story 1

- [X] T017 [US1] Add the static method `AlertExtraText(QueueAlertKind kind, string? reason, int attempts)` to `src/GameBot.Service/Services/Notifications/NotificationMessageFormatter.cs`. It gives the reason or "unknown" for `NotLive`, null for `LiveAgain`, and "after N attempts" for `RecoveryFailed`. Make `FormatAlert` use it. The Telegram text must not change, so the current `NotificationMessageFormatterTests` must stay green.
- [X] T018 [US1] Change `src/GameBot.Service/Services/Notifications/QueueNotificationWorker.cs` (plan "Design notes" 1 and 2):
  - add the constructor parameter `IAlertEventStore`;
  - add the field `_lastRecorded` (`LastSentMessage?`), for the worker thread only;
  - add the private methods `RecordRun`, `RecordAlert`, and `RecordText`; each has a `try`/`catch` that writes log 12050;
  - give the queue name and the sequence name from `HandleJobAsync` to `StartSend`;
  - in `StartSend`, call `RecordRun` after the cap check and before the read of the target list;
  - in `RecordRun`, skip a failure that is the same as `_lastRecorded`, and set `_lastRecorded` for each recorded run message;
  - in `HandleAlertAsync`, call `RecordAlert` before the read of the target list, and set `_lastRecorded`;
  - in `HandleTextAsync`, call `RecordText` after `LabelTextAsync`; read the sequence name one time; do not change `_lastRecorded`;
  - update `tests/unit/Notifications/NotificationTestSupport.cs` (line ~150) and each other `new QueueNotificationWorker(` call in the tests.

  Make T009 pass.
- [X] T019 [P] [US1] Create `src/GameBot.Domain/Alerts/AlertEventQuery.cs` (research R-006 and R-009, data-model "AlertEventQueryRequest"). Add the records `AlertEventQueryRequest`, `AlertEventRow` (the event and its 5 texts), and `AlertEventPage(Items, Total, Page, PageSize)`. Add `static AlertEventPage Run(IReadOnlyList<AlertEvent> snapshot, AlertEventQueryRequest request)`. It applies the 5 filters with `Contains` and `StringComparison.OrdinalIgnoreCase`. It applies `Q` to all 5 texts. It sorts with a stable sort and uses time, newest first, as the second key. Then it takes the page. Make T010 and T011 pass.
- [X] T020 [US1] Add `internal const string AlertEvents = Base + "/alerts/events";` to `src/GameBot.Service/ApiRoutes.cs`. Create the DTOs `AlertEventDto` and `AlertEventListResponseDto` in `src/GameBot.Service/Contracts/Alerts/AlertEventListResponse.cs`. Create `src/GameBot.Service/Endpoints/AlertEventsEndpoints.cs` with `MapAlertEventEndpoints`. The group has the tag `Alerts` and the 401 metadata. `GET ""` has the name `ListAlertEvents`. It checks each parameter of the contract and gives 400 `invalid_query` with the contract texts. Map it in `src/GameBot.Service/GameBotServiceSetup.cs` next to `MapExecutionLogEndpoints`. Make T012 pass.
- [X] T021 [P] [US1] Create `src/GameBot.Service/Swagger/AlertEventsSchemaFilter.cs`. It adds the `status` enum with the 9 keys and an STE description for each query parameter and field. Register it with the other schema filters. Make T013 pass.
- [X] T022 [P] [US1] Create `src/web-ui/src/services/alertEventsApi.ts`. Add the types `AlertEventStatus`, `AlertEvent`, `AlertEventPage`, and `AlertEventQuery`. Add `listAlertEvents(query)`. It calls `GET /api/alerts/events` with the shared API client. It sends `tzOffsetMinutes = -new Date().getTimezoneOffset()`. It does not send blank filters.
- [X] T023 [P] [US1] Create `src/web-ui/src/pages/alertEventText.ts` with `chipStateOf(status: AlertEventStatus): ChipState`. Use the table of research R-008.
- [X] T024 [US1] Change the navigation in `src/web-ui/src/types/navigation.ts` (research R-011) in one step:
  - add `'alerts'` to `NavigationAreaId`;
  - add the area `{ id: 'alerts', label: 'Alerts', path: '/alerts', order: 2, phone: 'reduced', icon: 'alerts', group: 'main' }`;
  - in `MainTabId`, `PhoneTabId`, `MAIN_TABS`, `PHONE_TABS`, and `phoneTabOf`, use `alerts` in place of `notifications`;
  - change the `notifications` area to `label: 'Alert settings'`, `order: 1`, `group: 'settings'`, `phone: 'full'`;
  - give the other settings areas the order `execution` 2, `configuration` 3, `gamepacks` 4, `update` 5, `more` 6;
  - add `notifications` to `SETTINGS_SUB_TABS` after `execution-logs`, to the start of `MORE_ROWS`, and to `hasMoreBack`.

  Make T016 pass. The `MorePage` reads `MORE_ROWS`, so the More row needs no other change.
- [X] T025 [US1] Change `src/web-ui/src/App.tsx`. `getInitialArea` accepts the area `alerts` and the path `/alerts`; put the `/alerts` check before the `/notifications` check. For `activeArea === 'alerts'`, show `AlertsPage`. Show the `notifications` page under the Settings sub-tabs on the desktop, and with the back arrow to More on the phone.
- [X] T026 [US1] Create `src/web-ui/src/pages/AlertsPage.tsx` and `src/web-ui/src/pages/AlertsPage.css` (contract "Alerts page"):
  - `PageHeader` with the title "Alerts";
  - `ListView` with the `aria-label` "Alert events" and the 5 columns and widths of the contract;
  - the time in monospace; the status as `StatusChip` with `chipStateOf`; a `text()` function for each column, so that "—" and the tooltip work;
  - a row under the table with "Page N of M" and the buttons "Previous" and "Next";
  - `usePolling(load, { intervalMs: 5000, enabled: true })`;
  - the list states, and the poll error in `ui-message-area`;
  - when `total` falls below the current page, go to the last page;
  - phone rows with `phone.title`, `phone.chip`, and `phone.meta`;
  - `onRowClick` opens `InfoDialog` with the title "<status text> · <time text>" and the lines Queue, Sequence, and Text.

  Make T015 and T016a pass.

**Checkpoint**: The Alerts tab shows the event stream on the desktop and on the phone, newest first, with no filter yet. The targets page shows under Settings and opens from `/notifications`.

---

## Phase 4: User Story 2 - Filter and sort the alert events (Priority: P2)

**Goal**: The operator filters each column with a part of the text and sorts with a click on a header.

**Independent Test**: Make events of "Farm A" and "Farm B". Type "rm b" into "Filter by queue". Only the rows of "Farm B" show. Click "Queue": the order changes. Click again: the direction changes.

### Tests for User Story 2

- [X] T027 [P] [US2] Add filter and sort tests to `tests/unit/Alerts/AlertEventQueryTests.cs`. Cover these cases:
  - each of the 5 filters matches a part of the text and ignores the case; "rm b" finds "Farm B";
  - the status filter matches the text; "goal" finds `goalReached`;
  - 2 filters combine with AND; `Q` matches any column and combines with AND; blank filters match all rows;
  - the sort by each of the 5 columns works in both directions;
  - rows with the same value stay in time order, newest first;
  - a filter that matches nothing gives `Total` 0.
- [X] T028 [P] [US2] Add a 200 case to `tests/contract/Alerts/AlertEventsContractTests.cs` with `filterQueue` and `sortBy=queue&sortDirection=asc`. The 400 cases are in T012 only.
- [X] T029 [P] [US2] Write Vitest tests in `src/web-ui/src/components/ui/__tests__/ListView.sort.test.tsx`. Cover these cases:
  - a column with `sortKey` shows a header button;
  - the active header has `aria-sort` "ascending" or "descending" and the `collapse` or `expand` icon;
  - the other sortable headers have `aria-sort` "none";
  - a click calls `onSortChange` with the key;
  - a column with no `sortKey` shows plain text;
  - a list with no `sort` prop shows as before; the current `ListView.test.tsx` stays green.
- [X] T030 [P] [US2] Add filter and sort tests to `src/web-ui/src/pages/__tests__/AlertsPage.test.tsx`. Cover these cases:
  - the filter bar has the 5 fields with their placeholders and `aria-label`s, and no labels above them;
  - a filter change sends the filter after a debounce of 300 ms, and the page goes back to 1;
  - a click on "Status" sends `sortBy=status&sortDirection=asc`; a second click sends `desc`;
  - a first click on "Time" sends `desc`;
  - "No items." shows when the result is empty, and the filter bar stays;
  - the phone shows one field "Filter" that sends `q`, and no sort control.

### Implementation for User Story 2

- [X] T031 [US2] Add the sort headers to the shared list (research R-013):
  - add `sortKey?: string` to `ListColumn` in `src/web-ui/src/components/ui/types.ts`;
  - add the props `sort?: { key: string; direction: 'asc' | 'desc' }` and `onSortChange?: (key: string) => void` to `src/web-ui/src/components/ui/ListView.tsx`;
  - in `DesktopList`, a header with `sortKey` and `onSortChange` is a `<button type="button" className="ui-list__sort">` with the header text;
  - the active column shows the `Icon` `collapse` (asc) or `expand` (desc), and its `th` gets `aria-sort`;
  - add the `.ui-list__sort` styles to `src/web-ui/src/components/ui/ui.css`: no border, the header font, the full cell width, and a focus ring.

  Make T029 pass.
- [X] T032 [US2] Add the filter bar and the sort to `src/web-ui/src/pages/AlertsPage.tsx`:
  - the desktop `ui-filter-bar` has 5 text fields, 40 px high, with 14 px text (rule H3);
  - the phone has one field "Filter", full width and 44 px high;
  - a filter change uses a debounce of 300 ms and sets the page to 1;
  - the default sort is `time`/`desc`; a new column starts with `asc`, but `time` starts with `desc`; a click on the same column changes the direction;
  - give `sortKey` to each column, and give `sort` and `onSortChange` to `ListView` on the desktop only.

  Make T030 pass.

**Checkpoint**: Stories 1 and 2 work. The table filters and sorts all stored events.

---

## Phase 5: User Story 3 - Find the alert targets under Settings (Priority: P2)

**Goal**: The targets page is "Alert settings" under Settings (desktop) and More (phone). Old links open it.

**Independent Test**: On the desktop, open Settings, then "Alert settings". Add a target and send a test message. On the phone, open More, then "Alert settings", and use the back arrow to go to More. `/notifications` opens "Alert settings".

### Tests for User Story 3

The navigation tests are in US1 (T016, T016a), because T024 and T025 move the navigation.

- [X] T033 [P] [US3] Update `src/web-ui/src/pages/__tests__/NotificationsPage.spec.tsx`. The page title is "Alert settings". All target functions work as before: list, add, edit, test, and delete.

### Implementation for User Story 3

- [X] T036 [US3] In `src/web-ui/src/pages/NotificationsPage.tsx`, change the title from "Alerts" to "Alert settings". If the `aria-label` of the section says "Alerts", change it too. Make T033 pass.

**Checkpoint**: All functions of the old Alerts page work from "Alert settings". The old address opens it.

---

## Phase 6: User Story 4 - Old events go away with the execution logs (Priority: P3)

**Goal**: The execution log retention cycle removes the old alert events with the same policy.

**Independent Test**: Set the retention on with 1 day. Make an event that is older than 1 day. After one cleanup cycle, the old event is gone and a new event stays. With the retention off, nothing is removed.

### Tests for User Story 4

- [ ] T037 [P] [US4] Write unit tests in `tests/unit/Alerts/AlertEventRetentionTests.cs`. Use the pattern of `tests/unit/ExecutionLogs/ExecutionLogRetentionCleanupServiceLogTests.cs`. Cover these cases:
  - with the policy on and N days, one cycle calls `DeleteOlderThanAsync` with the cutoff `UtcNow − max(1, N)` days;
  - when the count is more than 0, the cycle writes log 12053;
  - with the policy off, the cycle does not call `DeleteOlderThanAsync`;
  - an exception from the alert cleanup writes log 12054; the execution log cleanup still runs in the same cycle and in the next cycle;
  - a changed policy applies in the next cycle (FR-010).

### Implementation for User Story 4

- [ ] T038 [US4] Change `src/GameBot.Service/Hosted/ExecutionLogRetentionCleanupService.cs` (research R-005). After `CleanupExpiredAsync`, when `policy.Enabled` is true, get `IAlertEventStore` from the scope. Call `DeleteOlderThanAsync(DateTimeOffset.UtcNow - TimeSpan.FromDays(Math.Max(1, policy.RetentionDays)))` in its own `try`/`catch`. Add the `LoggerMessage` methods for 12053 and 12054. Make T037 pass.

**Checkpoint**: All 4 stories work.

---

## Phase 7: Polish and cross-cutting concerns

- [ ] T039 [P] Update `docs/architecture.md`:
  - add the section "Alert event stream (feature 215)"; write about the record points, the virtual last-sent rule, and the store with its day files;
  - in the same section, write about the writer, the retention, and the API `GET /api/alerts/events`;
  - add `<data>\alert-events` to the persistence layout;
  - change the web UI line: the Alerts page, and "Alert settings" under Settings;
  - change the "Notifications UI" bullet;
  - set a new "Last reviewed" date.
- [ ] T040 [P] Update `docs/ui-guidelines.md`:
  - N4: add "Alert settings" to the Settings sub-tabs;
  - N5: add "Alert settings" to the More rows;
  - add the rule "ST6. Alerts" for the Alerts page: the filter bar with 5 text fields and the sort headers;
  - write the 3 exceptions: S3 (status texts with 2 words), L13, and ST1 (text fields in the filter bar);
  - add the `ListView` sort props to section 13;
  - set a new "Last reviewed" date.
- [ ] T041 [P] Update `docs/mobile-ui-principles.md`. Add "Alerts | `reduced`" for the event table and "Alert settings | `full`" to the table of support levels. Use the new names on line 103 and line 155.
- [ ] T042 [P] Add the line for feature 215 to `specs/STATUS.md`. Set `**Status**: Implemented` in `specs/215-alerts-event-stream/spec.md`. Add a `CHANGELOG.md` entry in STE that also names the version bump.
- [ ] T043 Run `dotnet build "C:\src\GameBot\GameBot.sln"` with zero warnings. Run `dotnet test` for the unit, integration, and contract projects. Run `npm --prefix "C:\src\GameBot\src\web-ui" run lint`, `run test`, and `run build`. Fix each failure (constitution "release blocker").
- [ ] T044 Run `scripts/ci/measure-shards.ps1` for the test projects that have new test classes. Split each shard that is more than 20% above the average of its project (constitution "Shard balance").
- [ ] T045 Do the steps of `specs/215-alerts-event-stream/quickstart.md` with the service and the web UI, on the desktop and at phone width. Fix each difference.
- [ ] T046 Write the performance note for the PR description (constitution IV). Give the median query time from T011. Measure and give the memory of the store with 10,000 events. Say that the worker record is one memory append and one channel write.
- [ ] T047 Before the push, update `installer/versioning/version.override.json`. Run `git fetch origin master`. Set `patch` to the `patch` on `origin/master` plus 1, or to 0 if `minor` or `major` changed. Set `updatedBy` and `updatedAtUtc`.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: no dependency.
- **Foundational (Phase 2)**: after Phase 1. It blocks all stories. T005 needs T002 to T004. T007 needs T005 and T006. T008 needs T005 and T007.
- **US1 (Phase 3)**: after Phase 2. This is the MVP.
- **US2 (Phase 4)**: after US1. It changes `AlertsPage.tsx` and adds to `AlertEventQuery`.
- **US3 (Phase 5)**: after T024 and T025. It does not need US2.
- **US4 (Phase 6)**: after Phase 2 only. It can run in parallel with US1 to US3.
- **Polish (Phase 7)**: after all stories. T046 needs T011.

### Within each story

- Write the tests first, and make sure that they fail.
- US1: T017 before T018. T019 before T020. T022, T023, T024, and T025 before T026.
- US2: T031 before T032.

### Parallel Opportunities

- Phase 2: T002, T003, T004, and T006.
- US1 tests: T009 to T016a together.
- US1 implementation: T019, T021, T022, and T023 together, next to T017 and T018.
- US2 tests: T027 to T030 together.
- US4 (T037, T038) in parallel with US1 to US3.
- Polish docs: T039 to T042 together.

---

## Parallel Example: User Story 1

```text
Task: "Write unit tests for the record rules in tests/unit/Notifications/QueueNotificationWorkerAlertEventTests.cs"
Task: "Write unit tests for the query in tests/unit/Alerts/AlertEventQueryTests.cs"
Task: "Write contract tests in tests/contract/Alerts/AlertEventsContractTests.cs"
Task: "Write Vitest tests in src/web-ui/src/pages/__tests__/AlertsPage.test.tsx"

Task: "Create src/GameBot.Domain/Alerts/AlertEventQuery.cs"
Task: "Create src/web-ui/src/services/alertEventsApi.ts"
Task: "Create src/web-ui/src/pages/alertEventText.ts"
```

---

## Implementation Strategy

### MVP first (User Story 1 only)

1. Do Phase 1 and Phase 2.
2. Do Phase 3 (US1).
3. Stop and check. The Alerts tab shows the events, also with no target. The rows agree with Telegram.

### Incremental delivery

1. Setup and Foundational: the store is ready.
2. US1: the event stream (MVP).
3. US2: filters and sort.
4. US3: the "Alert settings" title and its page test.
5. US4: retention.
6. Polish: docs, full test run, quickstart, performance note, version bump.

---

## Notes

- [P] tasks change different files and have no open dependency.
- Write all new text (comments, log messages, UI text, docs) in STE (constitution Principle VI).
- Commit after each phase. A red build or a red test stops the work until it is fixed.
