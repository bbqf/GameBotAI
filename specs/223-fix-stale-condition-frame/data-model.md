# Data Model: feature 223

All data is in memory for each run, except the execution log detail attributes, which the existing log store keeps.

## FrameReadScope (changed, `GameBot.Domain.Sessions`)

| Member | Type | Rule |
|--------|------|------|
| `NotBefore` | `DateTimeOffset?` | The not-before time. Null until the first `MarkStepEnded`. A screen leaf accepts only a frame with `Timestamp >= NotBefore`. |
| `MarkStepEnded()` | method | Sets `NotBefore = Clock.GetUtcNow()`. |
| `IsBeforeNotBefore(FrameReadInfo)` | method | True when `NotBefore` is set and the frame capture time is earlier. |
| `StaleMessage()` | method (changed) | For a frame from before the not-before time: `stale_frame: the frame <id> is <n> ms old (captured before the end of the previous step).` For no frame: `stale_frame: the frame none is 0 ms old (limit <limit> ms).` (unchanged text for the age case). |

The wait delegate (`waitForFresh`) also waits while the frame capture time is before `NotBefore`. The total wait stays not more than `MaxAgeMs`.

## FrameReadInfo (changed)

`FrameReadInfo(string FrameId, long AgeMs, bool Stale, DateTimeOffset? CapturedAt = null)`. `FrameFreshness.Describe` sets `CapturedAt = frame.Timestamp`. The new parameter is optional, so existing callers do not change.

## ConditionOperandTraceScope (new, `GameBot.Domain.Services`)

Ambient (AsyncLocal) collector for one guard evaluation.

| Member | Type | Rule |
|--------|------|------|
| `Current` | static | The collector of the current flow, or null. |
| `Push()` | static, returns `IDisposable` | Makes a new collector current; dispose restores the earlier one. |
| `Add(Dictionary<string, object?>)` | method | Adds one operand result. Thread safe. |
| `Results` | `IReadOnlyList<Dictionary<string, object?>>` | A copy of the entries in add order. |

With no collector, the evaluator adds nothing (triggers, If, while-Loop, and Break conditions do not change).

## Operand result (dictionary entry in `ConditionEvaluationTrace.OperandResults`)

Common keys (each leaf):

| Key | Type | Value |
|-----|------|-------|
| `operandType` | string | The leaf type: `imageVisible`, `ocrText`, `commandOutcome`, `commandStepOutcome`, `matchedImage`, `parameter`, `lastRun`. |
| `targetRef` | string? | Image id, step ref, parameter name, or sequence. Null for `ocrText` (its pattern or expected text is in `expectedState`, its region in `region`). |
| `expectedState` | string? | Expected state or value (`visible` for `imageVisible`; the pattern or expected text for `ocrText`; the operator and value for `parameter`). |
| `threshold` | double? | `imageVisible` only: the threshold that the evaluation used (`minSimilarity`, or 0.85 by default). Null for other leaves. |
| `negate` | bool | The `negate` flag of the leaf. |
| `rawResult` | bool | The leaf result before `negate`. |
| `result` | bool | The leaf result after `negate`. |

`imageVisible` keys: `score` (double?, best score of the check), `captureId` (string?), `frameAgeMs` (long?).

`ocrText` keys: `region` (string, `x,y,w,h`), `parser` (string?), `readText` (string?), `captureId` (string?), `frameAgeMs` (long?), `ocrConfidence` (double?), `failureReason` (string?).

A leaf that throws (for example `stale_frame`) adds its entry first with `result: false`, `rawResult: false`, and `failureReason` set, when the frame data is known.

## SequenceExecutionResult and StepResult (changed)

- `StepResult.ConditionTrace` (`ConditionEvaluationTrace?`): the trace of the guard of the step. Omitted from the response when null.
- `SequenceExecutionResult.SetPendingConditionTrace(string stepKey, ConditionEvaluationTrace? trace)`: keeps the trace until the record of that step is added. `AddStep`, `AddLoopStep`, and `SetConditionForLatestLoopStep` take it when the key matches (`stepId` or `commandId`, as for the pending match).
- Each record add goes through one private method that calls `FrameReadScope.Current?.MarkStepEnded()`. This covers each method that adds a `StepResult` (Action, command, WaitForImage, Loop, If, Break, reschedule, goal) and `AddConditionTrace` (flow graph).
- A nested run pushes its own `FrameReadScope` (when it has a session). Its records move its own `NotBefore`. After the nested run, the outer scope is current again.

## OcrTextReadResult and OcrTextEvaluationRecord (changed)

Both get `double? Confidence = null` as the last optional parameter. `OcrTextEvaluationRecord.ToLogLine` adds ` confidence=<c>` (format `0.###`) when the value is set.

## Execution log detail attribute (changed)

The step detail of an Action, command, and Loop step gets the attribute `conditionTrace` when the step record has a trace. `ExecutionLogService.TryGetConditionTrace` reads `finalResult`, `selectedBranch`, `failureReason`, `operandResults`, and `operatorSteps` from a stored `JsonElement`. Each operand entry becomes a `Dictionary<string, object?>` with the JSON values.
