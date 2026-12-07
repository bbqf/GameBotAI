# Data Model: commandStepOutcome reads image_detected for a WaitForImage step that found its image

No stored data changes. The change is in one run-time map.

## Command step outcome (`PrimitiveTapStepOutcome`, not changed)

| Field | Meaning |
|-------|---------|
| `StepOrder` | The order of the step in its command. |
| `Depth` | 0 for a step of the command; 1 or more for a step of a nested command. |
| `StepType` | `waitForImage` for a wait; null for a primitive tap; `key`, `swipe`, and others. |
| `Status` | `executed`, `skipped_detection_failed`, `completed_timeout`, `completed_image_unavailable`, `failed`, `cancelled`, and others. |
| `Reason` | For a wait: `image_detected`, `timeout_elapsed`, `delay_elapsed`, `image_unavailable`. |

## Command step state map (`CommandDispatchOutcome.StepStates`, rule changed)

Key: step order (depth 0 only). Value: one of the four allowed states.

| Step outcome (depth 0) | State before | State after |
|------------------------|--------------|-------------|
| `waitForImage`, `executed`, `image_detected` | `executed` | `image_detected` |
| `waitForImage`, `executed`, `delay_elapsed` | `executed` | `executed` |
| `waitForImage`, `completed_timeout`, `timeout_elapsed` | `completed_timeout` | `completed_timeout` |
| `waitForImage`, `completed_image_unavailable` | none | none |
| tap (or other type), `executed` | `executed` | `executed` |
| tap, `skipped_detection_failed` | `skipped_detection_failed` | `skipped_detection_failed` |
| `executed` with reason `image_detected` and a step type other than `waitForImage` | `executed` | `executed` |
| any other status | none | none |

When two outcomes have the same order, the first one counts (unchanged).
