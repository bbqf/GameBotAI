# Data Model: Discard a fully transparent emulator capture and capture again (B-052)

**Feature**: `specs/232-transparent-capture-retry/spec.md`
**Date**: 2026-12-15

This feature adds no persisted data. All new data is in memory, in the step records of the execution log, and in the configuration.

## TransparentCaptureState (new, in memory)

File: `src/GameBot.Domain/Sessions/TransparentCaptureState.cs`. An immutable record. The capture loop of one session owns it (research R-003).

| Field | Type | Rule |
|---|---|---|
| `TotalCount` | `long` | All transparent captures since the start of the loop. It never decreases. A new loop starts at 0. |
| `CountSinceFrame` | `int` | Transparent captures since the newest normal frame. A normal capture sets it to 0. |
| `FirstAt` | `DateTimeOffset?` | The time of the first transparent capture since the newest normal frame. Null when `CountSinceFrame` is 0. |
| `LastAt` | `DateTimeOffset?` | The time of the newest transparent capture since the newest normal frame. Null when `CountSinceFrame` is 0. |

Derived value: `IsNewerThan(CachedFrame? frame)` is true when `LastAt` is not null and (`frame` is null or `LastAt` is later than `frame.Timestamp`).

State transitions (one capture of the loop):

| Capture | New state |
|---|---|
| Transparent | `TotalCount + 1`, `CountSinceFrame + 1`, `FirstAt ??= now`, `LastAt = now`. The current frame does not change. |
| Normal (new frame or stale repeat) | `TotalCount` unchanged, `CountSinceFrame = 0`, `FirstAt = null`, `LastAt = null`. |
| Failed or timed out | No change. |
| Idle pause of the loop (feature 229) | `TotalCount` unchanged, `CountSinceFrame = 0`, `FirstAt = null`, `LastAt = null`. The pause removes the frame, so old transparent data must not cause a wait or a 503 after the pause. |
| New loop (`StartCapture`) | `TransparentCaptureState.Empty` (all values 0 or null). |

## TransparentFrameDetector (new, static)

File: `src/GameBot.Domain/Sessions/TransparentFrameDetector.cs`.

- `bool IsFullyTransparent(Bitmap bitmap)`: true only when the pixel format has an alpha channel and each pixel has the alpha value 0 (FR-001, research R-002).
- `bool IsFullyTransparentPng(byte[]? png)`: decodes the PNG and calls the method above. Used by the direct capture helper. An empty or bad PNG gives false.

## DeviceLivenessOptions (changed)

File: `src/GameBot.Domain/Sessions/DeviceLivenessOptions.cs`. Section `Service:DeviceLiveness`.

| Field | Type | Default | Rule |
|---|---|---|---|
| `TransparentWaitMs` | `int` | 10000 | `Normalized()` clamps it to 0..60000. 0 turns off the wait (FR-005). |

## FrameReadScope (changed)

File: `src/GameBot.Domain/Sessions/FrameReadScope.cs` (research R-005).

| Member | Type | Rule |
|---|---|---|
| constructor parameter `transparentState` | `Func<TransparentCaptureState?>?` | Gives the transparent state of the session of the run. Null: no transparent data (tests, stub mode). |
| constructor parameter `transparentWaitMs` | `int` | The transparent wait limit. Default 0. |
| `TransparentWaitMs` | `int` | The limit, at least 0. |
| `TransparentBlocked` | `bool` | True when the last wait ended because the newest capture stayed transparent. Reset at the start of each wait. |
| `AddTransparentWait(long ms)` | method | Adds to the wait sum of the current step. |
| `TakeStepTransparency()` | `(int Count, long WaitMs)` | The count of transparent captures and the wait sum since the previous step end. Resets the wait sum. |
| `TransparentCountSinceStepEnd` | `int` | The same count, with no reset. Used by the wait step (research R-006). |
| `MarkStepEnded()` | method | Also stores `TotalCount` as the base of the next step. |
| `StaleMessage()` | method | Starts with `capture_transparent:` when `TransparentBlocked` is true (contract section 3). |

## StepResult (changed)

File: the `StepResult` model of `SequenceExecutionResult` in `src/GameBot.Domain/Services/`.

| Field | Type | Rule |
|---|---|---|
| `TransparentCaptureCount` | `int?` | Count of transparent captures during the step. Null when 0. |
| `TransparentWaitMs` | `long?` | Time that the frame gate waited because of transparent captures. Null when the count is null. |

## Execution log step attributes (changed)

Files: `src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs`, `src/GameBot.Service/Services/ExecutionLog/ExecutionLogService.cs`, `src/GameBot.Service/Models/ExecutionLogs.cs`, `src/GameBot.Service/Endpoints/ExecutionLogsEndpoints.cs`.

| Attribute | Type | Rule |
|---|---|---|
| `captureEvent` | `string?` | `capture_transparent` when `transparentCaptureCount` is set. Else omitted. |
| `transparentCaptureCount` | `int?` | From `StepResult`. Omitted when null. |
| `transparentWaitMs` | `long?` | From `StepResult`. Omitted when null. |
| `staleReason` | `string?` | Existing. New value `capture_transparent` for a wait step that timed out in a transparent period. |

## WaitForImageStepResultDetails (changed)

`StaleReason` can now have the value `capture_transparent` (constant `SequenceRunner.CaptureTransparentReason`).
