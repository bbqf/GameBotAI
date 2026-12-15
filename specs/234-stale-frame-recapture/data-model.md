# Data Model: When the frame is stale, get a new capture (B-053)

No stored data changes. The changes are in configuration, in memory state, and in the condition trace.

## DeviceLivenessOptions (changed)

Section `Service:DeviceLiveness`.

| Field | Type | Default | Rule |
|---|---|---|---|
| `StaleFrameWaitMs` (new) | int | 10000 | `Normalized()` clamps it to 0..60000. 0 gives the wait limit of today (the effective frame age limit). |

Constants: `MinStaleFrameWaitMs = 0`, `MaxStaleFrameWaitMs = 60000`.

## FrameReadScope (changed, in memory, one for each sequence run)

| Member | Type | Meaning |
|---|---|---|
| `StaleFrameWaitMs` (new) | int | The configured stale-frame wait. |
| `WaitLimitMs(bool transparentNewer)` (new) | long | `max(MaxAgeMs, StaleFrameWaitMs)`; with a transparent newest capture and `TransparentWaitMs > 0`, `max(MaxAgeMs, StaleFrameWaitMs, TransparentWaitMs)`; with a transparent newest capture and `TransparentWaitMs = 0`, 0. |
| `BeginCheck()` (new) | method | Sets the check start time to the clock time, the wait sum of the check to 0, and `FrameWaitLimitMs` to `WaitLimitMs(false)`. |
| `CheckStartedAt` (new) | DateTimeOffset? | The start time of the current check. |
| `FrameWaitMs` (new) | long | The wait sum of the current check, in milliseconds. |
| `FrameWaitLimitMs` (new) | long | The wait limit of the current check. `BeginCheck()` sets it; a wait that sees a transparent newest capture sets it to `WaitLimitMs(true)`. |
| `AddFrameWait(long ms)` (new) | method | Adds time to the wait sum. |
| `WaitTimeLeft()` (new) | bool | True when `CheckStartedAt` is set and the time since `CheckStartedAt` is less than `FrameWaitLimitMs`. |
| `RequestCapture()` (new) | bool | Calls the capture request delegate. True when the session has a capture loop. False with no delegate. Each wait calls it at most one time (at its first refused poll). |
| constructor | — | New optional parameters `requestCapture` (`Func<bool>?`) and `staleFrameWaitMs` (int, default 0). |

State transitions of one check: `BeginCheck` → wait (poll: admissible → read) or (poll: refused → `RequestCapture` once for this wait → delay one interval → poll …) → read → (usable → result) or (unusable and `WaitTimeLeft()` → new wait) → limit reached → fail.

Unchanged: `Admit`, `IsBeforeNotBefore`, `MarkStepEnded`, `NotBefore`, `MaxAgeMs`, the transparent members of feature 232.

## SessionCaptureLoop / BackgroundScreenCaptureService (changed)

| Member | Meaning |
|---|---|
| `SessionCaptureLoop.RequestCapture()` (new) | `Touch()`, then sets the capture-now signal (a `SemaphoreSlim(0, 1)`). The interval delay ends at once. |
| `BackgroundScreenCaptureService.RequestCapture(string sessionId)` (new) | Returns false when the session has no loop. Otherwise calls the loop method and returns true. |

## Operand result of a screen leaf (changed, condition trace)

| Key | Type | When present |
|---|---|---|
| `frameWaitMs` (new) | integer | The leaf waited for an admissible frame (the value is above 0). |
| `frameWaitLimitMs` (new) | integer | Same as `frameWaitMs`. |

The other keys (`captureId`, `frameAgeMs`, `score`, `failureReason`, …) do not change. After a successful wait, `captureId` and `frameAgeMs` describe the new frame.
