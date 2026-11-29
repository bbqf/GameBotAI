# Feature Specification: Move the Settings pages to the shared UI

**Feature Branch**: `212-settings-pages-shared-ui`  
**Created**: 2026-11-29  
**Status**: Draft  
**Input**: User description: "Move the five pages under Settings (Execution logs, Execution, Configuration, Gamepacks, Update) to the shared UI components and to docs/ui-guidelines.md, per proposal 6." The full description is in the pipeline call. On 2026-11-29 the user approved proposal 6 (`docs/ui-guidelines/6-settings-pages.png`, source `docs/ui-guidelines/mockups/6-settings-pages.html`) and chose: one PR for all five pages; the Configuration edit in the side panel for one value ("Apply All" goes away); no "SessionId (optional)" field on the Execution page; the rest as in the mockup. Configuration also follows proposal 3, section E/F.

## Background

The pages under Settings did not change in the earlier PRs of the UI consistency work:

- **Execution logs**: a table with rows of two heights, the status as raw text ("success", "failure"), "▸"/"▾" text glyphs, and a label above each of five filters.
- **Execution**: no shared styles. Native selects across the full window, labels at the side of the fields, h2/h3 headings, a free "SessionId (optional)" field, and a red error line above all sections.
- **Configuration**: collapsible bars, a row with an inline input per parameter, and one "Apply All" button for all changes.
- **Gamepacks**: old buttons, loose checkboxes ("Dry run", "Take over…") next to Refresh, large headings, and change logs in a monospace font.
- **Update**: old buttons, the release notes in a monospace font, and an own confirm dialog.

Each desktop page also sits in an extra white card. The other areas have the page header on the page background.

This is PR 11 of the UI consistency work. Configuration, Gamepacks, and Update are also on the phone (More). Execution logs and Execution stay desktop only.

## Clarifications

### Session 2026-11-29

The pipeline answered these questions itself (no manual review).

- Q: Does a policy file open as a sub-page or in place? → A: In place: a click on the row (or its chevron button) opens the parameter list of the file under the row inside the "Policy files" card, and the chevron turns; a second click closes it. Rationale: no new navigation state, the same pattern as the log rows, and the current file load and save calls stay.
- Q: What does "Show changes" of a gamepack open? → A: A dialog with the title "Changes of <name>", one section per version (version, then the change text as normal text), and one "Close" button. Rationale: read-only text needs no side panel; the dialog uses the shared dialog style.
- Q: What is "the selected session" on the Execution page? → A: The running session of the selected game and device (the current rule). A click on a session row sets the Game and Device selects to its game and device. Rationale: no new state; the run calls stay the same.
- Q: When is Apply of the configuration panel on? → A: When the typed value differs from the shown value, or the switch "Use the default value" is on. For a secret, the field starts empty, and Apply is on only after a typed value or with the switch on. Rationale: an empty secret field must not reset the secret by mistake.
- Q: Rule F6 asks for a segmented control for 2 to 4 values. Do the Status filter (4 values) and the Time display (2 values) of Execution logs use one? → A: No. Controls in a filter bar are selects, so that the bar stays on one row at 1024 px; F6 applies to form fields. Rationale: the filter bar pattern of feature 202 uses selects; the guidelines subsection records this exception (ST1).
- Q: Which version is the "latest version" of a gamepack? → A: The first version in the list from the API (the current order). Rationale: the current page shows the versions in this order.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Find a run in the execution logs (Priority: P1)

An operator opens Settings › Execution logs. One filter bar holds the name search, the Status and Origin selects, the time text filter, and the time display. The list has 56 px rows with a status chip. A run with steps opens in place with a chevron; its steps are 48 px rows with an indent.

**Why this priority**: The logs page is the first sub-tab of Settings and the most used page of the area.

**Independent Test**: Open the page with 14 runs (one running, one failed). Filter by "Failed": only the failed run shows. Open it with the chevron: its steps show as indented 48 px rows with chips.

**Acceptance Scenarios**:

1. **Given** the page is open, **Then** the header shows "Execution logs" and a secondary "Refresh" button, and the filter bar shows "Filter by name", "Status", "Origin", "Filter by time", and "Time" on one row, with no label above each filter.
2. **Given** runs with the states running, success, and failure, **Then** their status chips read "Running", "Done", and "Failed", and each run row is 56 px high.
3. **Given** a run with steps, **When** the operator clicks its chevron button, **Then** the button has `aria-expanded="true"`, the chevron turns, and the steps show as 48 px rows with an indent per depth. A run with no steps has no chevron.
4. **Given** the operator selects "Failed" in "Status", **Then** the list request has the status filter `failure`.
5. **Given** a failed run, **Then** its result text is in the danger color.
6. **Given** a column header, **When** the operator clicks it, **Then** the sort changes as now and the header has `aria-sort`.

---

### User Story 2 - Change a configuration value in the side panel (Priority: P1)

An operator opens Settings › Configuration. The page shows the cards Connection, Sign-in devices (when the sign-in function is on), Parameters, and Policy files. Each parameter is a 56 px list row with the name, the value, the source chip, and Edit (or "Read-only" with a lock). Edit opens the 480 px side panel; Apply saves that one value.

**Why this priority**: The configuration is the main reason to open Settings on the phone and the desktop, and the one-value edit is the user's choice.

**Independent Test**: Open the page. Edit "Detection:DefaultSimilarity", type 0.9, click Apply: one save request with only this key; the row shows 0.9 and the panel closes. A row from the environment has no Edit.

**Acceptance Scenarios**:

1. **Given** the page is open, **Then** the cards "Connection", "Parameters", and "Policy files" show with headings, and no collapsible bar and no "Apply All" button show.
2. **Given** a parameter that the page can change, **When** the operator clicks "Edit <name>", **Then** the side panel "Edit <name>" opens (480 px on the desktop) with the source chip, the field "Value", the switch "Use the default value", Cancel, and Apply.
3. **Given** the panel with a changed value, **When** the operator clicks Apply, **Then** the page sends one update with only this key, the row shows the new value, and the panel closes.
4. **Given** the switch "Use the default value" is on, **When** the operator clicks Apply, **Then** the update for this key has no value (the reset of the current page).
5. **Given** the save fails, **Then** the panel stays open, the field has a red border, and the error text shows under the field.
6. **Given** a parameter from the environment, the configuration, or the network file, or a network parameter, **Then** the row shows a lock with "Read-only" and no Edit button.
7. **Given** the operator drags a row to a new place, **Then** the order is saved as now.
8. **Given** the operator clicks the "Execution log policy" row, **Then** the parameters of that file show under the row in the card (clarification 1) with the same rows and the same edit panel, and Apply saves to that file.

---

### User Story 3 - Install or update a gamepack (Priority: P2)

An operator opens Settings › Gamepacks. Each gamepack is a 56 px list row with the installed version, a status chip, the latest version with its change text, and one main action (Update or Install). "⋮" holds the install of other versions and "Show changes". The install options are switches. The catalog settings are a form card.

**Why this priority**: Gamepacks change seldom, but the page has the most old controls.

**Independent Test**: Open the page with one gamepack with an update and one not installed. The first row has a primary "Update", the second a secondary "Install". Turn on "Dry run" and click "Update": the dry-run notice shows in the message area.

**Acceptance Scenarios**:

1. **Given** a gamepack with an update, **Then** its chip reads "Update" and its main action is the primary button "Update".
2. **Given** a gamepack that is not installed, **Then** its chip reads "Not installed" and its main action is the secondary button "Install".
3. **Given** a gamepack with the latest version installed, **Then** its chip reads "Installed" and the row has no main button, only "⋮".
4. **Given** the operator opens "More actions for <name>", **Then** the menu has "Install <version>" for each other version and "Show changes".
5. **Given** "Dry run" is on, **When** the operator installs, **Then** the request is a dry run and the result shows in the message area, as now.
6. **Given** the catalog card, **When** the operator changes the location and clicks "Save catalog", **Then** the current save call runs; "Clear token" shows only when a token is set.

---

### User Story 4 - Check for and install an update (Priority: P2)

An operator opens Settings › Update. A key-value card shows the installed version, the latest version, the status chip, and the last check. The release notes are normal text. On the desktop the header holds "Check for updates" and "Install <version>"; on the phone the footer bar holds them.

**Why this priority**: The page is small and used seldom, but it is on the phone.

**Independent Test**: Open the page with an update available. The chip reads "Update available" and the header shows "Install 1.13.0". Click it: the confirm dialog "Install update 1.13.0?" opens.

**Acceptance Scenarios**:

1. **Given** an update is available and the service can install here, **Then** the header (desktop) or the footer bar (phone) shows "Check for updates" (secondary; "Check" on the phone) and "Install <version>" (primary, last).
2. **Given** no update, **Then** the chip reads "Up to date" and no Install button shows.
3. **Given** the last check failed, **Then** the chip reads "Check failed" and the error text and the hint show.
4. **Given** release notes with lines that start with "- ", **Then** the notes show as a list in normal text.
5. **Given** the operator clicks "Install <version>", **Then** the shared confirm dialog opens with the title "Install update <version>?" and the confirm button "Stop queues and install".
6. **Given** an install runs, **Then** the chip reads "Installing…" and the progress text shows, as now.

---

### User Story 5 - Run a command or a sequence in a session (Priority: P3)

An operator opens Settings › Execution. The card "Session" has Game, Device, "Start session", and the list of running sessions. The cards "Run a command" and "Run a sequence" use the selected session. There is no SessionId field.

**Why this priority**: The page is a developer tool and desktop only.

**Independent Test**: Start a session, click its row, select a command, click "Run command": the run uses that session.

**Acceptance Scenarios**:

1. **Given** the page is open on a desktop at 1280 px, **Then** the cards show in 2 columns: "Session" on the left, "Run a command" and "Run a sequence" on the right.
2. **Given** running sessions, **Then** each is a list row with the game, the device, a status chip, and a Stop button.
3. **Given** the operator clicks a session row, **Then** the row is selected, the Game and Device selects show its game and device, and its run details show under the list.
4. **Given** a selected session, **Then** "Run a command" shows the help "Runs in the selected session: <game> · <device>."; with no session it shows "Start or select a session first."
5. **Given** the page, **Then** no "SessionId (optional)" field and no text about "sessionId" shows.
6. **Given** a run fails, **Then** the error shows in the message area of that card.

### Edge Cases

- Execution logs with no runs: the empty text shows in the list card, as now.
- A step of a log run with the state `not_executed` or `no_break`: the chip reads "Not run" or "No break".
- Configuration with a secret value: the row shows "••••"; the edit field is an empty password field; Apply stays off until the operator types a value or turns on "Use the default value" (clarification 4).
- A policy file that does not exist yet: the current empty text shows in its list.
- The configuration save fails with a network error: the panel shows the error and keeps the typed value.
- Gamepacks with no catalog location: the current text shows in the list card.
- An install with take-over before a valid dry run: the current rule (lastDryRun gate) stays.
- Update when the service cannot install here (`installBlockedReason`): no Install button, and a muted text in the card gives the reason.
- Execution with no adb devices or no games: the selects show the current empty text and "Start session" is off.
- The phone: Execution logs and Execution stay hidden (desktop-only rows on More, as now).

## Requirements *(mandatory)*

### Functional Requirements

**All five pages**

- **FR-001**: Each desktop page MUST show one PageHeader with its title on the page background, with no extra white card around the page content. The phone pages keep the phone app bar with the back arrow to More.
- **FR-002**: The pages MUST use the shared components: Button, IconButton, StatusChip (or the chip classes), Toggle, SegmentedControl where a form choice has 2 to 4 values (not in a filter bar, clarification 5), the list rows, the cards (`ui-card-block` or equal), `ui-kv`, `ui-message-area`, SidePanel, FooterBar, and ConfirmDialog. No old `btn` classes, no text glyph icons, and no unstyled native controls stay in these pages.
- **FR-003**: All API calls and payloads MUST stay, except the removed SessionId value (FR-020) and the one-key apply of Configuration (FR-012).

**Execution logs (desktop only)**

- **FR-004**: The header MUST have a secondary "Refresh" button that reloads the list.
- **FR-005**: The filters MUST be one filter bar with no label above each filter: "Filter by name" (search), "Status" (All, Running, Done, Failed → '', running, success, failure), "Origin" (All runs, Step-through only), "Filter by time" (the current text filter), and on the right "Time" (Exact local time, Relative time). Each control has an accessible name.
- **FR-006**: The list MUST have fixed column widths (expand 48 px, Time, Name, Type, Status, Origin, Result). A run row MUST be 56 px high; a step row MUST be 48 px high with an indent of 24 px per depth.
- **FR-007**: The expand control MUST be an icon button with a chevron (turned when open) with `aria-expanded` and the current accessible names. A row with no steps MUST have no expand button.
- **FR-008**: The status MUST be a chip: running → Running, success → Done, failure → Failed, skipped → Skipped, not_executed → Not run, no_break → No break. A failed result text MUST use the danger color. The type MUST show as a word with a capital first letter.
- **FR-009**: Sorting, paging, the auto refresh while a run is running, the step tree load and cache, the step links, the condition trace, the wait-for-image details, the empty state, the loading state, and the error MUST stay.

**Configuration**

- **FR-010**: The page MUST show the cards "Connection" (Service address, Access token (password), the switch "Remember the token" with the help "On this device only."), "Sign-in devices" (only when the sign-in function is on), "Parameters", and "Policy files", with headings and no collapsible bars.
- **FR-011**: "Parameters" MUST show the hint "Drag a row to change the order.", the filter "Filter parameters", and a list with the columns drag handle, Parameter, Value (monospace; "••••" for a secret), Source (chip: File, Environment, Configuration, Default, Network file), and Actions ("Edit <name>", or a lock with "Read-only" for a row that the page cannot change: source Environment, Configuration, or NetworkFile, or the network parameters GAMEBOT_BIND_HOST and GAMEBOT_PORT). The drag reorder MUST stay.
- **FR-012**: "Edit <name>" MUST open the side panel "Edit <name>" (480 px on the desktop; a full page with the app bar back arrow and a footer bar on the phone) with the source chip, the field "Value" (password for a secret), the switch "Use the default value", and Cancel and Apply. Apply MUST be on only as clarification 4 says. Apply MUST send one update with only this key (the typed value, or no value when the switch is on), update the row, and close the panel. An error MUST keep the panel open and show the error under the field.
- **FR-013**: The "Apply All" button, the inline inputs, and the change counting MUST go away.
- **FR-014**: "Policy files" MUST show the rows "Execution log policy" and "Logging policy" (56 px, the file name and the parameter count as the detail line, a chevron). A click MUST open the parameter list of that file under the row in the card (the chevron turns; a second click closes it), with the same rows and edit panel; Apply saves to that file.

**Gamepacks**

- **FR-015**: The header MUST have a secondary "Refresh" button. The install notices (texts, summary lines, take-over sentences) MUST show in the message area.
- **FR-016**: "Available gamepacks" MUST be a list with the columns Gamepack, Installed (version or "—"), Status (chip "Installed", "Update", or "Not installed"), Latest version (version and change text in one muted line with an ellipsis and a tooltip), and Actions: one main button (primary "Update" with an update, secondary "Install" when not installed, none when the latest is installed), then "More actions for <name>" with "Install <version>" for each other version and "Show changes" (a dialog with the change text of each version).
- **FR-017**: "Install options" MUST be a card with the switches "Dry run" (help "Checks the gamepack. Nothing changes.") and "Take over objects with the same name" (help "The gamepack replaces them. The old content goes to a backup."). The dry-run gate of take-over MUST stay.
- **FR-018**: "Catalog" MUST be a form card with "Catalog location" (help "A web address or a folder. The token and "Allow http" apply to web addresses only."), "Token" (password; the placeholder "A token is set. Type to replace it." when a token is set), the switch "Allow http addresses" (help "Not secure."), "Clear token" (danger outline, only when a token is set), and "Save catalog" (primary, last).

**Update**

- **FR-019**: The desktop header MUST hold "Check for updates" (secondary) and "Install <version>" (primary, only with an update and when the service can install here). The phone MUST show "Check" and "Install <version>" in a footer bar. The content MUST be max 720 px wide and centered on the desktop: a key-value card (Installed version, Latest version or "—", Status chip: Up to date, Update available, Check failed, Installing…; Last check in local time), the error text and hint for a failed check, the muted reason when the service cannot install here, and the card "What is new in <version>" with the notes as normal text (a line that starts with "- " or "* " is a list item). The install confirm MUST be the shared ConfirmDialog ("Install update <version>?", the current message, "Stop queues and install"). The result notices MUST show in the message area with a "Close" button.

**Execution (desktop only)**

- **FR-020**: The page MUST show 2 columns (1 column under 1100 px): the card "Session" (Game and Device with labels above, primary "Start session", the list of running sessions with game, device, status chip, and a Stop icon button; a click on a row selects that session and its game and device, and its run details show under the list) and the cards "Run a command" (Command, the help of User Story 5, secondary "Run command") and "Run a sequence" (Sequence, the parameter form, secondary "Run sequence"). The "SessionId (optional)" field and the texts about sessionId MUST go away; a run uses the session of the selected game and device, as the current page does with an empty field. Errors and results MUST show in the message area of the card that caused them.

**Style, documents, and tests**

- **FR-021**: The CSS MUST use the design tokens only, with hover rules inside `@media (hover: hover)`. The old rules that are not used after the change MUST be removed.
- **FR-022**: docs/ui-guidelines.md MUST have a subsection for the Settings pages, the new mockup in the image table, section 13 updates if components change, and a new "Last reviewed" line. The mockup MUST be in `docs/ui-guidelines/mockups/6-settings-pages.html` (relative CSS link) and `docs/ui-guidelines/6-settings-pages.png`.
- **FR-023**: The unit tests and the browser tests of the five pages MUST be updated with no weaker behavior checks; new tests MUST cover FR-005 to FR-008, FR-011, FR-012, FR-016, FR-019, and FR-020, plus a desktop and a phone layout test.

### Key Entities

- **Log row**: a run or a step of a run: time, name, type, status, origin, result, depth, and whether it has steps.
- **Parameter**: name, value, source, secret flag, and whether the page can change it.
- **Gamepack row**: name, installed version, versions with their change text, and the derived state (Installed, Update, Not installed).
- **Update state**: installed version, last check, current attempt, last result, and whether the service can install here.
- **Session**: game, device, state, and its run details.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: On the five pages, 100% of the buttons, switches, and chips use the shared components; no text glyph icon remains.
- **SC-002**: All run rows of Execution logs have the same height (56 px ±1), and all step rows 48 px ±1.
- **SC-003**: An operator can change one configuration value with 3 actions (Edit, type, Apply), and the save sends only that value.
- **SC-004**: At 1024 px and at 320/360/390 px (phone pages), no page scrolls sideways.
- **SC-005**: On the phone pages, each tap target is at least 44 px high, and each list row is 64 px high.
- **SC-006**: Each page shows its content in less than 100 ms after the API answer, as now.

## Assumptions

- The API has no time range filter, no parameter types, and no "add parameter" call; the page uses only the current data.
- "Network file" is the text of the source `NetworkFile`.
- The gamepack "latest version" is the first version in the list that the API returns (the current order).
- Execution logs and Execution stay desktop only (feature 205).
- RunDetails keeps its content; only its container changes.
