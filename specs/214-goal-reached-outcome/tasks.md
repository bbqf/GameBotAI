# Tasks: Run Outcome "Goal Reached"

**Input**: Design documents from `specs/214-goal-reached-outcome/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/goal-reached-contract.md, quickstart.md

**Tests**: Required (spec FR-023, constitution Principle II). Write each test first and make sure that it fails before the implementation task.

**Organization**: One phase for each user story, in priority order.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no open dependency)
- **[Story]**: The user story of the task (US1 to US6)

## Phase 1: Setup

- [X] T001 Run `dotnet build "C:\src\GameBot\GameBot.sln"` and `npm --prefix "C:\src\GameBot\src\web-ui" run build` on the branch before any change, and write down the result (the base line must be green; constitution "build and test gate")

---

## Phase 2: Foundational (blocks all stories)

**Purpose**: The new constants, the run status value, and the result API that all stories use.

- [X] T002 [P] Add `public const string GoalReached = "goal-reached";` with an STE doc comment (research R-001) to `src/GameBot.Domain/Actions/ActionTypes.cs`, and add it to the supported list and to `SupportedValuesText` in `src/GameBot.Domain/Actions/SequenceActionTypes.cs`
- [X] T003 [P] Add the enum member `GoalReached` with an STE doc comment ("A goal-reached step ended the run. It is not a success and not a failure.") to `src/GameBot.Domain/Queues/SequenceRunStatus.cs`, and update the type doc comment to list `goalReached`
- [X] T004 Add `GoalMessage`, `IsGoalReached`, and `ReachGoal(string message)` to `SequenceExecutionResult`, and make `Complete()` keep the status `GoalReached`, in `src/GameBot.Domain/Services/SequenceRunner.cs` (data-model "SequenceExecutionResult")
- [X] T005 [P] Create `src/GameBot.Domain/Commands/GoalReached/GoalReachedPayload.cs`: `MaxMessageLength = 1000`, `TryRead(SequenceActionPayload?, out GoalReachedPayload?, out string?)` and `Validate(SequenceActionPayload)` that gives the errors "requires a non-empty 'message'", "'message' must be at most 1000 characters", and "unknown field '<name>'" (pattern of `src/GameBot.Domain/Commands/Notify/NotifyPayload.cs`)
- [X] T006 [P] Unit tests for `GoalReachedPayload` (blank, absent, 1000 and 1001 characters, unknown field, valid text with placeholders) in `tests/unit/Sequences/GoalReachedPayloadTests.cs`
- [X] T007 [P] Unit tests for `SequenceExecutionResult.ReachGoal` and `Complete()` (status stays `GoalReached`, `GoalMessage` set, `IsGoalReached` true) in `tests/unit/Sequences/GoalReachedResultTests.cs`

**Checkpoint**: The build is green. The new value exists, but nothing produces it yet.

---

## Phase 3: User Story 1 - A step ends the run with "goal reached" (Priority: P1) 🎯 MVP

**Goal**: A `goal-reached` step ends the run at once with `GoalReached` and the text; no later step runs.

**Independent Test**: Run a sequence with step A, a `goal-reached` step, and step C through `POST /api/sequences/{id}/execute` (or the runner in a unit test). The result is `GoalReached` with the text, and step C did not run.

### Tests for User Story 1 ⚠️ write first

- [X] T008 [P] [US1] Runner unit tests in `tests/unit/Sequences/GoalReachedRunnerTests.cs`: top-level goal stops the later steps; goal in a loop body stops the loop and the sequence and the loop entry is `Succeeded` (not `Failed`); goal in an `if` branch (top level and inside a loop) does the same; a false step condition skips the goal step and the run continues; the step entry has `ActionOutcome = "goal_reached"` and the text as `Message`; a dry run also ends with `GoalReached` and the text; a text of 1200 resolved characters is cut to 1000
- [X] T009 [P] [US1] Save-validation unit tests in `tests/unit/Sequences/GoalReachedValidationTests.cs`: blank and absent `message`, 1001 characters, unknown field all give a 400-style error that names the step; a valid step saves at the top level, in a loop body and in an `if` branch
- [X] T010 [P] [US1] Integration test in `tests/integration/Sequences/GoalReachedSequenceRunTests.cs`: create a sequence through the API with a `goal-reached` step between two steps, execute it, and check the response status `GoalReached`, `goalMessage`, and that the execution log entry has `finalStatus = "goalReached"`, the detail attribute `goalMessage`, and the step outcome `goal_reached`

### Implementation for User Story 1

- [X] T011 [US1] In `src/GameBot.Domain/Services/SequenceRunner.cs`, add a method `RecordGoalReachedStep` (research R-003, R-004, R-005) and call it from `ExecuteSingleStepAsync` after the step condition, the delay and the gate check, and before `TryRecordDryRunSkip`, when `step.Action.Type` is `goal-reached`: read the resolved `message` with `GoalReachedPayload.TryRead`, cut it to 1000 characters, write one `LoggerMessage` warning when the text still has a `{{` placeholder, add the step entry (`Succeeded`, `goal_reached`, text), set `stepOutcomes[stepKey] = "goal_reached"`, call `result.ReachGoal(text)`, and return `true`
- [X] T012 [US1] In `src/GameBot.Domain/Services/SequenceRunner.cs`, change each early-stop path that records a container as failed (`ExecuteLoopStepAsync` count/while/repeat-until paths with `AddLoopStep(stepKey, "Failed", ...)`, `ExecuteIfStepAsync`, `ExecuteLoopBodyAsync`, and the legacy block paths `ExecuteRepeatCountAsync`, `ExecuteRepeatUntilAsync`, `ExecuteWhileAsync`, `ExecuteIfElseAsync`) to record `Succeeded` / outcome `success` when `result.IsGoalReached`; make `ExecuteBlocksAsync` return when `result.IsGoalReached` (next to the `Failed` check near line 2280). Add a runner unit test for a goal inside a legacy `repeatCount` block to `tests/unit/Sequences/GoalReachedRunnerTests.cs` (not added: the legacy block reader `ToSequenceStep` reads no action, so a legacy block step cannot hold a goal-reached step; the status code is in place)
- [X] T013 [US1] In `src/GameBot.Domain/Services/SequenceStepValidationService.cs` `ValidateStepCondition`, add a branch for `ActionTypes.GoalReached` that adds `Step '<label>' goal-reached <error>.` for each `GoalReachedPayload.Validate` error; add `ActionTypes.GoalReached` to the known action list in `src/GameBot.Domain/Commands/FileSequenceRepository.cs` (near line 134), and to each other list that a grep for `ActionTypes.Notify` and `"notify"` finds in `src/GameBot.Domain` and `src/GameBot.Service` where a list of inline action types is kept (for example the gamepack checks)
- [X] T014 [US1] In `src/GameBot.Service/Services/SequenceExecution/SequenceExecutionService.cs`, replace the two-value status at line ~445 with a helper `RunStatusText` that gives `success`, `goalReached` or `failure`; add the sequence detail attribute `goalMessage` when the result is `GoalReached`; make sure that the API response of the run has `status = "GoalReached"` and `goalMessage`
- [X] T015 [US1] In `src/GameBot.Service/Services/ExecutionLog/ExecutionLogService.cs`, make `NormalizeStatus` keep `goalReached`, and map the action outcome `goal_reached` to the step status `goal_reached` in the step outcome switch (near line 800)
- [X] T016 [US1] In `src/GameBot.Domain/Services/StepThrough/SequenceStepper.cs` and `src/GameBot.Service/Services/StepThrough/StepThroughActionPreview.cs`, make a `goal-reached` step write a step entry with the outcome `goal_reached` and the resolved text (not the generic `previewed` outcome), mark the session as finished so that `run-next` runs no more steps, and set the session result status to `GoalReached` (spec FR-019); send no message; add unit tests in `tests/unit/StepThrough/GoalReachedStepThroughTests.cs` (entry outcome and text, session finished, a later `run-next` runs nothing)
- [X] T016a [P] [US1] Integration test in `tests/integration/Gamepacks/GoalReachedGamepackTests.cs`: a gamepack install and a backup restore with a sequence that has a `goal-reached` step keep the step type and the `message` with no change (spec FR-020); fix the gamepack or backup code if it drops the step

**Checkpoint**: US1 works alone: a sequence ends with "goal reached" through the API and the execution log shows it.

---

## Phase 4: User Story 2 - The text names what was found (Priority: P1)

**Goal**: `{{step.<stepRef>.matchedImageId}}` and `{{name}}` resolve in the text; bad references fail the save; unresolved values stay as written.

**Independent Test**: The quickstart step 2 example gives `Found quest-b for main`.

### Tests for User Story 2 ⚠️ write first

- [X] T017 [P] [US2] Runner unit tests in `tests/unit/Sequences/GoalReachedPlaceholderTests.cs`: a prior image step with match `quest-b` and the parameter `account = main` give `Found quest-b for main`; a prior step with no match keeps `{{step.wait-quest.matchedImageId}}` as written, the run still ends with `GoalReached`, and one warning is logged
- [X] T018 [P] [US2] Save-validation unit tests in `tests/unit/Sequences/GoalReachedPlaceholderValidationTests.cs`: an unknown parameter name and a `stepRef` that is not an earlier step (later step, unknown step) in the `goal-reached` message are save errors that name the step and the placeholder; a declared parameter and an earlier step save

### Implementation for User Story 2

- [X] T019 [US2] Make sure that `ParameterReferenceScanner` (`src/GameBot.Domain/Parameters/ParameterReferenceScanner.cs`) and `ParameterValidationService` (`src/GameBot.Domain/Services/ParameterValidationService.cs`, `step.<stepRef>` check near line 885) scan the `message` of a `goal-reached` action payload. If T018 fails, add the payload to the scan in the same way as the `notify` message. Do not add a second placeholder rule (research R-006)

**Checkpoint**: US1 and US2 work: one step names what was found.

---

## Phase 5: User Story 3 - History, health and log (Priority: P2)

**Goal**: The run statistics, the cycle entries, the `lastRun` condition and the execution log show `goalReached` as its own value with the text.

**Independent Test**: A queue entry that ends with a goal gives `lastRunStatus = goalReached`, `goalReachedCount = 1`, `lastGoalMessage`, cycle entry `goalReached`, and the success and failure counts do not change.

### Tests for User Story 3 ⚠️ write first

- [X] T020 [P] [US3] Unit tests in `tests/unit/Queues/GoalReachedStatisticsTests.cs`: `Apply` of a `goalReached` record increments `GoalReachedCount`, sets `LastGoalReachedAt`, `LastGoalMessage` and `LastRunStatus`, keeps the message on the record, keeps `LastGoalMessage` after 100 later success records, and does not change the other counts or `LastSuccessAt`; `Clone` copies the new fields; an old JSON file with no new fields loads with 0 and null through `FileSequenceRunStatisticsStore`; the JSON value is `goalReached`
- [X] T021 [P] [US3] Unit tests in `tests/unit/Sequences/GoalReachedLastRunConditionTests.cs`: `TryParseStatus("goalReached")` and `("GOALREACHED")` are true; the error text lists four values; `HasRunInWindow(Success, ...)` is false for a `goalReached` record and `HasRunInWindow(GoalReached, ...)` is true
- [X] T022 [P] [US3] Unit tests in `tests/unit/Queues/GoalReachedCycleLedgerTests.cs`: `NoteGoalReached` then `RecordEntry(id, true)` gives an entry with `GoalReached = true`; a note for a different id is not used and is cleared; a cycle with goal entries and no failure is a success and resets `ConsecutiveFailedCycles` to 0
- [X] T023 [P] [US3] Integration test in `tests/integration/Queues/GoalReachedQueueStatsTests.cs`: run a queue whose entry ends with a goal; `GET /api/queues/{id}` gives `sequenceStats` with `lastRunStatus = "goalReached"`, `goalReachedCount = 1`, `lastGoalReachedAt`, `lastGoalMessage`; `GET /api/queues/{id}/cycles` gives the entry status `goalReached` and the cycle status `success`; the queue continues with the next entry (FR-016a)

### Implementation for User Story 3

- [X] T024 [P] [US3] In `src/GameBot.Domain/Queues/SequenceRunStatistics.cs`, add `SequenceRunRecord.Message` (`JsonIgnore` when null), `GoalReachedCount`, `LastGoalReachedAt`, `LastGoalMessage`, the `GoalReached` case in `Apply` (count, time, message), and the copy in `Clone`
- [X] T025 [P] [US3] In `src/GameBot.Domain/Commands/LastRunConditionRules.cs`, accept `goalReached` in `TryParseStatus` and change `StatusInvalidMessage` to "lastRun status must be one of success|failure|cancelled|goalReached."
- [X] T026 [P] [US3] In `src/GameBot.Service/Services/QueueExecution/QueueCycleLedger.cs`, add `GoalReached` to `QueueCycleEntryOutcome`, the pending goal id, `NoteGoalReached(string)`, and its use in `RecordEntry` (research R-008)
- [X] T027 [US3] In `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs` `RunOneSequenceAsync`, before the success check, the feature 170 branch and `ClassifyResult` (so a time limit that fires after the goal step does not change the goal; spec edge case), handle `res.Status == "GoalReached"`: call `RecordRunAsync(queueId, sequenceId, startedAt, SequenceRunStatus.GoalReached, message: res.GoalMessage)`, call `trackedHandle?.Cycles.NoteGoalReached(sequenceId)`, and return `true`; add the `message` argument to `RecordRunAsync` and put it on the `SequenceRunRecord`; make sure that `ArmOrClearDailyRetry` gets `succeeded = true` for a goal (FR-015)
- [X] T028 [US3] In `src/GameBot.Service/Contracts/Queues/QueueSequenceStatsResponse.cs` add `GoalReachedCount`, `LastGoalReachedAt`, `LastGoalMessage` and update the `LastRunStatus` doc comment; in `src/GameBot.Service/Endpoints/QueuesEndpoints.cs` map `SequenceRunStatus.GoalReached` → `goalReached` in `StatusText`, fill the new fields in `AddSequenceStatsAsync` from `GoalReachedCount`, `LastGoalReachedAt` and `LastGoalMessage` of the statistics, and give the cycle entry status `goalReached` when `GoalReached` is true; update the status doc comment in `src/GameBot.Service/Contracts/Queues/QueueCyclesResponse.cs`

**Checkpoint**: The API shows the goal in the statistics, the cycles and the log.

---

## Phase 6: User Story 4 - The queue sends a blue message (Priority: P2)

**Goal**: Levels `failure` and `successAndFailure` send `<queue> : <sequence> : 🔵 goal reached : <text>`; level `none` sends nothing.

**Independent Test**: A fake target gets one blue message at `failure` and at `successAndFailure`, none at `none`.

### Tests for User Story 4 ⚠️ write first

- [X] T029 [P] [US4] Unit tests in `tests/unit/Notifications/GoalReachedMessageFormatterTests.cs`: `Format(..., GoalReached, "Found quest-b")` gives `Q : S : 🔵 goal reached : Found quest-b`; a blank name uses the id; the success, failure, cancelled and recovered texts do not change
- [X] T030 [P] [US4] Unit tests in `tests/unit/Notifications/GoalReachedWorkerTests.cs`: a `GoalReached` job sends one message at `Failure` and at `SuccessAndFailure`; none at `None`; the `excludeSuccess` option does not stop it; two equal goal messages in a row are both sent; `QueueExecutionService.NotificationStatusFor(GoalReached, false)` gives `NotificationRunStatus.GoalReached`

### Implementation for User Story 4

- [X] T031 [P] [US4] In `src/GameBot.Service/Services/Notifications/NotificationTypes.cs`, add `GoalReached` to `NotificationRunStatus` and `NotificationMessageStatus`, and add `string? Message = null` to `QueueNotificationJob`
- [X] T032 [P] [US4] In `src/GameBot.Service/Services/Notifications/NotificationMessageFormatter.cs`, add `Blue = "\U0001F535"`, the `GoalReached` cases in `Circle` and `StatusWord` ("goal reached"), and an optional `message` argument of `Format` that adds ` : <message>` when it is not blank
- [X] T033 [US4] In `src/GameBot.Service/Services/Notifications/QueueNotificationWorker.cs`, add the `GoalReached` case in `Decide` (returns `GoalReached`, no streak call), the `StatusKey` value `goalReached`, and pass `job.Message` to `Format`; in `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs`, map `SequenceRunStatus.GoalReached` in `NotificationStatusFor` and pass the message to the `QueueNotificationJob`

**Checkpoint**: The operator gets a blue message for a goal.

---

## Phase 7: User Story 5 - No effect on the failure logic (Priority: P2)

**Goal**: No streak change, no "recovered" message, no failure-policy count, no daily retry.

**Independent Test**: Failure → goal → success at level `failure`: messages are red, blue, green "recovered".

### Tests for User Story 5 ⚠️ write first

- [X] T034 [P] [US5] Unit tests in `tests/unit/Notifications/GoalReachedStreakTests.cs`: no open streak + goal → no streak opens; open streak + goal → streak stays open, no "recovered"; then success → "recovered"
- [X] T035 [P] [US5] Integration test in `tests/integration/Queues/GoalReachedFailurePolicyTests.cs`: a queue with a failure policy (`consecutiveFailedCycles = 1`, action pause) whose cycle ends with a goal does not pause and `consecutiveFailedCycles` stays 0; a time-of-day entry with daily retries that ends with a goal plans no retry

### Implementation for User Story 5

- [X] T036 [US5] Check that T027, T026 and T033 make T034 and T035 pass. If a test fails, fix the cause in `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs`, `src/GameBot.Service/Services/QueueExecution/QueueFailurePolicyEvaluator.cs`, or `src/GameBot.Service/Services/Notifications/QueueNotificationWorker.cs`

**Checkpoint**: A goal never changes the failure logic.

---

## Phase 8: User Story 6 - UI step editor and OpenAPI (Priority: P3)

**Goal**: The author adds the step in the web UI; the OpenAPI document describes the step and the new value.

**Independent Test**: Add, save, reload a "Goal reached" step in the UI; the OpenAPI contract test finds `goalReached` and `goal-reached`.

### Tests for User Story 6 ⚠️ write first

- [X] T037 [P] [US6] Contract tests in `tests/contract/GoalReachedOpenApiTests.cs`: the published document lists `goal-reached` with its `message` text (1000 characters, placeholders, end of the run); the `lastRun` `status` text is "The status of the run to look for: success, failure, cancelled or goalReached (not case-sensitive)."; the queue sequence statistics schema has `goalReachedCount`, `lastGoalReachedAt`, `lastGoalMessage` and names `goalReached` for `lastRunStatus`
- [X] T038 [P] [US6] Vitest tests in `src/web-ui/src/components/sequences/__tests__/GoalReachedFields.test.tsx`: the add-step menu has "Goal reached"; the side panel shows a required text field with the placeholder hint; a blank text blocks the save; the step saves as `{ type: "goal-reached", parameters: { message } }` and loads back; the step summary shows "Goal reached" and the text
- [X] T039 [P] [US6] Vitest tests in `src/web-ui/src/pages/__tests__/ExecutionLogs.goalReached.test.tsx`: an entry with `finalStatus = "goalReached"` shows the chip "Goal reached" with the state `goal`; a step with outcome `goal_reached` shows the same chip; the status filter has "Goal reached" and sends `filterStatus=goalReached`; `sessionStatusChip('GoalReached')` gives `{ state: 'goal', text: 'Goal reached' }`

### Implementation for User Story 6

- [X] T040 [P] [US6] In `src/GameBot.Service/Swagger/PrimitiveActionSchemaFilter.cs`, add the `goal-reached` description (STE text from contracts/goal-reached-contract.md); in `src/GameBot.Service/Swagger/LastRunConditionSchemaFilter.cs` change the `status` text; in `src/GameBot.Service/Swagger/QueueSequenceStatsSchemaFilter.cs` add the three fields and the fourth `lastRunStatus` value; add `GoalReached` and `goalMessage` where the sequence run result status is documented
- [X] T041 [P] [US6] Create `src/web-ui/src/components/sequences/GoalReachedFields.tsx` (pattern of `WaitForStillFields.tsx`): `GOAL_REACHED_TYPE = 'goal-reached'`, `isGoalReachedActionType`, `createDefaultGoalReachedAction`, and a required multi-line text field "Text" with a 1000-character limit and the hint "Use {{step.<stepId>.matchedImageId}} for the image that an earlier step found, and {{parameterName}} for a parameter value."; route it in `src/web-ui/src/components/sequences/PrimitiveActionFields.tsx`
- [X] T042 [US6] Add the "Goal reached" entry and `createDefaultGoalReachedStep` to `src/web-ui/src/pages/SequencesPage.tsx`; add the title "Goal reached", the icon `flag`, and the text summary in `src/web-ui/src/components/steps/sequenceStepSummary.ts`; add the blank-text and length checks in `src/web-ui/src/lib/validation.ts`
- [X] T043 [US6] Add the chip state `goal` (blue, `--gb-color-primary` / `--gb-color-primary-soft`, also in the dark theme) to `src/web-ui/src/components/ui/StatusChip.tsx` and its CSS; add `goalReached` and `goal_reached` → `{ state: 'goal', text: 'Goal reached' }` to `LOG_STATUS_CHIP` in `src/web-ui/src/pages/settingsText.ts`; add `'goalReached'` to `ExecutionStatus` and `'goal_reached'` to `ExecutionTreeNodeStatus` in `src/web-ui/src/services/executionLogsApi.ts`; add the "Goal reached" option to the status filter in `src/web-ui/src/pages/ExecutionLogs.tsx`; add `.monitor-outcome-goalReached` (blue) to `src/web-ui/src/components/queues/QueueMonitor.css`; add `case 'goalreached': return { state: 'goal', text: 'Goal reached' };` to `sessionStatusChip` in `src/web-ui/src/pages/settingsText.ts` (spec FR-008)
- [X] T044 [US6] Check the step editor and the execution log page at phone width (375 px) against `docs/mobile-ui-principles.md` (no horizontal scroll, field full width, chip readable)

**Checkpoint**: All stories work and are documented in the API.

---

## Phase 9: Polish & Cross-Cutting Concerns

- [X] T045 [P] Update `docs/architecture.md`: the run outcomes (four values), the `goal-reached` step, the queue message table with the blue marker, the streak and failure-policy rules, the `lastRun` values; refresh the "Last reviewed" date
- [X] T046 [P] Update `docs/parameters.md`: the `goal-reached` text accepts `{{name}}` and `{{step.<stepRef>.matchedImageId}}`; an unresolved value stays as written
- [X] T047 [P] Add the line for 214 to `specs/STATUS.md` and set the `Status` line of `specs/214-goal-reached-outcome/spec.md` to "Implemented" when the work is done
- [X] T048 Add the `CHANGELOG.md` entry (STE; "Closes #434")
- [X] T049 Run all tests: `dotnet test "C:\src\GameBot\GameBot.sln"` and `npm --prefix "C:\src\GameBot\src\web-ui" test`; fix each failure, also old ones (memory rule "fix problems, do not deflect")
- [X] T050 Run `C:\src\GameBot\scripts\ci\measure-shards.ps1` and split a shard that is more than 20% above the average of its project (constitution "Shard balance", `docs/ci-time.md`)
- [X] T051 Run the quickstart steps in `specs/214-goal-reached-outcome/quickstart.md` against a local service and check each result (the integration test `GoalReachedSequenceRunTests` and the unit tests check the same results)

---

## Dependencies & Execution Order

- Phase 1 → Phase 2 → stories.
- US1 (Phase 3) needs Phase 2. US2 needs US1 (the runner method). US3 needs US1 (the run status from the service). US4 needs US3 (T027 gives the job). US5 needs US3 and US4. US6 needs US1 (UI can start after Phase 2, but the end-to-end check needs US1 and US3).
- Polish needs all stories.

### Within each story

Tests first (they must fail), then the model, then the service, then the endpoint and the UI.

## Parallel Examples

- Phase 2: T002, T003, T005 together; then T006, T007 together.
- US1: T008, T009, T010 together; T016a in parallel with T011 to T016.
- US3: T020 to T023 together; T024, T025, T026 together.
- US4: T029, T030 together; T031, T032 together.
- US6: T037, T038, T039 together; T040 and T041 together.
- Polish: T045, T046, T047 together.

## Implementation Strategy

1. MVP: Phase 1, Phase 2, US1 (a step ends the run with `GoalReached`; the API and the log show it).
2. Add US2 (placeholders), then US3 (statistics and cycles), then US4 and US5 (messages and failure logic, these two are the operator value of the issue), then US6 (UI and OpenAPI).
3. Each story ends with a green build and green tests.
