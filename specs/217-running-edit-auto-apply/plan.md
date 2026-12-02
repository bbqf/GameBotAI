# Implementation Plan: Running queue edits save at once and apply automatically

**Branch**: `217-running-edit-auto-apply` | **Date**: 2026-12-02 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/217-running-edit-auto-apply/spec.md`

## Summary

The desktop editor of a running queue keeps its edits in the page only, so they never get to the template or the
queue. This feature makes the desktop editor save each edit to the linked template at once (as the phone does), with
an 800 ms typing delay for text fields. Then the server applies the waiting template changes to each running queue
automatically, at the next point between two firing groups. The run loop does the apply at its operator gate
(feature 171). When the loop waits in an operator pause or a failure-policy pause, the request thread applies at once.
The notice on desktop and phone shows the progress and the result from a new `autoApply` object in the template-diff
response. The manual review of feature 171 stays for needs-upgrade and failed applies.

## Technical Context

**Language/Version**: C# 13 / .NET 9 (service); TypeScript 5 + React 18 (web UI)
**Primary Dependencies**: ASP.NET Core minimal APIs, `Microsoft.Extensions.Logging` source-generated log messages;
Vite, Vitest, React Testing Library, Playwright (e2e)
**Storage**: Unchanged. File-based template repository. All new state is in memory on `QueueRunHandle`.
**Testing**: xUnit (`tests/unit`, `tests/integration`, `tests/contract`); Vitest (`src/web-ui/src/**/__tests__`)
**Target Platform**: Windows service + browser UI (desktop and phone widths)
**Project Type**: Web service + web UI
**Performance Goals**: A desktop edit is in the template within 2 s after the last input (SC-001). An apply with no
firing in flight occurs within 5 s after the save (FR-006a). The extra check in the idle-hold poll is one lock read
each 250 ms. The template save does one list of queues (same as the upgrade endpoint today).
**Constraints**: Never interrupt a firing group (FR-006). All or none (FR-012). Keep the cycle position and the
consumed state of entries that did not change (FR-008).
**Scale/Scope**: A few queues for each template. Templates with tens of entries.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked
until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart,
tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature changes the web UI. Phone support level: **full**. The phone
already saves each edit at once. The shared `TemplateChangesNotice` shows the same new states on phone and desktop. The
feature follows docs/mobile-ui-principles.md (no new hover-only control, the notice uses `role="status"`).

| Gate | Result |
|---|---|
| I. Code quality | Pass. New code is in small units: `QueueAutoApplyService`, a register on the handle, one hook. The apply core is shared, not copied. Method names use CamelCase. |
| II. Testing | Pass. Plan has a failing test first for the defect (desktop edit does not save), unit tests for the register and the service, integration tests for the run loop apply and the endpoint, and Vitest tests for the hook, the editor, and the notice. |
| III. UX consistency | Pass. Same notice text on phone and desktop. Error texts tell the next step ("Review changes"). |
| IV. Performance | Pass. Goals above. The run loop hot path gets one lock read for each gate call. |
| V. Living docs | Pass with tasks: update `docs/architecture.md` (Last reviewed date), `docs/live-template-changes.md`, `CHANGELOG.md`, `specs/STATUS.md`, and the Status lines of specs 171 and 173 ("Implemented (iterated by 217)"). |
| VI. STE | Pass with a task: all new UI texts, log texts, comments, and docs in STE. |

Post-design re-check: Pass. No violation needs a justification.

## Project Structure

### Documentation (this feature)

```text
specs/217-running-edit-auto-apply/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   └── template-diff-auto-apply.md
├── checklists/
│   └── requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/GameBot.Service/
├── Services/QueueExecution/
│   ├── QueueRunHandle.cs              # + auto-apply request register and LastAutoApply
│   ├── QueueAutoApplyService.cs       # NEW: RequestForTemplate, TryApplyAtGateAsync
│   ├── QueueLiveApplyService.cs       # split ApplyAsync into ApplyCoreAsync + AutoApplyAsync
│   └── QueueExecutionService.cs       # gate apply in WaitAtOperatorGateAsync; idle-hold poll check
├── Endpoints/
│   ├── QueueTemplatesEndpoints.cs     # save and upgrade call RequestForTemplate
│   └── QueuesEndpoints.cs             # template-diff response gets autoApply
├── Contracts/...                      # QueueTemplateDiffResponse + AutoApplyResponse types
├── Swagger/...                        # schema and example of autoApply
└── Program.cs (or the DI setup file)  # register QueueAutoApplyService

src/web-ui/src/
├── services/queues.ts                           # QueueTemplateDiffDto.autoApply type
├── components/queues/
│   ├── useTemplateAutoSave.ts                   # NEW: debounce, one save at a time, state, flush, retry
│   ├── RunningQueueEditor.tsx                   # use the hook; new hint text; onSaveStateChange
│   ├── QueueTemplateControls.tsx                # templateOnly: no Save button, show the save state
│   ├── TemplateChangesNotice.tsx                # auto-apply texts
│   └── ReviewTemplateChangesDialog.tsx          # text: manual review for upgrade or failed apply
└── pages/QueuesPage.tsx                         # confirm on leave with a failed or running save

tests/unit/Queues/                 # register, auto-apply service, apply core
tests/integration/Queues/          # run loop gate apply, idle hold, operator pause, policy pause, endpoints
src/web-ui/src/**/__tests__/       # hook, editor, notice, phone notice

docs/live-template-changes.md, docs/architecture.md, CHANGELOG.md, specs/STATUS.md,
specs/171-*/spec.md and specs/173-*/spec.md (Status line)
```

**Structure Decision**: Use the current service and web UI layout. Add one service file and one hook file. Do not add
a project.

## Design notes for implementation

1. **Handle register** (data-model.md). Lock `_autoApplyLock`. `LastAutoApply` is set under the same lock.
2. **`QueueLiveApplyService.AutoApplyAsync(queueId, caller, ct)`**: resolve the context; if the template needs an
   upgrade, record `NeedsUpgrade`; if `TryEnterApply` fails, put back the request and return; compute a new diff; no
   differences → `NothingToApply`; select all keys; build, check, swap (same code as the manual path); record
   `Applied` or `Failed`; write a log line (new event ID, next free ID after 1136 in the queue range; check for
   conflicts with `grep EventId =`).
3. **`QueueAutoApplyService.RequestForTemplate(templateId)`**: list queues, keep those with `LinkedTemplateId ==
   templateId` and a live run. For each: if `handle.OperatorPause == Paused` or `handle.IsPolicyPaused` → call
   `AutoApplyAsync` at once (caller `OperatorPaused` or `PolicyPaused`); else `handle.RequestAutoApply(now)`.
   Note: a policy pause can start between the check and the request; the loop then applies at the next gate after
   the resume. This is acceptable.
4. **Run loop**: at the start of `WaitAtOperatorGateAsync`, if `handle.TakeAutoApplyRequest()` → `await
   AutoApplyAsync(queue.Id, RunLoopGate, ct)`. The next `PlanChangedSinceIterationStart()` check then sends the loop
   to a new iteration. In the idle-hold poll loop, `if (handle.AutoApplyRequested) break;` before the due check, with
   no back-out mark, so the normal hold end (foreground) runs and the loop reaches the gate. Also, before the loop
   takes a group at the top of an iteration, call the same gate check, so an apply also occurs when the loop goes
   from one iteration to the next with no group.
5. **Template endpoints**: after a successful write in `POST /api/queue-templates` and in the confirmed upgrade, call
   `RequestForTemplate`. Inject `QueueAutoApplyService` as a handler parameter.
6. **Diff response**: map `pending`, `requestedAt`, `sequenceRunning` (`handle.CurrentSequenceId != null`), and
   `lastResult` (state names in snake_case).
7. **Web hook** (research R-008). Keep the hook pure and testable with fake timers.
8. **Editor**: replace `handleSaveTemplate` with the hook. Call `schedule(rows, { immediate: true })` from
   `onToggleEnabled`, `onReorderAndReassign`, `onAdd`, `onRemove`; call `schedule(rows)` (800 ms) from the
   timer-time, relative-offset, timer-mode, and parameter-value handlers. New `RUNNING_EDIT_HINT`:
   "Changes save at once. They apply to the running queue after the current sequence."
9. **QueueTemplateControls** with `templateOnly`: do not show "Save to template". Show a `role="status"` line:
   "Saving…", "All changes saved.", or the error with a "Try again" button. Props: `saveState`, `onRetry`.
10. **Notice**: texts in data-model.md. Show the applied result for 10 s after `lastResult.at` (client clock), or until
    a new difference waits. Keep "Review changes" for needs-upgrade and failed only. The 10-second timer uses a
    state timeout, not a new poll.
11. **QueuesPage**: hold the editor save state; on Back, Settings, or a row click while `error` or `saving`, show
    `ConfirmDialog` with "Some edits are not saved. Leave the page?" and buttons "Leave" and "Stay".

## Complexity Tracking

No constitution violation. No entry.
