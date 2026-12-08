# API Contract: Standard log and verbose log setting

All routes are in the existing `ExecutionLogs` group (`/api/execution-logs`), with the same authorization. A request
with no valid token gets `401`.

## GET /api/execution-logs/standard

Lists the standard entries of kind `sequence`, newest first (`startedAtUtc` descending).

**Query parameters** (all optional; same names as `GET /api/execution-logs`):

| Name | Meaning |
|---|---|
| `filterObjectName` | Contains match (no case) on the sequence name or the queue name. |
| `filterStatus` | `running`, `success`, `failure` (also gives `cancelled`), or `goalReached`. |
| `filterTimestamp` | Contains match on the local text of the start time. |
| `origin` | For example `step-through`. |
| `pageSize` | 1 to 200. Default 50. |
| `cursor` | The `nextCursor` of the last page. |

**200 response**:

```json
{
  "items": [
    {
      "id": "6f1c...",
      "queueId": "q-farm",
      "queueName": "Farm",
      "sequenceId": "s-collect",
      "sequenceName": "Collect rewards",
      "startedAtUtc": "2026-12-08T10:00:00Z",
      "endedAtUtc": "2026-12-08T10:00:42Z",
      "result": "failure",
      "goalReached": false,
      "message": "Image 'reward-button' was not found in 5000 ms.",
      "origin": null,
      "hasVerboseEntry": true,
      "verboseRootId": "a93b..."
    }
  ],
  "nextCursor": "50"
}
```

- `queueId` and `queueName` are null for a direct run or a step-through run.
- `endedAtUtc` is null while `result` is `running`.
- `message` is null for `running` and `success`. It can be null for `failure` (the UI shows "No error message").
- `nextCursor` is null on the last page.

## GET /api/execution-logs/settings

**200 response**:

```json
{ "verboseEnabled": false, "updatedAtUtc": null }
```

## PUT /api/execution-logs/settings

**Request body**:

```json
{ "verboseEnabled": true }
```

- **200**: the new settings, same shape as the GET response, with `updatedAtUtc` set.
- **400**: the body is missing or `verboseEnabled` is not a boolean.
- The change applies to runs that start after the change. It does not delete entries.

## OpenAPI text (STE)

- `/standard`: "Lists the standard log. Each item is one sequence run, with its queue, start time, end time, result,
  and last error message. The newest run is first."
- `/settings` GET: "Gives the execution log settings."
- `/settings` PUT: "Sets the execution log settings. When verboseEnabled is false, GameBot writes no verbose log entries
  for runs that start after the change. The standard log is always on."

## Unchanged

`GET /api/execution-logs`, `GET /api/execution-logs/{id}`, `GET /api/execution-logs/{id}/subtree`, and
`GET`/`PUT /api/execution-logs/retention` keep their contracts. They read the verbose store only.
