# Tasks: Running queue edits save at once and apply automatically

**Input**: Design documents from `specs/217-running-edit-auto-apply/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/template-diff-auto-apply.md, quickstart.md

**Tests**: Requested by the spec (user input item 4, constitution Principle II). Write each test first and make sure
that it fails before the implementation task.

**Language**: Write all new comments, UI texts, log texts, docs, and the changelog in STE (constitution Principle VI).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependency on an incomplete task)
- **[Story]**: US1 (desktop auto-save), US2 (automatic apply), US3 (progress and result in the notice)

---

## Phase 1: Setup

- [X] T001 Run the current test suites to get a green baseline: `dotnet test C:\src\GameBot\GameBot.sln` and `npm test` in `C:\src\GameBot\src\web-ui`. Record any failure that exists before this feature, and fix it on this branch (constitution release-blocker rule).

---

## Phase 2: Foundational (blocks US2 and US3)

- [X] T002 [P] Write unit tests for the auto-apply register in `tests/unit/Queues/QueueRunHandleAutoApplyTests.cs`: `RequestAutoApply` sets the flag and keeps the first time; `TakeAutoApplyRequest` returns true one time and clears the flag; `PutBackAutoApplyRequest` sets it again; `LastAutoApply` is null at first and keeps the last record.
- [X] T003 Add the auto-apply register to `src/GameBot.Service/Services/QueueExecution/QueueRunHandle.cs` (data-model.md): lock `_autoApplyLock`, `AutoApplyRequested`, `AutoApplyRequestedAt`, `RequestAutoApply(at)`, `TakeAutoApplyRequest()`, `PutBackAutoApplyRequest(at)`, `LastAutoApply` with a setter method `RecordAutoApply(AutoApplyResult)`. Add the records `AutoApplyResult(DateTimeOffset At, AutoApplyState State, int AppliedCount, IReadOnlyList<string> Errors)`, the enum `AutoApplyState { Applied, NothingToApply, NeedsUpgrade, Failed }`, and the enum `AutoApplyCaller { RunLoopGate, OperatorPaused, PolicyPaused }` in the same file or in a new file `src/GameBot.Service/Services/QueueExecution/AutoApplyResult.cs`. T002 passes.
- [X] T004 Write unit tests in `tests/unit/Queues/QueueLiveApplyServiceAutoApplyTests.cs` for `QueueLiveApplyService.AutoApplyAsync` (follow the setup of the current `QueueApplyTemplateEndpointTests` / `QueueLiveApplyBuilderTests` for fakes): (a) applies all differences, schedule differences included, with no operator pause and no token, and the plan version goes up by 1; (b) no differences → `NothingToApply`, plan unchanged; (c) template needs upgrade → `NeedsUpgrade`, plan unchanged; (d) a sequence that does not exist → `Failed` with the error text, plan unchanged; (e) apply lock busy (`TryEnterApply` already taken) → request put back, no record; (f) each result is in `handle.LastAutoApply`.
- [X] T005 Refactor `src/GameBot.Service/Services/QueueExecution/QueueLiveApplyService.cs` (research R-004): move the build, check, and swap of `ApplyAsync` into a private `ApplyCoreAsync`. Keep the manual `ApplyAsync` behavior and its statuses unchanged (the tests in `tests/integration/Queues/QueueApplyTemplateEndpointTests.cs` must stay green). Add `AutoApplyAsync(string queueId, AutoApplyCaller caller, CancellationToken ct)`, which returns the `AutoApplyResult` (or null when the lock was busy) and records it on the handle. Add a source-generated log message with a new free event ID (find the used IDs with a search for `EventId =` in `src/GameBot.Service`): "Queue {QueueId} got {Count} template changes automatically ({Caller}, plan version {PlanVersion})" and one for a failure: "Queue {QueueId} could not get the template changes automatically: {Errors}". T004 passes.
- [X] T006 Create `src/GameBot.Service/Services/QueueExecution/QueueAutoApplyService.cs` (plan design note 3): `RequestForTemplateAsync(string templateId, CancellationToken ct)` and `TryApplyAtGateAsync(QueueRunHandle handle, CancellationToken ct)` (takes the request and calls `AutoApplyAsync` with `RunLoopGate`). Register it as a singleton in `src/GameBot.Service/GameBotServiceSetup.cs` next to `QueueLiveApplyService` (line ~371).
- [X] T007 [P] Write unit tests in `tests/unit/Queues/QueueAutoApplyServiceTests.cs`: a queue linked to the template with a live run and no pause gets the request; a queue in operator state "paused" gets the apply at once and stays paused; a policy-paused queue gets the apply at once and stays policy-paused; a queue that is not running, or that is linked to another template, gets nothing; two running queues on the same template both get the request.

**Checkpoint**: The register and the apply core work. The run loop and the endpoints do not use them yet.

---

## Phase 3: User Story 1 - A desktop edit of a running queue saves at once (Priority: P1) 🎯 MVP

**Goal**: Each desktop edit of a running queue goes to the linked template with no click (FR-001 to FR-005, FR-017).

**Independent Test**: Open a running queue with a linked template on the desktop, disable one entry, reload the page: the entry is disabled in the template.

### Tests for User Story 1 (write first, make sure that they fail)

- [X] T008 [P] [US1] Write the failing defect test in `src/web-ui/src/components/queues/__tests__/RunningQueueEditor.autoSave.test.tsx`: render `RunningQueueEditor` for a running queue with a linked template (mock `getQueueTemplate`, `saveQueueTemplate`, `getQueueMonitor`), toggle the enable switch of an entry, and expect one `saveQueueTemplate` call with the entry disabled and `overwrite: true`, with no click on a save button. Add: a parameter change sends no save before 800 ms and one save after 800 ms (fake timers); an order change, an add, and a remove save at once; "Save to template" is not in the document; the hint text is the new `RUNNING_EDIT_HINT`.
- [X] T009 [P] [US1] Write tests for the hook in `src/web-ui/src/components/queues/__tests__/useTemplateAutoSave.test.ts` (fake timers, `renderHook`): immediate save; 800 ms delay that restarts on each input; one save at a time and the latest rows go after the save in flight; state goes `waiting` → `saving` → `saved`; on a rejected save the state is `error` with the message, and `retry()` sends the same rows; `flush()` sends a waiting save at once; a changed Timer row with no time of day and no relative offset gives a field error and the save sends the last saved version of that row, while other rows still save; a new row that is not valid stays out of the save until it is valid (FR-004a); with the connection state `lost`, no save goes, and the latest rows go when the state is `online` again (FR-004c); `beforeunload` gets `preventDefault` while the state is `saving`, `waiting`, or `error`.
- [X] T010 [P] [US1] Write tests in `src/web-ui/src/pages/__tests__/QueuesPage.runningEdit.spec.tsx` (extend the current file): with a failed save, a click on Back shows the dialog "Some edits are not saved. Leave the page?"; "Stay" keeps the editor; "Leave" closes it. With the state `saved`, Back leaves with no dialog.

### Implementation for User Story 1

- [X] T011 [US1] Create `src/web-ui/src/components/queues/useTemplateAutoSave.ts` (research R-008, data-model "TemplateSaveState"). Input: the template name, a save function, and the connection state (FR-004c). Validation and new-row rule: FR-004a and research R-008. Output: `{ state, error, schedule(rows, { immediate }), flush(), retry() }`. The save calls `saveQueueTemplate({ name, entries: buildTemplateSaveEntries(rows), overwrite: true })` and passes the saved template to an `onSaved(template)` callback. Default delay: 800 ms (export it as `AUTO_SAVE_DELAY_MS`). T009 passes.
- [X] T012 [US1] Change `src/web-ui/src/components/queues/RunningQueueEditor.tsx`: remove `handleSaveTemplate`; use the hook; call `schedule(..., { immediate: true })` from `onToggleEnabled`, `onReorderAndReassign`, `onAdd`, `onRemove`; call `schedule(...)` with the delay from `onTimerTimeChange`, `onTimerModeChange`, `onTimerRelativeOffsetChange`, `onParameterValuesChange`; after each save call `showTemplate(saved)` when the entry count is the same (keeps entry IDs, FR-004b) and call `onTemplateSaved`; call `flush()` on unmount; pass the `connectionState` prop of the editor to the hook; add the prop `onSaveStateChange?: (state) => void`; set `RUNNING_EDIT_HINT` to "Changes save at once. They apply to the running queue after the current sequence." (FR-017). Update the doc comment of the component (it says that the run does not change until the operator pauses, reviews, and applies). T008 passes.
- [X] T013 [US1] Change `src/web-ui/src/components/queues/QueueTemplateControls.tsx`: with `templateOnly`, do not show "Save to template"; add props `saveState?: TemplateSaveState` and `onRetry?: () => void`; show a `role="status"` line: "Saving…" (`waiting` or `saving`), "All changes saved." (`saved`), or the error text and a "Try again" button (`error`). Keep the stopped-queue behavior unchanged. Update the doc comment of `templateOnly`.
- [X] T014 [US1] Change `src/web-ui/src/pages/QueuesPage.tsx`: hold the save state from `onSaveStateChange` of `RunningQueueEditor`; wrap `closeForms`, `openSettings`, and the row open (`openEdit`) of a running detail in a guard that shows a `ConfirmDialog` ("Some edits are not saved. Leave the page?", confirm "Leave", cancel "Stay") when the state is `error` or `saving`. T010 passes.
- [X] T015 [US1] Update the current tests that click "Save to template" on a running queue, for example `src/web-ui/src/pages/__tests__/QueuesPage.runningEdit.spec.tsx` and any test that finds `RUNNING_EDIT_HINT` or the old text "Changes to the sequences apply to the next run." (search `src/web-ui/src` and `src/web-ui/tests/e2e`). Run `npm test` in `src/web-ui`; all tests pass.

**Checkpoint**: The desktop saves each edit. The current manual notice and review show the waiting changes (same as the phone today).

---

## Phase 4: User Story 2 - Saved changes apply to the running queue automatically (Priority: P1)

**Goal**: After a save, the server applies the waiting changes at the next point between two firing groups (FR-006 to FR-013, FR-016).

**Independent Test**: Start a queue with a linked template. While a sequence runs, save a template change. When the sequence ends, the run plan has the change, the operator pause state stayed "none", and the run continues.

### Tests for User Story 2 (write first, make sure that they fail)

- [X] T016 [P] [US2] Write integration tests in `tests/integration/Queues/QueueAutoApplyRunLoopTests.cs` (use the harness of `tests/integration/Queues/QueueApplyTemplateEndpointTests.cs` and `SelfRescheduleRunIntegrationTests.cs`): (a) save the template through `POST /api/queue-templates` while a sequence runs; the running sequence completes; the next group uses the new plan; `operatorPause` stays `none`; (b) save while the run is in an idle hold (feature 073); the apply occurs within 5 s and the next due firing is computed again; (c) save while the operator state is `pausing`; the apply occurs at the gate, then the state becomes `paused`; (d) save while `paused`; the apply occurs at once and the state stays `paused`; (e) save while a failure-policy pause is in force; the apply occurs and the policy pause stays; (f) three saves before the gate give one apply with the latest template; (g) a template that needs an upgrade is not applied, and `lastResult.state` is `needs_upgrade`; (h) the upgrade endpoint with `confirm=true` also requests an apply; (i) a request waits while a sequence runs, and the operator then asks for a pause: at the gate the automatic apply runs first, then the state becomes `paused`, and `GET /api/queues/{id}/template-diff` returns no differences (the manual review has nothing to apply); (j) a stop of the queue while a request waits: no apply occurs and no error is logged.

### Implementation for User Story 2

- [X] T017 [US2] Change `src/GameBot.Service/Services/QueueExecution/QueueExecutionService.cs`: inject `QueueAutoApplyService` (optional constructor parameter with a null default, so the current test constructors still compile, or follow the injection pattern of the other optional services such as `_liveness`); at the start of the local function `WaitAtOperatorGateAsync`, call `TryApplyAtGateAsync(handle, ct)` before the gate wait; in the idle-hold poll loop (the `while (true)` loop near the `handle.OperatorPauseRequested` check), add `if (handle.AutoApplyRequested) break;` before the due check, with no `MarkGameBackedOut`, so that the hold ends and the loop gets to the gate; make sure that the top of each loop iteration also calls the gate check (it already calls `WaitAtOperatorGateAsync` at the top of each iteration per its comment; confirm it). Write the comments in STE.
- [X] T018 [US2] Change `src/GameBot.Service/Endpoints/QueueTemplatesEndpoints.cs`: add `QueueAutoApplyService` as a handler parameter of `MapPost("")` (save) and of `MapPost("{id}/upgrade")`; after a successful write (not on a dry run, not on a refusal), call `await autoApply.RequestForTemplateAsync(templateId, ct)`. The response bodies do not change. T016 passes.
- [X] T019 [US2] Run `dotnet test C:\src\GameBot\GameBot.sln`. All tests pass, the old feature 171 tests included.

**Checkpoint**: Edits from phone and desktop get to the running queue with no operator action.

---

## Phase 5: User Story 3 - The operator sees the apply progress and the result (Priority: P2)

**Goal**: The notice on desktop and phone shows waiting, applied, needs upgrade, and failed states (FR-014, FR-015, FR-018).

**Independent Test**: Save a change while a sequence runs: the notice says "Changes apply after the current sequence." After the sequence: "1 change applied to the running queue." for 10 s.

### Tests for User Story 3 (write first, make sure that they fail)

- [X] T020 [P] [US3] Write a contract test in `tests/contract/` (follow the current template-diff contract tests, if any; else add `tests/contract/Queues/TemplateDiffAutoApplyContractTests.cs`): the 200 response of `GET /api/queues/{id}/template-diff` has `autoApply` with `pending`, `requestedAt`, `sequenceRunning`, `lastResult` (null before the first apply; then `state`, `at`, `appliedCount`, `errors`) as in `contracts/template-diff-auto-apply.md`.
- [X] T021 [P] [US3] Write tests in `src/web-ui/src/components/queues/__tests__/TemplateChangesNotice.autoApply.test.tsx` (mock `getTemplateDiff`, fake timers): `pending` + `sequenceRunning` → "Changes apply after the current sequence."; `pending` with no sequence → "Changes apply now."; `lastResult.state = applied`, `appliedCount = 2`, no difference waits → "2 changes applied to the running queue." and the text goes away after 10 s; a new waiting difference removes the applied text at once; `needsUpgrade` → the current upgrade text and "Review changes"; `lastResult.state = failed` and a difference waits → "The changes could not be applied: <error>." and "Review changes"; no "Review changes" button while `pending` and no failure.
- [X] T022 [P] [US3] Extend `src/web-ui/src/components/queues/__tests__/PhoneQueuesView.test.tsx`: a running queue with a `pending` auto apply shows the same notice text on the phone detail (SC-005).

### Implementation for User Story 3

- [X] T023 [US3] Add the contract types in `src/GameBot.Service/Contracts/Queues/QueueApplyTemplateContracts.cs`: `AutoApplyStatusResponse { Pending, RequestedAt, SequenceRunning, LastResult }` and `AutoApplyResultResponse { At, State, AppliedCount, Errors }`, and the property `AutoApply` on `QueueTemplateDiffResponse`. Map them in the `template-diff` handler in `src/GameBot.Service/Endpoints/QueuesEndpoints.cs` (state names: `applied`, `nothing_to_apply`, `needs_upgrade`, `failed`; `sequenceRunning` from `handle.CurrentSequenceId != null`). To read the handle, add a method on `QueueLiveApplyService` or `QueueAutoApplyService` that returns the auto-apply snapshot for a queue ID. Add the schema description and an example to the Swagger filter that documents the template-diff response (search `src/GameBot.Service/Swagger` for `QueueTemplateDiffResponse` or `template-diff`). T020 passes.
- [X] T024 [US3] Add the client type in `src/web-ui/src/services/queues.ts`: `autoApply?: { pending: boolean; requestedAt: string | null; sequenceRunning: boolean; lastResult: { at: string; state: 'applied' | 'nothing_to_apply' | 'needs_upgrade' | 'failed'; appliedCount: number; errors: string[] } | null }` on `QueueTemplateDiffDto`.
- [X] T025 [US3] Change `src/web-ui/src/components/queues/TemplateChangesNotice.tsx` (data-model "notice state"): keep the auto-apply data in the state; show the texts of T021; show "Review changes" only for needs-upgrade and failed; show the applied text for 10 s after `lastResult.at` with a `setTimeout` (no new poll), and hide it when a new difference waits; keep `role="status"`. Update the component doc comment. Update the existing `src/web-ui/src/components/queues/__tests__/TemplateChangesNotice.test.tsx` where it expects "Review changes" for a plain waiting change. T021 and T022 pass.
- [X] T026 [US3] Change `src/web-ui/src/components/queues/ReviewTemplateChangesDialog.tsx`: set `REVIEW_EXPLANATION` to "Changes usually apply automatically. Use this review when the automatic apply cannot apply them. Pause the queue, then apply the changes that you select." Update the component doc comment. Update `src/web-ui/src/components/queues/__tests__/ReviewTemplateChangesDialog.test.tsx` if it checks the old text.

**Checkpoint**: All three stories work on desktop and phone.

---

## Phase 6: Polish & Cross-Cutting Concerns

- [X] T027 [P] Update `docs/live-template-changes.md`: the running editor saves at once on desktop and phone; the server applies the changes automatically at the next point between two firing groups; the table of safe points (research R-003); the manual review stays for needs-upgrade and failed applies. STE.
- [X] T028 [P] Update `docs/architecture.md`: `QueueAutoApplyService`, the auto-apply register on `QueueRunHandle`, the `autoApply` object of the template-diff response, and that the template save and upgrade endpoints request an automatic apply. Refresh the "Last reviewed" date to 2026-12-02. STE.
- [X] T029 [P] Check `docs/mobile-ui-principles.md` for text that names the manual review as the normal path for a running-queue edit, and change it to the automatic apply. STE.
- [X] T030 [P] Set the `**Status**:` line of `specs/217-running-edit-auto-apply/spec.md` to `Implemented`. Set the Status lines of `specs/171-live-template-changes/spec.md` and `specs/173-queues-ui-cleanup/spec.md` to `Implemented (iterated by 217)` (keep any earlier "iterated by" numbers). Add a 217 line to `specs/STATUS.md` and update the 171 and 173 lines to match.
- [X] T031 [P] Add a `CHANGELOG.md` entry: desktop edits of a running queue save at once, and the server applies template changes to running queues automatically between sequences. STE.
- [X] T032 Run the full checks: `dotnet build C:\src\GameBot\GameBot.sln -warnaserror` (or the build command that CI uses, see `.github/workflows/`), `dotnet test C:\src\GameBot\GameBot.sln`, and in `C:\src\GameBot\src\web-ui`: `npm run lint`, `npm run typecheck` (if the script exists), `npm test`. Fix every failure on this branch.
- [X] T033 (not done: the manual checks need a device and a browser session; the unit, integration, and web UI tests cover the same flows) Do the checks of `specs/217-running-edit-auto-apply/quickstart.md` that a test does not cover, where the environment permits; else record that they were not done.

---

## Dependencies & Execution Order

- **Setup (T001)** → **Foundational (T002–T007)**.
- **US1 (T008–T015)** depends on Setup only. It does not need the Foundational phase. It can start in parallel with Phase 2.
- **US2 (T016–T019)** depends on Phase 2.
- **US3 (T020–T026)** depends on Phase 2 (the register). T025 also works without US2, because it reads only the response.
- **Polish (T027–T033)** after all stories.

Within a phase: the tests first (they must fail), then the implementation tasks in ID order. T003 before T005; T005 before T006; T011 before T012; T012 before T013 and T014; T023 before T024 and T025.

## Parallel Examples

- Phase 2: T002 and T004 (different test files) in parallel; then T003, then T005, then T006 and T007.
- US1: T008, T009, T010 in parallel (different test files).
- US3: T020, T021, T022 in parallel.
- Polish: T027 to T031 in parallel.

## Implementation Strategy

1. MVP: Phase 1 + US1. This fixes the defect: the desktop edit gets to the template, and the current manual review then works as on the phone.
2. Phase 2 + US2: the automatic apply on the server.
3. US3: the notice texts.
4. Polish: docs, status lines, changelog, full checks.
