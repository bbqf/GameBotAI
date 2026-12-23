# UI Guidelines

Last reviewed: 2026-12-23 (feature 239, the sub-tab order, the chip Idle, and the queue rules; feature 216, the Clear list button of the Alerts page; feature 215, the Alerts page, and features 203, 204, 205, 206, 207, 208, 209, 210, 211, and 212, and the final check of all pages, with the Queues filter bar)

These rules give all pages of the web UI one design, on the phone and on the desktop. The phone layout is the base. The
desktop layout uses the same parts, in the same order, with more space.

This document adds to [mobile-ui-principles.md](mobile-ui-principles.md). Where the two documents do not agree, this
document is correct. Two old rules change:

- Old rule 5 ("Cards, not tables") changes to "one list component" (rule L1). On the phone the list still shows rows that
  look like cards.
- Old rule 11 ("Desktop does not change") does not apply to work that moves a page to these guidelines.

The mockups are in [ui-guidelines/](ui-guidelines/). The HTML sources are in
[ui-guidelines/mockups/](ui-guidelines/mockups/). Open an HTML file in a browser to see or change a mockup.

| Image | Content |
|-------|---------|
| [1-list-pattern.png](ui-guidelines/1-list-pattern.png) | Queues list, buttons, status chips, navigation |
| [2-form-detail-editor-logs.png](ui-guidelines/2-form-detail-editor-logs.png) | Form page, detail page, step editor, Execution Logs |
| [3-settings-images-backup-panel.png](ui-guidelines/3-settings-images-backup-panel.png) | Settings and More, Configuration, Images, Backup & Restore, side panel |
| [4-queue-detail.png](ui-guidelines/4-queue-detail.png) | Queue detail (stopped and running), queue settings form page, phone queue detail. The screenshot and the progress bar of the "Now running" card in frame 2 need API data and are not shown now. |
| [5-step-panels.png](ui-guidelines/5-step-panels.png) | Fields of the step side panels: Edit if, Edit loop (While and Count), Edit break, and Edit step. Source: [5-step-panels.html](ui-guidelines/mockups/5-step-panels.html). |
| [6-settings-pages.png](ui-guidelines/6-settings-pages.png) | The pages under Settings: Execution logs, Configuration (one-value edit in the side panel), Gamepacks, Update, and Execution. Source: [6-settings-pages.html](ui-guidelines/mockups/6-settings-pages.html). |

![List pattern](ui-guidelines/1-list-pattern.png)

## 1. Tokens

Use only these values. Do not write a color, a size, or a radius directly in a component. Put new values in
`src/theme/tokens.ts` and `src/theme/global.css` first.

| Token | Value | Use |
|-------|-------|-----|
| Font | System font (`Segoe UI`, `system-ui`) | All text. No web font. |
| Text sizes | 12 / 13 / 14 / 15 / 20 / 22 px | Header labels / meta / body / phone row title / phone page title / desktop page title |
| Text input font on phone | 16 px | Stops the iOS zoom on focus. |
| Spacing | 4, 8, 12, 16, 20, 24 px | Gaps and padding |
| Radius | 6 (thumbnail), 8 (button, input), 10 (card, list), 14 (dialog) | |
| Text | `#0f172a`, muted `#475467` | |
| Background | page `#f5f7fb`, surface `#ffffff`, border `#dfe5f2` | |
| Primary | `#2563eb`, soft `#e4edff` | Primary button, active tab, selected item |
| Danger | `#b91c1c`, soft `#fdecec` | Delete, failed |
| Success | `#15803d`, soft `#e7f6ec` | Running, done, on |
| Warning | `#b45309`, soft `#fdf1e3` | Paused, conflicts |
| Idle | `#64748b`, soft `#eef1f5` | Stopped, unknown |
| Block colors | loop `#7c3aed`, if `#0891b2` | Step editor only |

The buttons are flat. They have no gradient and do not move on hover.

## 2. Sizes

| Part | Desktop | Phone |
|------|---------|-------|
| App bar | 56 px | 56 px |
| Text button, input, select | 40 px | 40 px, tap area 44 px |
| Icon button | 36 x 36 px, icon 20 px | 44 x 44 px, icon 20 px |
| List row | 56 px | 64 px (two lines) |
| Step row in the step editor | 56 px | 56 px |
| Menu row, checkbox row | 56 px | 56 px |
| Key-value row | 40 px | 40 px |
| List header row | 40 px | none |
| Status chip | 24 px high, 96 px wide | 20 px high, width from the text |
| Thumbnail in a row | 40 x 40 px | 40 x 40 px |
| Footer bar | 68 px | 68 px |
| Side panel | 480 px wide | full page |
| Form width | max. 720 px, centered | full width |
| Step editor width | max. 880 px, centered | full width |

## 3. Navigation

- **N1. Main areas.** The phone and the desktop show the same areas with the same names, icons, and order:
  Queues, Monitor, Alerts, Authoring (desktop only), Settings (desktop) / More (phone). The Settings tab uses the
  gear icon. The More tab uses the three-dots icon.
- **N2. Phone.** A bottom tab bar with 4 tabs: Queues, Monitor, Alerts, More.
- **N3. Desktop.** Top tabs with an icon and a name, in the app bar.
- **N4. Second level.** On the desktop, the sub-tabs of Authoring go in a second row under the app bar. The pages of Settings go
  in a side navigation at the left (feature 234).
  - Authoring: Sequences, Commands, Games, Images, Backup & Restore. A click on the Authoring tab opens Sequences.
  - Settings, group "Emulators and games": Emulators, Game install, Account backups, Gamepacks. Group "System": Execution logs,
    Alert settings, Execution, Configuration, Update. A click on the Settings tab opens Emulators.
  - A tab, a sub-tab, or a Settings entry opens its main view, also when it is the active one. Edits that are not saved
    are not lost: the page asks first.
- **N5. More.** On the phone, More is a page of menu rows in the same two groups, with a heading for each group: Emulators, Game
  install, Account backups, Gamepacks, Execution logs, Alert settings, Configuration, and Update (56 px high). A menu
  row has an icon, a name, and a chevron. The group "Desktop only" follows, with the dimmed rows Execution logs and
  Authoring and the text "Use a computer". A dimmed row is not a button. A page opened from More shows a back arrow
  that returns to More.
- **N6. Detail pages.** The header has a back-arrow icon button and the title. Do not use the text "← Back".
- **N7. Connection.** The app bar shows the connection state ("Online", or the connection-lost banner).

## 4. Page header

- **H1.** The title is on the left. One primary button can be on the right. Other page actions are secondary buttons or
  go in a "⋮" menu.
- **H2.** A detail page header has: back arrow, title, status chip (if the item has a state).
- **H3.** The filter bar goes under the header. Filters are never inside a table header. The controls are 40 px high
  and use 14 px text. Example (mockup 1): Queues has "Filter by name" and the select "Status" (All statuses, Running,
  Paused, Stopped) on the desktop. On the phone it has only "Filter by name", over the full width and 44 px high. A
  filter that finds no row shows an empty state; the list does not go away.
- **H4. Page surface.** The page header and the page content are on the page background. There is no white card
  around the full page. Lists, forms, and help blocks have their own cards. The title is at the same height on all
  pages of the same navigation level.

## 5. Buttons and icons

- **B1. Five button types only:**
  - Primary: blue fill. Max. one on a screen.
  - Secondary: white with a grey border.
  - Danger outline: white with red text. For Delete on a page or in a form.
  - Danger: red fill. Only for the action button in a confirmation dialog.
  - Icon button: no border, muted icon, soft blue background on hover. Red icon for Delete.
- **B2. Where to use text and where to use icons.** Use text buttons for page, form, and dialog actions. Use icon
  buttons only in rows and in toolbars. Each icon button has a tooltip and an `aria-label`.
- **B3. One icon set.** All icons are inline SVG from one set (Material style, 24 px view box) in one shared module. Do
  not use text glyphs such as ⠿ ↑ ↓ ✕ ✓ ▶ ▾ ▸ ⋯ ☰ as icons.
- **B4. One icon for one action.** The same action has the same icon on all pages: play, pause, stop, edit (pencil),
  duplicate, delete (bin), more (⋮), open (chevron to the right), back (arrow), close (✕ as SVG), drag handle, expand (chevron), upload, download,
  search, filter, add (+).
- **B5. Delete.** Delete is red and always asks for confirmation (rule D1). In a row, Delete is always in the "⋮" menu.

## 6. Lists and tables

- **L1. One list component.** All lists use one shared component. On the desktop it shows a table. On the phone it
  shows rows.
- **L2. Fixed columns.** The desktop table uses `table-layout: fixed`. Each column has a fixed width in px. Only one
  column (normally the name) gets the remaining width. The columns do not change width when the data changes.
- **L3. Fixed rows.** All rows have the same height (see section 2). Text in a row does not wrap. Long text ends with
  "…". The full text shows in the tooltip and on the detail page.
- **L4. Phone rows.** Line 1: the name. Line 2: the status chip and one meta value. On the right: max. one main
  action icon and the "⋮" menu.
- **L5. Row actions.** Desktop: max. 3 icon buttons and the "⋮" menu. Phone: max. 1 icon button and the "⋮" menu. The
  actions column has a fixed width: (number of icons x 36 px) + gaps.
- **L6. Actions do not move.** An action that is not available now stays in its position and is dimmed. It does not
  go away. So the other icons do not move.
- **L7. Row click.** A click or a tap on the row (not on an action) opens the item: the detail page or the edit page.
  The name is not a separate link.
- **L8. Empty values.** An empty cell shows "—". It is not blank.
- **L9. Numbers and times.** Numbers align on the right and use tabular digits. Times and technical values (paths, IDs)
  use a monospace font.
- **L10. Thumbnails.** An image shows as a 40 x 40 px thumbnail in the row. There is no grid view.
- **L11. Expandable rows.** The expand chevron is an icon button in a fixed 48 px first column. The expanded panel is
  a full-width row under the row. It can have any height. The normal rows keep their height.
- **L12. Big lists.** Paging at the bottom with 25 rows on each page. No endless scroll.
- **L13. Filters.** Filters are chips (on or off) on the phone and on the desktop. On the phone a filter icon in the
  header opens all filters as a form page.
- **L14. States.** Loading, empty, and error states have one design for all lists, with the same text: "Loading…",
  "No items.", and the error text with a **Try again** button.

## 7. Status chips

- **S1.** One status chip component for all states. Each state has one color (see section 1) and a dot.
- **S2.** On the desktop the chip has a fixed width (96 px), so the column does not change.
- **S3.** The text of the chip is one word: Running, Idle, Paused, Stopped, Failed, Done, On, Off. "Idle" is a queue that runs
  and has no due work. It has the standby color (`--gb-color-standby`).
- **S4.** A device state (Live, Not live) is also this chip, also in a key-value row and in a phone meta line. Do not
  use a separate badge style.

## 8. Forms

- **F1.** The label is above the field. Never at the side.
- **F2.** Fields are in cards. Each card has a heading. The cards and the fields have the same order on the phone and
  on the desktop.
- **F3.** On the desktop the form is max. 720 px wide and centered. Use max. 2 columns, and only for short fields.
- **F4. Footer bar.** A footer bar at the bottom of the screen is always visible. Delete (danger outline, only in edit
  mode) is on the left. Cancel and Save are on the right. Save is always the last button. A short summary text can be
  on the left (for example "Changes are not saved").
- **F5. Errors.** A field with an error has a red border and the error text under it. Do not use a pop-up.
- **F6. Choices.** On/off values use a toggle. A choice of 2 to 4 values uses a segmented control. More values use a
  select. Exception: a choice inside a fixed list row uses a select, because a segmented control does not fit the row on
  the phone.
- **F7. Two modes on one page** (for example Backup and Restore) use a segmented control at the top of the page.
- **F8. Checkbox lists** use 56 px rows. The first row is "Select all" with a count.

## 9. Detail pages

- **P1.** The header follows rule H2.
- **P2. Actions.** On the desktop the main actions are text buttons in the header, with "⋮" for other actions. On the
  phone the same main actions (max. 2) are in the footer bar, and the other actions are in "⋮" in the app bar.
- **P3.** Key-value data is in a card. The label (muted) is on the left. The value is on the right.
- **P4.** A list in a detail page uses the list component.
- **P5.** On the desktop use max. 2 columns. On the phone use 1 column with the same order.

### Queue detail (feature 210)

- **Q1. Detail page and settings page.** A queue opens as a detail page that shows what the queue runs and its state. The
  settings are a separate form page ("Settings · <name>", also "New queue") with the cards General, Run, and Emulator
  instance and recovery. The footer has Cancel and Save (last). A switch hides the fields that depend on it.
- **Q2. Header actions.** Stopped: "Settings" and "Start" (primary). Running: "Settings", "Pause" or "Resume", and "Stop"
  (danger outline). "⋮" holds Duplicate, Reload from template, Unlink game, and Delete (last, danger).
- **Q3. Cards.** The main column has the card "Now running" (a running queue only) and the card "Sequences". The side
  column (320 px) has the read-only card "Queue" (key-value) and the card "Template".
- **Q4. Groups.** The five groups are titled sections of one list. A row is 56 px (64 px on the phone): handle, switch,
  name with a detail line, Run next, Edit, and "⋮" (Move to <group>, Remove). An empty group shows the drop zone
  "Drop a sequence here.".
- **Q5. Entry edit.** "Edit" opens the entry in the side panel with a draft. Apply writes the draft. Cancel, close, and
  Escape keep the entry.
- **Q7. Activity and links** (feature 239). A failure-policy pause shows "Paused after failures" and the action Resume. A
  failed device check shows the mark in the Activity column. The Device value of a running queue is a link to the monitor
  of its emulator, and the back arrow of the monitor opens the queue again.
- **Q6. Phone.** The app bar has the back arrow and the queue name (the entry name on the entry page). The page has the
  same cards in the same order. The footer bar has the main actions (Start, or Pause and Stop). The entry page has the
  footer Cancel and Save, and a "Drop your changes?" dialog.

## 10. Step editor

- **E1.** Each step is one 56 px row: drag handle, number (desktop), type icon, title and one detail line, actions.
- **E2.** The type icon has a colored background: blue for an action, purple for a loop, teal for an if.
- **E3.** A loop or an if is a block with a 4 px colored left border. Its child steps are indented by 28 px. The last
  row of the block is "Add step to …".
- **E4. Reorder.** Drag on the phone and on the desktop. "Move up" and "Move down" are in the "⋮" menu for keyboard and
  touch use. There are no ↑ or ↓ buttons in the row.
- **E5. Row actions.** Desktop: Edit, Duplicate, and "⋮". Phone: "⋮" only.
- **E6. Edit a step.** On the desktop a side panel opens (rule D2). On the phone a form page opens.

Implementation (feature 208): `StepRow` is the row and `StepBlock` is the block (E1 to E3). The number follows the tree: "2", "2.1",
and the else steps of an if continue the count after the then steps. Add rows ("Add step to loop", "Add step to then") end each
child list. The side panel is `StepEditorPanel`. It edits a draft copy; Cancel, the close icon, and Escape drop the draft, and
**Apply** writes it into the form. Edit on another row with a changed draft asks "Drop the changes to this step?". The Sequences
page and the command form use the same rows. The block colors are the tokens `--gb-color-block-loop` and `--gb-color-block-if`
(with `-soft` and `-bg` forms).

### Step panel fields (feature 211)

- **SF1.** Each field has a label above it, and the field is full width. A muted section heading groups the fields:
  "Condition" and "Limit". The panel title names the step type, so no badge ("If", "While", "Break") shows.
  "Step" and "Command step" are the only fields that share a line.
- **SF2.** Readable texts replace the raw values. The stored values do not change. Example: "Image shows" for
  `imageVisible`, "Result of a step" for `commandOutcome`, "Ran" for `executed`. The texts are in
  `components/sequences/conditionText.ts`, and the row details use the same words in lower case.
- **SF3.** An on/off value is the shared Toggle: "Invert the condition (NOT)" has a help text under it. A value with 2 to
  4 choices is the shared SegmentedControl: "Expected result", "Operator" (the signs =, ≠, >, <, with accessible names),
  and "Stop the loop".
- **SF4.** A reference to a step is a select with the label "Step". Its first option is "Select a step". The options are
  the steps before the edited step, as "Step <number> · <title>" (the number and title of the row). A stored value that is
  not in the list stays as an extra option, so no data is lost. `ConditionStepsContext` gives the list to the fields.
- **SF5.** The image field (`ImageSelectorDropdown`) looks like a select: 40 px high, the thumbnail (24 px) and the name on
  the left in normal weight, "Select image…" in the muted color when no image is set, and an arrow on the right.

### Settings pages (feature 212)

- **ST1. Execution logs.** The page has one filter bar with no labels above the controls: "Filter by name", "Status",
  "Origin", "Filter by time", and on the right "Time". The controls in a filter bar are selects. This is an exception to
  rule F6, so that the bar stays on one row at 1024 px; F6 applies to form fields. A run row is 56 px high. A step row is
  48 px high, with an indent of 24 px for each level. The status is a chip. A failed result has the danger color. The
  expand control is an icon button with a chevron that turns, and it is not shown for a run with no steps.
- **ST2. Configuration.** The page has the cards "Connection", "Sign-in devices", "Parameters", and "Policy files". A
  parameter is a 56 px row (64 px on the phone) with the source as a chip. "Edit <name>" opens the 480 px side panel with
  one value, the switch "Use the default value", Cancel, and Apply (last). Apply sends one key. A row that the page cannot
  change shows the `lock` icon with the name "Read-only". A policy file is a row that opens its list in place.
- **ST3. Gamepacks.** A row has one main action: primary "Update" or secondary "Install". The other versions and "Show
  changes" are in the "⋮" menu. "Dry run" and "Take over objects with the same name" are switches in a card. The catalog
  settings are a form card with "Save catalog" (primary, last).
- **ST4. Update.** The versions and the state are a key-value card. The actions are in the page header on the desktop
  ("Check for updates", then "Install <version>"). On the phone they are in the footer bar ("Check", "Install <version>").
  The release notes are normal text, and a line that starts with "- " is a list item. The install confirm uses the shared
  confirm dialog.
- **ST6. Alerts** (feature 215). The page shows the alert events in a `ListView` with the columns Time, Status, Queue,
  Sequence, and Text. The filter bar has 5 text fields (placeholder and `aria-label` "Filter by time", and so on), 40 px
  high, with 14 px text. Each header is a sort button. The phone shows one field "Filter" and no sort. The page has
  these exceptions: S3 (the status texts have 2 words, for example "Goal reached"), L13 (the table has a paging row with
  "Page N of M" and no row action), and ST1 (the filter bar has text fields, not a search box). The header has the
  button "Clear list" (danger outline, `delete` icon, feature 216). It is off when the list has no events and no filter
  is set. The confirm dialog (rule D1) has the title "Clear N alert events?" with the count of all events, not only
  the filtered events, and the red button "Clear". The result shows in the message area.
- **ST5. Execution.** The page has the cards "Session", "Run a command", and "Run a sequence" in 2 columns (1 column under
  1100 px). A click on a session row selects its game and device. There is no free session id field. An error shows in the
  card that caused it.

## 11. Dialogs and panels

- **D1. Confirmation dialog.** One design for all confirmations. The title is a question with the number of items
  ("Delete 3 queues?", "Restore 209 items?"). One sentence tells the effect. The buttons are Cancel and the action. The
  action is red (danger) when it deletes or replaces data.
- **D2. Side panel.** On the desktop, the edit form for one item of a list opens in a 480 px side panel on the right.
  The list stays visible. The edited row has a light blue background and a 3 px blue line on the left. The panel has a
  header (title and close icon), the form, and its own footer with Cancel and Apply. **Apply** changes the item in the
  list. **Save** in the page footer saves the page. On the phone the same form is a full page.
  While the panel is open, the list shows only its main columns (the name, the status, and the actions). Mark the other
  columns as secondary. Thus all rows and their actions stay visible, with no sideways scroll. The other columns come
  back when the panel closes.

## 12. Checklist (pass or fail)

Use this list together with the [phone checklist](mobile-ui-principles.md#checklist-pass-or-fail).

- [ ] The page uses only the tokens of section 1. No direct colors or sizes.
- [ ] The page header and the page surface follow H1 to H4.
- [ ] Each list uses the shared list component, with fixed column widths and fixed row heights.
- [ ] The columns do not change width when the data changes, a row expands, or an action turns off.
- [ ] Row actions are icon buttons with a tooltip. Max. 3 on the desktop, 1 on the phone, and "⋮".
- [ ] Delete is red, is in "⋮" in rows, and asks for confirmation with the shared dialog.
- [ ] All icons come from the shared icon set. No text glyphs as icons.
- [ ] The form uses labels above the fields, cards, and the footer bar.
- [ ] The phone and the desktop show the same parts in the same order.
- [ ] All new text is STE.

## 13. Shared components

The shared components are in `src/web-ui/src/components/ui/`. Import them from `components/ui`. Each component uses
only the tokens of section 1, and each hover rule is inside `@media (hover: hover)`.

- **Icon, icons.ts**: the one icon set. Rule: all icons come from the shared icon set (checklist). Feature 208 adds `loop`, `branch`, `tap`, `timer`, and `image`.
- **ListView sort** (feature 215): `ListColumn.sortKey`, and the optional `ListView` props `sort` and `onSortChange`. A header with a sort key is a button. The active header has `aria-sort` and the `collapse` (A to Z) or `expand` (Z to A) icon. A list with no `sort` prop does not change.
- **InfoDialog** (feature 212): a dialog with a title, text, and one "Close" button. It uses the style of ConfirmDialog. "Show changes" of a gamepack uses it.
- **lock icon** (feature 212): a closed lock for a read-only row (rule ST2).
- **StepRow, StepBlock, StepAddRow** (`components/steps/`): one 56 px step row, the block with a colored left border, and the add row (rules E1 to E3).
- **StepEditorPanel** (`components/steps/`): the side panel of one step with a draft, Cancel, and Apply (rules E6 and D2).
- **Toggle** (feature 210): `hideLabel` keeps the text as the accessible name only (a switch in a row). `invalid` and `describedBy` set `aria-invalid` and `aria-describedby`. The optional `testId` (feature 211) sets `data-testid` on the switch button.
- **Queue detail components** (`components/queues/`, feature 210): `QueueDetail`, `QueueSettingsPage`, `QueueSummaryCard`, `NowRunningCard`, and `EntryEditPanel` are used by the Queues page and the phone queue view. They are not shared outside Queues.
- **Button**: variants `primary`, `secondary`, `danger-outline`, and `danger`. 40 px high. Rule: the red color
  is for danger only (section 11, D1).
- **IconButton**: an icon with a required accessible name and a tooltip. 36 px, and 44 px on the phone. Rule: row
  actions are icon buttons with a tooltip.
- **PageHeader**: the title, an optional back button, an optional status chip, and the page actions (rules H1 to H4).
- **StatusChip**: a dot and one word, with the same size and colors on all pages.
- **ListView**: the list component. A table with fixed column widths and 56 px rows on the desktop, and two-line rows
  of 64 px on the phone. Rule: the columns do not change width when the data changes. While a side panel is open,
  set `compact` (the list hides the columns with `secondary: true`) and `selectedRowKey` (the open row gets its mark),
  as rule D2 says.
- **RowActionMenu**: the "more" menu of a row. A danger item is last and is red. Rule: Delete is in the menu of a row.
- **FooterBar**: the bar at the bottom of a form page (section 9). The target form of the Notifications area uses it.
- **ConfirmDialog**: the one confirmation dialog (rule D1). The focus starts on Cancel. The optional `details` prop shows extra content (for example a warning) between the message and the buttons. The optional `confirmDisabled` prop turns off only the confirm button (for example after a 409 answer); `busy` turns off both buttons.
- **SidePanel**: a form panel. It is 480 px wide at the right edge on the desktop, and a full page with a "Back" button on
  the phone. The page stays visible on the desktop. The focus moves into the panel on open and back to the opener on
  close. Escape closes it. Rule: D2.
- **Toggle**: an on/off switch with a label (40 x 24 px, a 44 px hit area on the phone). Rule: F6.
- **SectionHeader**: the title (`h3`) of a section of a page, with optional actions on the right.
- **SideNav** (feature 234): the vertical navigation of the Settings pages (desktop, 200 px wide). Props: `ariaLabel`, `groups`
  (each with a `title` and `items`), `active`, and `onSelect`. It has the roles `tablist` and `tab`. ArrowUp, ArrowDown, Home, and
  End move the focus. The group heading is small capital text. The class `app--settings` of `.app` puts it left of the content.
- **Emulators page** (feature 234, `components/emulators/`): `EmulatorList` (cards with a state chip, the settings in one line, the
  match with the recommended settings, and icon buttons), `EmulatorSettingsForm` (the settings in a `SidePanel`),
  `CreateEmulatorForm`, `DeleteEmulatorDialog`, `BulkApplyDialog`, and `RecommendedSettingsCard`. A change of a running emulator
  asks in a `ConfirmDialog` first. The text of each dialog says what GameBot does.
- **SubTabs**: the row of sub-tabs under the app bar (desktop, 44 px high). Props: `ariaLabel`, `tabs`, `active`, and
  `onSelect`. The active tab is in the tab order. ArrowLeft, ArrowRight, Home, and End move the focus only. Enter and
  Space select. Authoring and Settings use it.
- **AppBar** (`components/AppBar.tsx`): the desktop app bar (56 px) with the brand "GameBot", the 5 top tabs with
  icons, and the connection state ("Online" or "Connection lost"). The phone uses `PhoneTabBar` and `MorePage`.
- **Navigation icons**: `queue`, `monitor`, `alerts`, `authoring`, `logs`, `execution`, `gamepacks`, and `update`
  are in `icons.ts` (feature 205).
- **Form page card style** (`ui-form`): a form page puts its form in `ui-form`: 720 px wide, centered, with each `FormSection` as a card, labels above the fields, and a red border and text for an invalid field. The Games and Commands pages use it with `PageHeader` (back arrow) and `FooterBar` (Delete on the left, Cancel and Save on the right). A form with the step editor (the Sequences page) adds `ui-form--wide` (maximum 880 px); the other rules are the same.
- **List page classes**: `ui-filter-bar` (the filter input above the list), `ui-message-area` (the success and error messages above the list), `ui-num` (a number cell), and `ui-references` (the "Referenced by:" list in a delete dialog).
- **Authoring helpers** (`components/authoring/`): `useDeleteFlow` holds the state of a delete dialog (target, busy, and the 409 conflict with its references). `DeleteReferences` shows the conflict in the dialog `details`. The Games and Commands pages use both.
- **SegmentedControl**: a radio group of equal-width options, 40 px high. The selected option has the primary-soft background and primary text. Props: `ariaLabel`, `options`, `value`, `onChange`, `disabled`, and `testId`. An option can have `ariaLabel` (the accessible name when the visible text is a sign). A `value` that no option has (for example an empty text) means that no option is selected, and the first option has the tab stop (feature 211). The arrow keys move the focus and select (with wrap). Backup & Restore uses it for the modes (feature 209). The step panels use it for results, operators, and "Stop the loop" (feature 211).
- **Image field** (`components/images/ImageSelectorDropdown`, feature 211): the trigger looks like a select (rule SF5). The search, the clear button, the stale warning, and the error text do not change.
- **CheckboxList**: a titled list of checkboxes with 56 px rows (rule F8). The first row is "Select all" with the count "<n> of <m>" and a checked, unchecked, or mixed state. Props: `ariaLabel`, `title`, `items`, `selected`, `onChange`, and `disabled`. Backup & Restore uses it (feature 209).
- **Row thumbnail** (`.ui-thumb`): a 40 x 40 px image with radius 6 and `object-fit: contain`, in a 64 px list column. `ImageThumbnail` shows a box with the `image` icon while the image loads or when it fails. The Images list uses it (feature 209). The image detail page uses `ui-detail-grid` with the cards Preview, Details, Replace image, and Detect; below 900 px the grid has one column.
- **Form field classes**: `ui-form-card`, `ui-field`, `ui-field__label`, `ui-field__input`, `ui-field--error`,
  `ui-field__error`, and `ui-field__help`. A field has its label above it, and an error text under it. Rules: F1, F5.

The old `components/queues/IconButton.tsx` and `features/execution/StatusChip.tsx` are wrappers or old components
until all pages move to the shared components.