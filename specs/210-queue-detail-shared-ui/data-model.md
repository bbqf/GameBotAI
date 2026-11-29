# Data Model: Move the queue detail and edit pages to the shared UI components

No backend data changes. `QueueDto`, `QueueDetailDto`, `QueueMonitorDto`, the template types, and all payloads do not change.

## UI state (new)

| Name | Where | Fields |
|------|-------|--------|
| settingsOpen | `QueuesPage` | Boolean; with `creating` and `detail` it gives the view: list, detail, settings. |
| Entry edit | page (stopped) / `RunningQueueEditor` (running) | `editingEntryId`, `draft: { schedule: EntrySchedule; parameterValues: ParameterBinding[] }`, `original` |
| Remove target | page / `RunningQueueEditor` | `entryId`, `name` |
| Settings dirty | `QueueSettingsPage` | the form differs from the values when the page opened |
| Phone title | `PhoneQueuesView` → `App` | queue name, entry name, or the area label |

## Queue summary rows (`queueSummaryRows`)

| Label | Value | When |
|-------|-------|------|
| Emulator | `emulatorSerial` | always |
| Device | "Live" or the "Not live" mark | running |
| Game | `linkedGameName` or "—" | always |
| Cycle | "On" / "Off" | always |
| Pause when idle | "After <idleThresholdSeconds> s" / "Off" | always |
| Smart scheduling | "On, <window> min window" / "Off" | always |
| Resume after restart | "On" / "Off" | always |
| Device recovery | "Off" or the current recovery summary | always |
| Running since | local time of the run start | running |

Phone rows: Emulator, Game, Device (running).

## Entry detail line (`entryDetailLine`)

`<schedule summary>` + (`parameters` ? " · parameters set") + (`!enabled` ? " · Off") + (`stale` ? " · <stale text>") + (running ? " · " + state), with state: running → "Running", queued → "Queued", scheduled → "Scheduled", idle → "Waiting".

## Chip

| Status | operatorPause | Chip |
|--------|---------------|------|
| Stopped | — | stopped "Stopped" |
| Running | none | running "Running" |
| Running | pausing | paused "Pausing" |
| Running | paused | paused "Paused" |
