# UI Contract: Execution logs page

Route `/execution-logs` (Settings group). Phone support level: **reduced**.

## Page header (desktop layout and phone layout)

- Title "Execution logs".
- Checkbox "Verbose log", with the hint "Record all details of new runs. This uses more disk space."
  - The value comes from `GET /api/execution-logs/settings`. A change calls `PUT /api/execution-logs/settings`.
  - While the request runs, the checkbox is disabled. If the request fails, the checkbox goes back to the old value,
    and the page shows the error text.
- Button "Refresh".

## Filter bar (one state for the two tabs)

Name filter, status filter (All, Running, Done, Failed, Goal reached), origin filter (All runs, Step-through only),
time filter, and time display (Exact local time, Relative time). The same values apply to the "Standard" tab and the
"Verbose" tab. On a phone, the bar wraps to more lines. It has no horizontal scroll.

## Desktop layout

- Tabs: "Standard" (selected at the start) and "Verbose". The tabs use the existing tab style of the Settings pages
  and `role="tablist"`.
- **Standard tab**:
  - One group for each queue, and one group "Direct runs" for runs with no queue. A group header shows the queue name
    and the counts, for example "Farm · 12 runs · 2 failed". The group with the newest run is first.
  - Columns in a group: Started, Sequence, Ended, Result (status chip), Message, Details.
  - A `failure` row shows the message in the error color. If the message is null, it shows "No error message".
  - A `cancelled` row shows the chip "Cancelled" and the message.
  - A `running` row shows the chip "Running" and an empty Ended cell.
  - The Details cell has the link "Details" when `hasVerboseEntry` is true. Else it is empty.
  - "Load more" button when `nextCursor` is not null.
  - Empty state: "No runs found for the current filters."
- **Verbose tab**: the existing grid, with no change in columns, sort, tree, and updates.
  - Empty state when the list is empty and the setting is off: "No verbose log entries. Set the Verbose log checkbox
    to record all details of new runs."
- **"Details" link**: selects the "Verbose" tab. The grid shows the root entry `verboseRootId` (it adds the root at the
  top when the current page does not have it), expands it, and expands the path to the sequence execution `id`. The row
  of that sequence gets a highlight and scrolls into view.

## Phone layout

- No tabs. The page shows the checkbox, the filter bar, and the standard log.
- Each group is a section with the group header. Each run is a card: sequence name, result chip, start time, duration,
  and the message for `failure` and `cancelled`.
- No "Details" link. No verbose log.
- The More page lists "Execution logs" as a normal row (not dimmed).

## Status chip text

These are the result words of the spec (FR-002). The verbose log and the status filter use the same words.

| Result | Chip text | Chip state |
|---|---|---|
| `running` | Running | the existing running state |
| `success` | Done (or Goal reached when `goalReached`) | the existing success state |
| `failure` | Failed | the existing failure state |
| `cancelled` | Cancelled | the existing warning state |
