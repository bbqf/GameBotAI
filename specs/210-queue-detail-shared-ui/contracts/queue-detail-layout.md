# Contract: Queue detail layout (feature 210)

Desktop 1280 px (D) and phone 360 x 640 (P). The browser tests and the unit tests check these points.

| ID | Check |
|----|-------|
| D-01 | Stopped queue detail: "Back" button, heading = the name, chip "Stopped", buttons "Settings" and "Start" (primary, after Settings), and "More actions for <name>". |
| D-02 | "⋮" items: Duplicate, Reload from template (with a template), Unlink game (with a game), Delete (last, danger). |
| D-03 | `.ui-detail-grid`: right column 320 px (±1) with the cards "Queue" and "Template". |
| D-04 | The Sequences card shows the 5 group titles in order; an empty group shows "Drop a sequence here."; each `[data-testid="queue-entry"]` is 56 px (±1). |
| D-05 | Each entry row has "Enable <name>" or "Disable <name>" (switch), "Edit <name>", "More actions for <name>", and the run-next button; no gear button. |
| D-06 | "Edit <name>" opens `.ui-side-panel` (480 px ±1) "Edit <name>" with Cancel and Apply; the row is selected; the row name is visible left of the panel. |
| D-07 | Apply after setting "Timer" 14:00: the entry is in the group "Scheduled" and its detail line shows the timer. Cancel keeps the entry. |
| D-08 | "Settings" opens "Settings · <name>": cards General, Run, Emulator instance and recovery; the switches "Cycle execution", "Pause game when idle", "Smart scheduling", "Resume after service restart"; the footer with Cancel and Save (last). |
| D-09 | Turning "Pause game when idle" off hides "Idle threshold (seconds)". |
| D-10 | "Create queue" in the list opens "New queue" with an editable Emulator and no Game field. |
| D-11 | Running queue: chip "Running"; buttons "Settings", "Pause", "Stop"; the card "Now running" above the Sequences card; the running entry row has `queue-entry-row--running`. |
| D-12 | At 1024 x 768: no sideways scroll on the detail and the settings page. |
| D-13 | A queue name of 200 characters: the header title is one line with "…" (title height less than 2 lines). |
| P-01 | The app bar shows a "Back" button and the queue name; no "← Back" text. |
| P-02 | The phone detail: chip line; the Sequences card with group titles; each row 64 px (±1); the footer "Start" at least 44 px high. |
| P-03 | A tap on a row opens the entry page: app bar title = the entry name; card "Schedule"; the footer with Cancel and Save. |
| P-04 | No sideways scroll at 320, 360, and 390 px on the detail and the entry page. |
