# Data Model: Make a long transparent capture a device fault

All data are in memory. No storage format changes.

## 1. Liveness record of a session (`DeviceLivenessTracker.Record`), new fields

| Field | Type | Set by | Meaning |
|-------|------|--------|---------|
| `TransparentFaultAt` | `DateTimeOffset?` | `RecordTransparentFault` | Time of the newest step failure with `capture_transparent`. Null when no fault was recorded since the loop start. |
| `NormalRunStartAt` | `DateTimeOffset?` | `RecordCapture` (set when null), `RecordTransparentCapture` and `RecordTransparentFault` (clear) | First normal capture after the newest transparent capture or after the fault. Null while the newest capture is transparent. |
| `LastNormalCaptureAt` | `DateTimeOffset?` | `RecordCapture` | Time of the newest normal capture. Only the tracker uses it, to close a normal period. |
| `LongestNormalRunMs` | `long` | `RecordTransparentCapture` (max), `RecordTransparentFault` (reset to 0) | Longest closed continuous normal period since the fault, in ms. |

**Life cycle**: `LoopStarted` makes a new record (all fields empty). `Remove` deletes the record. So a loop restart (also after a recovery rebind) or a session stop ends the fault.

**Transitions**:

```text
normal capture       : LastCaptureAt = now; LastNormalCaptureAt = now; NormalRunStartAt ??= now
transparent capture  : LastCaptureAt = now;
                       if NormalRunStartAt set: LongestNormalRunMs = max(LongestNormalRunMs, LastNormalCaptureAt - NormalRunStartAt);
                       NormalRunStartAt = null
transparent fault    : TransparentFaultAt = now; LongestNormalRunMs = 0; NormalRunStartAt = null
```

A transparent capture and a transparent fault are ignored for an unknown session. A transparent capture is also ignored when the loop does not run (the same as `RecordCapture`).

## 2. `DeviceLivenessSample`, new optional fields

| Field | Type | Default |
|-------|------|---------|
| `TransparentFaultAt` | `DateTimeOffset?` | `null` |
| `NormalRunStartAt` | `DateTimeOffset?` | `null` |
| `LongestNormalRunMs` | `long` | `0` |

## 3. `DeviceLivenessOptions.TransparentClearMs`

| Property | Value |
|----------|-------|
| Section | `Service:DeviceLiveness` |
| Default | 60000 |
| Range | 0 to 600000 (`Normalized()` clamps) |
| 0 | The rule is off |

## 4. `DeviceLivenessReasons`

| Constant | Value | In `All` | In `Hard` |
|----------|-------|----------|-----------|
| `CaptureTransparent` (new) | `capture_transparent` | yes, after `capture_stalled` | yes |

## 5. Rule (evaluator rule 5)

`not_live`, `capture_transparent` when all are true:

- `TransparentClearMs > 0`
- `CaptureLoopRunning`
- `TransparentFaultAt` is not null
- `max(LongestNormalRunMs, currentNormalRunMs) <= TransparentClearMs`, where `currentNormalRunMs = LastCaptureAt - NormalRunStartAt` when `NormalRunStartAt` is set, else 0.

Rules 1 to 4 (`unknown` with no device, `transport_not_ready`, `input_timeout`, `capture_stalled`) come first.
