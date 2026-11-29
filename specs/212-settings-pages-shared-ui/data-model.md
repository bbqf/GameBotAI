# Data Model: Move the Settings pages to the shared UI

No stored data changes. The types below are view models.

## LogRow (executionLogGrid.ts)

| Field | Rule |
|-------|------|
| key | unique per run or step |
| depth | 0 for a run, 1+ for steps |
| expandable | true when the run or step has steps (run: `childCount > 0`) |
| time, name, type, origin, result | the current projected texts; `type` with a capital first letter |
| status | `ExecutionTreeNodeStatus` → chip by LOG_STATUS_CHIP |

## LOG_STATUS_CHIP

| Status | Text | Chip tone |
|--------|------|-----------|
| running | Running | run (success color) |
| success | Done | ok |
| failure | Failed | fail (danger) |
| skipped | Skipped | idle |
| not_executed | Not run | idle |
| no_break | No break | idle |

## ParameterRow

`name`, `value` (string; "••••" when `isSecret`), `source` (chip text: File, Environment, Configuration, Default,
Network file), `readOnly` (R4 rule).

## ConfigEditDraft

`value: string` (empty for a secret), `useDefault: boolean`. Apply is on when `useDefault` or `value !== shown value`
(secret: `value !== ''`). Apply sends `{ [name]: useDefault ? null : value }`.

## GamepackRow

`name`, `installedVersion | null`, `versions[]` (API order), `latest = versions[0]`, `state`:

- `update` when a version has `updateAvailable`, main action primary "Update" (installs that version);
- `notInstalled` when `installedVersion` is empty, main action secondary "Install" (installs `latest`);
- `installed` otherwise, no main action.

Menu: "Install <version>" for each version that is not the main action version and not installed; "Show changes".

## UpdateView

| Status chip | Condition |
|-------------|-----------|
| Installing… | an attempt is in progress |
| Check failed | `lastCheck.status === 'checkFailed'` |
| Update available | `lastCheck.status === 'updateAvailable'` |
| Up to date | `lastCheck.status === 'upToDate'` |
| — (no chip, "Not checked") | no last check |

Install button: `updateAvailable && canInstallHere && no attempt in progress`.

## ReleaseNotes

`parseReleaseNotes(text)` → blocks: a run of lines that start with "- " or "* " is one list; other non-empty lines are
paragraphs.
