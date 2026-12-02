# Feature Specification: Run Outcome "Goal Reached"

**Feature Branch**: `214-goal-reached-outcome`  
**Created**: 2026-12-02  
**Status**: Implemented  
**Input**: User description: "GitHub issue #434 (FR-047): a run outcome 'goal reached' that is not success and not failure. A step ends the run with 'goal reached' and an author text with placeholders. The run history, the queue health, the per-step run log, the queue notifications, the OpenAPI document and the step editor show the new outcome. 'goal reached' does not change the failure streak or the queue failure policy."

Closes #434

## Background

A sequence run ends with one of three outcomes: `success`, `failure`, or `cancelled`. No step type ends a run with another outcome.

Some sequences wait for a game state that is the goal of the task. Example (external repository PNS, task `PNS.ShowdownQuestWait`): the task waits for a wanted quest. When the quest shows, the task cancels its booking and must tell the operator. Today the author has two bad choices:

- A `notify` step, then a step that fails on purpose. The run ends as `failure`. The queue sends a red failure message for a run that reached its goal, opens a failure streak, and counts the run for the queue failure policy.
- A `notify` step and no failure. The run ends as `success`. A run that found the quest and a run that found nothing look the same in the run history and in the queue health.

Both choices teach the operator to ignore messages. This feature adds a fourth run outcome, "goal reached".

## Clarifications

### Session 2026-12-02

- Q: When a queue entry run ends with "goal reached", does the queue continue with its next entries? → A: Yes. Only the sequence run ends. The queue cycle continues as after a success. (Rationale: the issue says that "goal reached" ends the run, not the queue; a stop of the queue is the job of the failure policy or of a `reschedule-self` cancel.)
- Q: Does a `lastRun` condition with the status `success` match a "goal reached" run? → A: No. Only the status `goalReached` matches it. (Rationale: FR-001 says that the meaning of `success` does not change; an author who wants both writes an `anyOf` condition.)
- Q: What does the run do when a placeholder in the text cannot be resolved at run time? → A: The run still ends with "goal reached". The text keeps the placeholder as written, and the service writes a warning. (Rationale: the goal was reached; a text problem must not change it into a failure and hide the goal.)
- Q: Where does the system keep the text in the run statistics? → A: Each run record gets an optional `message` field (only for `goalReached`). The statistics get `goalReachedCount` and `lastGoalReachedAt`. The queue health shows the text of the newest "goal reached" record. (Rationale: the 100 kept records already give the history; two summary fields give the counts like the other statuses.)
- Q: Is a queue cycle with "goal reached" runs and no failed run a successful cycle for the failure policy? → A: Yes. It resets the count of consecutive failed cycles to 0, as a success does. (Rationale: FR-015 says that "goal reached" is not a failure; the policy knows only failed and not-failed cycles.)

## User Scenarios & Testing *(mandatory)*

### User Story 1 - A step ends the run with "goal reached" (Priority: P1)

A sequence author adds a "goal reached" step to a sequence. The step has an author text. When the run comes to this step, the run ends at once with the outcome "goal reached" and the resolved text. No later step runs.

**Why this priority**: This is the core of the feature. All other stories use the outcome that this story makes.

**Independent Test**: Make a sequence with step A (any step), a "goal reached" step with the text "found it", and step C. Run the sequence. Make sure that the run result is "goal reached" with the text "found it", and that step C did not run.

**Acceptance Scenarios**:

1. **Given** a sequence with a "goal reached" step between two other steps, **When** the run comes to the "goal reached" step, **Then** the run ends with the outcome "goal reached", the result holds the resolved text, and no later step runs.
2. **Given** a "goal reached" step inside a loop body or inside an `if` branch, **When** the run comes to the step, **Then** the loop stops, the run ends with "goal reached", and no later step of the sequence runs.
3. **Given** a "goal reached" step with a step condition that is false, **When** the run comes to the step, **Then** the step does not run and the run continues with the next step.
4. **Given** a "goal reached" step with an empty or blank text, **When** the author saves the sequence, **Then** the save fails with an error that names the step.
5. **Given** a sequence with a "goal reached" step, **When** the author runs it as a dry run, **Then** the run ends with `GoalReached`, the result has the resolved text, and no message is sent.
6. **Given** a step-through session of the same sequence, **When** the session comes to the "goal reached" step, **Then** the step entry has the outcome `goal_reached` and the resolved text, the session is finished, and a later "run next" runs no step.
7. **Given** a run that ends with "goal reached", **When** the result is read through the API, **Then** the run result status is the new value `GoalReached` (next to `Succeeded` and `Failed`) and the text is in the result field `goalMessage`.

---

### User Story 2 - The text names what was found (Priority: P1)

The author writes placeholders in the "goal reached" text. A placeholder reads the matched image of an earlier image step of the run (the `matchedImageId` value that the `matchedImage` condition reads) or a parameter value of the run. Thus one step can name what was found.

**Why this priority**: Without the placeholders, the author needs one "goal reached" step for each image that can match. The issue asks for the placeholders.

**Independent Test**: Make a sequence with an image wait step `wait-quest` that has two images, then a "goal reached" step with the text `Found {{step.wait-quest.matchedImageId}} for {{account}}`. Run it with the parameter `account` = `main` while image `quest-b` shows. Make sure that the text in the result is `Found quest-b for main`.

**Acceptance Scenarios**:

1. **Given** an earlier step `wait-quest` whose latest match is `quest-b`, **When** the "goal reached" step with `{{step.wait-quest.matchedImageId}}` runs, **Then** the text holds `quest-b`.
2. **Given** a run parameter `account` with the value `main`, **When** the "goal reached" step with `{{account}}` runs, **Then** the text holds `main`.
3. **Given** a placeholder that names a step that is not an earlier step of the sequence, or a parameter that the sequence does not declare, **When** the author saves the sequence, **Then** the save fails with an error that names the step and the placeholder.
4. **Given** a placeholder that names an earlier step that has no match in this run, **When** the "goal reached" step runs, **Then** the run still ends with "goal reached", the text keeps the placeholder as written, and the service writes a warning to the service log.

---

### User Story 3 - The operator sees "goal reached" in the history, the health and the log (Priority: P2)

The run history of a queue, the queue health, and the per-step run log show "goal reached" as its own value, with the text. The operator can tell a run that reached its goal from a success and from a failure without opening the game.

**Why this priority**: This is the visible value for the operator. It depends on story 1.

**Independent Test**: Run a queue entry whose sequence ends with "goal reached". Read the queue sequence statistics, the queue health page, and the execution log entry. Make sure that each shows "goal reached" and the text, and that the success and failure counts did not change.

**Acceptance Scenarios**:

1. **Given** a queue run whose sequence ends with "goal reached", **When** the operator reads the run statistics of that queue entry, **Then** the last run status is `goalReached`, the goal-reached count increases by 1, the newest run record has the status `goalReached` and the text, and the success, failure and cancelled counts do not change.
2. **Given** the same run, **When** the operator opens the execution log list in the web UI, **Then** the sequence entry shows "Goal reached" with a blue color, different from success (green) and failure (red), and the status filter "Goal reached" shows only such entries.
3. **Given** the same run, **When** the operator opens the execution log entry, **Then** the sequence entry shows the status "goal reached" with the text, and the entry of the "goal reached" step shows the status "goal reached" and the resolved text.
4. **Given** a `lastRun` condition with the status `goalReached`, **When** a run of that queue entry ended with "goal reached" in the window, **Then** the condition is true.

---

### User Story 4 - The queue sends a blue message (Priority: P2)

When a queue entry run ends with "goal reached", the queue sends a message at the notification levels `failure` and `successAndFailure`. The message has a blue marker, the queue name, the sequence name, and the text. The level `none` sends nothing.

**Why this priority**: The message is how the operator learns about the goal when the operator does not look at the UI. It removes the misleading red failure message.

**Independent Test**: Set a queue to level `failure`, run an entry that ends with "goal reached", and read the message that the fake target got. Do the same with `successAndFailure` and `none`.

**Acceptance Scenarios**:

1. **Given** a queue with level `failure` or `successAndFailure`, **When** an entry run ends with "goal reached", **Then** each enabled target gets one message with a blue marker, the queue name, the sequence name, the words "goal reached", and the text.
2. **Given** a queue with level `none`, **When** an entry run ends with "goal reached", **Then** no target gets a message.
3. **Given** a sequence with the option "exclude from success notifications", **When** its run ends with "goal reached" at level `failure` or `successAndFailure`, **Then** the message is sent.
4. **Given** two runs in a row that end with "goal reached" and the same text, **When** the queue sends the messages, **Then** each target gets both messages (the repeated-failure filter does not apply).

---

### User Story 5 - "goal reached" does not touch the failure logic (Priority: P2)

A run that ends with "goal reached" does not open, extend, or close a failure streak. It does not count as a failure for the queue failure policy. It sends no "recovered" message.

**Why this priority**: Without this rule, the new outcome causes the same noise as the old workaround.

**Independent Test**: Make a failure streak open with one failed run. Run the entry once with "goal reached", then once with success. Make sure that the "goal reached" run sends its blue message and no "recovered" message, and that the success run then sends the "recovered" message.

**Acceptance Scenarios**:

1. **Given** no open failure streak, **When** a run ends with "goal reached", **Then** no streak opens.
2. **Given** an open failure streak, **When** a run ends with "goal reached", **Then** the streak stays open, no "recovered" message is sent, and the next success run sends the "recovered" message.
3. **Given** a queue with a failure policy, **When** a cycle has runs that end with "goal reached" and no failed runs, **Then** the cycle is not a failed cycle and the count of consecutive failed cycles goes back to 0.
4. **Given** a time-of-day entry with daily retries, **When** its run ends with "goal reached", **Then** no retry is planned.

---

### User Story 6 - The author adds the step in the UI and reads it in the OpenAPI document (Priority: P3)

The step editor of the web UI has the step type "goal reached" with a text field. The OpenAPI document describes the step, the new run status value, and the `lastRun` status filter with the new value.

**Why this priority**: The API alone makes the feature usable. The UI and the documentation make it easy to find.

**Independent Test**: In the step editor, add a "goal reached" step, type a text, save, and reload. Make sure that the step and the text stay. Read the published OpenAPI document and make sure that it lists `goalReached` for the run status and the `lastRun` status and describes the step.

**Acceptance Scenarios**:

1. **Given** the step editor of a sequence, **When** the author adds a step, **Then** the add-step menu has "Goal reached", and the side panel of the step has a required text field with a hint about the placeholders.
2. **Given** a saved "goal reached" step, **When** the author opens the sequence again, **Then** the editor shows the step type and the text.
3. **Given** the published OpenAPI document, **When** a reader reads the run status, the queue sequence statistics, and the `lastRun` condition, **Then** each lists `goalReached` and its meaning, and the `lastRun` status text says "success, failure, cancelled or goalReached".
4. **Given** the published OpenAPI document, **When** a reader reads the step payloads, **Then** the "goal reached" payload is described with its text field, its length limit, and the supported placeholders.

### Edge Cases

- A "goal reached" step in a sequence that runs outside a queue (an ad hoc run from the UI or the API): the run result is "goal reached" with the text. No queue statistics change and no queue message is sent.
- A "goal reached" step in step-through mode or in a dry run: the step shows the resolved text as a preview, and the run ends with "goal reached". No message is sent.
- A command cannot hold a "goal reached" step. The step is a sequence step only, because a sequence run is the unit that has an outcome.
- The time limit fires after the "goal reached" step ran, before the queue reads the result: the result is `GoalReached`, so the queue records a goal. The goal check comes before the time-limit check.
- A goal in the steps of a sequence that also has legacy repeat blocks (`blocks`): the run returns before the blocks, so no block runs. A "goal reached" step inside a legacy block: the block stops, no later block runs, and the block entry is not marked as failed (the same rule as for a loop).
- A stop request or the time limit that comes before the "goal reached" step: the run ends as before (`cancelled`, or `success` for `onTimeLimit = end`). The outcome "goal reached" applies only when the step runs.
- A text with more than 1000 characters after the author writes it: the save fails. A resolved text with more than 1000 characters: the run keeps the first 1000 characters.
- An old client or an old stored file that does not know `goalReached`: stored statistics files with the old three counts load with a goal-reached count of 0.
- The `lastSuccessAt` value of the statistics does not change for a "goal reached" run, because "goal reached" is not a success.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The system MUST have a fourth sequence run outcome, "goal reached", with the stored and queue value `goalReached` and the run result status `GoalReached` (see Terminology). The meaning of `success`, `failure` and `cancelled` MUST NOT change.
- **FR-002**: The system MUST have a "goal reached" step. When the step runs, the run MUST end at once with the outcome "goal reached". No later step of the run MUST run, also when the step is inside a loop body or an `if` branch. The loop or `if` step that holds it MUST NOT show as failed.
- **FR-003**: The "goal reached" step MUST have a required author text of 1 to 1000 characters. The save of a sequence MUST fail when the text is absent, blank, or longer than 1000 characters.
- **FR-004**: The text MUST accept the placeholder `{{step.<stepId>.matchedImageId}}` for an earlier step of the sequence and the placeholder `{{<parameterName>}}` for a parameter of the run. The run MUST replace each placeholder with its value before it records the text.
- **FR-005**: The save of a sequence MUST fail when a placeholder in the text names a step that is not an earlier step of the sequence or a parameter that the sequence does not declare.
- **FR-006**: When a placeholder cannot be resolved at run time (for example, the step had no match), the run MUST still end with "goal reached", MUST keep the placeholder as written in the text, and MUST write a warning to the service log.
- **FR-007**: The step MUST obey its step condition like other steps: when the condition is false, the step does not run and the run continues.
- **FR-008**: The run result that the API returns MUST hold the status `GoalReached` and the resolved text in `goalMessage`. The web UI MUST show this run result as "Goal reached" (blue) on the Execution page and in the step-through run details.
- **FR-009**: The run statistics of a queue entry MUST record a "goal reached" run as its own status with the text (an optional `message` field of the run record), MUST have a goal-reached count (`goalReachedCount`) and the end time and the text of the newest "goal reached" run (`lastGoalReachedAt`, `lastGoalMessage`; the text stays when the record leaves the 100 kept records), and MUST NOT change the success, failure or cancelled counts or `lastSuccessAt` for such a run. Old statistics files MUST load with a goal-reached count of 0.
- **FR-010**: The queue health in the API (the queue sequence statistics and the entries of the queue cycles) MUST show "goal reached" as its own value; the sequence statistics MUST also give the text of the newest "goal reached" run. The web UI MUST show "goal reached" in blue, with the text, in the execution log list, the execution log details and the step outcomes, and MUST offer "Goal reached" in the status filter of the execution log list.
- **FR-011**: The per-step run log MUST show the sequence entry with the final status `goalReached` and the resolved text (detail attribute `goalMessage`), and the "goal reached" step entry with the step outcome `goal_reached` and the resolved text. The UI shows both as "Goal reached".
- **FR-012**: At the queue notification levels `failure` and `successAndFailure`, a "goal reached" run MUST send one message to each enabled target. The message MUST have a blue marker, the queue name, the sequence name, the words "goal reached", and the text. At the level `none`, no message MUST be sent. No new notification level MUST be added.
- **FR-013**: The "exclude from success notifications" option of a sequence MUST NOT stop a "goal reached" message. The repeated-failure filter MUST NOT apply to a "goal reached" message.
- **FR-014**: A "goal reached" run MUST NOT open, extend, or close a failure streak, and MUST NOT send a "recovered" message.
- **FR-015**: A "goal reached" run MUST NOT count as a failure for the queue failure policy and MUST NOT plan a daily retry. A cycle with "goal reached" runs and no failed run is a successful cycle and resets the count of consecutive failed cycles to 0.
- **FR-016**: The `lastRun` condition MUST accept the status `goalReached` (not case-sensitive), and its save error text MUST list the four values. A `lastRun` condition with the status `success` MUST NOT match a "goal reached" run.
- **FR-016a**: When a queue entry run ends with "goal reached", the queue MUST continue its cycle with the next entry, as after a success.
- **FR-017**: The OpenAPI document MUST describe the "goal reached" step (text, length limit, placeholders, end of the run), the run status value `goalReached` in each place that lists the run statuses (including the `lastRun` status filter and the queue sequence statistics), and the goal-reached count.
- **FR-018**: The step editor of the web UI MUST offer "Goal reached" in the add-step menu, with a required text field and a hint about the placeholders, and MUST save and load the step without loss.
- **FR-019**: A "goal reached" step in a dry run MUST show the resolved text and end the run with `GoalReached`, and MUST NOT send a message. In step-through mode, the step entry MUST have the outcome `goal_reached` with the resolved text, the session MUST be finished (no next step can run), and the session result status MUST be `GoalReached`. No message is sent.
- **FR-020**: The gamepack install and the backup restore MUST accept a sequence with a "goal reached" step and keep the step and its text with no change.
- **FR-021**: The web UI change MUST state its phone support level: full. The step editor field and the health value follow docs/mobile-ui-principles.md.
- **FR-022**: The user documentation MUST describe the step, the outcome, the message, and the effect on the failure logic, and the CHANGELOG MUST have an entry.
- **FR-023**: Unit, integration and contract tests MUST cover: the end of the run and the skipped later steps (top level, loop body, `if` branch); the placeholder resolution and the save errors; the statistics; the message at each level; the streak and failure-policy rules; the `lastRun` value; the OpenAPI text; the dry run and the step-through end; the gamepack install and the backup restore; the UI step editor and the UI chips.

### Key Entities

- **Sequence run outcome**: the end status of one sequence run. Values: `success`, `failure`, `cancelled`, `goalReached`.
- **Terminology** (one value, four forms): run result status `GoalReached` (API of a sequence run, next to `Succeeded` and `Failed`); stored and queue value `goalReached` (run statistics, cycle entries, `lastRun`, execution log `finalStatus`); step outcome `goal_reached` (per-step log, like `not_executed`); UI label "Goal reached"; message words "goal reached".
- **Goal-reached step**: a step with an author text (1 to 1000 characters, with placeholders). It ends the run with `goalReached`.
- **Goal text**: the resolved author text of the step that ended the run. It is part of the run result, the run record, the run log entry and the message.
- **Run record / run statistics**: per (queue, sequence) pair. Gets a goal-reached count. Each record can hold the goal text.
- **Queue message**: the text that a target gets for a finished queue entry run. A new kind with a blue marker.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A sequence author can make a task that tells the operator about a found goal with 1 step and no step that fails on purpose.
- **SC-002**: For each run that reaches its goal, the operator gets 1 blue message and 0 failure messages, and the run history shows 0 failures for it.
- **SC-003**: In the run history and in the queue health, 100% of the runs that reached their goal show "goal reached", different from success and from failure.
- **SC-004**: A run that reaches its goal changes the failure streak state and the failure-policy counter 0 times.
- **SC-005**: The message names what was found: the text holds the matched image and the parameter values that the author put in it, in 100% of the runs where those values exist.

## Assumptions

- The new step is an action step (the same kind of step as `notify`), so it can be in a loop or `if` branch and has the step condition, the label and the step id of other steps.
- The stored run status value is `goalReached` (camel case, like the notification level `successAndFailure`). The forms of the value are listed under Terminology in Key Entities.
- The placeholder syntax is the syntax that the run already supports for step results and parameters (features 115 and 181). This feature does not add a new placeholder kind.
- A "goal reached" run sends its message also at the level `failure`, because the issue says so: the goal is a thing that the operator must know.
- The marker is the blue circle emoji, next to the existing green, red, and yellow circles.
- The "goal reached" step does not send a message by itself. The queue sends the message at the end of the run. An author who wants a message outside a queue can still add a `notify` step before it.
- The external PNS repository does not change.
