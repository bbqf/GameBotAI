# Feature Specification: Move the Images and Backup & Restore pages to the shared UI components

**Feature Branch**: `209-images-backup-shared-ui`  
**Created**: 2026-11-28  
**Status**: Draft  
**Input**: User description: "Move the Authoring pages Images and Backup & Restore to the shared UI components and to docs/ui-guidelines.md." The full description is in the pipeline call. This is PR 8 of the UI consistency work, part 3 of 3 of Authoring. The user approved mockups G ("Images") and H ("Backup & Restore") of `docs/ui-guidelines/3-settings-images-backup-panel.png` earlier.

## Background

- **Images list** (`ImagesListPage.tsx`): an `<h2>`, the emulator capture panel, a "Refresh" button, an inline "Create Image" section, and an old one-column table of image ids as link buttons. No thumbnails, no filter, no row actions.
- **Image detail** (`ImageDetailPage.tsx`): "← Back to list", an `<h2>Image Detail</h2>`, a hint, metadata lines, the preview with an inline style (`#ddd`), upload buttons, a Delete button with `window.confirm`, and a Detect section.
- **Backup & Restore** (`BackupRestorePage.tsx`): two sections (Backup and Restore) one under the other, plain checkbox labels with "Select All" / "Deselect All" text buttons, and an inline `role="dialog"` conflict box in the page with "Confirm Overwrite" / "Confirm Restore".

The mockups show more data than the API gives now (image size, "used in" counts, a Replace / Keep mine choice for each conflict, queues and configuration in a backup). This feature uses only the data that exists.

## Clarifications

### Session 2026-11-28

- Q: Does this feature add the data of the mockups that the API does not give? → A: No. Image size, usage counts, per-item conflict choices, and queues and configuration in a backup are out of scope. Rationale: they need backend work; the user asked for one UI PR per area.

The other answers are from the pipeline with no manual review. Each is the most reasonable option, chosen from the guideline, the mockups, and the code.

- Q: Where does the metadata of an image show on the detail page? → A: In a key-value card "Details" (rule P3, the `ui-kv` card of feature 204) under the preview, with the current metadata fields (one row each; "—" for an empty value). Rationale: rule P3.
- Q: Where does "Capture from emulator" go? → A: On the "New image" page as a second card. Rationale: capture creates a new image; the list page keeps only the list (rule L1).
- Q: What happens after a delete on the detail page? → A: The list page shows, reloads, and shows "Image deleted." in its message area. Rationale: the same pattern as features 206 and 207.
- Q: Does each mode of Backup & Restore keep its state when the author switches the mode? → A: Yes, while the page stays open (the selection of Backup; the file and the check result of Restore). Rationale: a switch must not lose work.
- Q: What does a click on a "Select all" row do in the mixed state? → A: It selects all items of the group. A second click clears all. Rationale: the common pattern of a tri-state "select all" control.
- Q: When does the Restore footer bar show? → A: Only after a successful check of a file (the card "2. Check the content" shows). Before that, the page has no Restore action. Cancel in the footer clears the file and the check result. Rationale: Restore needs a check result.
- Q: What does the thumbnail show while it loads or when it fails? → A: A 40 x 40 px box with the surface-alt background and a muted `image` icon. Rationale: the row keeps its height and the column its width.
- Q: Does the "Upload new" button of the detail page stay? → A: Yes, with the same behavior (the create call with the same id) and the same disabled rule. Rationale: keep all behavior; a later change can remove it.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Find and open an image in the shared list (Priority: P1)

The author opens Authoring > Images. The header shows "Images", "Upload image", and "Refresh". The filter bar filters the ids. Each row shows a 40 x 40 thumbnail and the id. A click opens the image.

**Why this priority**: The list is the entry to the page; the thumbnails make it possible to find an image by its look.

**Independent Test**: Open Images at 1280 px with 3 images (one with a long id, one with a failed thumbnail). Measure and filter.

**Acceptance Scenarios**:

1. **Given** 3 images, **When** Images opens, **Then** each row is 56 px (±1), the thumbnail column is 64 px (±1), each thumbnail is 40 x 40 px (±1), and the ids are sorted with no difference between upper and lower case.
2. **Given** a thumbnail that fails to load, **When** the row shows, **Then** the row shows the placeholder box and keeps 56 px.
3. **Given** the list, **When** the author types "gold" in "Filter by ID", **Then** only the ids with "gold" (any case) show.
4. **Given** no image, **When** the page opens, **Then** the list shows "No images.". **Given** a failed list call, **Then** the list shows the error and **Try again**.
5. **Given** a row, **When** the author clicks the row or "Open <id>", **Then** the detail page of the image opens.
6. **Given** a row, **When** the author selects Delete in "More actions for <id>" and confirms "Delete image <id>?", **Then** the image is deleted, the list reloads, and the message area shows "Image deleted.".

---

### User Story 2 - Upload or capture a new image (Priority: P1)

The author selects **Upload image**. The "New image" page shows two cards: "Upload a file" and "Capture from emulator", and a footer bar with Cancel and Upload.

**Why this priority**: Adding images is the main work of the page.

**Independent Test**: Upload a file with an id; try with no id and with no file; capture from the emulator.

**Acceptance Scenarios**:

1. **Given** the list, **When** the author selects **Upload image**, **Then** the page shows a back arrow, "New image", the 720 px card form with the cards "Upload a file" and "Capture from emulator", and the footer bar with Cancel and Upload (last).
2. **Given** an empty id or no file, **When** the author selects Upload, **Then** the field shows its error under it ("Enter an image ID." / "Select a file.") and no call is sent.
3. **Given** an id and a file, **When** the author selects Upload, **Then** the upload call is sent as now, the detail page of the new image opens, and the message area shows "Image uploaded.".
4. **Given** the capture card, **When** the author captures and saves a crop, **Then** it works as now with the shared buttons.

---

### User Story 3 - See and manage one image (Priority: P2)

The author opens an image. The header shows the back arrow, the id, and Delete. The preview and the details are on the left; "Replace image" and "Detect" are in a 320 px column on the right.

**Why this priority**: The detail page holds replace, delete, and detect.

**Independent Test**: Open an image; overwrite it; run detect; delete it.

**Acceptance Scenarios**:

1. **Given** an image, **When** its detail page opens, **Then** the header has a back arrow, the id as the title, and Delete (danger outline); the left column has the cards "Preview" and "Details"; the right column is 320 px (±1) with the cards "Replace image" and "Detect".
2. **Given** a file, **When** the author selects "Overwrite", **Then** the overwrite call is sent as now and the message "Image overwritten." shows.
3. **Given** the Detect card, **When** the author selects "Run detect", **Then** the detect call and the results work as now.
4. **Given** the header, **When** the author selects Delete, **Then** "Delete image <id>?" shows (no browser confirm); Delete deletes the image and shows the list with "Image deleted.".
5. **Given** an id that does not exist, **When** the page opens, **Then** the not-found message shows as now.

---

### User Story 4 - Back up and restore with two modes on one page (Priority: P2)

The author opens Backup & Restore. A segmented control at the top switches between Backup and Restore. Backup shows the checkbox lists with "Select all" rows and a footer bar with the count and "Download backup". Restore shows the file choice, the check result, a footer bar with the summary and "Restore", and the shared confirmation dialog.

**Why this priority**: Both work now; this story moves them to the shared parts.

**Independent Test**: Select some items and download; select a file with conflicts and restore.

**Acceptance Scenarios**:

1. **Given** the page, **When** it opens, **Then** the header shows "Backup & Restore", the segmented control has "Backup" (selected) and "Restore", and the card "What to include" shows.
2. **Given** 3 commands, **When** the author selects 2, **Then** the "Select all" row of Commands shows "2 of 3" and the mixed state; a click on it selects all ("3 of 3"); a second click clears all ("0 of 3"). Each row is 56 px (±1).
3. **Given** nothing selected, **When** the footer bar shows, **Then** it shows "0 items selected" and "Download backup" is off; with 4 items selected it shows "4 items selected" and the button is on; the download sends `commandIds` and `sequenceIds` as now.
4. **Given** Restore mode, **When** the author selects a file, **Then** the file name and "Checking the file for conflicts…" show, then the card "2. Check the content" with the totals and the conflict lists (or "No conflicts.").
5. **Given** a check result of 209 items with 3 conflicts, **When** the author selects Restore, **Then** the dialog "Restore 209 items?" shows with "3 items will be replaced. You cannot undo this." and a red Restore; with 0 conflicts the message is "No item will be replaced." and the button is primary.
6. **Given** the dialog, **When** the restore succeeds, **Then** the message area shows "Restore complete: <c> commands, <s> sequences, <i> images restored." and "Restore another file"; when it rolls back or fails, the error and "Try again" show.
7. **Given** Backup with 2 items selected, **When** the author switches to Restore and back, **Then** the 2 items are still selected.

### Edge Cases

- An image id of 200 characters: the row stays 56 px with "…"; the title is one line with "…".
- 300 images: no paging (out of scope); each row loads its thumbnail once (the cache of `ImageThumbnail`).
- A delete of an image that a command uses (409): the dialog closes and the message area shows the API message.
- A backup with no commands and no sequences: the card shows "No commands or sequences exist yet. Create some content first." and the footer button is off.
- A file that is not a backup archive: the check fails and the error shows with "Try again".
- The window is 1024 px wide: no sideways scroll on the list, the detail page (the two columns become one when the width is too small), and Backup & Restore.

## Requirements *(mandatory)*

### Functional Requirements

**Images list**

- **FR-001**: The page MUST use `PageHeader` "Images" with the primary button "Upload image" (icon `upload`) and the secondary button "Refresh" (icon `reload`), the message area, and the filter bar "Filter by ID".
- **FR-002**: The list MUST use `ListView` (label "Images table") with the columns Thumbnail (64 px; a 40 x 40 px image, radius 6, `object-fit: contain`, the placeholder box when it loads or fails) and Image ID (flexible, monospace), sorted with no difference between upper and lower case.
- **FR-003**: Each row MUST have "Open <id>" and the menu "More actions for <id>" with Delete (red, last). A row click or "Open <id>" MUST open the detail page.
- **FR-004**: Delete MUST ask "Delete image <id>?" ("You cannot undo this.", danger Delete); success MUST reload the list and show "Image deleted."; an error MUST show in the message area.
- **FR-005**: The list MUST show "Loading…", "No images.", and the error with **Try again**. The `<h2>`, the old table, the link button, the inline "Create Image" section, the capture panel on the list, and the old empty hint MUST go away.

**New image page**

- **FR-006**: "Upload image" MUST open a form page with a back arrow, the title "New image", and the 720 px card form with the cards "Upload a file" (Image ID; File (PNG/JPEG, max. 10 MB)) and "Capture from emulator" (the current capture content with shared buttons).
- **FR-007**: The footer bar MUST have Cancel (secondary) and Upload (primary, last). Missing values MUST show "Enter an image ID." / "Select a file." under the fields, with no call.
- **FR-008**: A successful upload MUST open the detail page of the new image and show "Image uploaded.".

**Image detail**

- **FR-009**: The detail page MUST use `PageHeader` with a back arrow (to the list), the id as the title, and Delete (`danger-outline`).
- **FR-010**: The body MUST be a 2-column grid on the desktop: left the cards "Preview" (the image, max. 100% of the card width) and "Details" (key-value rows of the metadata, "—" when empty); right a 320 px column with "Replace image" (file input, "Upload new", "Overwrite") and "Detect" (current fields, "Run detect", results). When the window is narrower than 900 px, the grid MUST be one column (so that a 1024 px window with the page padding has no sideways scroll).
- **FR-011**: Delete MUST use the shared dialog "Delete image <id>?" instead of `window.confirm`. Success MUST show the list with "Image deleted.".
- **FR-012**: All current behavior of the detail page MUST stay: load, not-found, upload new, overwrite, detect and its results, `onUploaded`, and `onDeleted`. The `<h2>Image Detail</h2>`, the hint, the "← Back to list" button, and the inline style MUST go away.

**Segmented control**

- **FR-013**: A shared `SegmentedControl` MUST render a radio group (label, options) of equal-width segments, 40 px high; the selected segment has the primary-soft background and primary text; arrow keys move and select; the focus is visible; hover rules only inside `@media (hover: hover)`.

**Backup & Restore**

- **FR-014**: The page MUST use `PageHeader` "Backup & Restore", a `SegmentedControl` "Backup" | "Restore" (default Backup), and the 720 px card form of the selected mode. Each mode MUST keep its state while the page stays open.
- **FR-015**: Backup MUST show the card "What to include" with one checkbox list for each group that has items (Commands, Sequences): 56 px rows; the first row "Select all" with "<selected> of <total>" and a checked, unchecked, or mixed state; a click on "Select all" selects all unless all are selected, then it clears all.
- **FR-016**: Backup MUST show a footer bar with "<n> items selected" on the left and the primary button "Download backup" (icon `download`; off when nothing is selected; "Generating backup…" while it runs) on the right. The payload MUST stay `{ commandIds, sequenceIds }`. The empty text and the errors MUST show as described.
- **FR-017**: Restore MUST show the card "1. Select a backup file" with the secondary button "Select file…" (icon `upload`; the hidden input `data-testid="restore-file-input"` stays), the file name after the choice, and "Checking the file for conflicts…" while the check runs.
- **FR-018**: After the check, Restore MUST show the card "2. Check the content" with "<c> commands, <s> sequences, <i> images" and either "These items exist and will be replaced:" with the lists of conflicting commands, sequences, and images, or "No conflicts.".
- **FR-019**: After the check, a footer bar MUST show "<total> items · <conflicts> replaced" on the left and Cancel (clears the file and the result) and the primary button "Restore" on the right.
- **FR-020**: Restore MUST open the shared dialog: "Restore <total> items?"; "<conflicts> items will be replaced. You cannot undo this." or "No item will be replaced."; confirm "Restore" (danger when conflicts > 0).
- **FR-021**: While the restore runs, the message area MUST show "Restoring…" and the buttons MUST be off. Success MUST show "Restore complete: <c> commands, <s> sequences, <i> images restored." with "Restore another file". A rollback or an error MUST show the error with "Try again" (the rollback text as now).
- **FR-022**: The inline conflict dialog, "Upload & Check Archive", "Confirm Overwrite", "Confirm Restore", "Select All" / "Deselect All" buttons, and the two stacked sections MUST go away. `validateRestore`, `applyRestore`, and the `rolledBack` handling MUST stay.

**Cleanup, documents, tests**

- **FR-023**: CSS MUST use tokens only, with hover rules inside `@media (hover: hover)`. Unused old rules (for example `images-table`, `images-header`, `image-create`, `image-meta`, `actions-row`, `backup-section`, `restore-section`, `conflict-dialog`, `dialog-actions`, `restore-success`, `restore-error`, `selection-group`, `group-header`) MUST go away after a search.
- **FR-024**: `docs/ui-guidelines.md` section 13 MUST describe `SegmentedControl`, the checkbox list with "Select all", and the row thumbnail; the "Last reviewed" line MUST name feature 209.
- **FR-025**: The tests of these pages and of the capture component MUST change only for the layout and the names. No behavior check may be removed. New unit tests MUST cover `SegmentedControl`, the "Select all" row (count, mixed state, toggle), the backup payload, the restore dialog texts with and without conflicts, the rollback error, the image list filter and thumbnail column, and the image delete dialog.
- **FR-026**: A browser test (desktop 1280 px) MUST check the points of the contract, also no sideways scroll at 1024 px.
- **FR-027**: The phone support level of Authoring stays `desktop-only`.

### Key Entities

- **Image**: id, metadata, binary. No change.
- **Backup selection**: command ids, sequence ids. No change.
- **Conflict report / restore result**: totals, conflicting names and ids, restored counts, rolled back flag, error message. No change.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% of the image rows and of the checkbox rows are 56 px high (±1); 100% of the thumbnails are 40 x 40 px (±1).
- **SC-002**: The pages have 0 uses of `window.confirm`, 0 inline `role="dialog"` boxes, 0 text glyph icons, and 0 inline color styles.
- **SC-003**: The author finds an image by its look in the list with no extra click (thumbnails in the rows), and opens it with 1 click.
- **SC-004**: The backup payload and the restore calls are the same as before for the same choices (checked by tests).
- **SC-005**: All behavior checks of the current tests of these pages pass (changed only for names and layout).

## Assumptions

- No backend or API change is needed.
- The `ImageThumbnail` cache stays as it is.
- The capture component keeps its internals; only its buttons and its place change.
