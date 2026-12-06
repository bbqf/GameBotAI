# Implementation Plan: An imageVisible condition after a detecting WaitForImage reads a current frame, and the condition trace shows each operand result

**Branch**: `223-fix-stale-condition-frame` | **Date**: 2026-12-06 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/223-fix-stale-condition-frame/spec.md`

## Summary

Issue #453 (B-050): a guard `NOT imageVisible(X)` right after a `WaitForImage` step that detected X can read X as absent while the screen shows X. The run then fails at a `requireDispatch` step. The `conditionTrace` of the step has an empty `operandResults` list, so the log cannot show the frame or the score.

Research (R-001) found two gaps in the feature 197 frame gate: (1) the gate accepts each frame that is fresh by age (up to `max(FrameMaxAgeMs, 2 x interval)`, 5 s by default), also a frame from before the end of the previous step; (2) an `imageVisible` check whose pass got no frame (for example, no ambient device with two sessions) reads as "absent" with no error.

The fix:

1. **Not-before rule.** `FrameReadScope` gets `NotBefore` and `MarkStepEnded()`. `SequenceExecutionResult` calls `MarkStepEnded()` each time it adds a step record; the run service calls it once when it makes the scope. The wait delegate waits also while the frame capture time is before `NotBefore` (total wait not more than `MaxAgeMs`). After the read, a frame from before `NotBefore` fails the leaf with `stale_frame`. Only screen leaves of conditions use the rule; `WaitForImage` passes do not change.
2. **No frame is a failure.** In a run with a frame gate, an `imageVisible` check whose pass had no frame fails with `stale_frame`.
3. **Operand results.** A new ambient `ConditionOperandTraceScope` collects one entry for each evaluated leaf. `EvaluateStepGuardAsync` pushes it, builds a `ConditionEvaluationTrace`, and keeps it as the pending trace of the step. The step record gets `ConditionTrace`. The run service writes the detail attribute `conditionTrace`. `ExecutionLogService.TryGetConditionTrace` keeps `operandResults` and `operatorSteps` from a stored entry.
4. **OCR confidence.** `OcrTextReadResult` and `OcrTextEvaluationRecord` get `Confidence`. `OcrTextConditionReader` sets it from `OcrRegionReadResult.Confidence`.

## Technical Context

**Language/Version**: C# (`LangVersion` preview, from `Directory.Build.props`) / .NET 9 (`GameBot.Domain`, `GameBot.Service`, `GameBot.Emulator`)  
**Primary Dependencies**: None new.  
**Storage**: Execution log files (existing store). One new detail attribute `conditionTrace` for guarded steps; additive.  
**Testing**: xUnit + FluentAssertions (`tests/unit`, `tests/contract`, `tests/integration`), `FakeTimeProvider` for clock control (already used in `ImageVisibleStaleFrameTests`).  
**Target Platform**: Windows service (GameBot.Service); tests also run on CI runners  
**Project Type**: Web service with a domain library  
**Performance Goals**: A guard with a screen leaf waits at most `MaxAgeMs` (existing limit). Usually the wait is not more than one capture interval plus one capture duration, and zero when an inter-step delay is longer than one capture interval. A guard with no screen leaf does not wait. The operand trace adds one small dictionary for each leaf.  
**Constraints**: No change to template matching, thresholds, OCR engine, step messages, `WaitForImage` passes, or the flow-graph trace keys. No web UI change. Each new public member has XML docs. Zero analyzer warnings (`TreatWarningsAsErrors`).  
**Scale/Scope**: Domain: `FrameReadScope.cs`, `FrameReadInfo.cs`, `FrameFreshness.cs`, new `ConditionOperandTraceScope.cs`, `SequenceStepConditionEvaluator.cs`, `SequenceRunner.cs` (guard + result class), `OcrTextEvaluationScope.cs`. Service: `SequenceExecutionService.cs` (scope start mark, wait delegate, `conditionTrace` attribute), `OcrTextConditionReader.cs`, `ExecutionLogService.cs`. Tests and docs.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature does not change the web UI. The execution log view shows `conditionTrace` data as before. Phone support level: not applicable.

| Gate | Status | Note |
|------|--------|------|
| I. Code quality | PASS | Changes stay in existing classes plus one small scope class (same pattern as `ImageDetectionPassScope`). XML docs on each new public member. CamelCase method names. No new large method: the trace entry code goes into small helper methods of the evaluator, because analyzers fail on large methods (see evaluator class comment). |
| II. Testing | PASS | Bug fix: the failing tests come first (not-before wait, no-frame failure, non-empty trace). Unit tests for scope, evaluator, runner records, log parse, OCR reader. Contract test for the log API. |
| III. UX consistency | PASS | Step messages do not change. The `stale_frame` text keeps its form; one new variant names the cause. |
| IV. Performance | PASS | See Performance Goals. The wait is bounded by the existing limit. |
| V. Living documentation | PASS | `docs/architecture.md` (frame gate paragraph of feature 197; condition trace), `specs/STATUS.md` (new row 223; row 197 "Implemented (iterated by 223)"), spec 197 `Status` line, `CHANGELOG.md`. |
| VI. STE | PASS | All new text in STE. |
| Version bump | PASS (phase 2) | `installer/versioning/version.override.json` patch = master patch + 1 before the push. |
| Shard balance | PASS (phase 2) | New tests go into existing unit test classes or one new class in an existing folder. If CI reports a shard above the limit, split it in the same change. |

Post-design re-check: PASS. No violations.

## Project Structure

### Documentation (this feature)

```text
specs/223-fix-stale-condition-frame/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   └── condition-trace-operand-results.md
├── checklists/
│   └── requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/GameBot.Domain/Sessions/
├── FrameReadInfo.cs                 # + CapturedAt (optional)
├── FrameFreshness.cs                # Describe sets CapturedAt
└── FrameReadScope.cs                # + NotBefore, MarkStepEnded, IsBeforeNotBefore, StaleMessage variant

src/GameBot.Domain/Services/
├── ConditionOperandTraceScope.cs    # NEW: ambient collector of operand results
├── SequenceStepConditionEvaluator.cs# not-before check after read, no-frame failure, one trace entry per leaf
├── OcrTextEvaluationScope.cs        # + Confidence on OcrTextReadResult and OcrTextEvaluationRecord, log line
└── SequenceRunner.cs                # EvaluateStepGuardAsync pushes collector + pending trace;
                                     # SequenceExecutionResult: SetPendingConditionTrace, one add method that marks step end;
                                     # StepResult.ConditionTrace

src/GameBot.Service/Services/
├── SequenceExecution/SequenceExecutionService.cs  # MarkStepEnded at scope start; wait delegate obeys NotBefore; "conditionTrace" attribute
├── Ocr/OcrTextConditionReader.cs                  # pass Confidence
├── Conditions/ImageVisibleConditionAdapter.cs     # use SequenceStepConditionEvaluator.DefaultImageThreshold
└── ExecutionLog/ExecutionLogService.cs            # TryGetConditionTrace keeps operandResults/operatorSteps

tests/unit/Sessions/FrameReadScopeTests.cs                  # NotBefore, MarkStepEnded, message
tests/unit/Sequences/ImageVisibleStaleFrameTests.cs         # not-before wait and failure, no-frame failure
tests/unit/Sequences/GuardConditionTraceTests.cs            # NEW: operand results for leaf types, composites, any-of, failure
tests/unit/Sequences/WaitForFreshFrameNotBeforeTests.cs     # NEW: service wait delegate obeys NotBefore and the MaxAgeMs bound
tests/unit/Sequences/OcrTextConditionEvaluatorTests.cs      # confidence in record and log line
tests/unit/Services/Ocr/OcrTextConditionReaderTests.cs      # confidence passed through
tests/unit/ExecutionLogs/ExecutionLogServiceMapStepStatusTests.cs  # stored JSON trace keeps operandResults
tests/contract/ExecutionLogs/ConditionalExecutionLogsContractTests.cs # non-empty operandResults for a guarded step
tests/integration/Sequences/WaitForImageStaleFrameRunTests.cs # existing; must stay green (the issue reproduction is a unit test)

docs/architecture.md, specs/STATUS.md, specs/197-fix-stale-capture-frame/spec.md, CHANGELOG.md
```

**Structure Decision**: The fix stays in the existing frame gate and condition evaluator classes of features 197 and 088. The trace collector is a new small class because the evaluator is static and its overloads are public; an ambient collector adds data with no signature change.

## Complexity Tracking

No violations.
