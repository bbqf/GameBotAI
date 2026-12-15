# Research: When the frame is stale, get a new capture (B-053)

## R-001: Where the `stale_frame` failure of the issue comes from

**Finding**: `SequenceStepConditionEvaluator.CheckImageAsync` calls `FrameReadScope.EnsureFreshAsync` before the read. The scope delegate is `SequenceExecutionService.WaitForFreshFrameAsync`. It polls `BackgroundScreenCaptureService.GetCachedFrame` at each capture interval. It returns true for an admissible frame, and false when the frame is still stale (by age, or captured before `NotBefore`) after `scope.MaxAgeMs` (the effective frame age limit, default 5000 ms). The evaluator then throws `ConditionEvaluationException(StaleFrame)` at once.

In the evidence, the frame was approximately 1.2 s old at the start of the wait, and the wait ended after 5 s with `frameAgeMs` 6193, `score` null. Thus the platform did wait, but only passively, only for the age limit, and the trace did not show the wait.

The same path is in `EvaluateOcrTextAsync`. After the read, both leaves check the frame again (`IsFrameUnusable`, and the OCR check) and throw at once.

**Decision**: Change the wait, not the gate. `FrameReadScope.Admit`, `IsBeforeNotBefore`, and `FrameFreshness.Describe` do not change (FR-001).

## R-002: How to request a new capture

**Finding**: `SessionCaptureLoop.RunLoopAsync` waits `max(0, interval - capture time)` with `Task.Delay(delay, ct)` after each capture. `Touch()` wakes only a loop that is paused for idle time (feature 229). No method starts the next capture early. The per-device gate `DeviceCaptureGate` (feature 121) makes sure that one capture runs at a time.

**Decision**: Add a capture request signal to `SessionCaptureLoop`: a `SemaphoreSlim _captureNow` (0, 1). `RequestCapture()` calls `Touch()` (starts a paused loop and resets the idle time), then releases `_captureNow` when its count is 0. The interval delay becomes `await _captureNow.WaitAsync(delay, ct)`, so a request ends the delay at once. A request during a capture only sets the signal; the loop then skips the delay after that capture, and starts the next capture at once. The loop still calls `_gate.TryBegin` before each capture, so feature 121 stays true. `BackgroundScreenCaptureService.RequestCapture(sessionId)` returns true when the session has a loop.

**Alternatives considered**: A direct capture outside the loop (`AdbScreenCaptureProvider.CaptureScreenshotPngAsync`). Rejected: it can start a second screencap on the same device, it does not update the cached frame of the other readers, and it repeats the decode and the transparent check.

## R-003: The wait limit

**Decision**: New option `DeviceLivenessOptions.StaleFrameWaitMs`, default 10000, clamped to 0..60000 in `Normalized()`. `FrameReadScope` gets it in its constructor. The limit of a check is `max(MaxAgeMs, StaleFrameWaitMs)`. When the newest capture is transparent, the limit is `max(MaxAgeMs, StaleFrameWaitMs, TransparentWaitMs)`; when `TransparentWaitMs` is 0 the transparent case keeps its current behavior (fail at once with `capture_transparent`), because feature 232 defines 0 as "no transparent wait".

**Rationale**: The value 0 gives the limit of today (FR-005). 10 s covers the 6 s gap of the evidence with margin. The capture time limit (`CaptureTimeoutMs`, 10 s) is the worst case for one hung capture.

## R-004: One budget for each check, and a second read

**Finding**: After the wait, a frame can become unusable before the read (the read decodes a different frame than the wait saw, or the pass gets no frame). Today the check then throws at once.

**Decision**: `FrameReadScope.BeginCheck()` stores the start time of the check, sets the wait sum of the check to 0, and sets the limit of the check to `WaitLimitMs(false)`. Thus a check whose first poll was admissible, but whose read was then unusable, also has time for a second wait. Each wait sends one capture request at its first refused poll, so a second wait after an unusable read sends one more request. `WaitForFreshFrameAsync` uses the start time of the check (not its own start time) for the limit, and adds the time between its polls to the wait sum when it saw no admissible frame. `CheckImageAsync` and `EvaluateOcrTextAsync` run a loop: wait, read, and when the read is unusable and `scope.WaitTimeLeft()` is above 0, wait and read again. When no time is left, they throw `StaleFrame` as now. All waits of one check count against one limit (FR-007).

**Alternatives considered**: A retry of the full condition evaluation in `SequenceRunner`. Rejected: it is at the step level, it repeats leaves that do not read the screen, and the issue asks for the fix in the condition evaluation.

## R-005: No frame at all

**Finding**: Today `WaitForFreshFrameAsync` returns true at once when `GetCachedFrame` gives null and the newest capture is not transparent. The reader then gets no frame, and `IsFrameUnusable` (`FrameAvailable: false`) throws `StaleFrame` at once.

**Decision**: When the frame is null and the session has a capture loop (the request returned true), the wait continues as for a stale frame, in the same limit. When the session has no loop (the request returned false), the wait returns true at once as today, so a run with no loop does not get slower.

## R-006: Trace fields and message

**Decision**:
- `ConditionOperandEntries.AddImage` and `AddOcr` get `frameWaitMs` and `frameWaitLimitMs` (both `long?`). They write the two keys only when `frameWaitMs > 0`.
- `FrameReadScope.StaleMessage()` appends `; no new frame in <w> ms (limit <l> ms). Check the screen capture of the device, or increase Service:DeviceLiveness:StaleFrameWaitMs.` to the `stale_frame:` text when the wait sum of the check is above 0 (Constitution Principle III: a remediation hint). The `capture_transparent:` text does not change.
- `ImageVisibleLogLine` adds ` waitMs=<w>` after `ageMs` when the check waited.
- The execution log reads operand results as a dictionary (feature 223), so no DTO change is necessary. The Swagger description of the operand result gets the two new keys.

## R-007: Composite conditions and image lists

**Finding**: Each image check of a list (`imageIds`, feature 180) and each leaf of a composite calls `EnsureFreshAsync`. After a new frame came, the next check sees an admissible frame at the first poll and returns at once.

**Decision**: `BeginCheck()` at the start of each check. A check that did not wait has no wait fields. No change is necessary for composites.

The frame scope is ambient for the full run. Thus If and Break conditions, and the conditions of while loops and repeatUntil loops, also go through `CheckImageAsync` and `EvaluateOcrTextAsync`, and they get the same wait. This is correct: today they fail with the same `stale_frame` for the same cause.

## R-008: Cancellation

**Decision**: The wait uses `Task.Delay(..., scope.Clock, ct)` as today. A stop of the run cancels `ct`, and the `OperationCanceledException` goes up as today (no `stale_frame`). FR-010 needs no new code; a unit test proves it.

## R-009: Tests

**Decision**: Unit tests with a fake `TimeProvider` and a frame source delegate (the existing seams of `WaitForFreshFrameNotBeforeTests` and `WaitForFreshFrameTransparentTests`):
- A frame before `NotBefore`, a new frame after 7 s: the wait returns true, wait sum approximately 7000.
- No new frame: false after `max(MaxAgeMs, StaleFrameWaitMs)`; `StaleFrameWaitMs = 0` gives `MaxAgeMs`.
- The request delegate is called once at the first refused poll.
- Null frame with a loop: waits; with no loop: true at once.
- Evaluator tests with a fake scope: a second read after an unusable read; operand fields present after a wait, absent with no wait; message text.
- Capture loop test with a fake provider: after `RequestCapture`, the next capture starts within 100 ms with a 5000 ms interval (SC-005); no second capture during a capture in progress.
- Options test: default 10000, clamp to 0..60000.
- A failing test that reproduces the bug comes first: a frame before `NotBefore` and a new frame at 7 s fails today.
