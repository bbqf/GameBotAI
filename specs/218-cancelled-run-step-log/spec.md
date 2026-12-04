# Feature Specification: Keep the step log of a sequence run that is cancelled at its time limit

**Feature Branch**: `218-cancelled-run-step-log`
**Created**: 2026-12-04
**Status**: Implemented
**Input**: User description: "Keep the step log of a sequence run that is cancelled at its time limit" (issue #440, B-048, bug, P3). Closes #440.

## Background

When the platform cancels a sequence run at its time limit, the step log of that run is lost:

1. `GET /api/execution-logs/{id}/subtree` of the cancelled sequence run returns the root node only. It has no children.
2. The queue run segment that holds the run (`GET /api/execution-logs/{queueSegmentId}/subtree`) shows children for the cancelled run, but only `command` nodes. Each node has the command name as its label and the message "Command '<name>' failure with N tracked step outcomes". The step ids, the `If`, `Loop`, `Break`, `WaitForImage`, `WaitForStill`, and `reschedule-self` nodes, and the condition traces are not there.

A run that ends normally has all of these in both views.

Measured data from the issue (2026-12-03, about 06:50 to 07:05 UTC): sequence run `68089c3d404c492cb0261354c075182b` has the root message "Sequence '...' exceeded its time limit of 900000 ms and was cancelled before it finished." Its own subtree has 1 node. The queue segment `c9088666bd0945ca8e411b3fc9867215` has 161 `command` child nodes for this run, and no `reschedule-self` or `WaitForImage` step nodes. A normal run of the same sequence starts with `step | book-retry | Self-reschedule 'book-retry' scheduled: ...` and `wait | guard-settle | ...`, and its command nodes have the message form "Step '<step label>' ran command '<CommandName>' with outcome '...'".

Workaround today: read the queue segment subtree and find the steps from the command names.

## Clarifications

### Session 2026-12-04

- Q: Does the fix apply only to the time-limit cancel, or to all runs that end early (stop request, exception)? → A: To all runs that end early. Rationale: all use the same close path, and a stopped run needs its log for the same reason; the root summaries stay as today (FR-006).
- Q: Does a `Loop` step that is in progress at the cancel get its own node? → A: Yes, with the status `Failed` and the number of passes that started. Rationale: the issue asks to see which loop repeated; without the node the body steps have no parent context (FR-004).
- Q: Does a step other than a loop that is in progress at the cancel get a node? → A: No. Rationale: it has no outcome, and an invented outcome would be different from the form of a normal run; the root message tells about the cancel.
- Q: Does the legacy flow graph path (FlowSteps) get the same fix? → A: Yes, at no extra cost, because it fills the same run result. Rationale: one rule for all run forms.
- Q: Where must the partial log go when its write fails? → A: The root entry is still closed with its current message, and the failure goes to the service log only (FR-009). Rationale: same as the current close path.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Read the step log of a run that hit its time limit (Priority: P1)

A sequence author opens the log of a sequence run that the platform cancelled at its time limit. The author sees the same step nodes that a normal run shows: the step ids, the `If`, `Loop`, `Break`, `WaitForImage`, `WaitForStill`, and `reschedule-self` nodes, and the condition traces, for all steps that ran before the cancel. The author can see which loop repeated and which image check failed.

**Why this priority**: A run that hits its time limit is the run that most needs its log. Without the step log, the author must guess from command names (in the reported case, the author counted 37 repeats of one loop pass by hand).

**Independent Test**: Run a sequence with a short time limit that the platform cancels while the steps run. Read `GET /api/execution-logs/{id}/subtree` of the run. The tree has the root node and the step nodes of all steps that ran before the cancel.

**Acceptance Scenarios**:

1. **Given** a sequence run that the platform cancels at its time limit after some steps ran, **When** the author reads `GET /api/execution-logs/{id}/subtree` of that run, **Then** the tree has the root node and one child node for each step that ran before the cancel, with the step ids and the condition traces, in the same form as for a normal run.
2. **Given** the same run, **When** the author reads the root node, **Then** the root message stays "Sequence '<name>' exceeded its time limit of <N> ms and was cancelled before it finished." and the root keeps its cancellation reason and time limit value.
3. **Given** a run that was cancelled while a `Loop` step was in progress, **When** the author reads the subtree, **Then** the body steps of the passes that ran are in the tree, and the `Loop` step has its own node that shows the number of passes that started before the cancel.

---

### User Story 2 - Read the cancelled run in the queue run segment (Priority: P2)

A queue operator opens the subtree of the queue run segment that holds the cancelled run. The nodes of the cancelled run are the same step-level nodes as for a run that ends normally. Command nodes use the step-level message form, not the aggregate form.

**Why this priority**: The queue segment is the view that operators read most for queue runs. Today it shows only aggregate `command` nodes for a cancelled run.

**Independent Test**: Run a queue that holds a sequence with a short time limit. Read `GET /api/execution-logs/{queueSegmentId}/subtree`. The node of the cancelled run has step-level children, and its command nodes have the message form "Step '<step label>' ran command '<CommandName>' with outcome '...'".

**Acceptance Scenarios**:

1. **Given** a queue run segment that holds a sequence run that the platform cancelled at its time limit, **When** the operator reads the segment subtree, **Then** the node of that run has the same step-level child nodes as in its own subtree.
2. **Given** the same segment, **When** the operator reads a command node of the cancelled run, **Then** its message has the form "Step '<step label>' ran command '<CommandName>' with outcome '...'", not "Command '<name>' failure with N tracked step outcomes".

---

### User Story 3 - Runs that end normally keep their log (Priority: P3)

A run that ends normally (success, failure from a step, goal reached, or end at the time limit by choice with `onTimeLimit` = `end`) keeps its current log with no change.

**Why this priority**: This is a guard against a regression. It has no new value, but a change here must not break the current log.

**Independent Test**: Run the current tests of the execution log of normal runs. They pass with no change.

**Acceptance Scenarios**:

1. **Given** a run that ends normally, **When** the author reads its subtree, **Then** the subtree is the same as before this change.

---

### Edge Cases

- The cancel occurs before the first step ran: the subtree has the root node only, with the time-limit message. This is correct, because no step ran.
- The cancel occurs during a step (for example a `WaitForImage` step that waits): the steps that ended before the cancel have nodes. The step in progress has no step node, because it has no outcome. The root message tells that the run was cancelled. When the step in progress is a command step, the command entry of that command is still in the log. The subtree shows it as an extra command node at the end, with its own summary, as today.
- The cancel occurs during a `Loop` step: the body steps of each pass that ran have nodes. The `Loop` step gets a node with the number of passes that started, and the status `Failed`.
- The cancel occurs in a nested sequence (a sequence step that runs a different sequence): each sequence run that the cancel stops keeps the steps that ran before the cancel, in its own entry.
- A different stop (a stop request of the queue or the user, or an exception from a step) ends the run before its end: the same rule applies. The run keeps the steps that ran before the stop. Only the root message is different, as today.
- The write of the partial log fails: the root entry is still closed with its time-limit message, as today. The service log gets the failure, and the original exception does not change.
- A dry-run that is cancelled: the same rule applies.
- Nested sequences, dry-runs, and the legacy flow graph use the same close path and the same run result as a linear run. So they need no separate test (analyze result C4).

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: When the platform cancels a sequence run at its time limit, the system MUST write to the run entry the step records of all steps that ended before the cancel, with the same content and form as for a run that ends normally (step ids, step labels, step types, outcomes, condition results, condition traces, wait details, and reschedule details).
- **FR-002**: `GET /api/execution-logs/{id}/subtree` of a cancelled run MUST return the root node and the child nodes of FR-001.
- **FR-003**: The queue run segment subtree MUST show the same step-level nodes for the cancelled run as the run's own subtree. Command nodes of the cancelled run MUST use the step-level message form "Step '<step label>' ran command '<CommandName>' with outcome '...'".
- **FR-004**: A `Loop` step that is in progress at the cancel MUST get its own step record with the status `Failed`, the number of passes that started, and the message "Loop '<stepKey>' stopped during pass <N> because the run ended early." (with no pass: "Loop '<stepKey>' stopped before its first pass because the run ended early."). The body steps of the passes that ran MUST keep their own records.
- **FR-005**: The root entry of the cancelled run MUST keep its current status, summary text ("Sequence '<name>' exceeded its time limit of <N> ms and was cancelled before it finished."), cancellation reason, and time limit value.
- **FR-006**: The same partial step log MUST be written when a run ends early for a different reason (a stop request or an exception). The root summary of those runs stays as today.
- **FR-007**: A run that ends normally MUST keep its current log with no change.
- **FR-008**: The change MUST NOT add new log fields or new endpoints, and MUST NOT change the time limit value or the time when the platform cancels a run.
- **FR-009**: A failure to write the partial log MUST NOT replace the original exception, and the root entry MUST still be closed.

### Key Entities

- **Sequence run entry**: the execution log entry of one sequence run. It has a root summary, a status, an optional cancellation reason and time limit, detail items, and step outcomes. The step outcomes make the child nodes of the subtree.
- **Step record**: one detail item and step outcome per step that ran, with step id, label, type, outcome, and (where it applies) condition trace and wait details.
- **Command entry**: the entry of one command that a step ran. It is linked to the sequence run entry. The subtree shows it under the step that ran it.
- **Queue run segment**: the entry that holds the sequence runs of one queue run. Its subtree shows the sequence run entries with their step nodes.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: For a run that the platform cancels at its time limit after K steps ended, the run subtree has K step nodes (plus one node for each loop in progress), not 1 node.
- **SC-002**: 100% of the command nodes of steps that ended before the cancel use the step-level message form in the queue segment subtree. Only the command that was in progress at the cancel (at most one for each sequence run) can keep the form "Command '<name>' failure with N tracked step outcomes".
- **SC-003**: The root node of a cancelled run has the same message, status, cancellation reason, and time limit value as before this change.
- **SC-004**: All current tests of the execution log of runs that end normally pass with no change.
- **SC-005**: An author can find which loop repeated and how many passes it ran from the log of a cancelled run, with no count by hand.

## Assumptions

- The step records of a cancelled run use the same builder as a normal run, so the form is the same. Only the steps that ended before the cancel have records.
- A step that is in progress at the cancel (other than a `Loop` step) gets no record, because it has no outcome. The root message tells that the run was cancelled.
- The run of the issue uses linear steps (not the legacy flow graph). The legacy flow graph path gets the same rule, because it uses the same run result.
- No change to the web UI is necessary. The UI shows the subtree that the API returns. So no phone support statement is necessary.
