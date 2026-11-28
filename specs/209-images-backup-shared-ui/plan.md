# Implementation Plan: Move the Images and Backup & Restore pages to the shared UI components

**Branch**: `209-images-backup-shared-ui` | **Date**: 2026-11-28 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/209-images-backup-shared-ui/spec.md`

## Summary

Move the Images list to `PageHeader`, the filter bar, and `ListView` with 40 x 40 thumbnails; add a "New image" form
page for upload and capture; move the image detail to the detail grid of feature 204 with cards and the shared delete
dialog. Add a shared `SegmentedControl` and a shared `CheckboxList` ("Select all" row, rule F8), and use them on
Backup & Restore with footer bars and the shared confirmation dialog. No API change.

## Technical Context

**Language/Version**: TypeScript 5.6, React 18.3  
**Primary Dependencies**: Vite 8; shared components in `src/web-ui/src/components/ui/` (`PageHeader`, `ListView`, `Button`, `IconButton`, `RowActionMenu`, `ConfirmDialog`, `FooterBar`, the `ui-form`, `ui-kv`, `ui-detail-grid`, `ui-message-area`, `ui-filter-bar` classes); no new dependency  
**Storage**: N/A  
**Testing**: Jest 29 + Testing Library (`src/pages/__tests__/BackupRestorePage.test.tsx`, `src/components/images/__tests__/EmulatorCaptureCropper.spec.tsx`, `src/__tests__/navigation.spec.tsx`, new image page tests); Playwright 1.49 (project `chromium`, 1280 px)  
**Target Platform**: Current desktop browsers (Authoring is desktop-only on the phone)  
**Project Type**: Web application (frontend only: `src/web-ui`)  
**Performance Goals**: The list shows less than 200 ms after the ids arrive; thumbnails load after the rows (no layout shift: the cell is fixed at 40 x 40); the detail opens with the same calls as now.  
**Constraints**: The API calls and payloads do not change. Tokens only in CSS; hover rules only inside `@media (hover: hover)`. No backend change.  
**Scale/Scope**: 3 pages (Images list, Image detail, Backup & Restore), 1 new page view (New image), 2 new shared components (`SegmentedControl`, `CheckboxList`), the capture component buttons, about 5 changed test files, 1 new browser test file.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: Authoring keeps the phone support level `desktop-only`. `SegmentedControl` and `CheckboxList` also follow the phone rules (44 px tap targets in the phone layout), because other pages can use them later.

| Gate | Status | Note |
|------|--------|------|
| I. Code quality | Pass | Two shared components; no `window.confirm`; no inline dialog; old CSS goes away. |
| II. Testing | Pass | New tests for the shared components and the pages; one new browser test file. |
| III. UX consistency | Pass | Rules L10, F7, F8, D1, P1–P5. Phone level stated. |
| IV. Performance | Pass | Goals above; no new call. |
| V. Living documentation | Pass | `docs/ui-guidelines.md` section 13 and "Last reviewed"; `specs/STATUS.md` line 209. |
| VI. STE | Pass | New UI text: "Upload image", "Filter by ID", "No images.", "New image", "Upload a file", "Capture from emulator", "Enter an image ID.", "Select a file.", "Preview", "Details", "Replace image", "Detect", "Delete image <id>?", "What to include", "Select all", "<n> of <m>", "<n> items selected", "Download backup", "Select file…", "Checking the file for conflicts…", "Check the content", "These items exist and will be replaced:", "No conflicts.", "Restore <n> items?", "Restore another file". |
| Version bump | Pass | Done in phase 2 before the push. |

## Project Structure

### Documentation (this feature)

```text
specs/209-images-backup-shared-ui/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/images-backup-layout.md
└── tasks.md
```

### Source Code

```text
docs/ui-guidelines.md                                   # section 13, Last reviewed

src/web-ui/src/
├── components/ui/SegmentedControl.tsx                  # new
├── components/ui/CheckboxList.tsx                      # new (Select all row, rule F8)
├── components/ui/__tests__/SegmentedControl.test.tsx   # new
├── components/ui/__tests__/CheckboxList.test.tsx       # new
├── components/ui/index.ts, ui.css                      # exports, styles
├── components/images/ImageThumbnail.tsx                # placeholder box with the image icon
├── components/images/EmulatorCaptureCropper.tsx        # shared Button
├── pages/images/ImagesListPage.tsx                     # list, new image view, detail view switch
├── pages/images/NewImagePage.tsx                       # new (or a view inside ImagesListPage)
├── pages/images/ImageDetailPage.tsx                    # PageHeader, grid, cards, delete dialog
├── pages/BackupRestorePage.tsx                         # segmented modes, cards, footer bars, dialog
└── pages/__tests__/*.test.tsx                          # changed and new
src/web-ui/tests/e2e/
├── helpers/authoringMock.ts                            # images and backup routes
└── authoring-images-backup-layout.spec.ts              # new (chromium)
```

## Design

### `SegmentedControl`

```ts
type SegmentedOption<T extends string> = { value: T; label: string };
type SegmentedControlProps<T extends string> = { ariaLabel: string; options: SegmentedOption<T>[]; value: T; onChange: (v: T) => void; disabled?: boolean };
```

- `<div role="radiogroup" aria-label className="ui-segmented">` with `<button type="button" role="radio" aria-checked tabIndex={selected ? 0 : -1} className="ui-segmented__option">`.
- Keys: ArrowRight / ArrowDown → next (wrap), ArrowLeft / ArrowUp → previous (wrap); the key moves the focus and calls `onChange`.
- CSS: `.ui-segmented` inline-flex (or flex with `width: 100%` when `block`), border 1 px border-strong, radius 8, padding 2 px, surface background; options flex 1, height 36 px inside a 40 px control, 14 px 600, muted text, no border; `[aria-checked="true"]` primary-soft background and primary text, radius 6; focus-visible outline; hover inside the media query.

### `CheckboxList`

```ts
type CheckboxItem = { id: string; label: string };
type CheckboxListProps = { ariaLabel: string; title: string; items: CheckboxItem[]; selected: Set<string>; onChange: (next: Set<string>) => void; disabled?: boolean; testId?: string };
```

- `<fieldset className="ui-checklist" aria-label>` with `<legend className="ui-checklist__title">{title}</legend>`; the first row `<label className="ui-checklist__row ui-checklist__row--all">` with an input checkbox (`aria-label="Select all <title>"`, `checked = all`, `indeterminate` set by a ref when some), the text "Select all", and the count "<selected> of <total>" on the right (muted, tabular digits); then one row for each item (`label` + checkbox + text with "…"). Each row 56 px, bottom border, padding 0 16 px, gap 12 px; checkbox 18 px.
- "Select all" click: if all are selected → empty set; else → all ids.

### Images

- `ImagesListPage` holds the view state: `{ kind: 'list' } | { kind: 'new' } | { kind: 'detail'; id: string }` and the list message (`message`, `error`). `useResetSignal` → list view.
- List view: `PageHeader title="Images" actions={<><Button variant="secondary" icon="reload" onClick={load} disabled={loading}>Refresh</Button><Button variant="primary" icon="upload" onClick={() => setView({ kind: 'new' })}>Upload image</Button></>}`
  (the primary button is the last); the message area; the filter bar (`aria-label="Filter by ID"`, placeholder "Filter by ID");
  `ListView` with `ariaLabel="Images table"`, `tableClassName="images-list"`, `rowTestId` `image-row-<id>`, columns:
  - Thumbnail: width 64, header "" (an accessible header text "Thumbnail" hidden for the eye), render `<ImageThumbnail imageId={id} className="ui-thumb" alt="" />`.
  - Image ID: flexible, `<span className="ui-mono">{id}</span>`, `text` = id.
  - `rowActions`: visible `[{ id: 'open', label: 'Open', ariaLabel: 'Open <id>', icon: 'open', onSelect }]`, menu `[Delete (danger)]`; `menuLabel` "More actions for <id>"; `onRowClick` = open.
  - `state`: loading / error with no data (`onRetry: load`) / empty "No images." / ready.
- Delete: one `ConfirmDialog` in `ImagesListPage` ("Delete image <id>?", "You cannot undo this.", danger "Delete", `busy` while it runs). Success → reload, message "Image deleted."; error → close, error in the message area.
- `ui.css`: `.ui-thumb { width: 40px; height: 40px; border-radius: 6px; object-fit: contain; background: var(--gb-color-surface-alt); display: block; }`. `ImageThumbnail` placeholder: `<span className="image-thumbnail--placeholder ui-thumb">` with `<Icon name="image" size={18} />` centered and muted.
- New image view (`NewImagePage`): `PageHeader onBack={toList} title="New image"`; `<div className="ui-form">` with
  `<form aria-label="Upload image form" onSubmit>`: card "Upload a file" (`FormSection` with the fields `create-image-id`
  and `create-image-file`, labels above, errors under the fields with `aria-invalid`); `FooterBar right={<><Button variant="secondary" onClick={toList}>Cancel</Button><Button variant="primary" type="submit" icon="upload">Upload</Button></>}`;
  the order inside the form element: card "Upload a file", card "Capture from emulator" (`<EmulatorCaptureCropper />`),
  then the `FooterBar` as the last child (so Upload is a submit button of the form and the footer stays at the bottom).
  All buttons of the capture card are `type="button"` (the default of `Button`), so they do not submit the form.
  Upload success → `setView({ kind: 'detail', id })`, message "Image uploaded.", reload the list in the background.
  Upload error → the form error.
- `EmulatorCaptureCropper`: replace its plain buttons with `Button` (same texts, `disabled`); remove its `<h3>` when the
  card gives the heading (the card title "Capture from emulator"); keep all internals.

### Image detail

- `ImageDetailPage` props get `onBack`. Render: `PageHeader onBack={onBack} title={id} actions={<Button variant="danger-outline" icon="delete" onClick={openDelete} disabled={uploading}>Delete</Button>}`;
  the message area (error `role="alert"`, message `role="status"`, not-found text as now);
  `<div className="ui-detail-grid">`:
  - Left column: card "Preview" (`.ui-card` or `FormSection`-like card: heading `h3`) with `<img className="image-detail__preview" alt="Preview of <id>">` (CSS: max-width 100%, height auto, radius 6, border 1 px border token); card "Details" with `ui-kv` rows: "ID" (`data-testid="selected-image-id"`), "Content type", "Size" ("<n> bytes"), "File name", "Updated" ("—" when empty).
  - Right column (`ui-detail-side`, 320 px): card "Replace image" (file input with a label "File", `Button` "Upload new" and `Button` "Overwrite", same disabled rule `uploading || !file`); card "Detect" (the current fields with labels above; `Button` "Run detect"; the results as now).
- Delete: the shared `ConfirmDialog` ("Delete image <id>?", "You cannot undo this.", danger "Delete"). Confirm → the current delete logic without `window.confirm`; success → `onDeleted()` (the list page shows "Image deleted.").
- `ui-detail-grid` already turns into one column in the phone query; add a rule for widths below 900 px on the
  desktop: one column (so 1024 px with the card padding still fits).

### Backup & Restore

- State: `mode: 'backup' | 'restore'` (default `'backup'`); the current state of each mode stays when the mode changes
  (render both and hide the other, or keep the state in the page; the state is already in the page).
- Render: `PageHeader title="Backup & Restore"`; `<SegmentedControl ariaLabel="Mode" options={[Backup, Restore]} />`
  (margin 0 0 16 px); the message area; `<div className="ui-form">`:
  - Backup: card "What to include" with `CheckboxList` "Commands" and `CheckboxList` "Sequences" (only groups with
    items); the empty text; `FooterBar left={<span className="ui-muted">{n} items selected</span>} right={<Button variant="primary" icon="download" disabled={nothingSelected || backupLoading} onClick={handleDownloadBackup}>{backupLoading ? 'Generating backup…' : 'Download backup'}</Button>}`.
  - Restore: card "1. Select a backup file": the hidden input (`data-testid="restore-file-input"`, `accept=".zip"`),
    `Button variant="secondary" icon="upload"` "Select file…" that clicks the input, the file name (keep the `File` of
    the phase; for `uploading` keep the file name in a new state `selectedFileName`), "Checking the file for
    conflicts…" while `uploading`. Card "2. Check the content" when the phase is `conflict_report`: the totals line,
    the conflict text and lists (headings "Commands", "Sequences", "Images"), or "No conflicts."; `FooterBar left={<span className="ui-muted">{total} items · {conflicts} replaced</span>} right={<><Button variant="secondary" onClick={handleCancelRestore}>Cancel</Button><Button variant="primary" onClick={() => setConfirmOpen(true)}>Restore</Button></>}`.
    `total` = totalCommands + totalSequences + totalImages; `conflicts` = the sum of the 3 conflict list lengths.
  - `ConfirmDialog` (`open={confirmOpen}`): title `Restore ${total} items?`; message as FR-020; confirm "Restore";
    `danger={conflicts > 0}`; `onConfirm` → close the dialog and run `handleConfirmRestore`.
  - Phases `applying`, `success`, `error` show in the message area: "Restoring…" (`role="status"`); the success text
    with `Button` "Restore another file" (→ idle); the error (`role="alert"`) with `Button` "Try again" (→ idle).
  - Keep the singular/plural only as the numbers give: use the plain texts of the spec ("<n> items") for all n; do not
    add new plural logic.

### CSS removal

- Remove the old rules listed in FR-023 after a search (styles.css and other CSS files); keep a rule that other code
  uses.

## Complexity Tracking

No constitution violations.
