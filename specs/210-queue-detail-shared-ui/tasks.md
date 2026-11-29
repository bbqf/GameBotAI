# Tasks: Move the queue detail and edit pages to the shared UI components

**Input**: Design documents from `specs/210-queue-detail-shared-ui/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/queue-detail-layout.md, quickstart.md

**Tests**: The spec asks for tests (FR-032).

**Paths**: Source paths are relative to `src/web-ui/` unless they start with `docs/` or `specs/`.

**Rules for each task**: Use only theme tokens in new CSS. Put each hover rule inside `@media (hover: hover)`. Write all comments and UI text in STE. Do not remove a behavior check from a test; change only the flow (open "Settings"; "Edit <name>" then Apply), names, selectors, texts, and layout checks. Edit UTF-8 files with the Edit or Write tool, not with PowerShell `Set-Content`. All API calls and payloads stay; after each phase the payload tests must pass.

## Format: `[ID] [P?] [Story] Description`

---

## Phase 1: Setup

- [X] T001 Run `npm --prefix "C:\src\GameBot\src\web-ui" test`, `npm --prefix "C:\src\GameBot\src\web-ui" run lint`, `npm --prefix "C:\src\GameBot\src\web-ui" run build`, and `npx --prefix "C:\src\GameBot\src\web-ui" tsc --noEmit -p "C:\src\GameBot\src\web-ui"` before any change. Record the results in the implementation notes.
- [X] T002 Search `src/` and `tests/e2e/` for the parts that this feature removes or renames: "Back to list", "Edit Queue", "Create Queue", "Monitor:", "live monitor", "← Back", "›", `btn-secondary`, `btn-primary`, `className="btn`, `FormActions`, `badge-info`, `badge-muted`, `badge-param`, `queue-template-row`, `queue-section-label`, `queue-template-section`, `entry-settings-panel`, `phone-queue-detail__back`, `phone-entry-page__back`, `phone-entry-page__dialog`, `phone-schedule-row__chevron`, `monitor-badge`, "Queue created successfully.", "Queue updated successfully.", the gear button names ("Entry settings", "Settings for"), and `type="checkbox"` in `QueueForm.tsx`. Keep the list in the implementation notes; T031 and T032 use it.
- [X] T003 Read the 29 test files of research.md R6 and list in the implementation notes which flows each one uses (the inline form, the gear panel, the monitor box, the phone back buttons). T028 and T029 use this list.

---

## Phase 2: Foundational

- [X] T004 Add `operatorPause === 'pausing'` → `{ state: 'paused', text: 'Pausing' }` to `src/components/queues/queueStatus.ts` and a test.
- [X] T005 Create `src/components/queues/queueSummary.ts` with `queueSummaryRows(detail, { running, phone })` and `entryDetailLine(...)` per data-model.md, and `src/components/queues/__tests__/queueSummary.test.ts` (each row value for on/off states, running-only rows, the phone rows; each part of the detail line and each entry state).
- [X] T006 Create `src/components/queues/QueueSummaryCard.tsx` (the `ui-kv` card "Queue"; `NotLiveBadge` for not live) and a test.
- [X] T007 Create `src/components/queues/NowRunningCard.tsx` per plan.md ("Now running card") from the `QueueMonitor` render (keep the logic and test ids; `QueueMonitor` renders the card or becomes it). Update `src/components/queues/__tests__/QueueMonitor.test.tsx` for the card texts (keep each state check).
- [X] T008 Run the unit tests and lint.

---

## Phase 3: User Story 1 - See a stopped queue on its detail page (Priority: P1)

**Goal**: The desktop detail page with the header, the Sequences card, and the right column.

**Independent Test**: contract D-01 to D-05, D-12.

- [X] T009 [US1] Change `src/components/queues/SchedulingSequenceCard.tsx` to the 56 px entry row per plan.md ("Sequences card and entry rows"): handle icon, `Toggle`, text with the detail line, run next, Edit, the menu (Move to <group>, Remove). Remove the badges and the gear button. Keep the test ids.
- [X] T010 [US1] Change `src/components/queues/SchedulingArea.tsx` and `QueueSchedulingAreas.tsx` to one card with titled sections and the drop zone "Drop a sequence here."; keep the dnd-kit setup and droppable ids; the add row with the shared `Button`.
- [X] T011 [US1] Change `src/components/queues/QueueTemplateControls.tsx` to the Template card per plan.md ("Template card"): `ui-kv` "Linked to", the upgrade notice, "Save to template" and "Load…" as `Button`, the confirmations as `ConfirmDialog`, the result message.
- [X] T012 [US1] Create `src/components/queues/QueueDetail.tsx` per plan.md ("Desktop detail") and use it in `src/pages/QueuesPage.tsx` with the view state of plan.md ("View state"). Add the Remove `ConfirmDialog`. Remove "← Back to list", "Edit Queue", "Monitor: <name>", and the inline `QueueForm` from the detail view.
- [X] T013 [P] [US1] Add unit tests (new file `src/pages/__tests__/QueuesPage.detail.spec.tsx`): the header per state (stopped / running / pausing / paused); the menu items per state (with and without template and game); the summary card values; the group order and the drop zone text; the entry row parts and detail line; Move to <group> calls the reassign; Remove asks and calls the remove.

---

## Phase 4: User Story 2 - Edit an entry in the side panel (Priority: P1)

**Goal**: Edit opens the side panel with a draft; Apply writes it.

**Independent Test**: contract D-06, D-07.

- [X] T014 [US2] Change `src/components/queues/EntrySettingsPanel.tsx` to fields only (shared `Button`, no outer inline layout; keep labels and test ids).
- [X] T015 [US2] Create `src/components/queues/EntryEditPanel.tsx` per plan.md ("Entry side panel") and use it in the stopped detail (owner: the page) and in `RunningQueueEditor.tsx` (owner: the running editor). Add the `queue-detail--with-panel` rule to the queue CSS.
- [X] T016 [P] [US2] Add unit tests: Edit opens "Edit <name>" with the fields; Apply with a timer moves the entry to Scheduled and calls the same callbacks as the inline edit did; Apply of parameter values calls `onParameterValuesChange`; Cancel / Escape / close keep the entry; the row is selected while open. Update `EntrySettingsPanel.test.tsx`, `SchedulingSequenceCard.settings.test.tsx`, `QueueSchedulingAreas.openState.test.tsx`, `QueueSchedulingAreas.parameters.test.tsx`, and `EditorIconButtons.test.tsx` to the panel flow.

---

## Phase 5: User Story 3 - Change the queue settings on the settings page (Priority: P1)

**Goal**: One form page for Settings and New queue.

**Independent Test**: contract D-08 to D-10.

- [X] T017 [US3] Change `src/components/queues/QueueForm.tsx` per plan.md ("Settings form page"): 3 cards, `Toggle` instead of checkboxes, dependent fields shown only when on, the Game select in the General card (edit mode; move the `QueueGameControls` link behavior), no actions, no slots for template and game.
- [X] T018 [US3] Create `src/components/queues/QueueSettingsPage.tsx` and use it in `src/pages/QueuesPage.tsx` for "Settings" and "Create queue" per plan.md (save flow, messages "Queue created." / "Queue updated.", the running hint, the unsaved prompt). "Unlink game" goes into the detail menu.
- [X] T019 [P] [US3] Update `src/components/queues/__tests__/QueueForm.test.tsx` and the QueuesPage tests that use the form (T003 list) for the page flow; keep each payload check. Add tests: the toggles show and hide their fields; the create and update payloads equal the current ones (all members); the running hint; "New queue" has no Game field and an editable Emulator; the unsaved prompt on back with a changed field; the Game link call and the Unlink menu call.

---

## Phase 6: User Story 4 - See and control a running queue (Priority: P2)

**Goal**: The running header actions, the Now running card, the entry states.

**Independent Test**: contract D-11.

- [X] T020 [US4] Change `src/components/queues/QueuePauseControls.tsx` to render one shared `Button` with the current texts and calls (header and phone footer use). Use it in the running header with "Stop" (danger outline).
- [X] T021 [US4] Change `src/components/queues/RunningQueueEditor.tsx` to the running Template card and the entry rows with the entry states; the running entry row class; the hint "Changes to the sequences apply to the next run.". Keep `RunNextButton` rules and messages.
- [X] T022 [P] [US4] Update `QueuesPage.monitor.spec.tsx`, `QueuesPage.runningEdit.spec.tsx`, `RunningQueueEditor.test.tsx`, `RunNextButton.test.tsx`, and `QueuesPage.activity.spec.tsx` for the new layout; add tests: the running header (Pause / Resume / Pausing, Stop); the Now running card above the Sequences card; "Back to editor" shows the detail page of the stopped queue; entry state texts; the running entry row class.

---

## Phase 7: User Story 5 - The same cards on the phone (Priority: P2)

**Goal**: The phone detail and entry page with the app bar back arrow, cards, and footer bars.

**Independent Test**: contract P-01 to P-04.

- [X] T023 [US5] Add the phone title and back for the queue detail and the entry page to `src/App.tsx` and `src/components/queues/PhoneQueuesView.tsx` per plan.md ("Phone"); keep the history rules and the leave guard.
- [X] T024 [US5] Change the detail of `PhoneQueuesView.tsx` per plan.md: chip line, `NowRunningCard`, the Sequences card with 64 px rows and the `open` icon, `QueueSummaryCard` (phone rows), `FooterBar` with Start or Pause/Resume and Stop. Remove "← Back" and "›".
- [X] T025 [US5] Change `src/components/queues/PhoneEntryPage.tsx` per plan.md: the Schedule card, the parameter values card with shared buttons, `FooterBar` Cancel / Save, the `ConfirmDialog` leave prompt.
- [X] T026 [P] [US5] Update `PhoneQueuesView.test.tsx`, `PhoneQueuesView.entry.test.tsx`, `PhoneEntryPage.test.tsx`, `src/__tests__/App.phone.test.tsx`, `App.phoneHistory.test.tsx`, `PhoneEntryNavigation.test.tsx`, `PhoneQueuesView.taps.test.tsx`, and `QueueActivity.parity.test.tsx` for the app bar back, the cards, and the footer; add tests: the app bar title is the queue name, then the entry name; the footer actions per state; the leave dialog texts and buttons.

---

## Phase 8: Browser tests

- [X] T027 Extend `tests/e2e/helpers/queuesMock.ts` per the feature description: a queue detail with entries in 3 groups (one with parameter overrides, one off, one timer), a linked template (`GET` of the template and its entries), a game, a monitor snapshot (current, up next, run start, device), entry states, the pause and stop calls, and the queue update and create calls. Keep the current exports and defaults so the list tests still pass.
- [X] T028 Create `tests/e2e/queue-detail-layout.spec.ts` (project `chromium`) for contract D-01 to D-13 (the mock has one queue with a name of 200 characters), and `tests/e2e/queue-detail-layout.mobile.spec.ts` (project `mobile`) for P-01 to P-04.
- [X] T029 Update the other queue browser tests (`queues-list-layout*.spec.ts`, `queues-actions-width.spec.ts`, `mobile.spec.ts`, and others from the T002 list) for the new flow and names.

---

## Phase 9: Polish

- [X] T030 Run all unit tests; fix each failing test only by flow, names, and layout (T003 list); do not remove a behavior check.
- [X] T031 Remove unused CSS per plan.md ("CSS removal"). Search each class first (T002 list); keep a rule that other code still uses.
- [X] T032 Search again for the T002 list in `src/` and `tests/e2e/`. Each hit that stays must be correct and outside the changed views. Record the hits that stay and why.
- [X] T033 [P] Update `docs/ui-guidelines.md`: a new section "Queue detail" (or rules in section 9) for the pattern (detail page with a read-only summary card and a separate settings form page; groups as titled sections of one list; entry edit in the side panel; the phone footer actions), the image table row for `4-queue-detail.png` (with the note that the screenshot and the progress bar of frame 2 need API data and are not shown now), section 13 (new queue components only if shared), and the "Last reviewed" line (feature 210). Update `docs/mobile-ui-principles.md` (feature list: 210) and add the line for 210 to `specs/STATUS.md`.
- [X] T034 Run `npm --prefix "C:\src\GameBot\src\web-ui" run lint`, `npm --prefix "C:\src\GameBot\src\web-ui" run build`, `npx --prefix "C:\src\GameBot\src\web-ui" tsc --noEmit -p "C:\src\GameBot\src\web-ui"`, and `npm --prefix "C:\src\GameBot\src\web-ui" test` (the full suite, with the coverage limits). All must pass.
- [X] T035 Run all Playwright tests per quickstart.md step 3 (both projects, all files). All must pass. If a test fails only with a page-load timeout, run it again once and record it.
- [X] T036 Visual check (do not skip): with the preview server and the mock of T027, take screenshots at 1280 x 800 of the stopped detail, the open entry panel, the settings page (top and bottom), the new queue page, and the running detail; and at 360 x 640 of the phone detail (stopped and running) and the entry page; to `C:\Users\anton\AppData\Local\Temp\gb-ui-mock\qd-*.png`. Open each screenshot and compare it with `docs/ui-guidelines/4-queue-detail.png`: one title, the header actions per state, the 2 columns, the group sections, 56 / 64 px rows, toggles, the side panel with the row marked, cards, footer bars with the main action last and on the right, no old buttons or glyphs. Fix each defect and repeat. Record the result.
- [X] T037 Measure with the mock (Playwright, 5 runs each): the time from a list row click to the detail heading, and from "Edit <name>" to the panel heading. Record the medians; the goal for each is less than 100 ms after the data is there. Also measure, at 1280 x 800, the page scroll height of a stopped queue with 10 entries and record it in screen heights (spec SC-003: the entries and the summary with at most 1 screen of scroll, so the page height at most 2 × 800 px).

---

## Dependencies & Execution Order

- Phase 1 → Phase 2 → Phase 3 → Phase 4 → Phase 5 → Phase 6 → Phase 7 → Phase 8 → Phase 9.
- T009, T010 come before T012. T014 comes before T015. T017 comes before T018. T020 comes before T024.
- `QueuesPage.tsx` is changed by T012, T015, T018; do them in order and run the QueuesPage tests after each.

## Parallel Example

- Phase 2: T005 and T006 in parallel with T007.
- The test tasks (T013, T016, T019, T022, T026) can run in parallel with the next implementation task of another file.

## Implementation Strategy

1. Pure helpers and cards (Phase 2).
2. Desktop detail (US1), entry panel (US2), settings page (US3), running (US4).
3. Phone (US5).
4. Browser tests, cleanup, documents, visual check, measurement.

## Implementation notes

- Baseline (T001): 254 test suites and 2160 tests passed before any change.
- The entry side panel (`EntryEditPanel`) is rendered inside `QueueSchedulingAreas`, not in the page and not in `RunningQueueEditor`. Both owners pass the same callbacks, so one place holds the draft logic. The page makes room for the open panel with the CSS rule `.queue-detail:has(.ui-side-panel)`.
- `RunningQueueEditor` gets a `layout` prop. The detail page uses it to put the Sequences card in the main column and the Template card in the side column.
- `RunningQueueControls` now gives only the device state and the notice of waiting template changes. The pause button is in the header (`QueuePauseControls` with `variant="button"`). The `useQueueHealth` hook feeds both.
- The Game field of the settings form is a select (`QueueGameControls`). "Unlink game" is a menu item. `GamePickerDialog` is removed.
- The shared `Toggle` has the new props `hideLabel`, `invalid`, and `describedBy`.
- Left in place (not rendered by a changed view): `QueueEntryList.tsx` (only its types and its own test are used) and `queues/IconButton.tsx` (its own test only).
- Dialogs inside the detail page (`ReviewTemplateChangesDialog`, `TemplateUpgradePanel`, `DuplicateQueueModal`, `TemplatePickerDialog`, `TemplateChangesNotice`) now use the shared `Button`.
- T032 hits that stay: `ConfirmDeleteModal` (`btn btn-*`, used by the template delete and other pages), `ReviewTemplateChangesDialog` class `queue-template-section` (its own style in `styles.css`), the phone label "Entry settings for <name>" (the accessible name of the row button), and `type="checkbox"` outside `QueueForm`.
- T036 visual check: screenshots in `C:\Users\anton\AppData\Local\Temp\gb-ui-mock\qd-*.png`. Defects found and fixed: the add row had no style, the header Pause button used a larger font, and the phone footer bar sat under the tab bar. After the fixes the stopped detail, the open panel, the settings page, the new queue page, the running detail, and the phone pages match the mockup (one title, header actions per state, two columns, group sections, 56 and 64 px rows, toggles, row mark, footer bars with the main action last). The mockup shows the screenshot and the progress bar of the Now running card; they need API data and are not shown.
- T037 measurement (Playwright, mock, 5 runs): list row click to detail heading, median 105 ms (the run includes the mock answer and the test tool); "Edit <name>" to panel heading, median 78 ms; stopped queue with 10 entries at 1280 x 800: page height 1263 px = 1.58 screens (limit 2 screens).
- T034 and T035: lint, build, `tsc`, the full jest suite (257 suites, 2210 tests, with coverage limits), and the full Playwright run (176 tests, both projects) all passed.
