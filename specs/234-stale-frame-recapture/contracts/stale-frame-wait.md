# Contract: Stale-frame wait of a condition leaf (B-053)

## 1. Configuration

```json
"Service": {
  "DeviceLiveness": {
    "StaleFrameWaitMs": 10000
  }
}
```

- Range 0..60000. A value out of the range is clamped.
- The wait limit of one screen leaf check is `max(max(FrameMaxAgeMs, 2 x CaptureIntervalMs), StaleFrameWaitMs)`.
- When the newest capture is transparent (feature 232): `max(that limit, TransparentWaitMs)`, or 0 when `TransparentWaitMs` is 0.

## 2. Behavior of a screen leaf (`imageVisible`, `ocrText`) in a sequence run with a frame gate

This applies to each condition that the step condition evaluator evaluates in a run with a frame gate: step conditions, If and Break conditions, and the conditions of while loops and repeatUntil loops.

1. The check starts. The wait sum is 0, and the wait limit of the check is `max(effective frame age limit, StaleFrameWaitMs)`.
2. The gate reads the newest frame. When it is admissible (not older than the age limit, and captured at or after the end of the previous step), the leaf reads it. Go to 5.
3. When it is refused, or no frame exists and the session has a capture loop: the gate requests a new capture one time for this wait, and polls again at each capture interval. The time between polls adds to the wait sum. When the newest capture is transparent, the limit of the check changes to the transparent limit of section 1.
4. When the time since the start of the check reaches the wait limit and no admissible frame came, the leaf fails (section 4).
5. After the read, when the frame read is unusable (stale, before the end of the previous step, or no frame) and the time since the start of the check is less than the limit, go to 3 (a new wait, with one new capture request). When no time is left, the leaf fails (section 4).
6. The leaf gives its normal result on the admissible frame.

A stop of the run ends the wait at once with a cancel, not with `stale_frame`.

## 3. Operand result

When the wait sum of the check is above 0, the operand result has:

```json
{ "frameWaitMs": 3012, "frameWaitLimitMs": 10000 }
```

When the wait sum is 0, both keys are absent.

## 4. Failure text

For a frame from before the end of the previous step:

```
stale_frame: the frame <id> is <n> ms old (captured before the end of the previous step); no new frame in <w> ms (limit <l> ms). Check the screen capture of the device, or increase Service:DeviceLiveness:StaleFrameWaitMs.
```

For a frame that is too old:

```
stale_frame: the frame <id> is <n> ms old (limit <age limit> ms); no new frame in <w> ms (limit <l> ms). Check the screen capture of the device, or increase Service:DeviceLiveness:StaleFrameWaitMs.
```

For no frame: `<id>` is `none` and `<n>` is 0. When the wait sum is 0, the suffix (from `; no new frame` to the end) is absent and the text is the same as today. The `capture_transparent:` text of feature 232 does not change.

## 5. Step log line of an image check (`imageVisible` only)

```
imageVisible(<id>) capture=<frameId> ageMs=<n> waitMs=<w> score=<s>
```

`waitMs=<w>` is present only when the check waited. An `ocrText` leaf has no such log line; it shows the wait only in its operand result.

## 6. Capture loop

`BackgroundScreenCaptureService.RequestCapture(sessionId)`:
- returns false when the session has no capture loop;
- otherwise resets the idle time, starts a paused loop, ends the interval delay of the loop, and returns true;
- never starts a second capture on a device while one capture runs (feature 121).
