# UI Contract: Settings pages layout

The unit tests and the browser tests (`tests/e2e/settings-pages-layout*.spec.ts`) check these items. Tolerance 1 px.

## S1. All pages (desktop 1280)

- One `.ui-page-header` per page, title = the sub-tab name. No white card surface that holds the page header.
- No element with a class that starts with `btn` (old buttons); no text "▸", "▾", "⠿".
- No sideways scroll at 1024 px.

## S2. Execution logs

| Item | Check |
|------|-------|
| Refresh | button "Refresh" in the header |
| Filter bar | `.ui-filter-bar` with controls named "Filter by name", "Status", "Origin", "Filter by time", "Time"; all on one row (same top ±4 px) |
| Run row | 56 px; a chip with the texts of LOG_STATUS_CHIP |
| Expand | button with `aria-expanded`; names "Expand sub-elements" / "Collapse sub-elements"; absent for a run with no steps |
| Step row | 48 px; the name cell indent 24 px per depth |
| Failed result | danger color |

## S3. Configuration

| Item | Check |
|------|-------|
| Cards | headings "Connection", "Parameters", "Policy files" |
| Connection | fields "Service address", "Access token", switch "Remember the token" |
| Parameter row | 56 px desktop, 64 px phone; source chip; "Edit <name>" or "Read-only" |
| No old controls | no "Apply All", no inline value input in a row |
| Edit panel | dialog "Edit <name>", 480 px wide on the desktop; field "Value"; switch "Use the default value"; Cancel, Apply (last) |
| Apply | one update call with only one key |
| Policy files | rows "Execution log policy", "Logging policy" with `aria-expanded` |

## S4. Gamepacks

| Item | Check |
|------|-------|
| Row | 56 px desktop, 64 px phone; chip "Installed" / "Update" / "Not installed" |
| Main action | "Update" (primary) / "Install" (secondary) / none |
| Menu | "More actions for <name>": "Install <version>"…, "Show changes" |
| Options | switches "Dry run", "Take over objects with the same name" |
| Catalog | "Catalog location", "Token", switch "Allow http addresses", "Clear token" (only with a token), "Save catalog" (last) |

## S5. Update

| Item | Check |
|------|-------|
| Actions | desktop header: "Check for updates", "Install <version>" (last); phone footer bar: "Check", "Install <version>" |
| Card | `.ui-kv` with Installed version, Latest version, Status, Last check |
| Notes | card "What is new in <version>"; list items; font not monospace |
| Confirm | dialog "Install update <version>?" with "Cancel" and "Stop queues and install" |

## S6. Execution

| Item | Check |
|------|-------|
| Layout | 2 columns at 1280 px; 1 column under 1100 px |
| Session card | "Game", "Device", "Start session"; session rows with a chip and "Stop" |
| Run cards | "Run a command" (Command, "Run command"), "Run a sequence" (Sequence, "Run sequence") |
| No SessionId | no field named "SessionId" and no text "sessionId" |

## S7. Phone (360 x 640)

- Configuration, Gamepacks, Update: app bar back arrow to More; rows 64 px; tap targets ≥ 44 px; no sideways scroll at
  320, 360, 390 px; the Update footer bar with "Check" and "Install <version>".
