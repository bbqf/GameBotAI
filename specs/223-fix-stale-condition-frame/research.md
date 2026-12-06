# Research: imageVisible after a detecting WaitForImage, and operand results in the guard trace (feature 223)

## R-001: Why can an imageVisible guard read "absent" after a WaitForImage step detected the image?

**Findings**:

- `WaitForImage` and the `imageVisible` leaf read the same frame in memory: `BackgroundScreenCaptureService.GetCachedFrame(sessionId)` through `SessionScopedScreenSource` or `BackgroundCaptureScreenSource`, then `FrameReadScope.Admit`.
- The feature 197 gate (`FrameReadScope.EnsureFreshAsync` -> `SequenceExecutionService.WaitForFreshFrameAsync`) accepts each frame whose age is not more than `max(FrameMaxAgeMs, 2 x capture interval)`. With the default `FrameMaxAgeMs` of 5000 ms, a frame up to 5 s old is "fresh". The gate does not compare the frame capture time with the end of the previous step.
- `BackgroundCaptureScreenSource.ResolveSessionId` returns null when no device context is ambient and more than one session runs. `ImageMatchEvaluator.ComputeSimilarity` then gets no bitmap and gives similarity 0. `SequenceStepConditionEvaluator.CheckImageAsync` throws only for a frame with `Stale: true`. A pass with no frame (`ImageDetectionPass.FrameAvailable == false` and no stale read) gives `false` with no error. A negated leaf then becomes `true`, and the guarded step runs.
- `SequenceExecutionService.WaitForFreshFrameAsync` returns true when no frame exists. Thus also the "no frame at all" case reaches the read and gives a silent `false`.
- The step log line of feature 197 (`imageVisible(<id>) capture=... ageMs=... score=...`) goes to `CommandStepStateScope`. A guard that is true has no log entry of its own, so the line is lost for the measured steps. The `conditionTrace` of the step is built from the `conditionResult` attribute only (`ExecutionLogService.BuildConditionTraceFromAttributes`), so `operandResults` is always empty.

**Decision**: The fix closes the two gaps that let a leaf evaluate a frame that does not show the current screen:

1. A **not-before time** in `FrameReadScope`. The run sets it at the start and at the end of each step. A screen leaf waits until the frame capture time is at or after the not-before time, for not more than `MaxAgeMs`. After the read, a frame from before the not-before time fails the leaf with `stale_frame`.
2. **No frame is a failure** in a run with a frame gate. When the pass of an `imageVisible` check has no frame (`FrameAvailable == false`) and a `FrameReadScope` is current, the leaf fails with `stale_frame` (`the frame none ...`). It does not read as absent.

**Rationale**: Both gaps can give the measured result (a negated leaf true while the screen shows the image). The data of the issue cannot tell which gap fired, because the trace was empty. Thus the fix closes both gaps and adds the trace (R-003), so a new case shows the frame and the score.

**Alternatives considered**:

- Make the age limit smaller. Rejected: the limit also protects slow devices (feature 197), and an age rule still does not order frames against step ends.
- Re-use the frame of the `WaitForImage` detection for the next guard. Rejected: the screen can change after the detection, and the issue asks for a frame "not older than the end of the previous step".
- Force one new capture for each guard. Rejected: the capture loop owns the device (feature 121, one capture for each device at a time). A wait for the next loop frame gives the same result with no new capture path.

## R-002: Where does the runner set the not-before time?

**Decision**: `SequenceExecutionResult` adds each step record through one private method. That method calls `FrameReadScope.Current?.MarkStepEnded()`. `MarkStepEnded` sets `NotBefore` to the current time of the scope clock. `SequenceExecutionService.PushFrameReadScope` calls `MarkStepEnded()` once when it makes the scope, so the first step uses the run start.

**Rationale**: Each step type (Action, command, WaitForImage, Loop, If, Break, flow-graph condition, reschedule-self) ends with a record in `SequenceExecutionResult`. One call place covers each type, also future types. The scope is ambient, so no new parameter goes through the large runner methods.

**Alternatives considered**: Set the not-before time at the start of each guard evaluation. Rejected: this adds a wait of up to one capture interval to each guard, also when the previous step ended long before (for example after an inter-step delay). Set it in each step handler. Rejected: many call sites; easy to miss one.

**Note**: The capture loop stamps a frame when the `screencap` call completes. The screen content can be up to one capture duration older than the stamp. This feature does not change the stamp; the rule uses the stamp as the capture time (spec Assumptions).

## R-003: How does the guard trace get its operand results?

**Decision**: A new ambient collector `ConditionOperandTraceScope` (same AsyncLocal pattern as `ImageDetectionPassScope` and `OcrTextEvaluationScope`). `SequenceRunner.EvaluateStepGuardAsync` pushes one collector for each guard evaluation. `SequenceStepConditionEvaluator` adds one entry for each evaluated leaf (for an `imageVisible` leaf with a list: one entry for each checked image). After the evaluation, the runner builds a `ConditionEvaluationTrace` (final result, selected branch, failure reason, operand results, operator steps empty) and keeps it as the pending trace of the step key in `SequenceExecutionResult` (same pattern as `SetPendingMatch`). `AddStep`, `AddLoopStep`, and `SetConditionForLatestLoopStep` put the pending trace on the step record when the key matches.

`SequenceExecutionService` writes the trace to the step detail attribute `conditionTrace`. `ExecutionLogService.TryGetConditionTrace` reads `operandResults` and `operatorSteps` from a stored `JsonElement` (today it drops them).

**Rationale**: The evaluator is static and returns only `ConditionEvaluation`. An ambient collector adds the data with no change to the public overloads and no change to the result of the evaluation. The flow-graph path keeps its own trace code.

**Alternatives considered**: Add a trace list to `ConditionEvaluation`. Rejected: the leaf code and the composite code then need to merge lists in each return path, and each caller of the four overloads sees a new shape. Put the data in the step message. Rejected by clarification Q4.

**Scope**: Operand results are recorded for the guard of a step (the step `condition` of an Action, command, or Loop step, through `EvaluateStepGuardAsync`, also in the step-through mode). The conditions of If, while-Loop, and Break steps (`EvaluateResolvedConditionAsync`) get the not-before rule (shared leaf code) but no new trace field. Their records have no `conditionTrace` today, and the issue names step guards only.

## R-004: OCR confidence

**Findings**: `ITextOcr.Recognize` returns `OcrResult(Text, Confidence)`. `OcrRegionReader.Read` returns `OcrRegionReadResult(CropFailed, Text, Confidence)`. `OcrTextConditionReader.ReadFrame` drops the confidence. `POST /api/ocr/read` returns the same value as `confidence`.

**Decision**: Add `double? Confidence = null` to `OcrTextReadResult` and to `OcrTextEvaluationRecord`. `OcrTextConditionReader` sets it from the read. The operand result shows it as `ocrConfidence`, with the same value and scale as `POST /api/ocr/read`. A failed read has `ocrConfidence: null`.

**Rationale**: No engine change; the value already exists. The same scale as the OCR read endpoint lets an operator compare a condition read with a manual read.

## R-005: Compatibility of the stored log

**Decision**: The new attribute `conditionTrace` is additive. An old entry has no such attribute, so `BuildConditionTraceFromAttributes` gives the trace with empty lists, as today. The new operand keys are additive; the existing keys of the flow-graph trace do not change.
