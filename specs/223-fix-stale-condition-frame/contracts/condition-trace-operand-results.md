# Contract: guard frame rule and operand results (feature 223)

## 1. Frame rule of a screen leaf (`imageVisible`, `ocrText`)

In a run with a frame gate (a run with a session, not a dry-run):

1. Before the read, the leaf waits until the frame in memory is fresh by age (feature 197) **and** its capture time is at or after the not-before time. The wait is not more than the effective limit `max(FrameMaxAgeMs, 2 x capture interval)`.
2. The not-before time is the time when the run recorded the previous step. For the first step, it is the run start.
3. When the wait ends with no such frame, the leaf fails with the kind `StaleFrame`. The guard then fails the step (as in feature 197). The message is one of:
   - `stale_frame: the frame <id> is <n> ms old (limit <limit> ms).` (age rule, unchanged)
   - `stale_frame: the frame <id> is <n> ms old (captured before the end of the previous step).` (new)
   - `stale_frame: the frame none is 0 ms old (limit <limit> ms).` (no frame; for an `imageVisible` check whose pass had no frame)
4. The leaf never evaluates a frame from before the not-before time, and an `imageVisible` check with no frame never reads as "absent".

In a run with no frame gate (dry-run, no session), nothing changes.

The rule does not apply to the detection passes of a `WaitForImage` step or to the detection retries of a dispatched command.

## 2. `conditionTrace` of a step guard in the execution log

`GET /api/execution-logs/{id}` (detail) and `GET /api/execution-logs/{id}/subtree` return, for each Action, command, or Loop step whose guard was evaluated:

```json
"conditionTrace": {
  "finalResult": false,
  "selectedBranch": "false",
  "failureReason": null,
  "operandResults": [
    {
      "operandType": "commandOutcome",
      "targetRef": "p1-field-rider",
      "expectedState": "skipped",
      "threshold": null,
      "negate": true,
      "rawResult": false,
      "result": true
    },
    {
      "operandType": "imageVisible",
      "targetRef": "pns-troop-input-ok",
      "expectedState": "visible",
      "threshold": 0.85,
      "negate": true,
      "rawResult": true,
      "result": false,
      "score": 0.998,
      "captureId": "5d1c...",
      "frameAgeMs": 240
    }
  ],
  "operatorSteps": []
}
```

`selectedBranch` is `"true"`, `"false"`, or `"error"`. For `"error"`, `failureReason` holds the failure message (for example the `stale_frame` text), and `operandResults` holds the entries made before the failure.

An `ocrText` entry:

```json
{
  "operandType": "ocrText",
  "targetRef": null,
  "expectedState": "(?s)(Gathering.*){1}",
  "threshold": null,
  "negate": false,
  "rawResult": false,
  "result": false,
  "region": "10,170,115,640",
  "parser": null,
  "readText": "",
  "captureId": "048f...",
  "frameAgeMs": 180,
  "ocrConfidence": 0.0,
  "failureReason": null
}
```

Rules:

- One entry for each leaf that the evaluation reached, in evaluation order. A leaf that a short-circuit did not reach has no entry.
- An `imageVisible` leaf with `imageIds` adds one entry for each image that it checked.
- Frame keys are null when the run has no frame gate.
- A stored log entry from before this feature has no `conditionTrace` attribute. The API then returns the trace built from `conditionResult`, with empty lists (unchanged).
- The step `message` does not change.

## 3. Step log line of an `ocrText` read

`ocrText: read='<text>' pattern='<p>' result=<bool>[ reason=<code>][ <note>][ capture=<id> ageMs=<n>][ confidence=<c>]`. The `confidence` part is new and shows only when the engine gave a value.
