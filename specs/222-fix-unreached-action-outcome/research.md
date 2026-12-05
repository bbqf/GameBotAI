# Research: A commandOutcome reference to a step that did not run

## R-001: Where the error comes from

- **Finding**: `SequenceStepConditionEvaluator.EvaluateLeaf` (case `CommandOutcomeStepCondition`) throws `ConditionEvaluationException(CommandOutcomeUnavailable)` when `stepOutcomes` has no entry for `stepRef`. `SequenceRunner.EvaluateStepGuardAsync` changes this into "Step '<step>' commandOutcome reference '<ref>' is unavailable" and fails the step and the run.
- **Finding**: The outcome map is created in `SequenceRunner.ExecuteAsync` (`linearStepOutcomes`). Feature 117 seeds it with `BreakStepIndex.SeedNoBreakOutcomes`. A step writes its outcome when it runs. Nothing removes an entry during a run, so the last outcome stays across iterations.
- **Finding**: The step-through mode uses `StepperState.Outcomes`. `StepperState.Restart` clears it and calls `SeedNoBreakOutcomes`. `StepThroughService.StartAsync` calls `Restart` and then `Select` for a start path.

## R-002: How to make a step that did not run read as "not that state"

- **Decision**: Seed a default outcome `not_executed` for each step id that is not a Break, at the start of a run. Use `TryAdd` after the Break seed, so a Break keeps `no_break`.
- **Rationale**: This is the same design as feature 117, in the same class. The evaluator does not change. An unknown `stepRef` still has no entry, so FR-005 holds with no extra code. `not_executed` is already an outcome that the runner records (a command step that sent no input), and it is not in `StepOutcomeStates.All` or in the quiz or WaitForStill states. Thus `StepOutcomeStates.Matches` gives false for each allowed `expectedState`.
- **Alternatives considered**:
  - Give the evaluator a set of the known step ids, and return false for a known id with no entry. Rejected: this changes the signature of 4 `EvaluateAsync` overloads and each call site. The result is the same.
  - Return false for each missing entry, also for an unknown `stepRef`. Rejected: FR-005 needs the error for an unknown reference (a sequence from before the save validation, or an import).
  - A new value such as `not_run`. Rejected: `not_executed` already exists in the runner, in the run log map (`ExecutionLogService`), and in the step-through values form. A second word for the same thing breaks the STE rule "one term for one thing".

## R-003: Step-through mode

- **Decision**: `StepperState.Restart` calls the new seed. Thus a start at a middle step gives `not_executed` for the steps before the start. A guard on such a step reads "not that state" and the guarded step is skipped, not failed. The author can still set the outcome in the values form, as before.
- **Rationale**: FR-007 and the existing test name "AnOutcomeThatIsNotSetBehavesLikeARealRunWhenAConditionReadsIt": the step-through must give the same result as a real run. The values form already offers `not_executed` as a choice, so the UI needs no change.
- **Effect on tests**: 5 step-through tests assert the old "not set" behaviour. They change as follows:
  - `SequenceStepperSelectTests.StartingAtAMiddleStepLeavesTheOutcomesOfSkippedStepsUnset`: status `Failed` becomes `Skipped`. Rename to `StartingAtAMiddleStepGivesTheSkippedStepsTheNotExecutedDefault`.
  - `SequenceStepperSelectTests.RestartClearsHistoryFramesAndOutcomesButKeepsParameterValues`: `Outcomes` holds only the defaults (`loop` and `in` = `not_executed`).
  - `StepThroughValuesTests.AnOutcomeThatIsNotSetBehavesLikeARealRunWhenAConditionReadsIt`: history status `Failed` becomes `Skipped`; nothing is executed.
  - `StepThroughValuesTests.AStartAtAMiddleStepLeavesTheOutcomesOfSkippedStepsNotSet`: outcome `a` is `not_executed`. Rename to `AStartAtAMiddleStepGivesTheSkippedStepsTheNotExecutedDefault`.
  - `StepThroughHistoryTests.RestartClearsHistoryAndOutcomesAndKeepsValuesAndTheQueuePause`: outcome `a` is `not_executed` after the restart (the recorded outcome is gone).
- **Kept**: `StepThroughValuesTests.AnOutcomeWithNoValueMakesTheOutcomeNotSet` (a user can still remove an entry; then the reference fails, as the spec edge case says).

## R-004: Ids that two steps share

- **Decision**: Feature 117 gives no `no_break` default to an id that names a Break and also a step of another type. The new seed gives such an id the default `not_executed`.
- **Rationale**: The id names a step, so it is not an unknown reference. Before a step with that id runs, the honest answer is "not that state". After one of the steps runs, its outcome replaces the default, as before.

## R-005: Published text

- **Decision**: Change `ConditionReferenceScopeSchemaFilter.RuntimeUnavailableRule`. New text: a reference to a step that did not run evaluates as "not that state" (a step that is not a Break gets `not_executed`, which matches no `expectedState`); only a `stepRef` that names no step of the sequence fails the run with the "reference is not available" error. Add the text to `StepRefDescription` also. Keep `BreakNotRunRule`.
- **Test**: `SequencePerStepConditionsOpenApiTests` asserts that the descriptions contain "did not execute". Add an assertion for "not_executed".

## R-006: Out of scope

- The legacy flow-graph path (`ExecuteFlowGraphAsync`, `EvaluateFlowOperandAsync`) and `CommandOutcomeConditionAdapter` in the service use a different operand model. The issue does not name them. No change.
- Save validation (`SequenceStepValidationService`) and `CommandStepOutcomeRules.ValidateReferences`: no change.
