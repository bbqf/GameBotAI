# Research: Discard a fully transparent emulator capture and capture again (B-052)

**Feature**: `specs/232-transparent-capture-retry/spec.md`
**Date**: 2026-12-15

## R-001: Where to discard a transparent capture

**Decision**: Discard the transparent capture in the capture loop (`SessionCaptureLoop.RunLoopAsync` in `src/GameBot.Emulator/Session/BackgroundScreenCaptureService.cs`). The loop already decodes each PNG to a `Bitmap`. After the decode, the loop checks the bitmap. A transparent capture does not replace `_currentFrame`.

**Rationale**: All frame readers in a run, the triggers, the image detection endpoints, the game readiness probe, and the screenshot endpoint read the frame of the loop (`GetCachedFrame`, `BackgroundCaptureScreenSource`, `SessionScopedScreenSource`, `BackgroundCaptureSessionFrameSource`). One check at this point protects all of them (spec FR-002, assumption 3). A check in each reader repeats the work and can miss a reader.

**Alternatives considered**:
- A check in each reader (`ImageMatchEvaluator`, OCR reader, detections). Rejected: many places, and the frame id and age of the transparent frame then go into the frame gate and the log.
- Keep the transparent frame with a flag on `CachedFrame`. Rejected: each reader must then check the flag, and a reader that does not check it scores 0 again.

## R-002: How to identify a fully transparent capture

**Decision**: Add the static class `TransparentFrameDetector` in `src/GameBot.Domain/Sessions/`. Its method `IsFullyTransparent(Bitmap)` returns false at once when the pixel format has no alpha channel (`Image.IsAlphaPixelFormat` is false). For a format with alpha, it locks the bits as `Format32bppArgb` (read only), and it reads the alpha byte of each pixel row by row. It returns false at the first alpha byte above 0. It returns true only when all alpha bytes are 0.

**Rationale**: The decision uses the pixels, as the spec requires (FR-001, edge cases). A normal frame has an opaque pixel at the start, so the check ends after one pixel. A transparent frame of 540 x 960 has 518 400 pixels. A scan of one byte for each pixel with a `Span<byte>` takes approximately 1 ms or less. This is in the limit of 5 ms (FR-014).

**Alternatives considered**:
- Compare the PNG size with 2105 bytes. Rejected: the size changes with the screen size and the encoder, and a normal frame can have the same size by chance.
- Compare the PNG bytes with a stored blank PNG. Rejected: the same problem as the size.
- Decode the PNG a second time with another library. Rejected: the loop already has the `Bitmap`, and the repo has no other image library for this.

## R-003: Transparent state of a session

**Decision**: The loop keeps a `TransparentCaptureState` record for the session: `TotalCount` (all transparent captures since the start of the loop, never reset), `CountSinceFrame` (transparent captures since the newest normal frame), `FirstAt` and `LastAt` (the time of the first and the newest transparent capture since the newest normal frame). A normal capture sets `CountSinceFrame` to 0 and `FirstAt` and `LastAt` to null. An idle pause (feature 229) does the same, because the pause removes the frame. A new loop starts with all values 0 or null. `BackgroundScreenCaptureService.GetTransparentState(sessionId)` returns the record, or null when the session has no loop. The call does not touch the idle time (feature 229).

**Rationale**: `TotalCount` lets the frame gate count the transparent captures of one step (the difference between two reads). `LastAt` lets the endpoint tell if the newest capture was transparent (`LastAt` is later than the frame time). The record is immutable and the loop swaps it with `Volatile.Write`, the same pattern as `_currentFrame`.

**Alternatives considered**: An event for each transparent capture. Rejected: no reader needs each event, and an event needs subscriptions and disposal.

## R-004: Effect on the stale repeat rule and on liveness

**Decision**: A transparent capture calls `_gate.Completed(_deviceSerial)` (the device answered). It does not change `_lastCaptureFailed`. It calls `_tracker?.RecordCapture(_sessionId, changed: false)`. It does not increment `_frameCount`.

**Rationale**: Spec clarification 3 and FR-012: a transparent capture is a completed capture with no change. The stall check thus does not fire. A long transparent period gives the stale state after `StaleLimitMs` (default 5 min). The stale repeat rule of feature 197 compares a capture with the current frame. Because the transparent capture is not the current frame and `_lastCaptureFailed` does not change, the rule does not change (edge case 7).

## R-005: Frame gate of a run

**Decision**: Extend `FrameReadScope` (`src/GameBot.Domain/Sessions/FrameReadScope.cs`):
- New constructor parameter `Func<TransparentCaptureState?>? transparentState` and new property `TransparentWaitMs`.
- `MarkStepEnded()` also stores `TotalCount` of the transparent state as the base of the next step.
- New method `TakeStepTransparency()` returns `(int Count, long WaitMs)` for the step that ends: `Count` is `TotalCount` now minus the base; `WaitMs` is the sum that the wait added (see below). Then it resets the wait sum.
- New property `TransparentBlocked` is true when the last wait ended because of transparent captures.
- `StaleMessage()` returns `capture_transparent: the newest normal frame <id> is <n> ms old, and <count> transparent captures came after it (limit <limit> ms).` when `TransparentBlocked` is true. With no normal frame, the text is `capture_transparent: no normal frame, <count> transparent captures (limit <limit> ms).`

Extend `SequenceExecutionService.WaitForFreshFrameAsync`:
- When the frame is admissible (fresh and not before the not-before time), return true. No change (spec clarification 1).
- When the frame is null or not admissible, and the transparent state shows a transparent capture after the frame (or `CountSinceFrame > 0` with no frame), the wait continues up to `max(MaxAgeMs, TransparentWaitMs)` from the start. The time in this state adds to the wait sum of the scope.
- When the time ends and the newest capture is still transparent, set `TransparentBlocked` and return false.
- When the frame is null and there is no transparent capture, return true (no change).

**Rationale**: The existing gate is the single place where a step waits for a usable frame (features 197 and 223). The transparent wait extends this gate and keeps the same check pace (capture interval). The failure uses the existing `StaleFrame` failure kind of `ConditionEvaluationException` with a new message prefix, so the condition trace, the OCR path, and the step outcome do not need a new kind.

**Alternatives considered**: A new failure kind `CaptureTransparent`. Rejected for the condition path: the failure kind maps to existing outcomes in many places. The message prefix is enough for the operator and for the log (FR-006). The step record has its own fields (R-007).

## R-006: Wait steps (`WaitForImage`)

**Decision**: No change to the timeout of a wait step (spec clarification 2). A pass reads the frame of the loop, which is never transparent. A pass that gets no admissible frame is false, and the wait continues (feature 197). At the timeout, `SequenceRunner` sets `detail.StaleReason` to `capture_transparent` when the last pass had no usable frame and the scope shows transparent captures in the step (`FrameReadScope.Current` has `Count > 0` since the step start). Otherwise the existing `stale_frame` rule applies.

The outcome of the wait step stays `timeout_elapsed`; the message prefix `capture_transparent:` is only for condition leaves and image detections (spec FR-006). A condition step keeps the frame data (`captureId`, `frameAgeMs`) in its condition trace operand entry, as in feature 197. A wait step keeps it in the step record.

**Rationale**: The wait already polls each capture interval. A transparent period inside the timeout then only delays the detection. A wait "until absent" also cannot count a transparent capture as an absent capture, because the transparent capture never becomes the frame.

## R-007: Step record fields

**Decision**: Add `TransparentCaptureCount` (`int?`) and `TransparentWaitMs` (`long?`) to `StepResult` (`src/GameBot.Domain/Services/SequenceRunner.cs` or its model file). `SequenceExecutionResult.Record(StepResult)` calls `FrameReadScope.Current?.TakeStepTransparency()` before `MarkStepEnded()`, and sets the two fields only when `Count > 0`. `SequenceExecutionService.BuildStepDetailItemsAsync` writes `transparentCaptureCount`, `transparentWaitMs`, and `captureEvent = "capture_transparent"` into the step detail attributes. The execution log DTO (`ExecutionLogWaitForImageDetailAttributesDto` and the step DTO in `src/GameBot.Service/Models/ExecutionLogs.cs`) gets the same fields with `JsonIgnore(WhenWritingNull)`. `ExecutionLogsEndpoints` maps them.

**Rationale**: `Record` is the single place where each step entry is added, and it already marks the step end for the frame gate (feature 223). The condition trace entries (`AddConditionTrace`) also mark a step end; they take the data in the same way.

## R-008: Service log

**Decision**: Add two `LoggerMessage` methods to `BackgroundCaptureLog`: event 5009 (Warning) "Capture of session {SessionId} device {DeviceSerial} is fully transparent. The frame is discarded." for the first transparent capture of a period, and event 5010 (Information) "Transparent captures of session {SessionId} device {DeviceSerial} ended after {Count} captures in {DurationMs} ms." on the first normal capture after a period.

**Rationale**: FR-008. One message at the start and one at the end keeps the log small during a long period.

## R-009: Screenshot endpoint and direct capture

**Decision**:
- `GET /api/emulator/screenshot`, cached path: add the header `X-Capture-Transparent` (`true` when `TransparentCaptureState.LastAt` is later than the frame timestamp, else `false`). Add the header to `CaptureHeaders.ExposedHeaders`.
- Cached path with no frame but `CountSinceFrame > 0`: read the cached frame again at each capture interval up to `TransparentWaitMs`. If a frame comes, return it. If not, return 503 with `{ error: "capture_transparent", hint: "The emulator returns only fully transparent screenshots. Wait some seconds and retry, or restart the emulator." }`.
- Direct path (no loop) and `GET /api/sessions/{id}/snapshot`: a new helper `TransparentCaptureRetry.CaptureAsync` in `src/GameBot.Service/Services/Liveness/`. It calls the capture, decodes the PNG, and checks it with `TransparentFrameDetector`. A transparent capture waits one capture interval and captures again, up to `TransparentWaitMs`. Each attempt keeps its own `CaptureTimeoutMs` limit. If all captures stay transparent, the endpoint returns 503 `capture_transparent`. A normal direct capture has the header `X-Capture-Transparent: false`; a direct capture after one or more transparent attempts has `X-Capture-Transparent: false` too, because the returned frame is the newest capture.

**Rationale**: FR-009, FR-010, FR-011. The header gives the client the information without a change to the body (a PNG). The session snapshot endpoint is also a direct capture (FR-011).

**Alternatives considered**: Return the transparent frame with a flag only (the issue allows it). Rejected: a client that ignores the flag (for example the image cropper) can then save a transparent reference image.

## R-010: Configuration

**Decision**: Add `TransparentWaitMs` to `DeviceLivenessOptions` (section `Service:DeviceLiveness`), default 10000, minimum 0 (`MinTransparentWaitMs = 0`), maximum 60000 (clamped in `Normalized()`). Document it in `docs/architecture.md` with the other frame limits.

**Rationale**: Spec clarification 4. The maximum prevents a step that hangs for minutes.

## R-011: Readers not in scope of change

**Decision**: `AdbSessionDirectCapture` (the liveness probe and the session restart check) and the legacy `AdbScreenSource` do not change. The liveness probe only checks that the device answers; a transparent answer is an answer (R-004). `AdbScreenSource` stays registered for legacy use, and no current reader of a run uses it.

**Rationale**: Keep the change small. The spec requires the protection for frame readers of steps, triggers, and the screenshot endpoints.

## R-012: Tests

**Decision**:
- Unit: `TransparentFrameDetector` (all transparent, one opaque pixel, RGB with no alpha, 1 x 1, other sizes). Capture loop with a fake `IAdbScreenCaptureProvider` that returns normal, transparent, normal PNGs: the current frame, the transparent state, the tracker calls, the stale repeat rule, and the log events. `FrameReadScope` (base count, `TakeStepTransparency`, `StaleMessage` with the new prefix). `WaitForFreshFrameAsync` with a fake clock: wait through a transparent period, fail after `TransparentWaitMs`, no wait with no transparent capture. `DeviceLivenessOptions.Normalized` for the new value.
- Condition path: an `imageVisible` leaf with a transparent period gives the real score after the period, and gives the `capture_transparent:` failure after the limit, never a score of 0.
- Wait step: a wait with a transparent period detects the image in its timeout; a timeout in a transparent period gives `staleReason = capture_transparent`.
- Integration: screenshot endpoint headers and the 503 `capture_transparent`; session snapshot retry; execution log step attributes `transparentCaptureCount` and `transparentWaitMs`.
- The test PNGs are made in memory with `Bitmap` (`Format32bppArgb`, `Color.Transparent`), 540 x 960, to copy the evidence.
