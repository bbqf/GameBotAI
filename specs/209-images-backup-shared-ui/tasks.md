# Tasks: Move the Images and Backup & Restore pages to the shared UI components

**Input**: Design documents from `specs/209-images-backup-shared-ui/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/images-backup-layout.md, quickstart.md

**Tests**: The spec asks for tests (FR-025, FR-026).

**Paths**: Source paths are relative to `src/web-ui/` unless they start with `docs/` or `specs/`.

**Rules for each task**: Use only theme tokens in new CSS. Put each hover rule inside `@media (hover: hover)`. Write all comments and UI text in STE. Do not remove a behavior check from a test; change only names, selectors, texts, and layout checks. Edit UTF-8 files with the Edit or Write tool, not with PowerShell `Set-Content`. The API calls and payloads do not change.

## Format: `[ID] [P?] [Story] Description`

---

## Phase 1: Setup

- [ ] T001 Run `npm --prefix "C:\src\GameBot\src\web-ui" test`, `npm --prefix "C:\src\GameBot\src\web-ui" run lint`, and `npm --prefix "C:\src\GameBot\src\web-ui" run build` before any change. Record the results in the implementation notes.
- [ ] T002 Search `src/` and `tests/e2e/` for the parts that this feature removes or renames: `images-table`, `images-header`, `image-create`, `image-meta`, `actions-row`, `image-delete`, `image-detect`, `backup-section`, `restore-section`, `conflict-dialog`, `dialog-actions`, `restore-success`, `restore-error`, `selection-group`, `group-header`, `link-button`, "Create Image", "Image Detail", "Back to list", "No images found", "Upload & Check Archive", "Confirm Overwrite", "Confirm Restore", "Select All", "Deselect All", "Download Backup", "Restore Another", `window.confirm`. Keep the list in the implementation notes; T020 and T021 use it.

---

## Phase 2: Foundational

- [ ] T003 Create `src/components/ui/SegmentedControl.tsx` per plan.md, export it, add its CSS to `src/components/ui/ui.css`.
- [ ] T004 [P] Create `src/components/ui/__tests__/SegmentedControl.test.tsx`: radio group with its label; the selected option has `aria-checked="true"` and `tabIndex` 0; a click calls `onChange`; ArrowRight and ArrowLeft move the focus and call `onChange` (with wrap); `disabled` turns off all options.
- [ ] T005 Create `src/components/ui/CheckboxList.tsx` per plan.md, export it, add its CSS (`ui-checklist*`).
- [ ] T006 [P] Create `src/components/ui/__tests__/CheckboxList.test.tsx`: the title; "Select all" with "<n> of <m>"; the select-all checkbox is checked / unchecked / `indeterminate`; a click on "Select all" selects all, a second click clears all, a click in the mixed state selects all; an item click toggles the item.
- [ ] T007 Add `.ui-thumb` and the detail page classes (`image-detail__preview`, the one-column rule of `ui-detail-grid` below 900 px) to `src/components/ui/ui.css`. Change the placeholder of `src/components/images/ImageThumbnail.tsx` per plan.md (icon `image`, same box). Update its tests if any.
- [ ] T008 Run the unit tests and lint.

---

## Phase 3: User Story 1 - Find and open an image in the shared list (Priority: P1)

**Goal**: The images list on the shared parts.

**Independent Test**: contract I-01 to I-03, I-06 (row menu).

- [ ] T009 [US1] Change `src/pages/images/ImagesListPage.tsx` per plan.md ("Images", list view and delete): the view state, `PageHeader`, the message area, the filter bar, `ListView` with the thumbnail and id columns, the row actions, the delete dialog. Remove the `<h2>`, the old table, the link button, the inline create section, the capture panel, and the old hint.
- [ ] T010 [P] [US1] Add `src/pages/images/__tests__/ImagesListPage.test.tsx` (or the test folder that the project uses for pages): sorted ids; the filter; the thumbnail column (an `img` or the placeholder in each row); "No images."; the error with **Try again**; row click and "Open <id>" open the detail; row Delete asks, deletes, reloads, and shows "Image deleted."; a delete error shows in the message area.

---

## Phase 4: User Story 2 - Upload or capture a new image (Priority: P1)

**Goal**: The "New image" form page.

**Independent Test**: contract I-07.

- [ ] T011 [US2] Create the "New image" view (`src/pages/images/NewImagePage.tsx` or a view in `ImagesListPage.tsx`) per plan.md ("New image view"). Change `src/components/images/EmulatorCaptureCropper.tsx` to the shared `Button` (same texts and `disabled` rules) and remove its `<h3>` (the card gives the heading); keep all internals.
- [ ] T012 [P] [US2] Add tests: the title "New image" and the two cards; Upload with no id → "Enter an image ID." with `aria-invalid`; with no file → "Select a file."; success → the upload call with the id and the file, then the detail view and "Image uploaded."; Cancel and the back arrow show the list. Update `src/components/images/__tests__/EmulatorCaptureCropper.spec.tsx` for the shared buttons and the heading.

---

## Phase 5: User Story 3 - See and manage one image (Priority: P2)

**Goal**: The detail page with the grid, the cards, and the delete dialog.

**Independent Test**: contract I-04 to I-06.

- [ ] T013 [US3] Change `src/pages/images/ImageDetailPage.tsx` per plan.md ("Image detail"): `PageHeader` with back, title, and Delete; the message area; `ui-detail-grid` with "Preview", "Details" (`ui-kv`), "Replace image", "Detect"; the shared delete dialog instead of `window.confirm`. Keep all behavior.
- [ ] T014 [P] [US3] Add or update the detail tests: the title is the id; the details rows (and "—" for an empty value); "Upload new" and "Overwrite" calls and messages as now; detect call and results as now; not-found as now; Delete shows the dialog (no `window.confirm` call: spy on it and expect no call); confirm deletes and calls `onDeleted`; the list then shows "Image deleted.".

---

## Phase 6: User Story 4 - Back up and restore with two modes on one page (Priority: P2)

**Goal**: The segmented modes, the checkbox lists, the footer bars, and the restore dialog.

**Independent Test**: contract B-01 to B-05.

- [ ] T015 [US4] Change `src/pages/BackupRestorePage.tsx` per plan.md ("Backup & Restore"). Remove the inline conflict dialog and the old buttons and texts.
- [ ] T016 [P] [US4] Update `src/pages/__tests__/BackupRestorePage.test.tsx` for the new names (keep each behavior check) and add tests: the mode switch and the kept selection; the "Select all" count and mixed state; "<n> items selected" and the off state of "Download backup"; the download payload `{ commandIds, sequenceIds }`; the file choice shows the name and "Checking the file for conflicts…"; the check result card with and without conflicts; the footer summary "<total> items · <conflicts> replaced"; the dialog title and message with conflicts (danger) and without (not danger); confirm calls `applyRestore` with the file; success text and "Restore another file"; rollback text and "Try again"; Cancel clears the result.

---

## Phase 7: Browser tests

- [ ] T017 Extend `tests/e2e/helpers/authoringMock.ts`: `GET /api/images` (ids, one with "gold", one long id), `GET /api/images/{id}` (a small PNG), `GET /api/images/{id}/metadata` (or the real metadata path in `src/services/images.ts`), `DELETE /api/images/{id}`, the backup list calls, the restore check (a report with 209 items and 3 conflicts), and the restore apply. Read the real paths in `src/services/images.ts` and `src/services/backup.ts`.
- [ ] T018 Create `tests/e2e/authoring-images-backup-layout.spec.ts` (project `chromium`, 1280 px) for contract I-01 to I-07, B-01 to B-05, and X-01 (1024 x 768). Use `setInputFiles` on `restore-file-input` for the restore check.
- [ ] T019 Run the new file and the other authoring browser test files to check that the helper change does not break them.

---

## Phase 8: Polish

- [ ] T020 Remove unused CSS per plan.md ("CSS removal"). Search each class first (T002 list); keep a rule that other code still uses.
- [ ] T021 Search again for the T002 list in `src/` and `tests/e2e/`. Each hit that stays must be outside these pages. Record the hits that stay and why.
- [ ] T022 [P] Update `docs/ui-guidelines.md` section 13 (`SegmentedControl`, `CheckboxList`, the row thumbnail `.ui-thumb`) and the "Last reviewed" line (feature 209). Add the line for 209 to `specs/STATUS.md`.
- [ ] T023 Run `npm --prefix "C:\src\GameBot\src\web-ui" run lint`, `npm --prefix "C:\src\GameBot\src\web-ui" run build`, `npx --prefix "C:\src\GameBot\src\web-ui" tsc --noEmit -p "C:\src\GameBot\src\web-ui"`, and `npm --prefix "C:\src\GameBot\src\web-ui" test` (the full suite, with the coverage limits). All must pass.
- [ ] T024 Run all Playwright tests per quickstart.md step 3 (both projects, all files). All must pass. If a test fails only with a page-load timeout, run it again once and record it.
- [ ] T025 Visual check (do not skip): with the preview server and the mock of T017, take screenshots at 1280 x 800 of the images list, the "New image" page, the image detail page, the image delete dialog, Backup mode, Restore mode with the check result, and the restore dialog, to `C:\Users\anton\AppData\Local\Temp\gb-ui-mock\ib-*.png`. Open each screenshot and compare it with sections G and H of `docs/ui-guidelines/3-settings-images-backup-panel.png` (only for the data that exists): one title, the shared buttons, 56 px rows, 40 x 40 thumbnails, cards, footer bars with the main action last and on the right, no old buttons. Fix each defect and repeat. Record the result.
- [ ] T026 Measure with the mock (Playwright, 5 runs each): the time from a row click to the detail heading, and the time from the mode switch to the Restore card. Record the medians; the goal for each is less than 100 ms after the data is there.

---

## Dependencies & Execution Order

- Phase 1 → Phase 2 → Phases 3, 4, 5, 6 → Phase 7 → Phase 8.
- T009, T011, and T013 change the Images pages; do them in order. T015 needs T003 and T005.

## Parallel Example

- T004 and T006 (tests) in parallel with T007.
- Phase 6 (Backup & Restore) can run in parallel with Phases 3–5 (Images); they change different files.

## Implementation Strategy

1. Shared parts (Phase 2).
2. Images list, new image, detail; then Backup & Restore.
3. Browser tests, cleanup, documents, visual check, measurement.
