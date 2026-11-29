# Research: Move the Settings pages to the shared UI

## R1. The extra white card around the pages

- Decision: Remove the wrapper surface for the five Settings areas only (plan note 1), so that the page header is on the
  page background as on Queues and Authoring.
- Rationale: FR-001; the screenshots show a white card that holds the page header and all content.

## R2. Time filter of the logs

- Decision: Keep the current text filter `filterTimestamp` as "Filter by time" in the filter bar.
- Rationale: The API has no time range. The mockup's "Last 24 hours" select would need new API data (out of scope).

## R3. Status filter of the logs

- Decision: A select with All, Running, Done, Failed that sends '', running, success, failure as `filterStatus`.
- Rationale: These are the final states of a run (`ExecutionStatus`). The free text filter allowed other words, but
  the API matches the state text, so these values give the same results.

## R4. Configuration edit and reset

- Decision: One-key apply through the existing `onApply(updates)` callback with one key. `null` means reset (the current
  list sends `edits[key] || null`, so an empty edit already is a reset). The switch "Use the default value" sends `null`.
- Rationale: No API change; the user chose the one-value edit.
- Read-only rule (current `ConfigParameterRow`): source Environment, Configuration, or NetworkFile, or the names
  GAMEBOT_BIND_HOST and GAMEBOT_PORT. A secret is editable (password field) and shows masked.

## R5. Policy files

- Decision: Open in place in the "Policy files" card (spec clarification 1). The parameter count shows after the list
  loads; before that the detail line shows only the file name.
- Rationale: No navigation state; the current `ConfigFileSection` load and save stay.

## R6. Execution sessions

- Decision: The selected session is the running session of the selected game and device (current
  `selectedRunningSession`). A row click sets both selects. `manualSessionId` goes away; the call gets the selected
  session id or `undefined`.
- Rationale: The user chose to remove the field; the current page with an empty field already uses this rule.

## R7. Tests to update

- Unit: `src/__tests__/configuration.spec.tsx`, `execution.spec.tsx`, `navigation.spec.tsx`, `App.phone.test.tsx`,
  `App.phoneHistory.test.tsx`, `App.desktopOnly.test.tsx`, `PhoneEntryNavigation.test.tsx`,
  `components/__tests__/ConfigParameterRow.test.tsx`, `components/phone/__tests__/MorePage.test.tsx`,
  `PhoneTabBar.test.tsx`, `ConnectionBanner.test.tsx`, `features/execution/__tests__/*` (ExecutionPerf, ExecutionZoom,
  RunningSessionsList), `pages/__tests__/ExecutionLogs*.test.tsx` (7 files), `executionLogGrid.test.ts`,
  `GamepacksPage.test.tsx`, `UpdatePage.test.tsx`, `types/__tests__/navigation.test.ts` (only where the old texts or
  structure are checked).
- Browser: `tests/e2e/navigation-layout.spec.ts`, `navigation.spec.ts`, `mobile.spec.ts`, and any spec found by a search
  for the old texts ("Apply All", "Backend Connection", "SessionId", "Check for Update", "Filter timestamp").
