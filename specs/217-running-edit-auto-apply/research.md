# Research: Running queue edits save at once and apply automatically (217)

## R-001 Where the automatic apply runs

- **Decision**: On the server. A new service `QueueAutoApplyService` (in
  `src/GameBot.Service/Services/QueueExecution/`) gets a call from each template save. The run loop of
  `QueueExecutionService` does the apply at its operator gate (between two firing groups).
- **Rationale**: FR-010 needs the apply also when no page is open. The run loop already has a safe point between two
  firing groups: `WaitAtOperatorGateAsync` (feature 171). The manual apply of feature 171 already swaps the plan, and
  the loop already sees a new plan through `PlanChangedSinceIterationStart()`.
- **Alternatives considered**: (a) The client calls pause, waits, applies, and resumes. Rejected: it fails when the
  page closes, and two clients can fight. (b) A server pause + apply + resume with the operator pause register.
  Rejected: it shows a false "paused" state to the operator and it can end a pause that the operator asked for.

## R-002 How the loop learns that an apply waits

- **Decision**: A new register on `QueueRunHandle`: `RequestAutoApply(DateTimeOffset at)`, `AutoApplyRequested`,
  `TakeAutoApplyRequest()` (read and clear in one step, under a lock). Many saves set one flag (FR-013). The apply reads
  the latest template when it runs.
- **Rationale**: Same pattern as the other in-memory registers of the handle. A flag gives coalescing for free.

## R-003 The safe points of the apply

The apply runs only where no firing group is in flight.

| Run state | Who applies | When |
|---|---|---|
| Runs a firing group | The run loop | At the next call of `WaitAtOperatorGateAsync` (start of the next group). |
| Between groups, no hold | The run loop | At the next call of `WaitAtOperatorGateAsync`. |
| Idle hold (feature 073, waits for a timer) | The run loop | The hold poll (250 ms) sees `AutoApplyRequested` and ends the hold early, with no back-out mark. The loop then gets to the gate, applies, and computes the next due firing again. If nothing is due, it enters a new hold. |
| Operator state "pausing" | The run loop | At the gate, before it enters the pause wait. Then the pause takes effect as usual. |
| Operator state "paused" (loop waits in the gate) | `QueueAutoApplyService` | At once, on the request thread. No firing is in flight. |
| Failure-policy pause (loop waits at the loop top) | `QueueAutoApplyService` | At once, on the request thread. No firing is in flight. |
| Liveness hold (feature 106) | The run loop | The hold goes back through the gate before the next firing. |

- **Accepted cost**: An idle hold that ends for an apply brings the game to the front. A new hold can then send it
  back again. This occurs one time for each apply, so the cost is accepted.
- **Rationale**: FR-006, FR-006a, FR-009. The 250 ms poll of the idle hold gives the 5-second limit of FR-006a.
- **Gate placement check**: `FireGroupAsync` calls `WaitAtOperatorGateAsync` and then `PlanChangedSinceIterationStart()`.
  An apply in the gate changes the plan version, so the group returns null and the loop starts a new iteration with
  the new plan. This is the same path as a manual apply after a resume.

## R-004 One apply core for manual and automatic apply

- **Decision**: Split `QueueLiveApplyService.ApplyAsync` into a private core
  `ApplyCoreAsync(context, Func<TemplateDiffResult, IReadOnlyCollection<string>> select, string? baseToken, bool requirePaused)`.
  The manual path keeps its checks (`requirePaused: true`, the token check). A new public method
  `AutoApplyAsync(string queueId, AutoApplyCaller caller, CancellationToken ct)` selects all difference keys of a new
  diff, and it does not check the token or the operator pause (the caller guarantees the safe point).
- **Rationale**: FR-007, FR-008, FR-012: the same all-or-none build and checks as feature 171. The edge case "another
  client saved between read and apply" goes away, because the automatic apply reads and applies under one apply lock.

## R-005 The result register

- **Decision**: `QueueRunHandle.LastAutoApply` (record `AutoApplyResult(DateTimeOffset At, AutoApplyState State,
  int AppliedCount, IReadOnlyList<string> Errors)`), with states `Applied`, `NothingToApply`, `NeedsUpgrade`, `Failed`.
  The template-diff response gets a new object `autoApply` (see contracts). The notice reads it at its 5-second poll.
- **Rationale**: The notice already polls `GET /api/queues/{id}/template-diff` on desktop and phone (FR-014, FR-018).
  No new poll and no new endpoint.

## R-006 Apply lock busy (a manual apply runs)

- **Decision**: When `TryEnterApply` fails, the automatic apply puts the request flag back and tries at the next gate.
  It records nothing.

## R-007 Which saves set the request

- **Decision**: `POST /api/queue-templates` (save, also overwrite) and `POST /api/queue-templates/{id}/upgrade`
  (real call, not dry run). After a successful write, the endpoint calls
  `QueueAutoApplyService.RequestForTemplate(templateId)`. That method finds each queue whose `LinkedTemplateId` is the
  template and that has a live run (`IQueueRunRegistry`, `IQueueRuntimeStore`), and sets the request (or applies at
  once, R-003).
- **Rationale**: These are the only writes of a template. The phone and the desktop both use the save endpoint.

## R-008 Desktop auto-save

- **Decision**: A hook `useTemplateAutoSave` in `src/web-ui/src/components/queues/useTemplateAutoSave.ts`.
  - `schedule(rows, { immediate })`: a switch, an order change, an add, or a remove saves at once; a text, number, or
    time field waits 800 ms after the last input (FR-002).
  - One save at a time. A change during a save waits, and the hook sends the latest rows after the save (no lost edit,
    no out-of-order write).
  - State: `idle | waiting | saving | saved | error` plus the error text (FR-003). On error the rows stay; `retry()`
    sends them again.
  - `flush()`: sends a waiting save at once. The editor calls it on unmount (FR-004).
  - A `beforeunload` listener warns while the state is `saving`, `waiting`, or `error`.
- **Client validation (FR-004a)**: Before a save, the hook checks each row: a Timer entry needs a time of day or a
  relative offset. For a changed row that fails, the hook sends the last saved version of that row. A new row that
  fails stays out of the save until it is valid. The hook reports the field error in both cases.
- **Connection lost (FR-004c)**: The hook gets the connection state. While it is `lost`, the hook keeps the rows and
  sends nothing. When the state goes back to `online`, it sends the latest rows at once. Server field errors (400 with issues) show as the error
  text, and the edit stays.
- **Rationale**: Same save call as the phone (`saveQueueTemplate` with `overwrite: true`). After each save the editor
  shows the saved template (`showTemplate`), so the IDs of new entries stay (FR-004b).

## R-009 In-app leave with a failed save

- **Decision**: `RunningQueueEditor` reports its save state to `QueuesPage` through a new prop
  `onSaveStateChange(state)`. When the operator clicks Back, Settings, or another queue while the state is `error` or
  `saving`, `QueuesPage` shows a `ConfirmDialog`: "Some edits are not saved. Leave the page?" On `waiting`, the editor
  flush on unmount is enough.

## R-010 Docs

- **Decision**: Update `docs/live-template-changes.md` (main flow), `docs/architecture.md` (the new service and the
  register), and `docs/mobile-ui-principles.md` only where it names the manual review as the normal path. Add a
  `CHANGELOG.md` entry and a `specs/STATUS.md` line.
