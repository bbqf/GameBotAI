# Data Model: Alerts event stream (feature 215)

## AlertEvent (new, `GameBot.Domain.Alerts`)

One message that the notification worker decided to send. It is read-only after the store gets it.

| Field | Type | Rule |
|---|---|---|
| `Id` | string | A new GUID ("N" format). Unique. |
| `OccurredAtUtc` | DateTimeOffset | The time of the record, UTC. The run messages use the time of the record, not `RaisedAt` of the job, so the order in the table is the send order. |
| `Kind` | string | `run`, `device`, or `notify`. |
| `Status` | string | One of the status keys below. |
| `QueueId` | string? | Null only for a notify text outside a queue (scope `adhoc`). |
| `QueueName` | string? | The queue name at the time of the record. Null when the read failed or the name is blank. |
| `SequenceId` | string? | Null for a device alert. |
| `SequenceName` | string? | The sequence name at the time of the record. Null when the read failed or the name is blank. |
| `Text` | string? | The extra text. Null when there is none. Max. 4000 characters; a longer text is cut and ends with "…". |

### Status keys

| Kind | Status key | Text | `Text` field |
|---|---|---|---|
| `run` | `success` | Success | null |
| `run` | `failure` | Failure | null |
| `run` | `cancelled` | Cancelled | null |
| `run` | `recovered` | Recovered | null |
| `run` | `goalReached` | Goal reached | the goal message (`QueueNotificationJob.Message`), or null |
| `device` | `notLive` | Not live | the liveness reason, or "unknown" |
| `device` | `liveAgain` | Live again | null |
| `device` | `recoveryFailed` | Recovery failed | "after N attempts" |
| `notify` | `message` | Message | the author text of the step |

### Display labels (used by the query and the UI)

- Queue label: `QueueName`, else `QueueId`, else "" (shown as "—").
- Sequence label: `SequenceName`, else `SequenceId`, else "" (shown as "—").
- Time text: `OccurredAtUtc` in the client offset, form `yyyy-MM-dd HH:mm:ss`.
- These rules are the same as the Telegram text: a blank name is replaced by the ID.

### Lifecycle

```text
worker decides to send ──► Append (memory + channel) ──► writer appends line to the day file
                                                           │
retention cycle (policy on, age > N days) ──► removed from memory and from the files
```

There is no update and no delete by the user.

## File layout (new)

- Folder: `<data>\alert-events\`.
- One file for each UTC day of `OccurredAtUtc`: `alert-events-YYYYMMDD.jsonl`.
- Each line is one `AlertEvent` as JSON (web defaults, camelCase, null fields omitted).
- Load: all files, in name order. A line that does not parse is skipped, and the store writes one warning for each
  file. A file with a name that does not match the pattern is ignored.
- Cleanup with cutoff C: delete each file whose day is before the day of C. Rewrite the file of the day of C with only
  the events at or after C (write to `*.tmp`, then replace). Remove the same events from memory.

## AlertEventQueryRequest (new)

| Field | Type | Default | Rule |
|---|---|---|---|
| `SortBy` | string | `time` | `time`, `status`, `queue`, `sequence`, or `text`. Other values give 400. |
| `SortDirection` | string | `desc` | `asc` or `desc`. Other values give 400. |
| `FilterTime`, `FilterStatus`, `FilterQueue`, `FilterSequence`, `FilterText` | string? | null | Part of the cell text, case ignored. Blank = no filter. Max. 200 characters. |
| `Q` | string? | null | Part of any of the five cell texts (phone). Combines with AND with the other filters. |
| `Page` | int | 1 | 1 or more. A page after the last page gives an empty list and the correct `Total`. |
| `PageSize` | int | 25 | 1 to 100. |
| `TzOffsetMinutes` | int | 0 | −840 to 840. |

## Existing entities

- **ExecutionLogRetentionPolicy**: read only. `Enabled`, `RetentionDays`, and `CleanupIntervalMinutes` apply to the
  alert events with no change.
- **NotificationTarget**: no change.
- **NavigationArea** (web UI): new area `alerts`; area `notifications` changes group and label (research R-011).
