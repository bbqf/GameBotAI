---

description: "Task list for 222-fix-unreached-action-outcome (issue #450)"
---

# Tasks: A commandOutcome reference to a step that did not run reads as "not that state"

**Input**: Design documents from `specs/222-fix-unreached-action-outcome/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/command-outcome-step-not-run.md, quickstart.md

**Tests**: This is a bug fix. Constitution Principle II requires a failing test that reproduces the issue before the fix. Thus each story has test tasks first.

**Organization**: Tasks are grouped by user story.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: The user story of the task (US1, US2, US3)

## Path Conventions

- Domain: `src/GameBot.Domain/Services/`
- Service: `src/GameBot.Service/`
- Tests: `tests/unit/`, `tests/contract/`

---

## Phase 1: Setup

- [ ] T001 Build the solution and run the unit tests `SequenceRunnerUntakenBreakTests`, `BreakStepIndexTests`, and the `StepThrough` unit tests on the branch before any change, to get a green baseline: `dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~SequenceRunnerUntakenBreakTests|FullyQualifiedName~BreakStepIndexTests|FullyQualifiedName~StepThrough"`

---

## Phase 2: Foundational (blocks all stories)

- [ ] T002 Add the constant `public const string NotExecuted = "not_executed";` with an XML doc comment ("The step did not run in this run. This is not an allowed expectedState, so it matches no condition.") to `src/GameBot.Domain/Services/StepOutcomeStates.cs`. Do NOT add it to `All`. Do not change `IsAllowed`, `IsExpectedStateAllowed`, or `Matches`.

**Checkpoint**: The constant exists. The run behaviour does not change yet.

---

## Phase 3: User Story 1 - An Action that a loop iteration did not reach (Priority: P1) MVP

**Goal**: A reference to an Action that a Break skipped in a loop iteration reads as "not that state", with no error.

**Independent Test**: `dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~SequenceRunnerUnreachedStepTests"`

Order (Constitution Principle II): write the reproduction tests (T003), run them and see them fail with "is unavailable", then write the seed tests (T004), then change the product code (T005, T006), then run all of them again (T007).

- [ ] T003 [US1] Create `tests/unit/Sequences/SequenceRunnerUnreachedStepTests.cs` (namespace `GameBot.UnitTests.Sequences`, summary: feature 222, issue #450). Copy the `StubRepo`, the builders (`Outcome`, `Tap`, `Brk`, `If`, `CountLoop`, `Ordered`), `RunAsync`, `ShouldHaveNoUnavailableMessage`, and `Step` from `tests/unit/Sequences/SequenceRunnerUntakenBreakTests.cs`. Use the same `#pragma warning disable CA2007, CA1861, CA1859`. Wrap each loop body or branch body with more than one step in `Ordered(...)`, so the `Order` values are explicit. Add these tests for US1:
  - `ActionThatABreakSkippedReadsNotSuccess`: `CountLoop("loop1", 2, Ordered(Brk("brk"), Tap("ret-ok")))`, then `Tap("after", Outcome("ret-ok", "success"))`. Expect run `Succeeded`, `after` status `Skipped` with `ConditionResult` `"false"`, no "is unavailable" message, and no step result for `ret-ok` (FR-009: the step that did not run gets no log entry; the guard of `after` is a normal false guard).
  - `NegatedGuardOnAnActionThatABreakSkippedRunsTheStep`: same, with `negate: true`. Expect `after` status `Succeeded`.
  - `ActionThatABreakSkippedMatchesNoExpectedState`: a `[Theory]` over `success`, `failed`, `skipped`, `break`, `no_break`, `restarted`, `still`, `timeout_elapsed`, and the quiz states `pick_2` and `stored`. Expect `after` status `Skipped` for each. Check the exact quiz state texts in `src/GameBot.Domain/Quiz/QuizOutcomes.cs` and the WaitForStill texts in `src/GameBot.Domain/WaitForStill/` before you write the theory.
  - `Issue450ReproductionRunsTheSafetyStep`: `Tap("probe")`; `CountLoop("lvl-1", 7, Ordered(Brk("brk-empty-1"), Brk("brk-alert-1"), Tap("ret-ok-1")))`; `CountLoop("lvl-2", 1, Ordered(Tap("ret-ok-2", Outcome("probe", "failed")), Brk("brk-alert-2")))`; `Tap("al-open-info", new AllStepCondition { Children = [ new AnyStepCondition { Children = [Outcome("brk-alert-1", "break"), Outcome("brk-alert-2", "break")] }, new AnyStepCondition { Negate = true, Children = [Outcome("ret-ok-1", "success"), Outcome("ret-ok-2", "success")] }, new ImageVisibleStepCondition { ImageId = "pns-gather-troop-icon", MinSimilarity = 0.85 } ] }, requireDispatch: true)`. Expect run `Succeeded`, no "is unavailable" message, `ret-ok-2` status `Skipped`, `al-open-info` status `Succeeded` with `ConditionResult` `"true"`. Check the property names of `AnyStepCondition`, `AllStepCondition`, and `ImageVisibleStepCondition` in `src/GameBot.Domain/Commands/` before you write the test.
  - `ActionThatRanInIterationOneKeepsItsOutcomeWhenALaterIterationDoesNotReachIt`: `CountLoop("loop1", 3, Ordered(If("if1", new ImageVisibleStepCondition { ImageId = "img" }, Brk("brk")), Tap("ret-ok")))` with `imageAnswer: call => call > 1` (iteration 1 reaches `ret-ok`; iteration 2 breaks first), then `Tap("after", Outcome("ret-ok", "success"))`. Expect `after` status `Succeeded`.
  Run these tests before T005. Expect the tests that read a step that did not run to fail with the message "commandOutcome reference '<id>' is unavailable". Record this first failure.
- [ ] T004 [US1] Add the tests for the new seed to `tests/unit/Sequences/BreakStepIndexTests.cs`: (a) `SeedStepOutcomeDefaults` gives `no_break` to each Break and `not_executed` to each other step id at each depth (root, Loop body, If body, If else body); (b) a value that is already in the map does not change; (c) a step with an empty step id gets no entry; (d) an id that names a Break and an Action gets `not_executed`. Update the class summary to name feature 222 also. These tests do not compile until T005 adds the method. That is the expected first failure.
- [ ] T005 [US1] Add `public static void SeedStepOutcomeDefaults(IDictionary<string, string> outcomes, IReadOnlyList<SequenceStep> steps)` to `src/GameBot.Domain/Services/BreakStepIndex.cs`. It calls `SeedNoBreakOutcomes(outcomes, steps)` first, then walks the same tree (root, `Body`, `ElseBody`, recursive) and does `outcomes.TryAdd(stepId, StepOutcomeStates.NotExecuted)` for each step with a non-empty step id. Write an XML doc comment in STE (feature 222, issue #450). Update the class summary: a step that did not run reads as `not_executed`, a Break as `no_break`. Make the T004 tests pass.
- [ ] T006 [US1] In `src/GameBot.Domain/Services/SequenceRunner.cs` `ExecuteAsync`, replace the call `BreakStepIndex.SeedNoBreakOutcomes(linearStepOutcomes, sequence.Steps);` with `BreakStepIndex.SeedStepOutcomeDefaults(linearStepOutcomes, sequence.Steps);`. Change the comment above it: "Features 117 and 222: a step that does not run reads as no_break (a Break) or not_executed (each other step). A step that runs writes its own outcome over this default."
- [ ] T007 [US1] Run the tests of T003 and T004 with T002, T005, and T006 in place. All pass. If a test fails, fix the product code, not the expected result (unless the test has a wrong builder).

**Checkpoint**: The issue #450 case works in a real run.

---

## Phase 4: User Story 2 - A step in an If branch that did not run (Priority: P1)

**Goal**: A reference to a step in an If branch that did not run, or in a Loop with zero iterations, reads as "not that state".

**Independent Test**: `dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~SequenceRunnerUnreachedStepTests|FullyQualifiedName~SequenceRunnerUntakenBreakTests"`

- [ ] T008 [US2] Add to `tests/unit/Sequences/SequenceRunnerUnreachedStepTests.cs`:
  - `ActionInAnIfBranchThatDidNotRunReadsNotSuccess`: `Tap("probe")`, `If("if1", Outcome("probe", "failed"), Tap("then-tap"))`, `Tap("after", Outcome("then-tap", "success"))`. Expect `after` `Skipped`, no "is unavailable" message.
  - `NegatedGuardOnAnActionInAnIfBranchThatDidNotRunRunsTheStep`: same with `negate: true`. Expect `after` `Succeeded`.
  - `ActionInALoopWithZeroIterationsReadsNotSuccess`: `CountLoop("loop1", 0, Tap("in"))`, `Tap("after", Outcome("in", "success", negate: true))`. Expect `after` `Succeeded`.
  - `LoopAndIfStepsThatDidNotRunReadNotSuccess`: `Tap("probe")`, `If("outer", Outcome("probe", "failed"), Ordered(If("inner-if", Outcome("probe", "success"), Tap("x")), CountLoop("inner-loop", 1, Tap("y"))))`, `Tap("after-if", Outcome("inner-if", "success"))`, `Tap("after-loop", Outcome("inner-loop", "success"))` (wrap the root in `Ordered`). Expect `after-if` and `after-loop` `Skipped`, run `Succeeded`, no "is unavailable" message.
- [ ] T009 [US2] In `tests/unit/Sequences/SequenceRunnerUntakenBreakTests.cs`, change `ReferenceToAnActionInAnIfBranchThatDidNotRunStillFails` to `ReferenceToAnActionInAnIfBranchThatDidNotRunReadsNotSuccess`: expect run `Succeeded`, `after` status `Skipped`, no "is unavailable" message. Change the class summary: "A reference to a step that is not a Break and that did not run reads as not_executed (feature 222). A reference to an unknown step still fails."

---

## Phase 5: User Story 3 - The existing rules stay (Priority: P2)

**Goal**: The Break rule, the unknown-reference error, save, `dryRun`, and step-through parity.

**Independent Test**: `dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~StepThrough|FullyQualifiedName~SequenceRunnerUntakenBreakTests|FullyQualifiedName~Validation"`

- [ ] T010 [US3] Confirm that `UnknownReferenceStillFails` and all Break tests in `tests/unit/Sequences/SequenceRunnerUntakenBreakTests.cs` pass with no change to their expected results.
- [ ] T011 [US3] In `src/GameBot.Domain/Services/StepThrough/StepperState.cs` `Restart`, replace `BreakStepIndex.SeedNoBreakOutcomes(Outcomes, sequence.Steps);` with `BreakStepIndex.SeedStepOutcomeDefaults(Outcomes, sequence.Steps);`. Change the XML summary: "A step that does not run reads as no_break (a Break) or not_executed (each other step), as in a real run (features 117 and 222)."
- [ ] T012 [P] [US3] Update `tests/unit/StepThrough/SequenceStepperSelectTests.cs`: rename `StartingAtAMiddleStepLeavesTheOutcomesOfSkippedStepsUnset` to `StartingAtAMiddleStepGivesTheSkippedStepsTheNotExecutedDefault` and expect status `Skipped`; in `RestartClearsHistoryFramesAndOutcomesButKeepsParameterValues`, expect `Outcomes` to hold only `loop` and `in` with value `not_executed` (no recorded outcome stays). The `Start` helper in `tests/unit/StepThrough/StepperTestKit.cs` calls `StepperState.Restart`, so it gets the new defaults.
- [ ] T013 [P] [US3] Update `tests/unit/StepThrough/StepThroughValuesTests.cs`: in `AnOutcomeThatIsNotSetBehavesLikeARealRunWhenAConditionReadsIt`, expect history status `Skipped` and nothing executed; rename `AStartAtAMiddleStepLeavesTheOutcomesOfSkippedStepsNotSet` to `AStartAtAMiddleStepGivesTheSkippedStepsTheNotExecutedDefault` and expect `Outcomes["a"]` to be `not_executed`. Keep `AnOutcomeWithNoValueMakesTheOutcomeNotSet` as it is.
- [ ] T014 [P] [US3] Update `tests/unit/StepThrough/StepThroughHistoryTests.cs` `RestartClearsHistoryAndOutcomesAndKeepsValuesAndTheQueuePause`: after the restart, expect `Outcomes["a"]` to be `not_executed` (the recorded outcome is gone).
- [ ] T015 [US3] Search the unit, integration, and contract tests for other assertions on an empty or "not set" step-through outcome map, or on the "is unavailable" message for a step that exists (`Grep` for `Outcomes.Should().BeEmpty`, `NotContainKey`, `is unavailable`, `CommandOutcomeUnavailable`). Update each one that the new default changes, with the reason in the test name or comment. `tests/integration/StepThrough/StepperParityTests.cs` must still pass.
- [ ] T016 [US3] Add three step-through tests to `tests/unit/StepThrough/SequenceStepperTests.cs` (SC-002, FR-007). Use the builders of `tests/unit/StepThrough/StepperTestKit.cs`. In each test, a later Command has the guard `commandOutcome(<id>, success, negate: true)`. Run all steps. Expect the guarded step `Succeeded`, the same as the real run:
  - `StepperReadsACommandThatABreakSkippedAsNotExecuted`: a count Loop whose body has a Break and then a Command `ret-ok`.
  - `StepperReadsACommandInAnIfBranchThatDidNotRunAsNotExecuted`: an If with a false condition and a Command `then-cmd` in its body.
  - `StepperReadsACommandInALoopWithZeroIterationsAsNotExecuted`: a count Loop with count 0 and a Command `in` in its body.
  If the kit has no If or Break builder, add one to `StepperTestKit.cs`.

---

## Phase 6: Polish and cross-cutting

- [ ] T017 [P] Change `src/GameBot.Service/Swagger/ConditionReferenceScopeSchemaFilter.cs`: replace the text of `RuntimeUnavailableRule` with STE text: "A stepRef can name a step that did not execute in a run: a Break ended the loop iteration first, its If branch did not run, or its loop body ran zero iterations. A step that is not a Break then reads as not_executed, which matches no expectedState. Thus the leaf is false, and true with negate. Only a stepRef that names no step of the sequence fails the run with a 'reference is not available' error." Add `RuntimeUnavailableRule` to `StepRefDescription` also. Keep `BreakNotRunRule`.
- [ ] T018 [P] Add assertions to `tests/contract/Sequences/SequencePerStepConditionsOpenApiTests.cs` (near line 175): the `stepRef` description and the condition description contain `not_executed`, and the condition description does not contain "The service does not change this error into a skip".
- [ ] T019 [P] Update `docs/architecture.md`: in the paragraph "Run rule for a step that did not execute (feature 117 ...)", add the feature 222 rule (`BreakStepIndex.SeedStepOutcomeDefaults`; each other step id gets `not_executed`; an unknown `stepRef` still fails; an id shared by a Break and another step gets `not_executed`; the step-through `Restart` uses the same seed). Remove the sentence that says a reference to a step that is not a Break and that did not run still fails. Refresh the "Last reviewed" date on line 13 to 2026-12-05.
- [ ] T020 [P] Update `specs/STATUS.md`: change row 117 to `Implemented (iterated by 222)` and add the row `| 222 | A commandOutcome reference to a step that did not run reads as not_executed | Implemented |`. Change the `**Status**:` line of `specs/117-break-outcome-untaken-branch/spec.md` to `Implemented (iterated by 222)`. Change the `**Status**:` line of `specs/222-fix-unreached-action-outcome/spec.md` to `Implemented`.
- [ ] T021 Add a `### Fixed` entry at the top of `[Unreleased]` in `CHANGELOG.md` in STE: a `commandOutcome` condition on a step that did not run (a Break ended the loop iteration first, an If branch did not run, a loop with zero iterations) reads as `not_executed` and matches no state, so the guarded step does not fail with "reference is unavailable" (#450). Add "**Not changed**: save and dryRun validation; an unknown stepRef still fails the run." Add the "**Version**" line after the version bump of phase 2 step 10.
- [ ] T022 Run the full unit test project and the contract test project: `dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj"` and `dotnet test "C:\src\GameBot\tests\contract\GameBot.ContractTests.csproj"`. Run the integration tests for the step-through and the sequences: `dotnet test "C:\src\GameBot\tests\integration\GameBot.IntegrationTests.csproj" --filter "FullyQualifiedName~StepThrough|FullyQualifiedName~Sequences"`. Make sure that the save and `dryRun` validation tests (`ConditionReferenceScopeValidationTests`, `CompositeConditionValidationTests`, `LoopValidationTests`, `CompositeConditionContractTests`) pass with no change (FR-006, SC-004). Build with zero warnings. Fix each failure on the branch.
- [ ] T023 Run the checks in `specs/222-fix-unreached-action-outcome/quickstart.md`. If CI reports a test shard above the limit (`docs/ci-time.md`, "Shard balance rule"), split it in the same change.

---

## Dependencies and execution order

- Phase 1 (T001) → Phase 2 (T002) → US1 (T003 failing reproduction tests → T004 seed tests → T005 → T006 → T007) → US2 (T008, T009) → US3 (T010, T011 → T012/T013/T014 in parallel → T015 → T016) → Polish (T017 to T020 in parallel, then T021 → T022 → T023).
- US2 depends on US1, because US1 contains the product change (T005, T006) and creates the test file (T003).
- T011 must come before T012 to T016.

## Parallel examples

- After T011: T012, T013, T014 (three different test files).
- Polish: T017, T018, T019, T020 (different files).

## Implementation strategy

1. MVP: Phase 1, Phase 2, and US1. This fixes the measured production case.
2. Add US2 (same code, more tests and one changed test).
3. Add US3 (step-through parity and the kept rules).
4. Polish: API text, docs, status, changelog, full test runs.
