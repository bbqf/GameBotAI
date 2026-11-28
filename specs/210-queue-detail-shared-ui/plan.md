# Implementation Plan: Move the queue detail and edit pages to the shared UI components

**Branch**: `210-queue-detail-shared-ui` | **Date**: 2026-11-28 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/210-queue-detail-shared-ui/spec.md`

## Summary

Split the desktop queue edit page into a detail page (header with state actions and "⋮"; "Now running" card; the
Sequences card with the five groups as titled sections of 56 px entry rows; a 320 px column with the read-only Queue
card and the Template card) and a settings form page (also "New queue"). Move the entry settings into the shared side
panel with a draft. Restyle the phone queue detail and entry page with the same cards, the app bar back arrow, and
footer bars. No API change; the phone level stays "reduced".

## Technical Context

**Language/Version**: TypeScript 5.6, React 18.3  
**Primary Dependencies**: Vite 8; `@dnd-kit` (no change of the drag setup); shared components in `src/web-ui/src/components/ui/` (`PageHeader`, `StatusChip`, `Button`, `IconButton`, `RowActionMenu`, `ConfirmDialog`, `FooterBar`, `SidePanel`, `Toggle`, the classes `ui-form`, `ui-kv`, `ui-detail-grid`, `ui-detail-side`, `ui-message-area`); `components/steps/StepEditorPanel` (feature 208) for the draft panel footer if it fits; no new dependency  
**Storage**: N/A  
**Testing**: Jest 29 + Testing Library (the 29 test files that use the queue components, listed in research.md R6); Playwright 1.49 (projects `chromium` 1280 px and `mobile` 360 x 640)  
**Target Platform**: Current desktop and phone browsers  
**Project Type**: Web application (frontend only: `src/web-ui`)  
**Performance Goals**: The detail page shows less than 100 ms after the queue `get` answer; the entry panel opens in less than 100 ms; the current poll intervals stay (list, monitor, entry states, phone 5 s).  
**Constraints**: All API calls and payloads stay (FR-029). Tokens only in CSS; hover rules only inside `@media (hover: hover)`. 44 px tap targets and no sideways scroll at 320/360/390 px on the phone. No backend change.  
**Scale/Scope**: 1 page split into 3 views (detail, settings, the list stays), 6 changed queue components, 2 new components (`EntryRow`, `QueueSummaryCard`), 1 new hook or module for the summary texts, the phone detail and entry page; about 29 changed test files; 2 new browser test files.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: Queues keeps the phone support level `reduced`. The phone gets the same cards and order; no settings page, drag, add, or remove. The feature follows `docs/mobile-ui-principles.md` (44 px targets, no sideways scroll, back behavior) and `docs/ui-guidelines.md`.

| Gate | Status | Note |
|------|--------|------|
| I. Code quality | Pass | One entry row component; the inline panel, the badges, and the old buttons go away; ESLint `jsx-a11y`. |
| II. Testing | Pass | Changed tests (flow and names only); new unit tests per contract; 2 new browser test files. |
| III. UX consistency | Pass | Proposal 4 approved by the user; rules P1–P5, D2, F1–F6. Phone level stated. |
| IV. Performance | Pass | Goals above; no new call. |
| V. Living documentation | Pass | `docs/ui-guidelines.md` (queue detail pattern, image table, section 13, Last reviewed), the mockup files, `docs/mobile-ui-principles.md` feature list, `specs/STATUS.md` line 210. |
| VI. STE | Pass | New UI text: "Settings", "Settings · <name>", "New queue", "Now running", "Sequences", "Drop a sequence here.", "Move to <group>", "Remove <name> from this queue?", "Queue", "Template", "Linked to", "After <n> s", "On, <n> min window", "Changes to the sequences apply to the next run.", "Drop your changes?", "Keep editing", "Drop changes", "Queue created.", "Queue updated.". |
| Version bump | Pass | Done in phase 2 before the push. |

## Project Structure

### Documentation (this feature)

```text
specs/210-queue-detail-shared-ui/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/queue-detail-layout.md
└── tasks.md
docs/ui-guidelines/4-queue-detail.png                  # mockup image (in the design commit)
docs/ui-guidelines/mockups/4-queue-detail.html         # mockup source (in the design commit)
```

### Source Code

```text
src/web-ui/src/
├── pages/QueuesPage.tsx                               # view state: list | detail | settings | new
├── components/queues/QueueDetail.tsx                  # new: header, grid, cards (desktop)
├── components/queues/QueueSettingsPage.tsx            # new: the form page around QueueForm
├── components/queues/QueueForm.tsx                    # cards, toggles, no actions
├── components/queues/QueueSummaryCard.tsx             # new: the read-only Queue card (desktop and phone)
├── components/queues/queueSummary.ts                  # new: summary texts (pure, tested)
├── components/queues/NowRunningCard.tsx               # new: QueueMonitor content as a card (desktop and phone)
├── components/queues/QueueMonitor.tsx                 # becomes NowRunningCard or uses it
├── components/queues/QueueSchedulingAreas.tsx         # one card with titled sections
├── components/queues/SchedulingArea.tsx               # titled section + drop zone
├── components/queues/SchedulingSequenceCard.tsx       # → entry row (56 px)
├── components/queues/EntrySettingsPanel.tsx           # fields only; used in the side panel and the phone entry page
├── components/queues/EntryEditPanel.tsx               # new: SidePanel + draft + Cancel/Apply
├── components/queues/QueueTemplateControls.tsx        # Template card; ConfirmDialog
├── components/queues/RunningQueueEditor.tsx           # running Template card + rows
├── components/queues/QueueGameControls.tsx            # Game select in the settings form
├── components/queues/QueuePauseControls.tsx           # header Button / phone footer Button
├── components/queues/PhoneQueuesView.tsx              # phone cards, footer bar, app bar back
├── components/queues/PhoneEntryPage.tsx               # phone entry page
├── components/queues/*.css                            # remove unused rules
├── App.tsx                                            # PhoneHeader title/back for the queue detail and entry
└── tests (see research.md R6)
src/web-ui/tests/e2e/
├── helpers/queuesMock.ts                              # detail with entries, template, game, monitor, entry states
├── queue-detail-layout.spec.ts                        # new (chromium)
└── queue-detail-layout.mobile.spec.ts                 # new (mobile)
```

## Design

### View state (`QueuesPage`)

- Keep the current state and handlers. Add `view: 'list' | 'detail' | 'settings'` derived from the current
  `creating` / `detail` / a new `settingsOpen` flag: list = `!creating && !detail`; settings = `creating ||
  settingsOpen`; detail = `detail && !settingsOpen`. `openCreate` → settings page in create mode; `openEdit(id)` →
  detail page; "Settings" → `settingsOpen = true` (fill the form from `detail` as `openEdit` does now);
  `closeForms` → list. After save: create → `openEdit(created.id)` (`createQueue` returns the `QueueDto` with the new id) with the message "Queue
  created."; update → `settingsOpen = false` with "Queue updated.".
- The list `PageHeader` and `ListView` stay (feature 202). The detail and settings views render their own
  `PageHeader` (the list header does not show).

### Desktop detail (`QueueDetail`)

- `PageHeader onBack={closeForms} title={detail.name} status={queueChipState(detail)}` with `actions`:
  stopped: `Button secondary icon settings "Settings"`, `Button primary icon play "Start"` (`runAction(startQueue)`);
  running: "Settings", the pause button (`QueuePauseControls` with a `variant="header"` that renders one secondary
  `Button` with the current texts "Pause" / "Resume" / the pausing state, and the current calls), `Button
  danger-outline icon stop "Stop"`; then `RowActionMenu label="More actions for <name>"` with the items of FR-002.
- `queueChipState`: add `operatorPause === 'pausing'` → `{ state: 'paused', text: 'Pausing' }`.
- Body: `<div className="ui-detail-grid queue-detail">` → left `<div>`: `NowRunningCard` (running) + the Sequences card;
  right `<div className="ui-detail-side">`: `QueueSummaryCard` + the Template card.
- Message area under the header: `tableMessage` / `tableError` / the run-next error (as now, `role` status/alert).

### Sequences card and entry rows

- `QueueSchedulingAreas` renders one card (`<section className="ui-card queue-sequences" aria-label="Sequences">`
  with `<h3>Sequences</h3>` and the hint "Drag a row to another group to change when it runs.") and for each group a
  `SchedulingArea`: a title row (12 px, 600, muted, uppercase as the mockup; the group label as now) and the entry
  rows, or the drop zone `<div className="queue-group__empty">Drop a sequence here.</div>` (40 px, dashed border)
  when empty. Keep the droppable ids and the dnd-kit setup.
- `SchedulingSequenceCard` becomes the entry row (`queue-entry-row`, 56 px, `data-testid="queue-entry"` kept):
  handle (`<Icon name="drag" />`, `aria-label="Drag to reorder"` kept with the listeners), `Toggle` (`aria-label`
  "Enable <name>" / "Disable <name>"), text (name 14 px 600; detail line 12 px muted per FR-007, with
  `data-testid="schedule-summary"` kept on the summary part), `RunNextButton` as now (an `IconButton runNext`),
  `IconButton edit "Edit <name>"`, `RowActionMenu "More actions for <name>"` with "Move to <group label>" for the other
  groups (`onReassign`) and "Remove" (danger; the page opens the `ConfirmDialog`).
- The detail line helper `entryDetailLine({ summary, hasParameters, enabled, stale, state })` in `queueSummary.ts`.
- Running entry: class `queue-entry-row--running` (primary-soft background, inset 3 px success line).
- The add row: the current `SearchableDropdown` (or select) and `Button secondary icon add "Add"`.

### Entry side panel (`EntryEditPanel`)

- State in the owner (the page for a stopped queue, `RunningQueueEditor` for a running queue): `editingEntryId`
  and a draft `{ schedule: EntrySchedule; parameterValues: ParameterBinding[] }`.
- Renders `SidePanel open title="Edit <name>"` with `EntrySettingsPanel` bound to the draft (its `on…` callbacks write
  the draft) and a footer (`StepEditorPanel` of feature 208 if its API fits; else a footer row with `Button
  secondary "Cancel"` and `Button primary "Apply"`).
- Apply: call the current owner callbacks with the draft values in this order: `onReassign` (if the schedule type
  changed), `onTimerModeChange`, `onTimerTimeChange` / `onTimerRelativeOffsetChange`, `onParameterValuesChange`
  (if changed) — so the effect equals the inline edits. Then close.
- `EntrySettingsPanel` keeps its fields, labels, and test ids; its plain buttons become `Button`; it has no outer
  inline layout of its own.
- Desktop layout while open: `queue-detail--with-panel` on the grid: at `min-width: 1100px` `margin-right: 504px`.

### Settings form page (`QueueSettingsPage`)

- `PageHeader onBack={cancel} title={creating ? 'New queue' : `Settings · ${detail.name}`}`; message area;
  `<div className="ui-form"><form aria-label="Queue settings" onSubmit={submitForm}>` with `QueueForm` (the 3 cards)
  and `FooterBar left={running ? hint : undefined} right={<><Button secondary onClick={cancel}>Cancel</Button><Button primary type="submit" disabled={submitting}>Save</Button></>}`.
- `QueueForm` keeps its value model, ids, labels, validation display, and the recovery fields; it renders the cards
  with `FormSection`; the checkboxes become `Toggle` (with the same accessible names); the dependent fields show only
  when their toggle is on (the value stays in the form model when hidden, so the payload does not change). Remove
  `FormActions`, `saveResult` display inside the form (the message area shows it), `gameControls` /
  `templateControls` slots (the Game select goes into the General card in edit mode; the template goes to the detail
  page).
- Unsaved prompt: `useUnsavedChangesPrompt(dirty)` with `dirty` = the form differs from the values when the page
  opened.

### Template card

- Stopped (`QueueTemplateControls`): card "Template" with a `ui-kv` row "Linked to", `TemplateUpgradeNotice`,
  `Button secondary "Save to template"` (opens the current name prompt, inline in the card as a small form with the
  name field and Save/Cancel buttons) and `Button secondary "Load…"` (the current template select in the card);
  the overwrite / load / reload confirmations (`pendingConfirm`) render as `ConfirmDialog` with the current titles
  and texts; the save result message in the card (status / alert).
- Running (`RunningQueueEditor`): the same card shell; with no template: the current text, select, and a `Button
  "Link template"`; with a template: the save of the live edits as `Button "Save to template"` and its message, and
  the hint "Changes to the sequences apply to the next run.". Its rows use the same entry row.

### Now running card (`NowRunningCard`)

- The `QueueMonitor` logic stays (polling, states). Render a card "Now running" with `ui-kv` rows: "Now" (the
  current text as now), "Started" (local time of `runStartedAt`), "Device" (`deviceSerial`), "Last result" (as the
  phone shows now), then "Up next" as a small list (name, reason, timing; "repeats" as text), or the empty texts.
  The run-ended state: the ended text, `Button "Back to editor"`, and the Execution logs link. Keep the
  `data-testid` values of the monitor (`queue-monitor`, `monitor-now`, `monitor-ended`, `monitor-nothing`,
  `monitor-device`, `monitor-smart-scheduling`, `monitor-idle-paused`).

### Queue summary card

- `queueSummaryRows(detail, { running })` in `queueSummary.ts` → the label/value rows of FR-012 (pure, tested).
  `QueueSummaryCard` renders them in `ui-kv`; the Device value uses `NotLiveBadge` for not live.

### Phone

- `App.tsx`: the phone header title for the Queues area is the queue name when a queue is open and the entry name
  when an entry is open (pass a title callback or let `PhoneQueuesView` report its title with an `onTitleChange`
  prop); `onBack` = the current close of the detail / entry (history back rules as now).
- `PhoneQueuesView` detail: status chip line + `NotLiveBadge`; `NowRunningCard` when running; the Sequences card
  (group titles; rows 64 px: name, detail line from `entryDetailLine`, `Icon open`; the whole row is a button that
  opens the entry page; off entries muted); `QueueSummaryCard` with the phone rows (Emulator, Game, Device);
  `FooterBar right`: stopped `Button primary block icon play "Start"`; running: the pause `Button` and `Button
  danger-outline "Stop"`. Remove the "← Back" buttons and the "›" glyph. Keep polling, stale mark, connection rules.
- `PhoneEntryPage`: title in the app bar; the card "Schedule" (`ui-kv`: Schedule = `scheduleSummary(entry)`, State
  "On"/"Off"); the parameter values card (current content, shared buttons); `FooterBar` with Cancel and Save
  (current save call); the leave prompt → `ConfirmDialog` "Drop your changes?" / "Your changes to this entry are not
  saved." / cancel "Keep editing" / danger "Drop changes". Keep `phoneLeaveGuard` integration.

### CSS removal

- After a search, remove: the badge rules of the old entry cards, `queue-template-row`, `queue-section-label`,
  `queue-template-section*`, the inline layout rules of `entry-settings-panel`, `phone-queue-detail__back`,
  `phone-entry-page__back`, `phone-entry-page__dialog`, `phone-schedule-row__chevron`, and the `monitor-badge` rules
  that no code uses. Keep rules that other code uses.

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| A large change (desktop and phone) in one PR | The user chose desktop and phone in this PR | A desktop-only PR would leave two designs for some time (the user rejected it) |
