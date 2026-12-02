# Research: Alerts event stream (feature 215)

All decisions below resolve the open points of the plan. No item stays "NEEDS CLARIFICATION".

## R-001: Where the worker records an event

- **Decision**: `QueueNotificationWorker` records the event. It records a run message in `StartSend`, after the send
  cap check and before the target list read. It records a device alert in `HandleAlertAsync`, after the format of the
  text and before the target list read. It records a notify text in `HandleTextAsync`, after `LabelTextAsync`.
- **Rationale**: The worker is the one place that decides to send (level, streak, exclude option, send cap). A record
  at these points gives the events "that the mechanism decides to send" (FR-001) and also works with no target
  (FR-002). A message that `Decide` drops, or that the send cap drops, never reaches these points (FR-003). The test
  message does not go through the worker (FR-003).
- **Alternatives considered**: A record in each channel (`TelegramNotificationChannel`): rejected, because no event
  is recorded when no target exists. A record in `QueueNotificationDispatcher`: rejected, because the dispatcher does
  not know the level and streak decision.

## R-002: The repeated-failure rule with no target

- **Decision**: The event log applies the feature 126 rule as one extra "virtual target" that gets all run messages
  and all device alerts. The worker keeps one `LastSentMessage` for the event log (`_lastRecorded`). A failure message
  that is the same as `_lastRecorded` is not recorded. Each recorded run message and device alert replaces
  `_lastRecorded`. A notify text does not change it, the same as for a real target.
- **Rationale**: Telegram drops a repeated failure for each target (`NotificationLastSentState.IsSame`). The table
  must agree with Telegram (spec story 1, scenario 6), also when no target exists. One virtual target gives the same
  result as a Telegram target that gets all messages.
- **Alternatives considered**: Record the failure when at least one real target gets it: rejected, because with no
  target no failure is ever recorded. Record each failure: rejected, because the table then shows rows that Telegram
  does not show.

## R-003: Storage format

- **Decision**: One JSON Lines file for each UTC day: `<data>\alert-events\alert-events-YYYYMMDD.jsonl`. The store
  `FileAlertEventStore` (in `GameBot.Domain\Alerts`) keeps all events of the retention period in memory. It loads the
  files one time, at the first read. An append adds the event to the memory list and writes one line to the file of
  the day. A broken line is skipped at load, and the store writes a warning.
- **Rationale**: An append of one line is fast and safe. A day file makes the retention cleanup simple: the store
  deletes the old files and rewrites only the file of the boundary day. 10,000 events need about 3 MB of memory. The
  execution log store uses one file for each entry, which is too many files for small events.
- **Alternatives considered**: One file for each event (the execution log pattern): rejected, too many small files.
  One file for all events: rejected, the cleanup must rewrite the full file. A database: rejected, the project uses
  JSON files only.

## R-004: A store failure must not delay the send (FR-007)

- **Decision**: `IAlertEventStore.Append` is synchronous and does not block. It adds the event to memory under a
  short lock and writes the event to an unbounded `Channel<AlertEvent>`. The hosted service `AlertEventWriter` reads
  the channel and appends the lines to the files. A write failure goes to the service log (new `LoggerMessage`, event
  IDs 12050 to 12059). `Append` catches all exceptions.
- **Rationale**: The worker thread must not wait for the disk. The memory list makes the event visible in the table
  at once, also before the line is on the disk.
- **Alternatives considered**: An `await` of the file write in the worker: rejected (FR-007).

## R-005: Retention (FR-009, FR-010)

- **Decision**: `ExecutionLogRetentionCleanupService` calls `IAlertEventStore.DeleteOlderThanAsync(cutoff)` in the
  same cycle, after the execution log cleanup, with the same policy read. When the policy is off, it does not call it.
  The cutoff is `UtcNow - max(1, RetentionDays)` days, the same as `CleanupExpiredAsync`. A failure of the alert
  cleanup is logged and does not stop the execution log cleanup.
- **Rationale**: One policy, one cycle, no second setting. The next cycle uses a changed policy (FR-010).
- **Alternatives considered**: A second hosted service: rejected, it duplicates the cycle and the policy read.

## R-006: The API and the filter on the time text

- **Decision**: New endpoint `GET /api/alerts/events` with server-side sort, filter, and page (25 rows). The client
  sends `tzOffsetMinutes` (the value of `-new Date().getTimezoneOffset()`). The server makes the time text
  `yyyy-MM-dd HH:mm:ss` in that offset, and the time filter matches a part of this text. The response gives the time
  text for each row, and the UI shows this text.
- **Rationale**: The filters and the sort apply to all stored events (FR-016), so the server must do them. The time
  filter must match the text that the operator sees, so the server and the UI must use one format. A fixed format also
  sorts correctly as text.
- **Alternatives considered**: Client-side filter over all events: rejected, the 5-second poll then loads up to
  10,000 rows each time. The `toLocaleString` format of the execution logs: rejected, the server cannot make the same
  text for each browser locale. The spec assumption is updated to this format.

## R-007: The live update (FR-017)

- **Decision**: The Alerts page polls the current query every 5 seconds with the shared `usePolling` hook. The poll
  stops when the page is hidden.
- **Rationale**: The query reads memory, so the cost is small. The project uses a poll for all live pages (Monitor,
  Queues). No push channel exists.
- **Alternatives considered**: Server-sent events or SignalR: rejected, a new mechanism for one page.

## R-008: The status values and the chip colors

- **Decision**: The status keys are `success`, `failure`, `cancelled`, `recovered`, `goalReached`, `notLive`,
  `liveAgain`, `recoveryFailed`, and `message`. The chip states of the shared `StatusChip` give the colors:

  | Status key | Text | Chip state (color) |
  |---|---|---|
  | `success` | Success | `done` (green) |
  | `recovered` | Recovered | `done` (green) |
  | `liveAgain` | Live again | `done` (green) |
  | `failure` | Failure | `failed` (red) |
  | `notLive` | Not live | `failed` (red) |
  | `recoveryFailed` | Recovery failed | `failed` (red) |
  | `cancelled` | Cancelled | `paused` (yellow) |
  | `goalReached` | Goal reached | `goal` (blue) |
  | `message` | Message | `unknown` (neutral) |

- **Rationale**: The colors are the circles of `NotificationMessageFormatter.Circle` and `FormatAlert` (FR-006). The
  current chip states have these colors, so no new CSS is necessary.
- **Alternatives considered**: New chip states with the same colors: rejected, no new value.

## R-009: The status filter and sort use the text

- **Decision**: The status filter and the status sort use the displayed text ("Goal reached"), not the key. The server
  owns one text map for the keys, and the response gives `statusText`.
- **Rationale**: The filter matches "a part of the displayed cell text" (FR-016), and the sort is A to Z of the text
  (story 2, scenario 4).

## R-010: A notify text outside a queue

- **Decision**: A notify step that runs outside a queue (scope `adhoc`) records an event with no queue. The queue cell
  shows "—". The sequence ID comes from `TextSend.SequenceId`, and the worker reads the sequence name.
- **Rationale**: Telegram gets this text, so the table must show it (FR-001).

## R-011: The navigation change

- **Decision**: The area `notifications` keeps its ID and its address `/notifications`, and moves to the group
  `settings` with the label "Alert settings" (order 1, after Execution logs). A new area `alerts` (address `/alerts`,
  group `main`, phone `reduced`, icon `alerts`) is the Alerts top tab and bottom tab. `MainTabId` and `PhoneTabId` use
  `alerts` in place of `notifications`. `MORE_ROWS` gets `notifications` first. `hasMoreBack` gets `notifications`.
- **Rationale**: Old links to `/notifications` and `?area=notifications` open "Alert settings" with no redirect code
  (FR-022). The new page gets its own address.
- **Alternatives considered**: A new ID for the settings page and a redirect from the old one: rejected, more code and
  the same result.

## R-012: The phone list (FR-023)

- **Decision**: On the phone the page uses the `ListView` phone rows: line 1 is "<queue> · <sequence>" (or one of them
  when the other is empty), line 2 is the chip and the time text. The filter bar has one field "Filter" that sends
  `q`. The server matches `q` against all five cell texts. A tap on a row opens the shared `InfoDialog` with the full
  text. Column sort is not shown on the phone; the order is time, newest first.
- **Rationale**: Rule L4 and the reduced level that the user selected.

## R-013: Sort headers in the shared list

- **Decision**: `ListColumn` gets an optional `sortKey`. `ListView` gets optional `sort` and `onSortChange` props. A
  column with `sortKey` shows its header as a button with the `aria-sort` value and a sort arrow icon. Other pages do
  not change.
- **Rationale**: Rule L1 (one list component). The filter controls stay in the filter bar (rule H3), and the sort is
  a header click (FR-015). The arrow uses the current icons `collapse` (chevron up, A to Z) and `expand` (chevron down,
  Z to A). Thus the icon set does not change.
