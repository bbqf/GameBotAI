# Research: Clearer Monitor and Queues pages, and tabs that always open their main view

All facts come from a read of the code on commit `96ca2eaf`. No unknown stays open.

## R-001: Why "Up next" misses the next sequence

**Finding**: `QueueMonitorService.BuildUpcoming` reads only the registers (`PendingLiveSchedules`, `SnapshotPendingTimerFirings`, `SnapshotRunNext`) and the schedule. The run loop (`QueueExecutionService`) takes a booking out of its register, calls `handle.AddInFlight`, and then calls `FireGroupAsync`. `FireGroupAsync` runs the "before each run" pass first. The projection does not read `handle.SnapshotInFlight()`, thus the booking is in no list during this pass. For due self-reschedule timers and for once-per-run bookings, the loop puts all due bookings in flight at one time, thus all of them are missing.

Three more gaps have the same cause:

- `PendingNextCycleStart`, `PendingOncePerRun`, and the daily retries are not in the projection.
- A daily or relative timer gets its "fired" mark only after its main sequence. It shows as "due" while it runs.
- The projection excludes the current run by sequence ID, not by run. It then removes a different booking of the same sequence, or it removes nothing.

## R-002: How the projection knows the run in progress

**Decision**: The run loop publishes a small marker on `QueueRunHandle`: the current firing group (`QueueFiring`: step, sequence, entry key or booking, state). The projection reads it.

**Rationale**: `CurrentSequenceId` gives only a sequence ID. A sequence can be a helper and also a main sequence, and it can have more than one booking. Only the loop knows which booking it fires.

**Rules**:

- The marker is an observer. It does not raise `QueueRunHandle.Changed` (this event starts a write of the resume state), and no scheduling decision reads it (FR-006).
- With no marker, the projection keeps the old rule: it excludes the first once-per-run entry that has the current sequence ID. Tests that build a handle by hand use this rule.

**Alternatives**: (a) Compare the current sequence ID with the in-flight list: it is wrong when a helper and a booking use the same sequence. (b) Take the booking out of its register only after the helpers: it changes the run rules and the resume state (FR-006).

## R-003: The order of the due items

**Decision**: Sort the due items by the order of the steps in one iteration of the loop, from the current step. An item of an earlier step waits for the next iteration, thus it comes after the rest of this iteration. The full table is in [data-model.md](data-model.md), section 3.

**Rationale**: FR-004 asks for the run order. The loop order is fixed: next-cycle-start bookings, daily timers, daily retries, relative timers, live schedules, run-next requests, self-reschedule timers, the once-per-run pass, the once-per-run bookings.

**Details that the code gives**:

- `DrainDueTimerFirings` reads its list from the end. The due timers that still wait in the register run in the reverse order of `SnapshotPendingTimerFirings()`. The in-flight timers are already in run order.
- Run-next requests also drain after each group of the once-per-run pass.
- On a queue that does not cycle, a once-per-run booking that is made after the once-per-run pass never runs. The projection must not show it, or the queue shows "Running" for all time.
- A cancelled once-per-run booking stays in the in-flight list until the loop gets to it. The projection must skip it.

**Limit**: The register and the in-flight list are two reads. In the very short time between the two writes of the loop, one snapshot can miss a booking. The same is true while the loop puts held next-cycle-start bookings back. The next refresh (2.5 s) shows it. The projection reads the registers first and the in-flight list second, and removes duplicates, thus it never shows a booking two times.

## R-004: How the UI knows that a queue is idle

**Decision**: A new field `hasDueWork` in the monitor response. The UI shows "Idle" only when `hasDueWork` is `false`, no real sequence runs, and no pause is in force. An absent field or no monitor data gives "Running".

**Rationale**: The service has the due rules. A comparison of times in the browser depends on the clock of the browser, and it cannot see once-per-run entries. The stored status `Running` stays, thus no other client changes.

`hasDueWork` is true in one of these cases: a sequence runs; a firing group is in progress; the run did not publish its schedule yet (it starts); a main item is due; a standalone "after every step" pass is pending.

**Alternatives**: A new value of the queue status in the API: it breaks clients that compare with `Running`.

## R-005: The failure-policy pause in the list

**Decision**: A new optional field `failurePolicyPaused` in the queue list response, set only for a live run. The detail page uses the current field `health.pauseKind`.

**Rationale**: The list has only `operatorPause`. `SnapshotPause` gives the failure policy first, thus `pauseKind` is sufficient on the detail page. `POST /api/queues/{id}/resume` already ends one pause for each call, the operator pause first.

## R-006: The session for the Device link

**Decision**: A new field `sessionId` in the monitor response. The endpoint gives the session ID of the run handle only when `ISessionManager.GetSession` still knows it. If not, it gives null.

**Rationale**: A recovery removes the session, but the handle keeps the old ID until the next bind. A link to a removed session is an error for the operator. The two Device values are both on a page that already polls the monitor.

## R-007: The text of the Monitor list

**Decision**: The Monitor page reads the queues and their monitors with the same loader as the Queues pages. It calls the same function `buildQueueActivity`.

**Rationale**: FR-018 asks for the same text. A second text on the server can become different. The Queues list already does the same number of calls every 5 s.

**Alternative**: A text field in `/api/sessions/monitoring`: it puts UI text in the service.

## R-008: Why a tab does not open its main view

**Finding**: The address sync in `App.tsx` removes `queue`, `entry`, `create`, and `id`, but not `session`. `MonitoringPage` reads `session` when it mounts. `gameId` and `instanceIndex` of the pages Game install and Account backups have the same problem. A linked item (`initialEditId`) is given to the page at each mount.

**Decision**: One function `navigateTo` for all navigation controls:

1. It asks the leave guard.
2. It writes the clean address before the new page mounts.
3. It drops the linked item.
4. It raises a counter that is the React key of the area content.

A new key mounts the page again. Thus the main view opens for each page, also for pages that have their own subviews.

**Rationale**: The reset signals (`navResetSignal`, `useResetSignal`) work only for some pages, and only when the tab is already active. A new mount works for all pages with one rule. The reset signals are then not necessary, and this feature removes them.

**Phone history**: `pushScreen` must not change the old entry, because back must open the detail page again (FR-011). Thus the phone first adds the new entry with a clean address. The position in the history gets the session, so that a click on Monitor from a Monitor detail page adds an entry.

**Related defects that this feature repairs, because the new rules need it**:

- `KNOWN_AREAS` in `phoneHistory.ts` does not have `emulators`, `game-install`, and `account-backups`. Back to these pages opens Queues (FR-011).
- `normalizeTab` does not know "Backup & Restore". An address that names this sub-tab opens the default sub-tab (FR-029, FR-007 with a reload).

## R-009: One question for unsaved edits

**Finding**: Three mechanisms exist: `useUnsavedChangesPrompt` (`window.confirm`) for commands, games, sequences, triggers, and queue settings; `guardLeave` with a dialog in `QueuesPage`; and `phoneLeaveGuard` with a counter for the phone entry page. Only the last one stops a tab.

**Decision**: One module `lib/leaveGuard.ts` with a list of guards. A guard has `isBlocking()` and `ask(proceed)`. `requestLeave(proceed)` asks only the newest guard that blocks, one time, and then runs `proceed`. Each editor keeps its own dialog. The new module replaces `phoneLeaveGuard.ts` and the counter `leaveRequest`.

**Rationale**: The texts and dialogs that the operator knows stay. A guard that is asked with a callback can continue to the selected tab after "Leave". The counter could only go back.

## R-010: Open a queue from the Monitor page

**Decision**: The address of a Monitor detail page that opened from a queue has the extra parameter `fromQueue=<queueId>`. The back arrow then opens this queue. A tab click and a different selection remove the parameter.

**Rationale**: It stays after a reload, and it needs no state in the app. On a phone, the back arrow uses the history, as now, and uses `fromQueue` only on the first entry. On the desktop, `QueuesPage` gets a new input `openQueueId` that it uses one time at the mount.

## R-011: The look of "Idle" and the marks

- The gray tokens `--gb-color-idle` and `--gb-color-idle-soft` belong to "Stopped". Blue belongs to "Goal", green to "Running", orange to "Paused". "Idle" gets the new tokens `--gb-color-standby` and `--gb-color-standby-soft` (teal) with a contrast of 4.5:1 or more for the text.
- On the Queues list, the mark "Not live" goes into the Activity column (320 px). The Status column (132 px) has no space for two chips.
- On the Monitor page, the mark has the text "Queue check failed", because "Not live" beside the State "Live" is a contradiction (FR-020).
