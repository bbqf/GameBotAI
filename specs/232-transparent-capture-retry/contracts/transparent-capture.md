# Contract: Transparent captures (B-052)

**Feature**: `specs/232-transparent-capture-retry/spec.md`

## 1. `GET /api/emulator/screenshot`

The query parameters and the session choice do not change.

### 1.1 Normal response (200, `image/png`)

The body is never a fully transparent frame.

| Header | Value | Change |
|---|---|---|
| `X-Capture-Id` | The frame id or the capture id | No change |
| `X-Capture-Age-Ms` | Milliseconds since the capture of the returned frame | No change |
| `X-Capture-Unchanged-Ms` | Milliseconds since the frame bytes changed | No change |
| `X-Capture-Stale` | `true` or `false` | No change |
| `X-Capture-Transparent` | `true` when a transparent capture came after the returned frame, else `false` | New |

`X-Capture-Transparent` is in `Access-Control-Expose-Headers`.

### 1.2 No normal frame (503)

When the session has no normal frame and transparent captures continue for `TransparentWaitMs`:

```json
{
  "error": "capture_transparent",
  "hint": "The emulator returns only fully transparent screenshots. Wait some seconds and retry, or restart the emulator."
}
```

The other errors (`session_not_found` 404, `ambiguous_session` 409, `emulator_unavailable` 503, `capture_timeout` 504) do not change.

## 2. `GET /api/sessions/{id}/snapshot`

A direct capture. A transparent capture is discarded and captured again at each capture interval, up to `TransparentWaitMs`. Each attempt has the limit `CaptureTimeoutMs`. The 200 response has `X-Capture-Transparent: false`. When all captures stay transparent:

```json
{
  "error": {
    "code": "capture_transparent",
    "message": "The device returned only fully transparent screenshots for 10000 ms.",
    "hint": "Wait some seconds and retry, or restart the emulator."
  }
}
```

Status 503. The failure is logged with `MonitoringLog.ScreenshotFailed(..., "capture_transparent")`.

## 3. Failure message of a step

A condition leaf (`imageVisible`, `ocrText`) or an image detection fails with the `StaleFrame` failure kind and one of these messages:

```text
capture_transparent: the newest normal frame <frameId> is <ageMs> ms old, and <count> transparent captures came after it (limit <limitMs> ms).
capture_transparent: no normal frame, <count> transparent captures (limit <limitMs> ms).
```

`<limitMs>` is `max(MaxAgeMs, TransparentWaitMs)`. The step does not report a score for the leaf.

## 4. Step record attributes (execution log)

Each step detail item of `kind = "step"` can have these attributes. Each is omitted when no transparent capture occurred in the step.

```json
{
  "captureEvent": "capture_transparent",
  "transparentCaptureCount": 6,
  "transparentWaitMs": 2980
}
```

A `WaitForImage` step that timed out while the newest capture was transparent has `"staleReason": "capture_transparent"`. The existing attributes `captureId`, `frameAgeMs`, and `bestScore` keep their meaning: they describe the last normal frame that a pass read.

## 5. Service log

| Event id | Level | Message |
|---|---|---|
| 5009 | Warning | `Capture of session {SessionId} device {DeviceSerial} is fully transparent. The frame is discarded.` (first capture of a period) |
| 5010 | Information | `Transparent captures of session {SessionId} device {DeviceSerial} ended after {Count} captures in {DurationMs} ms.` (first normal capture after a period) |

## 6. Configuration

```json
{
  "Service": {
    "DeviceLiveness": {
      "TransparentWaitMs": 10000
    }
  }
}
```

Range 0..60000. The value 0 turns off the wait: a step and the endpoints fail at once with `capture_transparent` when no normal frame is usable.
