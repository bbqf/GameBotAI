# Data Model: Move the Images and Backup & Restore pages to the shared UI components

No backend data changes. The services `images.ts` and `backup.ts` and their payloads do not change.

## UI state

| Name | Where | Fields |
|------|-------|--------|
| ImagesView | `ImagesListPage` | `{ kind: 'list' } \| { kind: 'new' } \| { kind: 'detail'; id }` |
| Image delete target | `ImagesListPage`, `ImageDetailPage` | `id`, `busy` |
| Mode | `BackupRestorePage` | `'backup' \| 'restore'` (default `'backup'`) |
| Selected file name | `BackupRestorePage` | The name of the chosen file, shown in card 1. |
| Restore confirm open | `BackupRestorePage` | Boolean. |

## Derived values

| Value | Rule |
|-------|------|
| Items selected | `selectedCommandIds.size + selectedSequenceIds.size` |
| Restore total | `totalCommands + totalSequences + totalImages` |
| Restore conflicts | `conflictingCommandNames.length + conflictingSequenceNames.length + conflictingImageIds.length` |
| Select all state | all → checked; none → unchecked; else → mixed (`indeterminate`) |

## Image list columns

| Column | Width | Value |
|--------|-------|-------|
| Thumbnail | 64 px | 40 x 40 image or placeholder |
| Image ID | flexible | id (monospace) |

Row actions: Open (icon `open`) and "⋮" with Delete (danger).

## Image details card

| Label | Value |
|-------|-------|
| ID | id (`data-testid="selected-image-id"`) |
| Content type | `contentType` or "—" |
| Size | "<sizeBytes> bytes" or "—" |
| File name | `filename` or "—" |
| Updated | `updatedAtUtc` or "—" |
