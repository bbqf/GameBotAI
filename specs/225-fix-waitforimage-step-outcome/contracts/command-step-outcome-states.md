# Contract: the states that each command step type gives to `commandStepOutcome`

The allowed `expectedState` names do not change: `executed`, `skipped_detection_failed`, `completed_timeout`, `image_detected` (not case-sensitive). Save and `dryRun` refuse other values with the current message:

```text
Step '<label>' commandStepOutcome expectedState must be one of executed|skipped_detection_failed|completed_timeout|image_detected.
```

## States for each command step type

| Command step type | States that the step can give |
|-------------------|-------------------------------|
| `WaitForImage` with an image | `image_detected` (the image appeared), `completed_timeout` (the time limit ended) |
| `WaitForImage` with no image (a delay) | `executed` |
| Primitive tap with an image | `executed`, `skipped_detection_failed` |
| Other input steps (key, swipe, text input, and others) | `executed` |

Some steps end with a state that is not in this list. Examples are an image that does not load, a failure, and a cancel. These steps have no recorded state. Each `expectedState` then reads `false` before `negate`, and the run log shows `actual=none (no outcome recorded)`.

## API description (`expectedState` field of `CommandStepOutcomeConditionContract`)

The description MUST keep the list of the four names and their meaning, and MUST add the states of each step type, for example:

```text
A WaitForImage step with an image gives image_detected or completed_timeout. A WaitForImage step with no image (a delay) gives executed. A tap step with an image gives executed or skipped_detection_failed. Other input steps give executed.
```

## Condition trace and run log (not changed in form)

For a found wait, the operand of `commandStepOutcome` with `expectedState: image_detected` has `rawResult: true`, and the run log line shows `actual=image_detected`.
