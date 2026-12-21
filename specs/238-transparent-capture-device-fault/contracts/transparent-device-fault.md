# Contract: Transparent capture device fault (feature 238)

## 1. Liveness reason

- New value `capture_transparent` of `reason` in:
  - `GET /api/sessions/{id}/health` → `liveness.reason`
  - `GET /api/queues/...` health → `health.deviceLiveness.reason`
- The OpenAPI enum of both `reason` fields has `capture_transparent` (from `DeviceLivenessReasons.All`).
- `state` is `not_live` with this reason. `stale`, `frameAgeMs`, and `unchangedMs` do not change their meaning.

OpenAPI description, added to the reason text:

> 'capture_transparent': a step failed because the captures stayed fully transparent, and the capture loop did not give normal captures for longer than TransparentClearMs since then.

## 2. Rule order

1. No device: `unknown`.
2. `transport_not_ready`.
3. `input_timeout`.
4. `capture_stalled`.
5. **`capture_transparent`** (new).
6. `no_change_after_input`.
7. `live`.
8. `unknown` with a probe.

## 3. Queue reaction (no change in code; `capture_transparent` is a hard reason)

| Step | Behavior |
|------|----------|
| Gate | A due firing is held. The first held firing of each sequence in the episode writes one failed entry `device_not_live: capture_transparent`. |
| Grace | After `QueueGracePeriodMs`, the watch writes one failed `queue` entry, records one failed cycle, and calls the failure policy one time. |
| Alert | After `AlertAfterMs`, one alert `device not live (capture_transparent)`. After the device is live again, one "device live again" message. |
| Recovery | With `deviceRecovery.action = reboot-instance`, after `afterMs` the recovery runner starts. The rebind makes a new session and a new capture loop, so the fault ends. |

## 4. Configuration

| Key | Default | Range | Note |
|-----|---------|-------|------|
| `Service:DeviceLiveness:TransparentClearMs` | 60000 | 0 to 600000 | 0 turns the rule off. A value out of range is set to the nearest limit. |

## 5. Log

| ID | Level | Text |
|----|-------|------|
| 1178 | Warning | `Session {SessionId}: a step failed with capture_transparent. The device is not live (capture_transparent) until the capture loop gives normal captures for longer than TransparentClearMs.` |

## 6. No change

- The step failure text (`capture_transparent: ...`), the `TransparentWaitMs` wait, the detector, the screenshot and snapshot endpoints, the step attributes `captureEvent`, `transparentCaptureCount`, `transparentWaitMs`.
- A `WaitForImage` step that ends with `staleReason` `capture_transparent` records no fault.
