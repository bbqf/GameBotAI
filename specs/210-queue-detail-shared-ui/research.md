# Research: Move the queue detail and edit pages to the shared UI components

## R1. Detail page and settings page from one page state

- **Decision**: Keep the state of `QueuesPage` and add a `settingsOpen` flag; the views are derived.
- **Rationale**: The page holds many handlers (start, stop, template, entries, game, duplicate, delete) that work on `detail` and `form`. A derived view keeps them and their tests.

## R2. Entry draft with Apply through the current callbacks

- **Decision**: The side panel edits a draft; Apply calls the current owner callbacks in order.
- **Rationale**: The schedule state lives in two owners (the page for a stopped queue, `RunningQueueEditor` for a running queue). Calling the same callbacks gives the same effect and keeps the save model (template save).

## R3. Settings fields hidden when the toggle is off

- **Decision**: A dependent field shows only when its toggle is on; its value stays in the form model.
- **Rationale**: Rule F6 and the mockup; the payload must not change (`smartWindowToSend` and `recoveryMember` already send the values by the toggles).

## R4. Phone title in the app bar

- **Decision**: `PhoneQueuesView` reports the title (queue name or entry name) to `App`, which passes it to `PhoneHeader` with `onBack`.
- **Rationale**: Rule N6 and feature 205: the phone app bar has the back arrow; the page must not show a second title or a text back button.

## R5. Data of the "Now running" card

- **Decision**: Only the monitor snapshot fields (current, reason, runStartedAt, deviceSerial, upcoming, lastOutcome, entryStates).
- **Rationale**: The API has no screenshot or step progress for a queue (spec clarification).

## R6. Test files to change

`components/queues/__tests__/`: EditorIconButtons, EntrySettingsPanel, PhoneEntryPage, PhoneQueuesView.entry, PhoneQueuesView, QueueForm, QueueMonitor, QueueSchedulingAreas.openState, QueueSchedulingAreas.parameters, QueueSchedulingAreas, QueueTemplateControls, RunNextButton, RunningQueueEditor, SchedulingSequenceCard.settings. `pages/__tests__/`: QueuesPage.activity, .autoload, .execution, .layout, .link, .monitor, .reload, .runningEdit, QueuesPage.spec, .templates. `__tests__/`: App.phone, App.phoneHistory, PhoneEntryNavigation, PhoneQueuesView.taps, QueueActivity.parity. Browser: the queues e2e files and `mobile.spec.ts`.
