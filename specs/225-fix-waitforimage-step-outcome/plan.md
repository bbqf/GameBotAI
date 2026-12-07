# Implementation Plan: commandStepOutcome reads image_detected for a WaitForImage step that found its image

**Branch**: `225-fix-waitforimage-step-outcome` | **Date**: 2026-12-07 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/225-fix-waitforimage-step-outcome/spec.md`

## Summary

Issue #457 (B-051): a `commandStepOutcome` condition with `expectedState: image_detected` reads `false` for a `WaitForImage` command step that found its image. Research (R-001) confirmed the cause on master 92f8428:

- `CommandExecutor.ExecuteWaitForImageStepAsync` gives a found wait the outcome `Status: "executed"`, `Reason: "image_detected"`, `StepType: "waitForImage"`.
- `SequenceExecutionService.ReadStepStates` copies only `Status` into the state map. Thus order 1 has the state `executed`, and `image_detected` is never in the map.

Fix: in `ReadStepStates`, give the state `image_detected` to a depth 0 outcome with `StepType` `waitForImage`, `Status` `executed`, and `Reason` `image_detected`. All other outcomes keep the current rule (the status, when it is an allowed state). The command executor, the command status, the dispatch classification, and the execution log do not change.

Also: the API description of `expectedState` and `docs/architecture.md` list the states that each command step type can give (FR-007). The save and `dryRun` checks do not change (FR-008).

## Technical Context

**Language/Version**: C# (`LangVersion` preview, from `Directory.Build.props`) / .NET 9 (`GameBot.Domain`, `GameBot.Service`)  
**Primary Dependencies**: None new.  
**Storage**: None. The state map lives for one run only (`CommandStepStateScope`). Saved sequences do not change.  
**Testing**: xUnit + FluentAssertions. Unit tests in `tests/unit/Commands/CommandExecutorStepDepthTests.cs` (they call `SequenceExecutionService.ClassifyDispatch`); integration tests in `tests/integration/Sequences/` (they run `SequenceRunner` with a `commandDispatcher`); contract tests in `tests/contract/Sequences/` (OpenAPI text and save/`dryRun` checks).  
**Target Platform**: Windows service (GameBot.Service); tests also run on CI runners  
**Project Type**: Web service with a domain library  
**Performance Goals**: No change. One more string compare for each depth 0 step outcome of a command run.  
**Constraints**: No change to `PrimitiveTapStepOutcome` values, the command status, `ClassifyDispatchCore`, `requireDispatch`, the retry booking, the execution log, the web UI, or the allowed state names. Zero analyzer warnings (`TreatWarningsAsErrors`).  
**Scale/Scope**: Service: `SequenceExecutionService.cs` (`ReadStepStates` and one new small private helper). Service: `CommandStepOutcomeConditionSchemaFilter.cs` (text). Tests and docs.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature does not change the web UI. Phone support level: not applicable.

| Gate | Status | Note |
|------|--------|------|
| I. Code quality | PASS | One small change in one private method, plus one private helper. A comment names feature 225. |
| II. Testing | PASS | Bug fix: the failing tests come first. A unit test gives `ClassifyDispatch` the real outcome of a found wait (`executed` / `image_detected` / `waitForImage`). An integration test runs the `PNS.EnhanceChip` shape through `SequenceRunner`. The old unit test that used the status `image_detected` (a status that the executor never gives) is corrected. |
| III. UX consistency | PASS | The allowed names and the error text do not change. The API description gets the list of states for each step type. |
| IV. Performance | PASS | See Performance Goals. Not a hot path change. |
| V. Living documentation | PASS | `docs/architecture.md` (the `commandStepOutcome` paragraph and "Last reviewed"), `specs/STATUS.md` (new row 225; row 167 "Implemented (iterated by 225)"), spec 167 `Status` line, `CHANGELOG.md`. |
| VI. STE | PASS | All new text in STE. |
| Version bump | PASS (phase 2) | `installer/versioning/version.override.json` patch = master patch + 1 before the push. |
| Shard balance | PASS (phase 2) | New tests go into existing classes, or one new class in an existing folder. If CI reports a shard above the limit, split it in the same change. |

Post-design re-check: PASS. No violations.

## Project Structure

### Documentation (this feature)

```text
specs/225-fix-waitforimage-step-outcome/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   └── command-step-outcome-states.md
├── checklists/
│   └── requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/GameBot.Service/Services/SequenceExecution/
└── SequenceExecutionService.cs      # ReadStepStates: a found WaitForImage step gives image_detected

src/GameBot.Service/Swagger/
└── CommandStepOutcomeConditionSchemaFilter.cs   # expectedState text: the states of each step type

tests/unit/Commands/CommandExecutorStepDepthTests.cs                    # + real outcome of a found wait; fix the old status-only case
tests/integration/Sequences/CommandStepOutcomeWaitForImageIntegrationTests.cs  # NEW: PNS.EnhanceChip shape
tests/contract/Sequences/CommandStepOutcomeOpenApiTests.cs              # + expectedState text lists the states of each step type
tests/contract/Sequences/CommandStepOutcomeValidationContractTests.cs   # + (only if missing) dryRun accepts image_detected

docs/architecture.md, specs/STATUS.md, specs/167-command-step-outcome-condition/spec.md, CHANGELOG.md
```

**Structure Decision**: The fix stays in the one method that builds the state map. No new class in `src`.

## Implementation notes

- Add a private static helper, for example `StateOf(PrimitiveTapStepOutcome outcome)`, that returns:
  - `CommandStepOutcomeStates.ImageDetected` when `StepType` is `waitForImage`, `Status` is `executed`, and `Reason` is `image_detected` (all not case-sensitive);
  - else the lowercase `Status` when `CommandStepOutcomeStates.IsAllowed(Status)`;
  - else null.
- In `ReadStepStates`, keep the depth 0 filter. Use the helper, and skip the outcome when it returns null. Keep `TryAdd` (the first outcome for an order counts).
- Update the XML summary of `ReadStepStates` to name the rule of feature 225.
- Do not use the constant `"image_detected"` text twice: use `CommandStepOutcomeStates.ImageDetected` for the reason compare too.
- Schema filter: extend the `expectedState` description with the states of each step type (see `contracts/command-step-outcome-states.md`). Keep the enum.

## Complexity Tracking

No violations.
