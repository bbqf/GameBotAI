# Research: Run Outcome "Goal Reached" (214)

## R-001: Step shape

- **Decision**: A new inline action type `goal-reached` on an `Action` step. Payload: `{ "type": "goal-reached", "message": "<text>" }`. The constant is `ActionTypes.GoalReached = "goal-reached"`.
- **Rationale**: An `Action` step can be at the top level, in a loop body, and in an `if` branch (feature 099 nesting rules). It has the step condition, the label and the step id. The `notify` step uses the same shape with `message`, so authors know it. `ApplyScope` in `SequenceRunner` already resolves `{{...}}` placeholders in action payload strings, so the text gets the parameter and the step-result placeholders with no new code path. The kebab-case name follows `reschedule-self` and `go-to-home-screen`.
- **Alternatives considered**: A new `SequenceStepType.GoalReached` (rejected: it needs changes in the step type enum, the nesting rules, the gamepack step reader, the flow converter, and the UI step type list; the action route needs none of these). An option on the `notify` step (rejected: the issue wants the outcome also without a message send, and an option that changes the run end on a send step is hard to read).

## R-002: Run result value

- **Decision**: `SequenceExecutionResult` gets the status `"GoalReached"` and a `GoalMessage` property. A new method `ReachGoal(string message)` sets both and `EndedAt`. `Complete()` keeps `GoalReached` (today it changes each status that is not `Failed` to `Succeeded`). A new property `IsGoalReached` reads the status.
- **Rationale**: The result status is a string today (`Succeeded` / `Failed`). One more value keeps the shape. The API response of a sequence run shows the status as it is, so clients see `GoalReached` and `goalMessage`.
- **Alternatives considered**: A separate flag next to `Succeeded` (rejected: each reader that tests `Succeeded` then treats a goal as a success, and the run statistics need a fourth value anyway).

## R-003: Early stop without failure

- **Decision**: `RecordServiceLevelActionAsync` (or a new branch before it) handles `goal-reached`: it reads the resolved `message`, adds the step entry with status `Succeeded`, action outcome `goal_reached` and the text as the message, calls `result.ReachGoal(text)`, sets `stepOutcomes[stepKey] = "goal_reached"`, and returns `true` (early stop). Each place that today records a container as failed after an early stop (loop steps: `AddLoopStep(stepKey, "Failed", ...)`; if steps; the legacy `repeatCount`, `repeatUntil`, `while` and `ifElse` block paths) checks `result.IsGoalReached` first and records the container as `Succeeded` / outcome `success` instead. `ExecuteBlocksAsync` also returns when `result.IsGoalReached`, so no later legacy block runs. The goal check in `QueueExecutionService.RunOneSequenceAsync` comes before the time-limit check, so a time limit that fires after the goal step does not change the goal.
- **Rationale**: The runner already stops all containers on `earlyStop == true` and returns the result at the top level. Only the status of the container entries must change, so the per-step log does not show a red loop for a goal.
- **Alternatives considered**: An exception to leave the loops (rejected: it skips the entry writes of the containers, and exceptions are for faults).

## R-004: Dispatcher and dry run

- **Decision**: The `goal-reached` action does not use the action dispatcher callback: it touches no device and no service. It is handled in the runner before the service-level dispatch and before the dry-run skip (`TryRecordDryRunSkip`), so a dry run also ends with `GoalReached` and shows the resolved text (FR-019). The step-through stepper (`SequenceStepper`) and `StepThroughActionPreview` get the same rule: the step entry has the outcome `goal_reached` (not the generic `previewed`) and the resolved text, the session is finished (a later `run-next` runs no step), and the session result status is `GoalReached`. No message is sent.
- **Rationale**: The step has no side effect, so a dry run can do the real work. The author sees the resolved text in a dry run, which is the best test of the placeholders.
- **Alternatives considered**: Report `skipped_dry_run` (rejected: the author then cannot test the text and the end of the run).

## R-005: Unresolved placeholders

- **Decision**: `TemplateSubstitutor.Substitute` keeps an unknown placeholder as written. After the substitution, when the text still has a `{{...}}` placeholder, the runner writes one warning to the service log (`LoggerMessage`, event id in the runner range) with the sequence id, the step key and the placeholder name. The run still ends with `GoalReached`.
- **Rationale**: Clarification 3 of the spec. The goal is the important fact; the text is a help.
- **Alternatives considered**: Fail the step (rejected: a found goal turns into a failure message, which is the bug of the issue).

## R-006: Save-time checks

- **Decision**: `SequenceStepValidationService.ValidateStepCondition` gets a branch for `goal-reached` that calls a new `GoalReachedPayload.Validate` (message required, not blank, at most `GoalReachedPayload.MaxMessageLength = 1000` characters, no other payload field). The placeholder names are checked by the existing parameter reference scan (`ParameterReferenceScanner` and `ParameterValidationService`, features 078, 115 and 181): an unknown parameter and a `step.<ref>.matchedImageId` with a `stepRef` that is not an earlier step are save errors there already. A test proves this for the `goal-reached` message.
- **Rationale**: Reuse. The same checks apply to the `notify` message today.
- **Alternatives considered**: A separate placeholder check for this step (rejected: duplicate rules drift).

## R-007: Service mapping of the run status

- **Decision**: `SequenceExecutionService` maps the result status: `Succeeded` → `success`, `GoalReached` → `goalReached`, other → `failure`, for the execution log `FinalStatus` of the sequence entry. The execution log `NormalizeStatus` keeps `goalReached`. The step outcome map in `ExecutionLogService` maps the action outcome `goal_reached` to the step status `goal_reached`. The detail item of the sequence gets the attribute `goalMessage`.
- `QueueExecutionService.RunOneSequenceAsync`: when `res.Status` is `GoalReached`, it records `SequenceRunStatus.GoalReached` with the message, notes the goal on the cycle ledger, and returns `true` (the firing is not a failure). `ClassifyResult` is not used for this case. `ArmOrClearDailyRetry` gets `succeeded = true`, so no retry is planned.
- `NotificationStatusFor` maps `GoalReached` → `NotificationRunStatus.GoalReached`. `QueueNotificationJob` gets an optional `Message`.
- **Rationale**: Each consumer gets one explicit mapping. The `bool` return value of `RunOneSequenceAsync` keeps its meaning "not a failure" for the nine call sites, the cycle ledger, and the failure policy.

## R-008: Cycle ledger

- **Decision**: `QueueCycleEntryOutcome` gets `bool GoalReached` (default false). `QueueCycleLedger` gets `NoteGoalReached(string sequenceId)`: it keeps the id as the pending goal. `RecordEntry(sequenceId, succeeded)` sets `GoalReached = true` on the new entry when the pending goal has the same id, and clears the pending goal in all cases. The cycle response shows an entry status `goalReached`. A cycle with goal entries and no failed entry has the status `success`.
- **Rationale**: `RecordEntry` is called right after `RunOneSequenceAsync` at nine call sites with a `bool`. The note keeps these call sites as they are. The ledger is still a pure observer.
- **Alternatives considered**: Change the return type of `RunOneSequenceAsync` to a record (rejected: nine call sites and their retry logic change for a display value).

## R-009: Run statistics

- **Decision**: `SequenceRunStatus.GoalReached` (JSON `goalReached`, the store uses `JsonStringEnumConverter(CamelCase)`). `SequenceRunRecord.Message` (string, optional, `JsonIgnore` when null). `SequenceRunStatistics.GoalReachedCount` (long), `LastGoalReachedAt` (DateTimeOffset?) and `LastGoalMessage` (string?). `Apply` increments the count and sets the time and the message; `LastSuccessAt` does not change. `Clone` copies the new fields. An old file has no such fields and loads with 0 and null. `QueueSequenceStatsResponse` gets `GoalReachedCount`, `LastGoalReachedAt` and `LastGoalMessage` from these fields. The message is kept on the statistics, not read from the 100 kept records, so it does not disappear after 100 later runs. `QueuesEndpoints.StatusText` maps `GoalReached` → `goalReached`.
- **Rationale**: Clarification 4 of the spec. Same pattern as the three existing counters.

## R-010: `lastRun` condition

- **Decision**: `LastRunConditionRules.TryParseStatus` accepts `goalReached` (not case-sensitive). `StatusInvalidMessage` says "success|failure|cancelled|goalReached". `HasRunInWindow` already compares the status, so `success` does not match a goal (clarification 2).

## R-011: Notifications

- **Decision**: `NotificationRunStatus.GoalReached` and `NotificationMessageStatus.GoalReached`. `QueueNotificationWorker.Decide`: for `GoalReached` it returns `NotificationMessageStatus.GoalReached` and does not touch the streak state, at levels `Failure` and `SuccessAndFailure`. The level `None` returns before `Decide` today. The `excludeSuccess` option does not apply. `StartSend` applies the repeated-failure filter only to `Failure` today, so a goal message is never filtered. `StatusKey` → `"goalReached"`.
- `NotificationMessageFormatter`: a new `Blue = "\U0001F535"` marker. `Circle(GoalReached)` → blue, `StatusWord(GoalReached)` → `"goal reached"`. `Format` gets an optional `message` argument: when it is not blank, the text is `<queue> : <sequence> : 🔵 goal reached : <message>`. The other texts do not change.
- **Rationale**: Issue acceptance criteria 4 and 5. The `Format` change is additive, so existing message tests stay green.

## R-012: OpenAPI

- **Decision**: `PrimitiveActionSchemaFilter` gets a description for `goal-reached` (message, 1000 characters, placeholders, end of run, the queue message). `LastRunConditionSchemaFilter` status text: "success, failure, cancelled or goalReached". `QueueSequenceStatsSchemaFilter` documents `goalReachedCount`, `lastGoalReachedAt`, `lastGoalMessage` and the fourth `lastRunStatus` value. The sequence run result schema (where the status is described) lists `GoalReached` and `goalMessage`. The supported action type list (`SequenceActionTypes.SupportedValuesText`) includes `goal-reached`. Contract tests read the published document.

## R-013: Web UI

- **Decision**: A new `GoalReachedFields.tsx` in `src/web-ui/src/components/sequences/` (pattern of `WaitForStillFields.tsx`): one required multi-line text field "Text" with a hint that names `{{step.<stepId>.matchedImageId}}` and `{{parameterName}}`, and a counter for 1000 characters. `PrimitiveActionFields` routes `goal-reached` to it. `SequencesPage` and the add-step menu get "Goal reached" (a new `createDefaultGoalReachedStep`). `sequenceStepSummary.ts` gets the title "Goal reached", an icon (`flag`), and a summary with the text. `validation.ts` blocks the save of a blank text.
- Execution log: `ExecutionStatus` gets `'goalReached'`, `ExecutionTreeNodeStatus` gets `'goal_reached'`. `LOG_STATUS_CHIP` gets `goalReached` and `goal_reached` → a new chip state `goal` with the text "Goal reached". `StatusChip` gets the state `goal` with the blue `--gb-color-primary` color tokens. The status filter list on the Execution logs page gets "Goal reached". The queue monitor last-outcome style gets `.monitor-outcome-goalReached` in blue. `sessionStatusChip` (Execution page and step-through run details) maps the run result `GoalReached` to the same chip, so the result does not show as "Unknown".
- Terminology: run result `GoalReached`; stored and queue value `goalReached`; step outcome `goal_reached`; UI label "Goal reached" (spec, Key Entities).
- Phone support: full. The new field is a normal text area in the step side panel, which follows `docs/mobile-ui-principles.md` (feature 211). The chip has no new layout.
- **Rationale**: Reuse of the shared UI (features 202 to 212).

## R-014: Places that list action types

- **Decision**: Add `ActionTypes.GoalReached` to `SequenceActionTypes` (supported list), to the known action types of `FileSequenceRepository` (line 134 list), and to the gamepack checks that list action types, if any. `SequenceRunner.IsServiceLevelAction` does not get it, because R-004 handles the step first. A grep for `ActionTypes.Notify` gives the full list at implementation time. An integration test proves that a gamepack install and a backup restore keep the step (spec FR-020).

## R-015: Documentation

- **Decision**: `docs/architecture.md` (run outcomes, queue notifications, `lastRun`), `docs/parameters.md` (placeholders in the `goal-reached` text), `README.md` if it lists step types, and `CHANGELOG.md`.
