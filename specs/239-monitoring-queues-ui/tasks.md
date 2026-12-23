# Tasks: Clearer Monitor and Queues pages, and tabs that always open their main view

**Input**: Design documents from `specs/239-monitoring-queues-ui/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, contracts/ui.md, quickstart.md

**Tests**: Constitution Principle II asks for tests first. Write each test first and make sure that it fails before the change.

**Paths**: All paths are relative to the repository root. In the commands, use absolute paths. Build: `dotnet build GameBot.sln -c Debug`. Unit tests: `dotnet test tests/unit/GameBot.UnitTests.csproj`. Integration tests: `dotnet test tests/integration/GameBot.IntegrationTests.csproj`. Contract tests: `dotnet test tests/contract/GameBot.ContractTests.csproj`. Web UI: `npm --prefix src/web-ui test`, `npm --prefix src/web-ui run lint`, `npm --prefix src/web-ui run build`, `npm --prefix src/web-ui run e2e -- --trace off`.

**Short names**: `QE/` = `src/GameBot.Service/Services/QueueExecution/`. `UI/` = `src/web-ui/src/`. `E2E/` = `src/web-ui/tests/e2e/`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: The user story of the task (US1 to US5)

---

## Phase 1: Setup

- [X] T001 Get a green baseline: build `GameBot.sln`; run the unit tests with `--filter "FullyQualifiedName~Queue"`; run `npm --prefix src/web-ui ci` when `src/web-ui/node_modules` is missing; run the Jest tests, the lint, and the build of the web UI. Write down each failure. A failure that is there before the change is also repaired in this branch.

---

## Phase 2: Foundational (blocks US1 and US3)

**Purpose**: The marker of the firing group (plan D1; data-model, sections 1 and 2).

- [X] T002 [P] Add `tests/unit/Queues/QueueFiringMarkerTests.cs` with tests of `QueueRunHandle`: (a) `BeginFiring` gives `Preparing`, `MarkFiringRunning` gives `Running`, `CompleteFiring` gives `Done`, `ClearFiring` gives null; (b) the last three calls do nothing with no marker; (c) none of the four calls raises `Changed`; (d) `IsInFlightCancelled(id)` is true after `BeginOncePerRunDrain` and `RemovePendingBookings` for this sequence, and false for a different ID and after `EndOncePerRunDrain`.
- [X] T003 Add `QE/QueueFiring.cs` with the internal types `QueueLoopStep` and `QueueFiringState` (data-model sections 1 and 2, in this order). Add the record `QueueFiring(QueueLoopStep Step, string SequenceId, string? EntryKey = null, InFlightBooking? Booking = null, QueueFiringState State = QueueFiringState.Preparing)`. In `QE/QueueRunHandle.cs` add `Firing`, `BeginFiring`, `MarkFiringRunning`, `CompleteFiring`, `ClearFiring`, and `IsInFlightCancelled(string id)` with XML docs. Run T002; it passes.
- [X] T004 In `QE/QueueExecutionService.cs` set the marker (plan D1). Do not change a condition, an order, or a wait.
  - `FireGroupAsync(QueueFiring firing, ParameterScope scope, bool beforeEachRun, string? originActionId = null)`: `handle.BeginFiring(firing)` is the first line, before the pause gate. `handle.CompleteFiring()` comes before each `return null`. `handle.MarkFiringRunning()` comes directly before `RunOneSequenceAsync`.
  - `RunEveryStepPassAsync`: `handle.CompleteFiring()` is the first line, before the early return.
  - Give each call site its step: at queue start `AtQueueStart` with the key; (a0) `NextCycleStart` with `nextFlight`; (a) `TimeOfDay` with `plan.Keys[timerIndex]`; (a2) `Relative` with the key; (a3) `LiveSchedule` with `liveFlight`; (a4) `SelfTimer` with `dueTimerFlights[timerPos]`; (b) `OncePerRun` with `plan.Keys[entryIndex]`; the once-per-run bookings `OncePerRunBooking` with `oprFlights[oprPos]`.
  - `DrainRunNextAsync(QueueLoopStep step)`: `RunNext` at (a3b), `RunNextInPass` in the once-per-run pass, with `runNextFlight`.
  - (a1b) daily retries: `BeginFiring(DailyRetry, key)` before `WaitAtOperatorGateAsync`, `CompleteFiring()` before each `continue`, `MarkFiringRunning()` before `RunOneSequenceAsync`.
  - `ClearFiring()` after the at-queue-start pass, and directly before `if (replanRequested && !held) continue;`.
  - Run all unit tests with the filter `FullyQualifiedName~Queue`; they pass with no change of a test.

**Checkpoint**: The run rules did not change, and the handle tells which run the loop handles.

---

## Phase 3: User Story 1 - "Up next" shows the sequence that runs next (Priority: P1) MVP

**Goal**: The first item of "Up next" is the next main sequence (FR-001 to FR-006).
**Independent Test**: A test run compares the first item with the sequence that runs next, for each run.

### Tests for User Story 1 (write first)

- [X] T005 [P] [US1] Add `tests/unit/Queues/QueueMonitorUpNextTests.cs` (partial class `QueueMonitorServiceTests`, with its `Harness`). Build the handle by hand, with a published schedule and a marker. Tests, one for each line:
  - A self-reschedule timer is in flight, the marker is `SelfTimer`/`Preparing`, and the current sequence is the helper H: the first item is the booking with the label `due`; H shows only in the group at the end (spec US1 scenarios 1 and 6).
  - The same booking with the marker state `Running`: it is not in the list; the next booking is first (scenario 2).
  - Three timers in flight A, B, C with A `Running`: the first items are B, C (scenario 3).
  - A runs and A has a later timer in the register: the later booking shows with its time (scenario 4).
  - A daily entry with the marker `TimeOfDay`: `Preparing` shows it first with `due`; `Running` shows it only with the time of the next day (scenario 5).
  - A relative entry with the marker state `Running` does not show.
  - An item of an earlier step comes after the once-per-run entries of this iteration (P-2). Two due timers in the register show in reverse register order.
  - The place of a run-next request: each row of the table in P-3.
  - `PendingNextCycleStart`, `PendingOncePerRun`, and an armed daily retry show with the values of the table "Item values". A held entry with the prefix `at-queue-start:` shows "At queue start".
  - A queue that does not cycle, with its once-per-run pass done: an item of `PendingOncePerRun` does not show (P-6).
  - An in-flight once-per-run booking with a cancel mark does not show (P-7). A booking that is in the register and in flight shows one time (P-8).
  - On a cycling queue, the last once-per-run entry runs: the entries of the next cycle show (P-5).
  - The marker `AtQueueStart`: the at-queue-start entries that did not run show first (P-9). The handle has the default `RunStartedAt`: a relative entry of 1 hour is not due (P-10).
- [X] T006 [P] [US1] Add `tests/unit/Queues/QueueUpNextAgreementTests.cs` (partial class `QueueExecutionServiceTests`, with its `Harness`; make a `QueueMonitorService` on `h.Registry`, `h.Queues`, `h.Templates`, and a fake sequence repository). In `h.Sequences.Handler`, read the monitor before each sequence returns and keep (sequence that runs, first item of "Up next"). After the run, for each kept value whose next main run exists, the first item is this next main run (SC-001). Do this for: (a) a "before each run" sequence and 10 self-reschedule timers, with groups of 3 due at the same time; (b) a mix of a daily timer, a relative timer, a live schedule, a run-next request, once-per-run entries, and a once-per-run booking; (c) two "before each run" sequences and an "after every step" sequence. A booking that is made while the sequence runs, after the read, is not compared. Assert also that `h.Sequences.Executed` has the same order as without the reads (FR-006).

### Implementation for User Story 1

- [X] T007 [US1] In `QE/QueueRunSchedule.cs` add `IReadOnlyList<(int Index, DateTimeOffset DueAt, int Attempt)> SnapshotDailyRetries()` under `_gate`: only the entries of the plan, in the order of `DueDailyRetries`, no change of data.
- [X] T008 [US1] Add `QE/QueueUpcomingBuilder.cs`: move `BuildUpcoming` and its helpers out of `QE/QueueMonitorService.cs` and implement the rules P-1 to P-10 of data-model section 3. Use one small method for each source and one for the sort key (pass, step, order), each under 50 lines. Return the items and `HasDueWork` (data-model section 4). Keep the labels `next`, `up next`, and `waiting`, the postponed text, and the helper group as they are. `QueueMonitorService.BuildAsync` calls the builder and uses `now` as the anchor when `handle.RunStartedAt` is the default value. Add a speed test to `tests/unit/Queues/QueueMonitorUpNextTests.cs` with 100 entries and 100 bookings. After a warm-up, 50 calls of `BuildAsync` take less than 5 ms each on average (plan, Performance Goals).
- [X] T009 [US1] Run T005, T006, and all current tests of `QueueMonitorServiceTests`, `QueueMonitorSmartSchedulingTests`, and `tests/integration/Queues/QueueMonitorEndpointTests.cs`, `QueueRunNextEndToEndTests.cs`, `SmartSchedulingRunIntegrationTests.cs`. Repair the code, not the test, when a current test fails. Change a current test only when it asserts an order that the run loop does not use, and write the reason in the commit message.
- [X] T010 [P] [US1] In `UI/components/queues/__tests__/queueActivity.test.ts` add a test of `buildScheduleRows`: an entry whose booking is due (label `due`) keeps its row and its time. Change `UI/components/queues/queueActivity.ts` only if the test fails.

**Checkpoint**: "Up next" is correct. This is the MVP.

---

## Phase 4: User Story 2 - A tab always opens its main view (Priority: P1)

**Goal**: Each navigation control opens the main view, with one question for unsaved edits (FR-007 to FR-012, FR-029; contract N and G).
**Independent Test**: On each tab, open an item, go to a different tab, and come back. The main view opens.

### Tests for User Story 2 (write first)

- [X] T011 [P] [US2] Add `UI/lib/__tests__/leaveGuard.test.ts`: no guard runs `proceed` at once; a guard that does not block is not asked; only the newest blocking guard is asked, one time; `proceed` after a question runs with the guard removed; no answer runs nothing; the return function of `registerLeaveGuard` removes only its guard. Move the still valid cases of `UI/lib/__tests__/phoneLeaveGuard.test.ts` to it and delete the old file.
- [X] T012 [P] [US2] In `UI/lib/__tests__/phoneHistory.test.ts` add: `parseAddress` reads `session` only for the area `monitoring`, and the key `sessionId` is absent when there is none; `pushScreen` from a Monitor detail address to the Monitor list adds an entry with no `session`; `pushScreen` removes all item parameters of data-model section 7; `emulators`, `game-install`, and `account-backups` are known areas. In `UI/lib/__tests__/navigation.spec.ts` add: `normalizeTab('Backup & Restore')` gives this tab.
- [X] T013 [P] [US2] Add `UI/__tests__/App.tabs.test.tsx` (desktop, with the mocks of `UI/__tests__/navigation.spec.tsx`): (a) Monitor detail → Queues → Monitor shows the list, and the address has no `session`; (b) Monitor detail → Monitor shows the list; (c) a queue is open → Alerts → Queues shows the list; (d) `?tab=Commands&id=c1` opens the command one time; Queues → Authoring shows the list of sequences, and the sub-tab Commands shows the list of commands; (e) Games → Authoring shows Sequences; (f) `?area=game-install&gameId=g1` → Emulators → Game install has no `gameId`; (g) an open image → sub-tab Images shows the list; (h) the sub-tab order of N-04, and Sequences is the default; (i) `pushState` is never called.
- [X] T014 [P] [US2] Add `UI/__tests__/App.leaveGuard.test.tsx`: use a changed command, sequence, game, and queue settings form. A click on a main tab, a sub-tab, and a Settings entry calls `window.confirm` exactly one time. Cancel keeps the page, the value, the active tab, and the address; OK opens the main view; with no change there is no question. With a failed automatic save of a running queue, the dialog "Leave the page?" shows one time; "Leave" opens the selected tab.
- [X] T015 [P] [US2] Add `UI/__tests__/App.phoneTabs.test.tsx`: Monitor detail → Queues tab → `history.back()` shows the detail again (scenario 3); Monitor detail → Monitor tab shows the list, and back shows the detail; back to Emulators opens Emulators. In `UI/__tests__/PhoneEntryNavigation.test.tsx` add: "Drop changes" after a tab click opens the selected tab, and after a back step goes back.
- [X] T016 [P] [US2] Update the tests of the old order and of the old signals:
  - Jest: `UI/types/__tests__/navigation.test.ts`, `UI/__tests__/navigation.spec.tsx`, `UI/__tests__/authoring-regression.spec.tsx`, and `UI/components/queues/__tests__/PhoneEntryPage.test.tsx` (`leaveRequest`).
  - e2e: `E2E/navigation-layout.spec.ts` (lines 75 and 108).
  - e2e tests that read the Commands page directly after a click on Authoring: add a click on the correct sub-tab. Check `authoring-commands-games-layout`, `authoring-images-backup-layout`, `authoring-sequences-layout`, `authoring-step-editor`, `commands.steps`, `editor-row-height`, `step-panel-fields`, `sequences-loop-steps`, `auth-passkey`, and `navigation`.

### Implementation for User Story 2

- [X] T017 [US2] Add `UI/lib/leaveGuard.ts` and `UI/hooks/useLeaveGuard.ts` (plan D7) with TSDoc comments. Run T011; it passes.
- [X] T018 [P] [US2] In `UI/lib/phoneHistory.ts` add `sessionId` to `NavigationPosition`, `parseAddress`, `buildAddress`, `samePosition`, and `withQuery`; remove the item parameters in `withQuery`; add the three areas to `KNOWN_AREAS`; export `clearItemParams()`, which removes the item parameters from the current entry with `replaceState`. In `UI/lib/navigation.ts` add `'backup & restore'` to `tabMap`. In `UI/types/navigation.ts` change `AUTHORING_TABS` to the order of N-04 and add `AUTHORING_FIRST = 'Sequences'`. Run T012; it passes.
- [X] T019 [US2] Register the guards: `UI/hooks/useUnsavedChangesPrompt.ts` (with `window.confirm`), `UI/pages/QueuesPage.tsx` (states `error` and `saving`, with the current dialog; `openSettings` sets the save state to `idle`), and `UI/components/queues/PhoneEntryPage.tsx` (its dialog keeps the pending action and runs it after "Drop changes"; its own back uses `requestLeave(onBack)`). Remove the prop `leaveRequest` from `PhoneEntryPage` and `UI/components/queues/PhoneQueuesView.tsx`. Delete `UI/lib/phoneLeaveGuard.ts`.
- [X] T020 [US2] In `UI/App.tsx` add `navigateTo(area, tab?)` (plan D6) and use it for each control of N-01. The main tab Authoring gives the tab `AUTHORING_FIRST`; the default tab is `AUTHORING_FIRST`. Put the area content in a fragment with the key `navKey`. Replace `initialLocation` as the source of `initialCreate` and `initialEditId` by the state `linkedItem`. Extend the address sync (plan D6). `handlePhoneQueuesBack` and the popstate handler use `requestLeave`.
- [X] T021 [US2] Remove `navResetSignal` from `CommandsPage`, `GamesPage`, `SequencesPage`, `QueuesPage`, and `images/ImagesListPage` in `UI/pages/`, and delete `UI/hooks/useResetSignal.ts` and the tests that only check it. Run T013 to T016; they pass.
- [X] T022 [US2] Add `E2E/tabs-main-view.spec.ts` (desktop) and `E2E/tabs-main-view.mobile.spec.ts` (phone) with the current mocks in `E2E/helpers/`. Test each main tab, each sub-tab, and each Settings entry: open an item where the page has one, go to a different tab, and come back. The main view shows (SC-002). Reload after a tab click: the main view shows (scenario 7). On the phone also check the back control.

**Checkpoint**: Each tab opens its main view, and no edit is lost without a question.

---

## Phase 5: User Story 3 - The Queues list shows an idle queue as "Idle" (Priority: P2)

**Goal**: Status, filter, activity, and pause controls follow data-model section 5 (FR-013 to FR-016, FR-026 to FR-028; contract S and A).
**Independent Test**: One queue runs a sequence, and one queue has a booking in one hour. The rows show "Running" and "Idle".

### Tests for User Story 3 (write first)

- [X] T023 [P] [US3] Add `tests/unit/Queues/QueueMonitorDueWorkTests.cs` (partial class `QueueMonitorServiceTests`): one test for each case.
  - `HasDueWork` is false: a queue that does not run; a timer in one hour; an idle pause; a queue that does not cycle, with its pass done and only a later timer.
  - `HasDueWork` is true: a running sequence; each marker state; a due item; a once-per-run entry that still has to run; a run with no published schedule; a cycling queue with only "after every step" entries.
- [X] T024 [P] [US3] In `tests/integration/Queues/QueueMonitorEndpointTests.cs` add: the response has `hasDueWork` for a running and for a stopped queue. In `tests/integration/Queues/QueueFailurePolicyRunTests.cs` add: the list gives `failurePolicyPaused: true` during a failure-policy pause and `false` after the resume; with an operator pause also, the first resume keeps it `true`. In `tests/contract/Queues/QueueFailurePolicyApiContractTests.cs` add: the field is absent for a stopped queue, and the Swagger schema of the monitor response has `hasDueWork`.
- [X] T025 [P] [US3] Change `queueStatus.test.ts`, `queueActivity.test.ts`, and `queueFilter.test.tsx` in `UI/components/queues/__tests__/`. Add one case for each row of the table in data-model section 5 (chip and activity). Add the case of an absent `hasDueWork` (Running), the four filter options, and `queueStatusInput`. In `UI/components/ui/__tests__/StatusChip.test.tsx` add the state `idle` with the class `ui-chip--idle`.
- [X] T026 [P] [US3] In `UI/components/queues/__tests__/QueuePauseControls.test.tsx` and `QueueRowActions.test.tsx` add: a failure-policy pause shows "Resume"; a click calls `resumeQueue`; with two pauses the button stays "Resume" after the first call and the new read; an idle queue has Pause, Stop, and Edit. In `UI/pages/__tests__/QueuesPage.activity.spec.tsx` and `UI/components/queues/__tests__/PhoneQueuesView.test.tsx` add: the chip "Idle", the mark "Not live" in the Activity cell and on the phone card, and "Waiting for the device". Add `UI/components/queues/__tests__/NowRunningCard.test.tsx` and `QueueDetail.test.tsx`: the texts of S-07 and the header chip "Idle" and "Paused".

### Implementation for User Story 3

- [X] T027 [US3] Add `HasDueWork` (default `false`) at the end of the record in `QE/QueueMonitorSnapshot.cs` and set it in `QE/QueueMonitorService.cs`. Add the field with XML docs to `src/GameBot.Service/Contracts/Queues/QueueMonitorResponse.cs` and to `ProjectMonitor` in `src/GameBot.Service/Endpoints/QueuesEndpoints.cs`. Add `bool? FailurePolicyPaused` (absent when null) to `src/GameBot.Service/Contracts/Queues/QueueResponse.cs` and set it from `handle.IsPolicyPaused` in `ListQueues`. Update `QueueMonitorExample` in `src/GameBot.Service/Swagger/SwaggerConfig.cs`. Run T023 and T024; they pass.
- [X] T028 [US3] In `UI/services/queues.ts` add `failurePolicyPaused?: boolean` to `QueueDto`, and `hasDueWork?: boolean` to `QueueMonitorDto`. Change `UI/components/queues/queueStatus.ts`, `queueFilter.ts`, and `queueActivity.ts` to data-model section 5. Run T025; it passes.
- [X] T029 [P] [US3] Add the state `idle` to `UI/components/ui/StatusChip.tsx`, the class `.ui-chip--idle` to `UI/components/ui/ui.css`, and the tokens `--gb-color-standby: #0f766e` and `--gb-color-standby-soft: #e0f2f1` to `UI/theme/global.css` (the file has one `:root` block). Check that the text contrast is 4.5:1 or more.
- [X] T030 [US3] Add `UI/services/queueOverview.ts` with `loadQueueOverview()` (`listQueues`, then `getQueueMonitor` for each started queue; a failed monitor call gives no entry) and a test `UI/services/__tests__/queueOverview.test.ts`. In `UI/pages/__tests__/QueuesPage.activity.spec.tsx` add a test with fake timers: the service changes `hasDueWork`, and the chip changes in 10 seconds or less (SC-004). Use it in `UI/pages/QueuesPage.tsx` (`pollQueues`) and `UI/components/queues/PhoneQueuesView.tsx` (`loadList`). Both lists give the monitor to the chip and to the filter, and show the mark in the Activity cell or the second line (S-04).
- [X] T031 [US3] In `UI/components/queues/QueueDetail.tsx` keep the last monitor snapshot (not only `runStartedAt`), and use `queueStatusInput` for the header chip. Do the same for the detail header in `PhoneQueuesView.tsx`. Give the activity text to `NowRunningCard` for S-07.
- [X] T032 [US3] In `UI/components/queues/QueuePauseControls.tsx` and `useQueuePauseCalls` in `QueueRowActions.tsx`, a failure-policy pause gives the action "Resume" before all other pause states. After a resume, read the health again. The panel text is "Paused after failures". Run T026; it passes.
- [X] T033 [US3] Update `E2E/helpers/queuesMock.ts` (an idle queue, a failure-policy pause, a started queue that is not live) and add tests to `E2E/queues-list-layout.spec.ts` and `E2E/queues-list-layout.mobile.spec.ts`: the chip "Idle", the filter "Idle", the mark in the Activity column, and no change of the row height.

**Checkpoint**: The status column tells which queues work, wait, or need a Resume.

---

## Phase 6: User Story 4 - The Monitor page shows each fact one time (Priority: P2)

**Goal**: One queue name, one state, and the current work (FR-017 to FR-020; contract M).
**Independent Test**: Count the queue name in the list and on the detail page. It shows one time.

### Tests for User Story 4 (write first)

- [X] T034 [P] [US4] In `UI/components/monitoring/__tests__/sessionView.test.ts` add one case for each rule of data-model section 6 and two cases of `queueNameLine`. In `SessionList.test.tsx` change the column test to Name, State, Activity, remove the `device-live-chip` cases, and add: the queue name shows one time (desktop and phone); the second line for a sequence, an idle queue, and no queue; the mark `queue-check-chip` for the States "Live" and "No answer"; no mark for a live check or no result.
- [X] T035 [P] [US4] In `UI/pages/__tests__/MonitoringPage.restart.test.tsx` and `MonitoringPage.layout.test.tsx` change the Device cases to M-04 and M-05, and add: the row Queue shows only when the title does not contain the name; a failed read of the queues keeps the session list; the list uses the activity text of the owner queue.

### Implementation for User Story 4

- [X] T036 [US4] In `UI/components/monitoring/sessionView.ts` add `sessionActivity` and `queueNameLine` and remove `deviceKind` when nothing uses it. In `UI/components/queues/NotLiveBadge.tsx` add the optional props `text` and `testId`. Change `UI/components/monitoring/SessionList.tsx` to M-01, M-02, M-03, and M-06; it gets the overview as a prop.
- [X] T037 [US4] In `UI/pages/MonitoringPage.tsx` call `loadQueueOverview` in `loadList` (only when a session has an owner queue; a failure keeps the old overview), and change the detail rows to M-04 and M-05. Run T034 and T035; they pass.
- [X] T038 [US4] Update `E2E/helpers/monitoringMock.ts` (queues and monitors of the owner queues) and `E2E/monitoring-layout.spec.ts` and `E2E/monitoring-layout.mobile.spec.ts` to the new columns, the mark, and the second line. A long sequence name does not make the row higher.

**Checkpoint**: The Monitor page shows each fact one time.

---

## Phase 7: User Story 5 - Open the emulator monitor from the queue (Priority: P3)

**Goal**: The Device values are links, and the back arrow opens the queue (FR-021 to FR-024; contract D).
**Independent Test**: Two running queues open their own emulator.

### Tests for User Story 5 (write first)

- [X] T039 [P] [US5] In `tests/integration/Queues/QueueMonitorEndpointTests.cs` add: `sessionId` is the session of the run; it is null for a stopped queue and after the session is removed. In `tests/contract/Queues/QueueFailurePolicyApiContractTests.cs` add: the Swagger schema of the monitor response has `sessionId`.
- [X] T040 [P] [US5] Add `UI/components/queues/__tests__/DeviceMonitorLink.test.tsx` (address, accessible name, normal click, click with Ctrl, Enter key) and add cases to `NowRunningCard.test.tsx` and `QueueSummaryCard.test.tsx`: a link with a `sessionId`, plain text without it, and the mark "Not live" inside the link.
- [X] T041 [P] [US5] Add `UI/__tests__/App.deviceLink.test.tsx`: on the desktop, the link opens the correct session and the Monitor tab is active; the back arrow opens the queue; after the Monitor tab, the list shows and the address has no `fromQueue`; after a reload with `fromQueue`, the back arrow opens the queue; an unknown queue shows the list with an error; a failed automatic save asks first; a session that is not in the list shows "Session ended" and the list. On the phone, the back arrow is a step back to the queue.

### Implementation for User Story 5

- [X] T042 [US5] Service: add `SessionId` (default null) at the end of the record in `QE/QueueMonitorSnapshot.cs`. Set it from `handle.SessionId` in `QE/QueueMonitorService.cs`. Add it to `QueueMonitorResponse.cs`, `ProjectMonitor`, and `QueueMonitorExample`. The endpoint `GetQueueMonitor` gets `ISessionManager` and gives null for a session that `GetSession` does not know. Run T039; it passes. Web UI: add `sessionId?: string | null` to `QueueMonitorDto` in `UI/services/queues.ts`. Add `UI/components/queues/DeviceMonitorLink.tsx` with its style (D-02, D-03, D-07). Use it in `NowRunningCard.tsx` and `QueueSummaryCard.tsx`; pass `onOpenMonitor`, the queue ID, and `sessionId` through `QueueMonitor.tsx`, `QueueDetail.tsx`, `UI/pages/QueuesPage.tsx`, and `PhoneQueuesView.tsx`. `queueSummaryRows` marks the Device row with `opensMonitor: true`.
- [X] T043 [US5] In `UI/App.tsx` add `handleOpenMonitor(sessionId, queueId)` (plan D8) and the state `openQueueId`. In `UI/pages/MonitoringPage.tsx` add `onOpenQueue`: the desktop back arrow uses `fromQueue`; the phone back arrow uses it only on the first history entry; `select` removes `fromQueue`. In `UI/pages/QueuesPage.tsx` add `openQueueId`: open it one time at the mount, and show an error in the list when the read fails. Run T040 and T041; they pass.
- [X] T044 [US5] Add `E2E/queue-device-link.spec.ts` and `E2E/queue-device-link.mobile.spec.ts`: from a running queue to its emulator and back, with the mouse or a tap, and with the keyboard. On the phone, the link is 44 px high or more.

**Checkpoint**: All five stories work.

---

## Phase 8: Polish & Cross-Cutting Concerns

- [X] T045 [P] Update `docs/architecture.md`:
  - The queue monitor section: the marker, the order of the due items, `hasDueWork`, and `sessionId`.
  - The operator pause and failure-policy sections: `failurePolicyPaused` and Resume.
  - The Authoring sub-tab order, the leave guard, and `navigateTo`.
  - The monitoring section (feature 141): the columns, the mark, and `fromQueue`.
  - The places of the "Not live" mark (feature 199), the list of additive API fields, and the "Last reviewed" date.
- [X] T046 [P] Update `docs/ui-guidelines.md` (N3 and N4: sub-tab order and the page that a tab opens; S1 to S4: the chip "Idle" and its color; the queue rules) and `docs/mobile-ui-principles.md` ("Last reviewed", the second line of the Monitor list, the leave guard rule).
- [X] T047 [P] Set the status of `specs/239-monitoring-queues-ui/spec.md` to Implemented and change its row in `specs/STATUS.md`. Feature 239 changes earlier features. Write these texts in the `**Status**:` line of each spec and in its row in `specs/STATUS.md`. They also repair the lines of 173, 184, and 210, which do not agree today:
  - 072, 185, 199, 202, 204, 210: `Implemented (iterated by 239)`.
  - 087: `Implemented (iterated by 096, 171, 239)`. 171: `Implemented (iterated by 173, 217, 239)`.
  - 141: `Implemented (iterated by 239; real-emulator check pending)`.
  - 173: `Implemented (iterated by 185, 217, 239)`. 184: `Implemented (iterated by 185, 239)`.
- [X] T048 [P] Add entries to `CHANGELOG.md` under `[Unreleased]`:
  - Fixed: "Up next", the tabs, and the lost edits.
  - Changed: the status "Idle", the failure-policy pause, the Monitor page, the Device link, the sub-tab order, and the three API fields.
- [X] T049 Run the full build and the unit, integration, and contract tests. Run Jest with `--coverage`, the lint, the web UI build, and the e2e tests. Run the first e2e tests alone one time, because the first start can time out. Repair each failure, also in old code. Check that the coverage of the touched files is 80% of the lines and 70% of the branches or more.
- [X] T050 Do the checks of `specs/239-monitoring-queues-ui/quickstart.md` that need no real emulator, with the e2e mocks. Write down the checks that need a real emulator (6 and the real Resume of 5) for the PR description.
- [X] T051 Measure the shard balance (`docs/ci-time.md`, "Shard balance rule"): build the solution in Release, then run `scripts/ci/measure-shards.ps1` three times: with `-Project unit`, `-Project integration`, and `-Project contract`. If the script prints a `Split <shard>` line, split that shard as the document says and measure again until the exit status is 0.
- [X] T052 Before the push: run `git fetch origin master` and set the version in `installer/versioning/version.override.json` (constitution, "Version bump"). Write the new version in the CHANGELOG entry.

---

## Dependencies & Execution Order

- Phase 1 → Phase 2 → Phase 3 (US1).
- Phase 4 (US2) needs only Phase 1. It can run in parallel with Phase 2 and Phase 3.
- Phase 5 (US3) needs T008 (`HasDueWork`) of US1.
- Phase 6 (US4) needs T028 (activity text) and T030 (overview) of US3.
- Phase 7 (US5) needs T020 (`navigateTo`) of US2 and T031 (monitor snapshot in the detail page) of US3.
- Phase 8 comes last.
- `UI/App.tsx`, `UI/pages/QueuesPage.tsx`, and `UI/components/queues/PhoneQueuesView.tsx` change in more than one story. Do the stories in order when one person or agent does the work.

## Parallel Examples

```text
US1: T005 | T006, then T007 → T008 → T009; T010 at any time
US2: T011 | T012 | T013 | T014 | T015 | T016, then T017 | T018 → T019 → T020 → T021 → T022
US3: T023 | T024 | T025 | T026, then T027 → T028 | T029 → T030 → T031 → T032 → T033
US4: T034 | T035, then T036 → T037 → T038
US5: T039 | T040 | T041, then T042 → T043 → T044
```

## Implementation Strategy

- **MVP**: Phases 1 to 3. "Up next" is correct.
- **Then**: US2, which is independent of the service.
- **Then**: US3, US4, and US5 in this order.
- **Last**: docs, status, changelog, the full test run, the shard balance, and the version.
