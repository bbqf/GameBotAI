# Research: Move the Images and Backup & Restore pages to the shared UI components

## R1. Only the data that exists

- **Decision**: No image size column, no usage counts, no per-item conflict choice, no queues or configuration in the backup.
- **Rationale**: The API gives only image ids in the list, the metadata on the detail page, and a conflict report with names. The user asked for one UI PR per area; the extra data needs backend work.

## R2. Shared `CheckboxList`

- **Decision**: A shared component for the "Select all" list (rule F8).
- **Rationale**: Rule F8 is a general rule; other pages (for example a future backup of queues) can use it. A tri-state checkbox needs the `indeterminate` property, which only a ref can set; one tested component holds this detail.

## R3. Shared `SegmentedControl`

- **Decision**: A radio group of buttons.
- **Rationale**: Rules F6 and F7 name the segmented control for 2 to 4 choices and for two modes on one page; the parameter choice field has its own copy, which can move to this component later.

## R4. New image as a page view

- **Decision**: "Upload image" opens a form page; the capture panel goes there as a second card.
- **Rationale**: Rule L1 (the list page has only the list) and the form page pattern of features 206–207.

## R5. Detail grid

- **Decision**: Use `ui-detail-grid` and `ui-detail-side` of feature 204 (picture left, 320 px column right).
- **Rationale**: The same layout as the Monitoring detail page; rule P5.
