# Contract: `autoApply` in `GET /api/queues/{id}/template-diff` (217)

The response of feature 171 gets one new property. All old properties stay the same. A client that does not read the
new property works as before.

```json
{
  "queueId": "q1",
  "templateId": "t1",
  "needsUpgrade": false,
  "baseToken": "…",
  "differences": [ /* unchanged */ ],
  "autoApply": {
    "pending": true,
    "requestedAt": "2026-12-02T10:15:03+01:00",
    "sequenceRunning": true,
    "lastResult": {
      "at": "2026-12-02T10:14:00+01:00",
      "state": "applied",
      "appliedCount": 2,
      "errors": []
    }
  }
}
```

| Property | Type | Rule |
|---|---|---|
| `autoApply` | object | Always present when the response is 200. |
| `autoApply.pending` | bool | True while an automatic apply request waits for a safe point. |
| `autoApply.requestedAt` | string (date-time) \| null | Time of the waiting request. Null when `pending` is false. |
| `autoApply.sequenceRunning` | bool | True while a firing group runs (`CurrentSequenceId` is not null). |
| `autoApply.lastResult` | object \| null | The last automatic apply of this run. Null before the first one. |
| `lastResult.state` | string | `applied`, `nothing_to_apply`, `needs_upgrade`, `failed`. |
| `lastResult.appliedCount` | int | Number of applied differences. |
| `lastResult.errors` | string[] | Error texts of a `failed` apply. Empty for the other states. |

Swagger: add the schema and an example to the schema filter of the template-diff response (same file as feature 171).

## Changed behavior of the template writes

`POST /api/queue-templates` and `POST /api/queue-templates/{id}/upgrade` (with `confirm=true`): after a successful
write, the server requests an automatic apply for each running queue linked to the template. The response body does
not change.

## Unchanged

`POST /api/queues/{id}/apply-template`, `/pause`, and `/resume` keep their contract. The manual review stays available.
