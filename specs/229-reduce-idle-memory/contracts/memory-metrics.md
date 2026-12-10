# Contract: GET /api/metrics/memory

**Feature**: 229-reduce-idle-memory (FR-011)

## Request

`GET /api/metrics/memory`

- Authentication: required. `AccessGateMiddleware` protects the `/api/metrics` group. A request with no valid sign-in gets the same response as other protected API calls.
- Parameters: none.

## Response 200

```json
{
  "privateMemoryBytes": 412345344,
  "workingSetBytes": 398458880,
  "managedHeapBytes": 61234567,
  "gcMode": "workstation",
  "executionLogSummaryCount": 100168,
  "standardLogEntryCount": 3793,
  "activeCaptureLoops": 0,
  "pausedCaptureLoops": 2,
  "capturedAtUtc": "2026-12-10T19:30:00Z"
}
```

| Field | Type | Meaning |
|---|---|---|
| `privateMemoryBytes` | integer | The private memory of the service process. |
| `workingSetBytes` | integer | The working set of the service process. |
| `managedHeapBytes` | integer | The managed heap size after the last garbage collection. |
| `gcMode` | string | `workstation` or `server`. |
| `executionLogSummaryCount` | integer | The number of execution log summaries in memory. 0 before the first load. |
| `standardLogEntryCount` | integer | The number of standard log entries in memory. 0 before the first load. |
| `activeCaptureLoops` | integer | The number of capture loops that capture now. |
| `pausedCaptureLoops` | integer | The number of capture loops that are paused because of idle time. |
| `capturedAtUtc` | string (ISO 8601) | The time of the measurement. |

## Rules

- The endpoint does not start a garbage collection and does not load the logs.
- The anonymous `/health` endpoint does not change. It does not show these values.
- The endpoint is in the Swagger document under the "Metrics" tag.
