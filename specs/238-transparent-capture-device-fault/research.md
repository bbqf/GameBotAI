# Research: Make a long transparent capture a device fault

## R-001. Where the fault comes into the liveness data

- **Decision**: The step failure records a fault in the liveness tracker of the session (`IDeviceLivenessTracker.RecordTransparentFault`). The evaluator reads it through the sample, as it reads all other liveness data.
- **Rationale**: The queue gate, the watch, the health endpoint, and the recovery runner all read one report from `DeviceLivenessEvaluator`. A new reason in this report reaches all of them with no queue change. The tracker is already per session, has a lock, and is cleared at a loop restart and at a session removal.
- **Alternatives considered**:
  - A queue event from the run result (the queue reads the step failure message and opens an episode). Rejected: a second path next to the liveness report; the gate and the watch would need new logic; the health endpoint would not show it.
  - A rule on the transparent period of the capture loop only (`TransparentCaptureState.FirstAt` older than `TransparentWaitMs`). Rejected: a normal capture resets the period, and the field data show short normal periods in the transparent period, so the device would be `live` again at each normal capture and the next entry would start and fail. Also the issue names the step failure as the trigger.

## R-002. The one place where a leaf fails with `capture_transparent`

- **Decision**: Call the fault callback in `FrameReadScope.EnsureFreshAsync`, when the wait returns false and `TransparentBlocked` is true.
- **Rationale**: `SequenceStepConditionEvaluator` builds the failure message with `FrameReadScope.StaleMessage()`. The message starts with `capture_transparent:` only when `TransparentBlocked` is true. `WaitForFreshFrameAsync` sets `TransparentBlocked = false` at its start and sets it to true only before it returns false. The image leaf and the OCR leaf throw at once when `EnsureFreshAsync` is false. Their other throw paths come after a wait that returned true, so `TransparentBlocked` is false there and the message is `stale_frame:`. Thus "`EnsureFreshAsync` is false and `TransparentBlocked` is true" is exactly "the leaf fails with `capture_transparent`".
- **Alternatives considered**: A side effect in `StaleMessage()` (rejected: a message method must not change state, and it can be called two times). A catch of `ConditionEvaluationException` in the runner with a text check (rejected: text parse, and more places).

## R-003. When the fault ends

- **Decision**: The fault ends when, since the fault, one continuous normal period (from its first to its newest normal capture, with no transparent capture in it) is longer than `TransparentClearMs` (default 60000). A loop restart or a session removal also ends it.
- **Rationale**: The field data show a failed run about each minute through a 10 to 17 minute period, so the normal periods in it are shorter than 1 minute. A period measured between captures does not grow during an idle pause or a capture failure, so the fault does not end only because time passed with no capture.
- **Alternatives considered**: End at the first normal capture (rejected: this is the defect). A fixed fault time (for example 5 minutes) (rejected: a period of 17 minutes would end the hold too early, and a short period would hold too long). Count `now - NormalRunStartAt` (rejected: an idle pause would end the fault with no proof that the device is normal).

## R-004. Hard reason and queue reaction

- **Decision**: `capture_transparent` is in `DeviceLivenessReasons.Hard`. No queue code change.
- **Rationale**: `QueueExecutionService` holds a firing when `report.IsHardNotLive`. `QueueLivenessWatch` opens an episode for each `not_live` reason and runs the grace period, the alert, and the recovery for it. The issue asks to use the `capture_stalled` handling as the model.

## R-005. Default interface members on `IDeviceLivenessTracker`

- **Decision**: The two new members have default bodies.
- **Rationale**: Test doubles (for example `FixedSampleTracker` in `tests/contract/Sessions/LivenessTestDoubles.cs`) compile with no change. The real tracker overrides both. `RecordTransparentCapture` defaults to `RecordCapture(sessionId, changed: false)`, the behavior before this feature.

## R-006. Rule order

- **Decision**: The new rule comes after `capture_stalled` and before `no_change_after_input`.
- **Rationale**: A stalled loop or a dead transport is the stronger fault and must keep its reason. The new rule is a hard reason, so it must come before the soft `no_change_after_input`, or that soft reason could hide it (the gate does not hold for a soft reason).

## R-007. Option range

- **Decision**: `TransparentClearMs` default 60000, range 0 to 600000, 0 turns the rule off.
- **Rationale**: 0 gives the operator a way back to the behavior before this feature with no release. 10 minutes is a safe upper limit: above it, a long hold of a queue is more likely an error of the setting than a need.
