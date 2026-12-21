# Implementation Plan: Make a long transparent capture a device fault that starts the queue recovery

**Branch**: `238-transparent-capture-device-fault` | **Date**: 2026-12-21 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/238-transparent-capture-device-fault/spec.md`

## Summary

A step that fails with `capture_transparent` (feature 232) does not change the device liveness. The tracker counts a transparent capture as a completed capture, so the device stays `live`. The queue gate, the liveness watch, the alert, and the device recovery (features 106 and 121) thus never act, and each next queue entry fails in the same way.

The fix adds a new liveness reason `capture_transparent`, as a hard reason:

1. When a condition screen check fails with `capture_transparent`, the frame gate of the run calls `IDeviceLivenessTracker.RecordTransparentFault(sessionId)`.
2. The tracker records the time of the fault and the normal periods of the capture loop after it (the first normal capture after the newest transparent capture, and the longest continuous normal period since the fault).
3. `DeviceLivenessEvaluator` gets a new rule 5 (after `capture_stalled`): a capture loop runs, a fault is recorded, `TransparentClearMs > 0`, and no continuous normal period since the fault was longer than `TransparentClearMs` → `not_live`, `capture_transparent`.
4. `DeviceLivenessReasons.Hard` gets `capture_transparent`. The queue gate, the watch, the alert, and the recovery already act on each hard reason, so they need no new logic.

## Technical Context

**Language/Version**: C# 13 / .NET 9 (`src/GameBot.Domain`, `src/GameBot.Emulator`, `src/GameBot.Service`)
**Primary Dependencies**: Current code only: `DeviceLivenessTracker`, `DeviceLivenessEvaluator`, `FrameReadScope`, `SequenceExecutionService`, `BackgroundScreenCaptureService`, Swashbuckle schema filter, source-generated logs, `TimeProvider`
**Storage**: None. The fault data are in memory, in the liveness record of the session.
**Testing**: xUnit + FluentAssertions (`tests/unit`, `tests/contract`), `FakeTimeProvider`, the current liveness fakes (`FakeSessionLivenessService`, `LivenessTestDoubles`), the queue liveness test rigs (`QueueLivenessGateTests`, `QueueLivenessWatchTests`)
**Target Platform**: Windows host of the bot (LDPlayer emulators)
**Project Type**: Web service (backend only, no web UI change; the UI shows the reason text as it is)
**Performance Goals**: The tracker calls are O(1) behind the current lock. The capture loop does one extra field update for each capture.
**Constraints**: No change to `TransparentFrameDetector`, to the `TransparentWaitMs` wait, to the `capture_transparent:` step message, or to the score of image checks (FR-011). `TransparentClearMs` 0 gives the behavior before this feature.
**Scale/Scope**: 4 to 10 queues for each host, one session for each queue.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature does not change the web UI. No phone support level applies.

| Gate | Status | Note |
|------|--------|------|
| I. Code quality | PASS | Small changes in current classes. Two new tracker members with default interface bodies, one new sample field set, one new evaluator rule, one new option. New members get XML docs. No new dependencies. |
| II. Testing | PASS | Tests that fail before the fix come first: evaluator rule, tracker normal-period data, frame gate callback, queue gate hold and watch recovery with the new reason. All use fakes and a fake clock, no real waits. |
| III. UX consistency | PASS | The reason text follows the current reasons (`snake_case`). The alert text "device not live (capture_transparent)" uses the current formatter. |
| IV. Performance | PASS | O(1) work for each capture and each check. |
| V. Living documentation | PASS | Update `docs/architecture.md` (rules list, configuration, queue gate list, transparent captures block) and its "Last reviewed" date, the OpenAPI descriptions, `specs/STATUS.md`, and `CHANGELOG.md`. The feature changes features 232 and 106, so their Status lines get "iterated by ... 238" in their spec.md and in `specs/STATUS.md`. |
| Shard balance | PASS | Task T026 measures the unit and contract shards with `scripts/ci/measure-shards.ps1` and splits a shard above the limit. |
| VI. STE | PASS | All new text in STE. |
| Version bump | PASS | Phase 2 raises `patch` in `installer/versioning/version.override.json` before the push. |

## Project Structure

### Documentation (this feature)

```text
specs/238-transparent-capture-device-fault/
├── plan.md              # This file
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/
│   └── transparent-device-fault.md   # Reason, rule, option, log, API contract
├── checklists/
│   └── requirements.md
└── tasks.md             # Phase 2 output (/speckit-tasks)
```

### Source Code (repository root)

```text
src/GameBot.Domain/Sessions/
├── DeviceLivenessStates.cs        # DeviceLivenessReasons: + CaptureTransparent; in All and Hard
├── DeviceLivenessOptions.cs       # + TransparentClearMs (default 60000, range 0..600000), Normalized()
├── DeviceLivenessSample.cs        # + TransparentFaultAt, NormalRunStartAt, LongestNormalRunMs (optional, default null/0)
├── DeviceLivenessEvaluator.cs     # + rule 5 CaptureTransparent; doc list renumbered
├── IDeviceLivenessTracker.cs      # + RecordTransparentCapture, RecordTransparentFault (default interface bodies)
├── DeviceLivenessTracker.cs       # record fields; normal-period bookkeeping; Sample() copies the fields
└── FrameReadScope.cs              # + optional ctor param onTransparentFault; EnsureFreshAsync calls it

src/GameBot.Emulator/Session/
└── BackgroundScreenCaptureService.cs   # DiscardTransparentCapture → _tracker?.RecordTransparentCapture

src/GameBot.Service/
├── Services/SequenceExecution/SequenceExecutionService.cs  # + optional IDeviceLivenessTracker ctor param; PushFrameReadScope passes the callback; log 1178
└── Swagger/DeviceLivenessSchemaFilter.cs                    # reason description; gatedFirings and queue descriptions name capture_transparent

tests/unit/
├── Sessions/DeviceLivenessEvaluatorTests.cs        # rule 5 cases
├── Sessions/DeviceLivenessTrackerTests.cs          # fault and normal-period bookkeeping
├── Sessions/DeviceLivenessOptionsTests.cs          # default and clamp of TransparentClearMs (current file)
├── Sessions/FrameReadScopeTests.cs                 # callback on a transparent failure only
├── Emulator/BackgroundScreenCaptureTransparentTests.cs  # loop calls RecordTransparentCapture
├── Sequences/ImageVisibleTransparentFrameTests.cs  # a failed leaf calls the fault callback
├── Sequences/SequenceExecutionTransparentFaultTests.cs  # NEW: BuildTransparentFaultCallback records the fault and logs 1178
├── Queues/QueueLivenessGateTests.cs                # firing held with device_not_live: capture_transparent
└── Queues/QueueLivenessWatchTests.cs               # fault entry, alert, recovery start for capture_transparent

tests/contract/
├── DeviceLivenessOpenApiTests.cs                   # enum has capture_transparent
└── Sessions/SessionHealthLivenessContractTests.cs  # health shows capture_transparent

docs/architecture.md, specs/STATUS.md, CHANGELOG.md
```

**Structure Decision**: Backend only. The change stays in the liveness data path (tracker, sample, evaluator, options), the frame gate of a run, and the capture loop. The queue code does not change.

## Design

### D1. New reason and option

- `DeviceLivenessReasons.CaptureTransparent = "capture_transparent"`. Add it to `All` after `CaptureStalled` (rule order: `TransportNotReady, InputTimeout, CaptureStalled, CaptureTransparent, NoChangeAfterInput`) and to `Hard`.
- `DeviceLivenessOptions.TransparentClearMs` (int, default 60000). Constants `MinTransparentClearMs = 0`, `MaxTransparentClearMs = 600000`. `Normalized()` clamps it. 0 turns the rule off. Section `Service:DeviceLiveness`, the same as the other options; no appsettings entry is necessary (the default applies).

### D2. Sample

Add three optional positional parameters at the end of `DeviceLivenessSample` (default values, so current `new DeviceLivenessSample(...)` calls compile):

- `DateTimeOffset? TransparentFaultAt = null`: the time of the newest step failure with `capture_transparent`.
- `DateTimeOffset? NormalRunStartAt = null`: the first normal capture after the newest transparent capture or after the fault. Null while the newest capture is transparent.
- `long LongestNormalRunMs = 0`: the longest closed continuous normal period since the fault.

### D3. Tracker

Record fields: `TransparentFaultAt`, `NormalRunStartAt`, `LongestNormalRunMs`.

- `RecordCapture(sessionId, changed)` (a normal capture): current code, plus `NormalRunStartAt ??= now`.
- `RecordTransparentCapture(sessionId)` (new): no record or stopped loop → nothing. Else `LastCaptureAt = now` (the same as `RecordCapture(changed: false)` today, so `capture_stalled` does not fire). Then, when `NormalRunStartAt` is set: `LongestNormalRunMs = max(LongestNormalRunMs, LastNormalCaptureAt - NormalRunStartAt)` and `NormalRunStartAt = null`. The record keeps `LastNormalCaptureAt` (the time of the newest normal capture) for this calculation; it is not in the sample.
- `RecordTransparentFault(sessionId)` (new): no record → nothing. Else `TransparentFaultAt = now`, `LongestNormalRunMs = 0`, `NormalRunStartAt = null` (FR-013).
- `LoopStarted` makes a new record, so a loop restart clears the fault (FR-007). `Remove` deletes it.
- `Sample` copies `TransparentFaultAt`, `NormalRunStartAt`, `LongestNormalRunMs`.
- Interface: both new members have default bodies (`RecordTransparentCapture` → `RecordCapture(sessionId, changed: false)`; `RecordTransparentFault` → nothing), so the test doubles compile with no change.

### D4. Evaluator rule

New rule 5, after `CaptureStalled` and before `NoChangeAfterInput`:

```csharp
private static bool CaptureTransparent(DeviceLivenessSample s, DeviceLivenessOptions o) {
  if (o.TransparentClearMs <= 0 || !s.CaptureLoopRunning || s.TransparentFaultAt is null) return false;
  var current = s.NormalRunStartAt is { } start && s.LastCaptureAt is { } last ? Math.Max(0L, (long)(last - start).TotalMilliseconds) : 0L;
  return Math.Max(s.LongestNormalRunMs, current) <= o.TransparentClearMs;
}
```

The current normal period counts from its first to its newest normal capture (`LastCaptureAt` is the newest normal capture while `NormalRunStartAt` is set). So an idle pause, or a time with no capture, does not count as a normal period (spec edge case). The rule needs no `now`. Update the XML doc list of the class (rules 5 to 8).

### D5. Frame gate callback

- `FrameReadScope` gets an optional constructor parameter `Action? onTransparentFault = null` (last parameter).
- `EnsureFreshAsync` becomes: with no wait delegate, `true`. Else await the delegate; when the result is false and `TransparentBlocked` is true, call `onTransparentFault` (a throw from the callback is caught and ignored, so the step failure stays `capture_transparent`). Return the result.
- This is the only place where a condition leaf fails with `capture_transparent`: the other failure paths of `SequenceStepConditionEvaluator` run after a successful wait, which resets `TransparentBlocked` to false (research R-002).
- A `WaitForImage` step does not call `EnsureFreshAsync`, so it never records a fault (spec clarification).

### D6. Wiring in `SequenceExecutionService`

- New optional constructor parameter `GameBot.Domain.Sessions.IDeviceLivenessTracker? livenessTracker = null` (last). DI resolves it (the tracker is a singleton in `GameBotServiceSetup`).
- New `internal Action? BuildTransparentFaultCallback(string sessionId)`: null when the tracker is null; else `() => { _livenessTracker.RecordTransparentFault(sessionId); if (_logger is not null) SequenceExecutionLog.TransparentFaultRecorded(_logger, sessionId); }`. It is internal so that a unit test can call the callback directly.
- `PushFrameReadScope` passes `onTransparentFault: BuildTransparentFaultCallback(resolved)`.
- New log event 1178 (Warning): `Session {SessionId}: a step failed with capture_transparent. The device is not live (capture_transparent) until the capture loop gives normal captures for longer than TransparentClearMs.`

### D7. Capture loop

`BackgroundScreenCaptureService.DiscardTransparentCapture` calls `_tracker?.RecordTransparentCapture(_sessionId)` in place of `_tracker?.RecordCapture(_sessionId, changed: false)`. Nothing else in the loop changes.

### D8. Queue

No code change. `DeviceLivenessReport.IsHardNotLive` reads `DeviceLivenessReasons.Hard`, so the gate holds (entry `device_not_live: capture_transparent`), and `QueueLivenessWatch` handles the episode, the fault entry after `QueueGracePeriodMs`, the alert after `AlertAfterMs`, the "live again" message, and the recovery after `afterMs`. Tests prove each step with the new reason.

### D9. OpenAPI and docs

- `DeviceLivenessSchemaFilter.ReasonDescription`: add `'capture_transparent': a step failed because the captures stayed fully transparent, and the capture loop did not give normal captures for longer than TransparentClearMs since then.` The enum comes from `DeviceLivenessReasons.All`.
- The `gatedFirings` description and `QueueDeviceLivenessDescription` list the hard reasons: add `capture_transparent`.
- `docs/architecture.md`: rules list (new rule 5, renumber), configuration (`TransparentClearMs`, feature 238), the queue gate list of hard reasons, the transparent captures block (a step failure records a fault), "Last reviewed" date.

## Complexity Tracking

No constitution violations.
