# Tasks: Move the Settings pages to the shared UI

**Input**: Design documents from `specs/212-settings-pages-shared-ui/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/settings-pages-layout.md, quickstart.md

**Tests**: The spec asks for tests (FR-023). Paths are relative to `src/web-ui/` unless they start with `docs/` or `specs/`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependency on an open task)
- **[Story]**: The user story of the task (US1 to US5)

## Phase 1: Setup

- [ ] T001 Read `specs/212-settings-pages-shared-ui/plan.md` (notes 1–10), `contracts/settings-pages-layout.md`, `data-model.md`, and `docs/ui-guidelines/6-settings-pages.png` (also proposal 3 E/F in `docs/ui-guidelines/3-settings-images-backup-panel.png`). Search `src/` and `tests/e2e/` for the old texts "Apply All", "Backend Connection", "Main Configuration", "SessionId", "Check for Update", "Filter timestamp", "Filter object", "Filter status", "Start a session", "Execute a command", "Execute a sequence", "Release notes", "Save settings", and keep the list of files for the test tasks (T009, T014, T019, T023, T027, T030).
- [ ] T002 Create `tests/e2e/helpers/settingsMock.ts`: `mockSettingsApi(page)` on top of `mockAuthoringApi` with sample data for `/api/execution-logs` (14 runs: one running, one failed with 2 steps, others done; a subtree answer for the failed run), `/api/config` and the policy file routes (read the exact paths of `getConfigFileParams`, `updateConfigFileParams`, and the apply and reorder calls in `services/config.ts`; 7 parameters with the sources File, Environment, Configuration, Default, one secret, and GAMEBOT_PORT), `/api/gamepacks/catalog` (one with an update, one not installed, one installed) and `/api/gamepacks/catalog/settings` (tokenSet true), `/api/update/status` (update available, canInstallHere true), `/api/sessions/running` (one session, in the shape that `getRunningSessions` reads), `/api/adb/devices`. Record the update calls in a state object (for the one-key apply check).

## Phase 2: Foundational (blocks all stories)

- [ ] T003 [P] Add the `lock` icon (Material "lock") to `src/components/ui/icons.ts` and to the icon name list test, if there is one.
- [ ] T004 [P] Create `src/pages/settingsText.ts` per data-model.md: `LOG_STATUS_CHIP`, `capitalize`, `gamepackState`, `gamepackChip`, `updateStatusChip`, `parseReleaseNotes`. Add `src/pages/__tests__/settingsText.test.ts` (each status text; gamepack state per case; update chip per case; notes with lists and paragraphs).
- [ ] T005 In `src/App.tsx`, remove the extra white surface around the five Settings areas (plan note 1) and make sure each desktop page has exactly one `PageHeader` with its title (Execution logs, Execution, Configuration, Gamepacks, Update). Keep the phone `PhoneHeader` and the back arrow to More.

**Checkpoint**: The shared parts exist; the pages are not restyled yet.

## Phase 3: User Story 1 - Find a run in the execution logs (Priority: P1) 🎯 MVP

**Goal**: Filter bar, 56/48 px rows, chips, chevron buttons.

**Independent Test**: Filter by "Failed", open the failed run, see 48 px step rows with chips.

- [ ] T006 [US1] Update `src/pages/executionLogGrid.ts`: each projected row has `depth`, `expandable`, the chip state, and the capitalized type (data-model LogRow). Update `src/pages/__tests__/executionLogGrid.test.ts`.
- [ ] T007 [US1] Rewrite the layout of `src/pages/ExecutionLogs.tsx` per contract S2 and plan note 3: PageHeader with "Refresh"; `ui-filter-bar` with "Filter by name", "Status" (select: All, Running, Done, Failed → '', running, success, failure), "Origin", "Filter by time", and "Time" on the right (each with `aria-label`); a `colgroup` table with fixed widths; the chevron `IconButton` (`icon="open"`, turned when open, the current `aria-label` texts, `aria-expanded`); `StatusChip` with LOG_STATUS_CHIP; danger color for a failed result; keep sort, paging, polling, subtree cache, links, condition trace, and wait details.
- [ ] T008 [US1] Write the CSS of the log list (56 px run rows, 48 px step rows, indent 24 px per depth, chevron turn) with tokens only, in the page CSS or `styles.css`; remove the old `execution-logs-filter-group` and glyph rules.
- [ ] T009 [P] [US1] Update the 7 `src/pages/__tests__/ExecutionLogs*.test.tsx` files for the new names and controls (status as a select, the chevron button) with no weaker checks, and add tests: the chip text per status, no expand button for a run with no steps, the status select sends `failure`, the danger class on a failed result.

**Checkpoint**: Execution logs matches proposal 6 section A.

## Phase 4: User Story 2 - Change a configuration value in the side panel (Priority: P1)

**Goal**: Cards, parameter list, one-value edit, policy files in place.

**Independent Test**: Edit a parameter, Apply: one update call with one key; a read-only row has no Edit.

- [ ] T010 [US2] Rewrite `src/components/ConfigParameterRow.tsx`: a list row (desktop 56 px: drag handle 44 px, name, monospace value or "••••", source chip, "Edit <name>" IconButton or the `lock` icon with "Read-only"; phone 64 px: name, then the chip and value as the detail line, Edit or lock on the right). Keep the read-only rule of research R4 and the drag events.
- [ ] T011 [US2] Rewrite `src/components/ConfigParameterList.tsx`: the filter "Filter parameters", the rows, the reorder (current `onReorder`), and an `onEdit` that opens `ConfigEditPanel`; remove the edits state, the dirty marks, and "Apply All".
- [ ] T012 [US2] Create `src/components/ConfigEditPanel.tsx` per data-model ConfigEditDraft: desktop `SidePanel` "Edit <name>" (480 px) with the source chip, the field "Value" (password for a secret, monospace), the `Toggle` "Use the default value", footer Cancel and Apply; Apply on only per spec clarification 4; Apply calls `onApply({ [name]: useDefault ? null : value })`, closes on success, and on an error keeps the panel open with a red border and the error text under the field. Phone: a full page with the app bar back arrow and a `FooterBar` (Cancel, Apply).
- [ ] T013 [US2] Rewrite `src/pages/Configuration.tsx` (and `ConfigFileSection.tsx`): the cards "Connection" (Service address, Access token (password), Toggle "Remember the token" with help "On this device only."; 2 columns on the desktop), "Sign-in devices" (as now, only when the sign-in function is on), "Parameters" (hint "Drag a row to change the order."), and "Policy files" (two 56 px rows with `aria-expanded` and a chevron; the file list opens in place; the detail line per research R5). Remove `CollapsibleSection` from this page.
- [ ] T014 [P] [US2] Update `src/__tests__/configuration.spec.tsx` and `src/components/__tests__/ConfigParameterRow.test.tsx` for the new layout with no weaker checks, and add tests: Edit opens the panel; Apply sends one key; the default switch sends `null`; an error keeps the panel open; Cancel sends nothing; a read-only row (Environment, Configuration, NetworkFile, GAMEBOT_PORT) has no Edit; a secret starts empty and Apply is off; a policy file row opens its list; the drag reorder still calls `onReorder`.

**Checkpoint**: Configuration matches proposal 6 section B.

## Phase 5: User Story 3 - Install or update a gamepack (Priority: P2)

**Goal**: The list with one main action, the menu, the switches, the catalog card.

**Independent Test**: The row with an update has "Update"; Dry run then Update shows the dry-run notice.

- [ ] T015 [US3] Rewrite the list part of `src/pages/GamepacksPage.tsx` per contract S4 and data-model GamepackRow: PageHeader with "Refresh"; the message area for the notices (the current texts); the list with the columns Gamepack, Installed, Status chip, Latest version (one muted line with ellipsis and `title`), Actions (main Button per state, `RowActionMenu` "More actions for <name>" with "Install <version>" items and "Show changes"); keep `handleInstall` and the dry-run gate.
- [ ] T016 [US3] Add the "Show changes" dialog ("Changes of <name>", one section per version, one "Close" button) with the shared dialog style (plan note 5).
- [ ] T017 [US3] Rewrite the options and the catalog parts of `src/pages/GamepacksPage.tsx`: card "Install options" with the two Toggles and their help texts (2 columns on the desktop); card "Catalog" with "Catalog location" and its help, "Token" (password, the placeholder when a token is set), Toggle "Allow http addresses" (help "Not secure."), "Clear token" (danger outline, only with a token), "Save catalog" (primary, last). Keep the save and clear calls and messages. Phone: 64 px rows; Refresh as an IconButton in the phone app bar if `PhoneHeader` has an actions slot, else as a secondary Button at the top of the page (read `components/phone/PhoneHeader.tsx` first; do not add a new slot only for this).
- [ ] T018 [US3] Update `src/pages/GamepacksPage.css`: tokens only; remove unused old rules.
- [ ] T019 [P] [US3] Update `src/pages/__tests__/GamepacksPage.test.tsx` for the new names and controls with no weaker checks, and add tests: the main action per state, the menu items, "Show changes" dialog, the Toggles send the dry-run and take-over flags, "Clear token" only with a token.

**Checkpoint**: Gamepacks matches proposal 6 section C.

## Phase 6: User Story 4 - Check for and install an update (Priority: P2)

**Goal**: Key-value card, header or footer actions, shared confirm, notes list.

**Independent Test**: With an update, the chip reads "Update available" and "Install 1.13.0" opens "Install update 1.13.0?".

- [ ] T020 [US4] Rewrite `src/pages/UpdatePage.tsx` per contract S5: desktop header actions ("Check for updates" secondary with the `reload` icon; "Install <version>" primary with the `download` icon, only per data-model UpdateView); phone `FooterBar` ("Check", "Install <version>"); content max 720 px centered; the `ui-kv` card with the chip of `updateStatusChip`; the failed-check error and hint; the muted install-blocked reason; the card "What is new in <version>" from `parseReleaseNotes`; `ConfirmDialog` ("Install update <version>?", the current message, "Stop queues and install"); the result notices in the message area with "Close". Keep the polling and the reload after success.
- [ ] T021 [US4] Remove the old `confirm-dialog` CSS if only UpdatePage used it (search first).
- [ ] T022 [US4] If the update page needs the desktop header actions from `App.tsx`, pass them through props, so that there is still one PageHeader (T005).
- [ ] T023 [P] [US4] Update `src/pages/__tests__/UpdatePage.test.tsx` with no weaker checks, and add tests: the chip per state, the Install button rules, the confirm dialog texts, the notes as list items in normal text, the phone footer bar.

**Checkpoint**: Update matches proposal 6 section D.

## Phase 7: User Story 5 - Run a command or a sequence in a session (Priority: P3)

**Goal**: Session card, run cards, no SessionId.

**Independent Test**: Click a session row, run a command; no SessionId field.

- [ ] T024 [US5] Rewrite the layout of `src/pages/Execution.tsx` per contract S6 and plan note 7: PageHeader "Execution"; a 2-column grid (1 column under 1100 px); card "Session" (Game, Device with labels above, primary "Start session", the session list rows with a chip and a Stop IconButton; a row click sets the game and device; the RunDetails of the selected session under the list); cards "Run a command" and "Run a sequence" with the help texts of User Story 5 and secondary run buttons; a message area per card; remove `manualSessionId`, its input, and the sessionId texts; remove `CollapsibleSection` and the h2/h3 headings.
- [ ] T025 [US5] Update `src/features/execution/RunDetails.css` (container only) and `src/pages/Execution.phone.css` (remove unused parts) with tokens only.
- [ ] T026 [US5] Make sure that the run calls get the selected session id or `undefined` (research R6), with the same payload as the current page with an empty field.
- [ ] T027 [P] [US5] Update `src/__tests__/execution.spec.tsx` and `src/features/execution/__tests__/*` with no weaker checks, and add tests: the session row click selects game and device; the help text with and without a session; no SessionId field; an error shows in the card that caused it; the run call payload; with no adb devices or no games, "Start session" is off and the selects show the current empty text.

**Checkpoint**: Execution matches proposal 6 section E.

## Phase 8: Polish & Cross-Cutting

- [ ] T028 Create `tests/e2e/settings-pages-layout.spec.ts` (desktop 1280, `settingsMock`) per contract S1–S6: one PageHeader per page and no white card around it; log rows 56 px and step rows 48 px, chips, the filter bar on one row; Configuration cards, 56 px rows, Edit opens a 480 px panel, Apply sends one key; Gamepacks 56 px rows with one main action; Update kv card and header actions; Execution 2 columns; no sideways scroll at 1024 px.
- [ ] T029 Create `tests/e2e/settings-pages-layout.mobile.spec.ts` (360 x 640) per contract S7: Configuration, Gamepacks, Update with the app bar back arrow; 64 px rows; tap targets ≥ 44 px; the Update footer bar; no sideways scroll at 320, 360, 390 px.
- [ ] T030 [P] Update the e2e files of T001 (`navigation-layout.spec.ts`, `navigation.spec.ts`, `mobile.spec.ts`, and others) and the App tests (`App.phone.test.tsx`, `App.phoneHistory.test.tsx`, `App.desktopOnly.test.tsx`, `navigation.spec.tsx`, `PhoneEntryNavigation.test.tsx`, the phone component tests) for the new texts and structure with no weaker checks.
- [ ] T031 Remove the CSS that is not used after the change (plan note 9) after a search of each class in `src/`.
- [ ] T032 The mockup files `docs/ui-guidelines/mockups/6-settings-pages.html` and `docs/ui-guidelines/6-settings-pages.png` are in the design commit; do not change them. Update `docs/ui-guidelines.md`: subsection "Settings pages (feature 212)" with rules ST1 (Execution logs filter bar and tree rows; filters in a filter bar are selects, an exception to F6), ST2 (Configuration one-value edit in the side panel, read-only rows, policy files in place), ST3 (Gamepacks one main action, "⋮" for other versions), ST4 (Update key-value card, header actions, footer bar on the phone), ST5 (Execution cards, session selection); the image table row; section 13 (the `lock` icon and any new dialog); the "Last reviewed" line. Update `docs/mobile-ui-principles.md` (feature list), `specs/STATUS.md` (line 212), and `CHANGELOG.md`.
- [ ] T033 Run `npx tsc --noEmit`, `npm run lint` (if present), the full Jest run, and the Playwright `chromium` and `mobile` projects for the new specs and the files of T030 (from `src/web-ui`, with `--trace off`). Fix all failures, also old ones.
- [ ] T034 Take screenshots of the five pages at 1280 px and the three phone pages at 360 px with a temporary spec `tests/e2e/zz-tmp-*.spec.ts`, compare them with `docs/ui-guidelines/6-settings-pages.png`, fix the differences, measure the time from the sub-tab click to the page header with content (goal: less than 100 ms after the API answer, SC-006) and report it, and delete the temporary spec.

## Dependencies & Execution Order

- Phase 1 → Phase 2 → stories. T004 blocks T006, T015, T020. T005 blocks T007, T013, T015, T020, T024 (one header per page).
- The stories are independent of each other after Phase 2 (different files), except T022 with T005.
- Phase 8 after all stories.

## Parallel Example

- T003 and T004 together.
- After their story tasks: T009, T014, T019, T023, T027 together (different test files).

## Implementation Strategy

MVP is US1 (Execution logs) and US2 (Configuration). Then US3, US4, US5, and the polish phase. Commit once at the end of phase 2 of the pipeline.
