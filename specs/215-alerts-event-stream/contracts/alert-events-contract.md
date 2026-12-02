# Contract: Alerts event stream (feature 215)

## API: `GET /api/alerts/events`

Tag: `Alerts`. Name: `ListAlertEvents`. The same authentication as the other `/api` routes (401 with no sign-in).

### Query parameters

| Name | Type | Default | Meaning |
|---|---|---|---|
| `sortBy` | string | `time` | `time`, `status`, `queue`, `sequence`, `text` |
| `sortDirection` | string | `desc` | `asc`, `desc` |
| `filterTime` | string | — | Part of the time text |
| `filterStatus` | string | — | Part of the status text |
| `filterQueue` | string | — | Part of the queue label |
| `filterSequence` | string | — | Part of the sequence label |
| `filterText` | string | — | Part of the extra text |
| `q` | string | — | Part of any of the five texts |
| `page` | int | 1 | Page number, 1 or more |
| `pageSize` | int | 25 | 1 to 100 |
| `tzOffsetMinutes` | int | 0 | Offset of the client from UTC in minutes, −840 to 840 |

All text filters ignore the case. Filters combine with AND. The sort is stable. Rows with the same sort value are in
time order, newest first.

### 200 response

```json
{
  "items": [
    {
      "id": "3f2a…",
      "occurredAtUtc": "2026-12-02T13:45:10.123Z",
      "timeText": "2026-12-02 14:45:10",
      "kind": "run",
      "status": "goalReached",
      "statusText": "Goal reached",
      "queueId": "q1",
      "queueLabel": "Farm A",
      "sequenceId": "s1",
      "sequenceLabel": "Daily quest",
      "text": "Level 40 reached"
    }
  ],
  "total": 132,
  "page": 1,
  "pageSize": 25
}
```

- `queueId`, `sequenceId`, and `text` are omitted when null. `queueLabel` and `sequenceLabel` are "" when there is no
  value. The UI shows "—" for "".
- `status` is one of `success`, `failure`, `cancelled`, `recovered`, `goalReached`, `notLive`, `liveAgain`,
  `recoveryFailed`, `message`. The OpenAPI document lists these values as an enum.

### 400 response

Same error shape as the other routes:

```json
{ "error": { "code": "invalid_query", "message": "The value of sortBy is not valid.", "hint": "Use time, status, queue, sequence, or text." } }
```

| Case | Message | Hint |
|---|---|---|
| Bad `sortBy` | The value of sortBy is not valid. | Use time, status, queue, sequence, or text. |
| Bad `sortDirection` | The value of sortDirection is not valid. | Use asc or desc. |
| Bad `page` | The value of page is not valid. | Use a number of 1 or more. |
| Bad `pageSize` | The value of pageSize is not valid. | Use a number from 1 to 100. |
| Bad `tzOffsetMinutes` | The value of tzOffsetMinutes is not valid. | Use a number from -840 to 840. |
| Filter too long | A filter has more than 200 characters. | Use a shorter filter. |

## Service log messages (new)

| Event ID | Level | Message |
|---|---|---|
| 12050 | Warning | The alert event could not be recorded. The message is sent. Error type: {ErrorType}. |
| 12051 | Warning | The alert event file {File} could not be written. Error type: {ErrorType}. |
| 12052 | Warning | The alert event file {File} has {Count} lines that cannot be read. The lines are skipped. |
| 12053 | Information | Alert event cleanup removed {Count} events. |
| 12054 | Warning | Alert event cleanup failed. The next cycle tries again. Error type: {ErrorType}. |

## Web UI

### Navigation

| Place | Before | After |
|---|---|---|
| Desktop top tab "Alerts" | opens the targets page (`/notifications`) | opens the event table (`/alerts`) |
| Phone bottom tab "Alerts" | opens the targets page | opens the event table |
| Desktop Settings sub-tabs | Execution logs, Execution, Configuration, Gamepacks, Update | Execution logs, **Alert settings**, Execution, Configuration, Gamepacks, Update |
| Phone More rows | Configuration, Gamepacks, Update | **Alert settings**, Configuration, Gamepacks, Update |
| `/notifications`, `?area=notifications` | targets page | "Alert settings" (same page, under Settings) |
| `/alerts`, `?area=alerts` | — | event table |

### Alerts page (desktop)

- Page header: title "Alerts". No button.
- Filter bar (rule H3), no labels above the controls. Five text fields with placeholders: "Filter by time", "Filter by
  status", "Filter by queue", "Filter by sequence", "Filter by text". Each field has an `aria-label` with the same text.
- Table (`ListView`, `aria-label` "Alert events"):

  | Column | Width | Content |
  |---|---|---|
  | Time | 176 px | `timeText`, monospace |
  | Status | 136 px | `StatusChip` with the state of research R-008 and `statusText` |
  | Queue | 200 px | `queueLabel` |
  | Sequence | 200 px | `sequenceLabel` |
  | Text | flex | `text`, one line with "…"; full text in the tooltip |

- Each header is a sort button. The active header has `aria-sort="ascending"` or `"descending"` and the arrow icon.
  The other headers have `aria-sort="none"`. A click on a new header sorts A to Z (time: newest first). A second click
  changes the direction.
- Paging under the table: "Page N of M", buttons "Previous" and "Next" (secondary), 25 rows on each page.
- States: "Loading…" (first load only, not on a poll), "No items." (also when a filter finds nothing; the filter bar
  stays), and the error text "The alert events could not be loaded." with **Try again**. A failed poll keeps the rows
  and shows the error text above the list in `ui-message-area`.

### Alerts page (phone, level `reduced`)

- Filter bar: one field "Filter" over the full width, 44 px high. It sends `q`.
- Rows: line 1 "<queue> · <sequence>" (only the label that is not empty, or "—"); line 2 the chip and the time text.
- A tap on a row opens the `InfoDialog` with the title "<status text> · <time text>" and the lines "Queue", "Sequence",
  and "Text" with their full values.
- No sort control. The order is time, newest first.

### Alert settings page

- The current page with no change of function. The title changes from "Alerts" to "Alert settings".
- Phone: back arrow to More.
