# Implementation Plan: A commandOutcome reference to a step that did not run reads as "not that state"

**Branch**: `222-fix-unreached-action-outcome` | **Date**: 2026-12-05 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/222-fix-unreached-action-outcome/spec.md`

## Summary

Issue #450 (B-049): a `commandOutcome` guard that names a step that did not run (for example, an Action after a Break in the same loop iteration) fails the guarded step with "commandOutcome reference '<id>' is unavailable". Feature 117 fixed this for Break steps only: at the start of a run, `BreakStepIndex.SeedNoBreakOutcomes` puts `no_break` into the outcome map for each Break.

The fix extends this seed. At the start of a run, the runner also puts the value `not_executed` into the outcome map for each other step id of the sequence, at each depth. `not_executed` is not an allowed `expectedState`, so `StepOutcomeStates.Matches` gives false for each state. A step that runs writes its own outcome over the default, as before. A `stepRef` that the sequence does not contain still has no entry, so it still fails with the "is unavailable" error. The step-through mode applies the same seed in `StepperState.Restart`. The OpenAPI description text, `docs/architecture.md`, `specs/STATUS.md`, and the feature 117 spec status change to match.

## Technical Context

**Language/Version**: C# (`LangVersion` preview, from `Directory.Build.props`) / .NET 9 (`GameBot.Domain`, `GameBot.Service`)  
**Primary Dependencies**: None new. Swashbuckle (OpenAPI text only).  
**Storage**: N/A (the outcome map is in memory for each run)  
**Testing**: xUnit + FluentAssertions (`tests/unit`, `tests/contract`)  
**Target Platform**: Windows service (GameBot.Service); tests also run on CI Linux/Windows runners  
**Project Type**: Web service with a domain library  
**Performance Goals**: The seed is one walk of the step tree at the start of each run: O(number of steps). This is the same cost as the feature 117 seed. No measurable change to run time (< 1 ms for a sequence with 1000 steps).  
**Constraints**: No change to save validation, `dryRun` validation, condition types, or allowed `expectedState` values. No change to the legacy flow-graph path. No web UI change.  
**Scale/Scope**: 2 domain files changed (`BreakStepIndex.cs` gets the new seed, `StepOutcomeStates.cs` gets the constant), 2 call sites (`SequenceRunner.cs`, `StepperState.cs`), 1 service file (`ConditionReferenceScopeSchemaFilter.cs`), tests, docs.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature does not change the web UI. The step-through values form already lists `not_executed` as a choice, so it shows the new default with no code change. Phone support level: not applicable.

| Gate | Status | Note |
|------|--------|------|
| I. Code quality | PASS | Small change in existing classes. XML docs on each new public member. Zero analyzer warnings (`TreatWarningsAsErrors`). Method names in CamelCase, no underscores. |
| II. Testing | PASS | Bug fix: the failing tests (issue reproduction, If branch, zero-iteration loop, step-through) come first. Unit tests cover the seed. Contract test covers the OpenAPI text. |
| III. UX consistency | PASS | The error message for an unknown `stepRef` does not change. The API description tells the new rule. |
| IV. Performance | PASS | One extra walk of the step tree for each run. See Performance Goals. |
| V. Living documentation | PASS | `docs/architecture.md` (feature 117 paragraph and "Last reviewed"), `specs/STATUS.md` (new row 222; row 117 becomes "Implemented (iterated by 222)"), spec 117 `Status` line, `CHANGELOG.md`. |
| VI. STE | PASS | All new text in STE. |
| Version bump | PASS (phase 2) | `installer/versioning/version.override.json` patch = master patch + 1 before the push. |
| Shard balance | PASS (phase 2) | New tests go into existing test classes of the unit project. If CI reports a shard above the limit, split it in the same change. |

## Project Structure

### Documentation (this feature)

```text
specs/222-fix-unreached-action-outcome/
├── plan.md              # This file
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/
│   └── command-outcome-step-not-run.md
├── checklists/
│   └── requirements.md
└── tasks.md             # Phase 2 output (/speckit-tasks)
```

### Source Code (repository root)

```text
src/GameBot.Domain/Services/
├── StepOutcomeStates.cs          # + const NotExecuted = "not_executed" (not in All)
├── BreakStepIndex.cs             # + SeedStepOutcomeDefaults(outcomes, steps): no_break for Breaks, then not_executed for each other step id
├── SequenceRunner.cs             # ExecuteAsync: call SeedStepOutcomeDefaults (replaces SeedNoBreakOutcomes call)
└── StepThrough/StepperState.cs   # Restart: call SeedStepOutcomeDefaults

src/GameBot.Service/Swagger/
└── ConditionReferenceScopeSchemaFilter.cs   # RuntimeUnavailableRule text: only an unknown stepRef fails; StepNotRunRule added

tests/unit/Sequences/
├── BreakStepIndexTests.cs                   # seed tests for the new method
├── SequenceRunnerUntakenBreakTests.cs       # ReferenceToAnActionInAnIfBranchThatDidNotRunStillFails -> now "not that state"
└── SequenceRunnerUnreachedStepTests.cs      # NEW: issue #450 reproduction and the three causes

tests/unit/StepThrough/
├── SequenceStepperSelectTests.cs            # middle start and Restart expectations
├── StepThroughValuesTests.cs                # not-set outcome now reads as not_executed
├── StepThroughHistoryTests.cs               # Restart expectation
├── SequenceStepperTests.cs                  # three parity tests (Break skipped, If not run, zero iterations)
└── StepperTestKit.cs                        # If or Break builder, only if missing

tests/contract/Sequences/
└── SequencePerStepConditionsOpenApiTests.cs # new rule text in the description

docs/architecture.md, specs/STATUS.md, specs/117-break-outcome-untaken-branch/spec.md, CHANGELOG.md
```

**Structure Decision**: The fix stays in the existing domain service files. The new seed method goes into `BreakStepIndex`, because that class already walks the step tree for the feature 117 seed. One walk collects the Break ids and the other ids. The class name stays, so no rename touches other files.

## Complexity Tracking

No violations.
