# Quickstart: Alerts event stream (feature 215)

Use these steps to check the feature by hand after the implementation.

## Prerequisites

- The service runs with a data folder, and the web UI is open.
- One queue with the alert level "Success and failure" and one sequence that you can make fail.

## 1. Events with no target (stories 1 and 4)

1. Open Settings, then "Alert settings". Disable or delete all targets.
2. Run the sequence one time with success and one time with a failure.
3. Open the top tab "Alerts".
4. Make sure that 2 rows show, the failure first: a red "Failure" chip and a green "Success" chip, with the queue name
   and the sequence name.
5. Run the failure again. Make sure that no new row shows (repeated failure).
6. Run the sequence with success. Make sure that a green "Recovered" row shows in 5 seconds or less, with no reload.

## 2. Same as Telegram (story 1)

1. Add a Telegram target in "Alert settings" and send a test message. Make sure that no row shows for the test
   message.
2. Run a sequence with a goal-reached step that has a message. Make sure that the Telegram message and the new row
   have the same status ("Goal reached", blue), queue, sequence, and text.
3. Stop the emulator of the queue until the not-live alert comes. Make sure that the row shows "Not live" (red), "—"
   in the Sequence column, and the reason in the Text column.

## 3. Filter and sort (story 2)

1. Type a part of the queue name in lower case into "Filter by queue". Make sure that only the rows of that queue show.
2. Type "fail" into "Filter by status". Make sure that only the failure rows show.
3. Type a text that matches nothing. Make sure that "No items." shows and the filter bar stays.
4. Clear the filters. Click "Queue". Make sure that the rows sort A to Z. Click again. Make sure that they sort Z to A.

## 4. Navigation (story 3)

1. Desktop: open Settings. Make sure that the second sub-tab is "Alert settings" and that it has all target functions.
2. Open `/notifications` in the address bar. Make sure that "Alert settings" opens under Settings.
3. Phone width: tap "Alerts" in the bottom bar. Make sure that the event rows show. Tap a row and make sure that the
   full text shows.
4. Tap "More", then "Alert settings". Make sure that the back arrow returns to More.

## 5. Retention (story 4)

1. Open Settings, then "Execution logs". Set the retention to 1 day and on.
2. Copy an old day file into `<data>\alert-events` (for example `alert-events-20260101.jsonl` with one line).
3. Restart the service and wait for one cleanup cycle.
4. Make sure that the old file is gone and that the new events still show.
5. Restart the service again. Make sure that the events of today still show.

## Automated checks

```powershell
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~Alert"
```

```powershell
dotnet test "C:\src\GameBot\tests\integration\GameBot.IntegrationTests.csproj" --filter "FullyQualifiedName~AlertEvent"
```

```powershell
npm --prefix "C:\src\GameBot\src\web-ui" run test -- AlertsPage ListView navigation
```
