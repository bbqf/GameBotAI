# Implementation Plan: Move the Settings pages to the shared UI

**Branch**: `212-settings-pages-shared-ui` | **Date**: 2026-11-29 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/212-settings-pages-shared-ui/spec.md`

## Summary

Restyle the five pages under Settings with the shared UI components (proposal 6): Execution logs (filter bar, 56/48 px
tree rows, status chips, chevron buttons), Configuration (cards, parameter list, one-value edit in the side panel,
policy files that open in place), Gamepacks (list with one main action, "⋮" for other versions, switches, catalog form
card), Update (key-value card, header or footer actions, shared confirm dialog), and Execution (Session card with a
session list, run cards, no SessionId field). Remove the extra white card around the pages. No API change.

## Technical Context

**Language/Version**: TypeScript 5.6, React 18.3  
**Primary Dependencies**: Vite 8; shared components in `src/web-ui/src/components/ui/` (`PageHeader`, `Button`, `IconButton`, `Icon`, `StatusChip`, `Toggle`, `SidePanel`, `FooterBar`, `ConfirmDialog`, `RowActionMenu`, `ListView`, the classes `ui-card-block`, `ui-kv`, `ui-message-area`, `ui-filter-bar`, `ui-form`, `ui-muted`, `ui-num`); no new dependency  
**Storage**: N/A  
**Testing**: Jest 29 + Testing Library (the 25 test files of research R7); Playwright 1.49 (projects `chromium` 1280 px and `mobile` 360 x 640)  
**Target Platform**: Current desktop and phone browsers  
**Project Type**: Web application (frontend only: `src/web-ui`)  
**Performance Goals**: Each page shows its content less than 100 ms after the API answer; the edit panel opens in less than 100 ms; the current poll intervals stay (log auto refresh, update status).  
**Constraints**: All API calls and payloads stay (FR-003), except the SessionId value and the one-key apply. Tokens only in CSS; hover rules only inside `@media (hover: hover)`. 44 px targets and no sideways scroll at 320/360/390 px on the phone pages. No backend change.  
**Scale/Scope**: 5 pages (`ExecutionLogs.tsx`, `Execution.tsx`, `Configuration.tsx`, `GamepacksPage.tsx`, `UpdatePage.tsx`), 3 config components (`ConfigParameterList`, `ConfigParameterRow`, `ConfigFileSection`), 1 new component (`ConfigEditPanel`), 1 new pure module (`pages/settingsText.ts` for chip and text maps), 1 new icon (`lock`), `App.tsx` render functions, CSS in `styles.css`, `GamepacksPage.css`, `Execution.phone.css`, `phone.css`; about 25 changed test files and 2 new browser test files plus 1 helper.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: Configuration, Gamepacks, and Update keep their current phone level and stay on More (feature 205); Execution logs and Execution stay "desktop only". The phone pages follow `docs/mobile-ui-principles.md` (44 px targets, no sideways scroll, back to More) and `docs/ui-guidelines.md`.

| Gate | Status | Note |
|------|--------|------|
| I. Code quality | Pass | Shared components replace own buttons, dialogs, and badges; the inline-edit code of the config list goes away; ESLint `jsx-a11y`. |
| II. Testing | Pass | Changed tests (layout and names); new unit tests per contract; 2 new browser test files. |
| III. UX consistency | Pass | Proposal 6 approved by the user; proposal 3 E/F; rules H1–H3, B1–B5, L1–L8, F1–F8, P1–P5, D1, D2, S1–S3. |
| IV. Performance | Pass | Goals above; no new call. |
| V. Living documentation | Pass | `docs/ui-guidelines.md` (Settings pages subsection, image table, section 13 for the `lock` icon, Last reviewed), the mockup files, `docs/mobile-ui-principles.md` feature list, `specs/STATUS.md` line 212, `CHANGELOG.md`. |
| VI. STE | Pass | New UI texts are in the spec (FR-004 to FR-020) and the contract. |
| Version bump | Pass | Done in phase 2 before the push. |

## Project Structure

### Documentation (this feature)

```text
specs/212-settings-pages-shared-ui/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/settings-pages-layout.md
└── tasks.md
docs/ui-guidelines/6-settings-pages.png                # mockup image (in the design commit)
docs/ui-guidelines/mockups/6-settings-pages.html       # mockup source (in the design commit)
```

### Source Code

```text
src/web-ui/src/
├── App.tsx                                  # render functions: no extra card; PageHeader per page
├── components/ui/icons.ts                   # new icon: lock
├── pages/settingsText.ts                    # new: status chip maps (log, gamepack, update), release notes parser
├── pages/ExecutionLogs.tsx                  # filter bar, list, chevron IconButton, chips
├── pages/executionLogGrid.ts                # depth, hasChildren, chip state per row
├── pages/Execution.tsx                      # Session card, run cards, no SessionId
├── features/execution/RunDetails.tsx/.css   # container only
├── pages/Configuration.tsx                  # cards; Connection; Policy files rows
├── components/ConfigParameterList.tsx       # list rows, filter, reorder, Edit; no Apply All
├── components/ConfigParameterRow.tsx        # one row (desktop 56 px, phone 64 px)
├── components/ConfigEditPanel.tsx           # new: SidePanel (desktop) / full page (phone) with Value, default switch
├── components/ConfigFileSection.tsx         # list of one file, in place
├── pages/GamepacksPage.tsx/.css             # list, main action, ⋮, options card, catalog card, changes dialog
├── pages/UpdatePage.tsx                     # kv card, header/footer actions, ConfirmDialog, notes list
├── styles.css, pages/Execution.phone.css, components/phone/phone.css   # remove unused rules
src/web-ui/tests/e2e/helpers/settingsMock.ts                 # new
src/web-ui/tests/e2e/settings-pages-layout.spec.ts           # new
src/web-ui/tests/e2e/settings-pages-layout.mobile.spec.ts    # new
```

**Structure Decision**: Frontend only. Each page keeps its file. One pure module holds the chip and text maps, so that
the pages and the tests use the same words.

## Phase 0: Research

See [research.md](research.md). No NEEDS CLARIFICATION is left.

## Phase 1: Design

- [data-model.md](data-model.md): view models (log row, parameter row, gamepack row, update view) and the text maps.
- [contracts/settings-pages-layout.md](contracts/settings-pages-layout.md): the UI contract (names, roles, sizes) that the unit and browser tests check.
- [quickstart.md](quickstart.md): how to check the feature.

## Implementation notes

1. **App.tsx**: find the wrapper that gives the extra white surface around the Settings pages (the `.content` panel or a
   page class) and remove it for these five areas only, so the page header is on the page background as on Queues. Keep
   `PageHeader` per page on the desktop (Execution logs: in `ExecutionLogs.tsx`; others in `App.tsx` or the page; one
   header per page). The phone keeps `PhoneHeader` with the back arrow.
2. **settingsText.ts**: `LOG_STATUS_CHIP` (running→Running/run, success→Done/ok, failure→Failed/fail,
   skipped→Skipped/idle, not_executed→Not run/idle, no_break→No break/idle), `gamepackState(pack)` →
   `installed | update | notInstalled` and its chip text, `updateStatusChip(status, attempt)`, `parseReleaseNotes(text)`
   → blocks of paragraphs and list items, `capitalize(type)`.
3. **Execution logs**: the filter bar uses `ui-filter-bar` with `aria-label` on each control. The expand button is
   `IconButton` with `icon="open"` and a CSS turn (`.is-open { transform: rotate(90deg) }`); keep the current
   `aria-label` texts ("Expand sub-elements" / "Collapse sub-elements"). Row heights by CSS (`height: 56px` run,
   `48px` step), indent `padding-left: calc(depth * 24px)` on the name cell. The table uses `table-layout: fixed` and a
   `colgroup`.
4. **Configuration**: `ConfigParameterList` loses `edits`, `dirty`, and "Apply All"; it renders rows and an `onEdit(param)`
   callback; reorder stays. `ConfigEditPanel` owns the draft: `value` (string), `useDefault` (bool); Apply calls
   `onApply({ [name]: useDefault ? null : value })` (the existing callback type) and closes on success; it shows the
   thrown error. On the phone (`useLayoutMode`) the panel renders as a full page with `PhoneHeader`-style back and a
   `FooterBar`; use the same pattern as the phone entry page of feature 210. `ConfigFileSection` renders inside the
   "Policy files" card when its row is open; the detail line shows the file name, and " · <n> parameters" after the list of
   that file has loaded (research R5); the page does not load the files before a row opens.
5. **Gamepacks**: one list (`ListView` or a table with fixed columns). The main action derives from `gamepackState`. The
   `RowActionMenu` items: `Install <version>` for each version that is not the main action version, then "Show changes".
   The changes dialog uses the shared dialog markup of `ConfirmDialog` (or a small `InfoDialog` in `components/ui` if
   `ConfirmDialog` cannot hide its second button; document it in section 13). Toggles replace the checkboxes.
6. **Update**: `ConfirmDialog` replaces the own `confirm-dialog`; header actions via `PageHeader` actions on the desktop;
   `FooterBar` on the phone; `ui-kv` card; notes via `parseReleaseNotes`.
7. **Execution**: grid `display:grid; grid-template-columns: 1fr 1fr` with a media rule under 1100 px. The session list
   uses list rows; `onClick` sets `selectedGameId` and `selectedAdbSerial` from the session. Remove `manualSessionId` and
   its input; the run calls get the session id of `selectedRunningSession` or `undefined` (the same value as an empty
   field now). Each card has its own message state (start/stop, command, sequence).
8. **Icon**: add `lock` (Material "lock") to `components/ui/icons.ts` and its icon test list.
9. **CSS**: remove unused rules after a search (`execution-logs-filter-group`, `execution-logs-expand` glyph styles,
   `config-param-*` inline styles, `badge-env`/`badge-file`/`badge-default` if unused elsewhere, `confirm-dialog` if only
   UpdatePage used it, old Gamepacks classes, unused parts of `Execution.phone.css`).
10. **Docs**: `docs/ui-guidelines.md` subsection "Settings pages (feature 212)" with rules ST1–ST5, the image table row,
    section 13 (`lock` icon, any new dialog), Last reviewed; `docs/mobile-ui-principles.md` feature list; `specs/STATUS.md`;
    `CHANGELOG.md`.

## Complexity Tracking

No violation of the constitution.
