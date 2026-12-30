# Spec Status Index

This is the at-a-glance audit of every `specs/NNN-*` folder. Each spec's own `**Status**:`
line (just under its title) is the source of truth; this table is the roll-up.

**Specs are immutable per-feature history, not living documentation.** They record what one
feature set out to do at a point in time. For *current* system behaviour, read
[`docs/architecture.md`](../docs/architecture.md), not the specs. When a later feature reworked
or replaced an earlier one, the earlier spec is marked **Superseded** / **iterated by** so a
reader knows it no longer describes today's behaviour.

Status vocabulary:

- **Implemented** — merged; still reflects current behaviour.
- **Implemented (iterated by N)** — merged and still in the product, but a later spec reworked the
  same surface; spec N is authoritative for current behaviour.
- **Superseded by N** — the model this spec describes was replaced; it no longer reflects current
  behaviour (the capability may live on in a different form).
- **Meta** — process/housekeeping spec, not a product feature.
- **Draft (active)** — not yet implemented; the spec currently being worked on.
- **Abandoned** — early attempt that never reached a `spec.md`; superseded by a later proper spec.

## Important corrections to the historical mental model

- **Triggers and Actions are no longer first-class authored objects in the product.** The Authoring
  nav exposes only **Commands, Games, Sequences, Images** (see `src/web-ui/src/lib/navigation.ts`).
  - **Actions** as a data model were removed by **039** and replaced with **Primitive Actions**
    (tap, swipe, key, wait-for-image, connect-to-game, ensure-game-running).
  - **Triggers UI** was deleted by **020**. The trigger *evaluation engine* still exists in the
    domain (`GameBot.Domain/Triggers`, used internally for image/text detection conditions), and
    `Command.TriggerId` is a vestigial field, but there is no trigger-authoring surface.
  - Orphaned dead code still in the tree (not routed): `web-ui/src/pages/TriggersPage.tsx`,
    `services/triggers.ts`, `components/TriggerPicker.tsx`. Candidates for deletion.

## Audit table

| Spec | Title | Status |
|------|-------|--------|
| 001 | Save Configuration | Implemented |
| 002 | Config & HTTP Logging Adjustments | Implemented |
| 003 | Action/Command Refactor | Abandoned (no spec.md; superseded by 019, 039) |
| 004 | Command & Trigger Test Confidence | Implemented |
| 005 | Logging Config Refresh | Abandoned (no spec.md; superseded by 007) |
| 006 | Tesseract Logging & Coverage | Implemented |
| 007 | Runtime Logging Control | Implemented |
| 008 | Evaluate-And-Execute Trigger Guard | Implemented |
| 009 | OCR Confidence via TSV | Implemented |
| 010 | Disk-backed Reference Image Storage | Implemented |
| 011 | Image Match Detections | Implemented |
| 012 | Commands Based on Detected Image | Implemented |
| 013 | Command Sequences | Implemented |
| 014 | Sequence Logic Blocks (Loops & Conditionals) | Superseded by 031–034 |
| 015 | Web UI — Authoring (MVP) | Superseded by 018 |
| 016 | Authoring CRUD UI | Superseded by 018, 020, 039 |
| 017 | Semantic Actions UI | Superseded by 039, 064 |
| 018 | Unified Authoring Object Pages | Implemented |
| 019 | API Structure Cleanup | Implemented |
| 020 | Web UI Navigation Restructure | Implemented (removed the Triggers UI) |
| 021 | Connect to Game Action | Implemented (re-homed as a primitive action by 039) |
| 022 | Images Authoring UI | Implemented |
| 023 | Emulator Screenshot Cropping | Implemented |
| 024 | Authoring & Execution UI Visual Polish | Implemented |
| 025 | Backend and Web UI Installer | Superseded by 026 |
| 026 | Standalone Windows Installer (EXE/MSI) | Implemented |
| 027 | Installer Semantic Version Upgrade Flow | Implemented |
| 028 | Primitive Tap in Commands | Implemented (iterated by 064) |
| 029 | Persisted Execution Log | Implemented |
| 030 | Execution Logs Tab | Implemented (iterated by 063, 050) |
| 031 | Visual Conditional Sequence Logic | Superseded by 032, 033 |
| 032 | Per-Step Optional Conditions | Implemented |
| 033 | Conditional Sequence Steps (Minimal) | Implemented |
| 034 | Command Loop Structures | Implemented (iterated by 066) |
| 035 | Background Screenshot Service | Implemented |
| 036 | UI Configuration Editor | Implemented |
| 037 | Tap Wait-and-Retry Before Execution | Implemented (iterated by 190) |
| 038 | Randomized Sequence Step Delays | Implemented |
| 039 | Primitive Actions Data Model Refactor | Implemented (removed the Action data model) |
| 040 | Wait for Image Primitive Action | Implemented |
| 041 | Preserve Sequence Step Command Names | Implemented |
| 042 | Sequence Loop Step Management | Implemented (iterated by 066) |
| 043 | Reorder Spec Folders | Meta (housekeeping) |
| 044 | Drag and Drop for Command Steps | Implemented |
| 045 | Image Selector Dropdown | Implemented |
| 046 | Emulator Execution Queue | Implemented |
| 047 | Queue Templates | Implemented |
| 048 | Edit Queue Page Layout | Implemented (iterated by 061, 062) |
| 049 | Queue–Template Link with Auto-Load | Implemented |
| 050 | Execution Log Grid Cleanup | Implemented |
| 051 | Queue Execution Runtime | Implemented (FR-013 superseded by 079) |
| 052 | Ensure Game Running Primitive Action | Implemented |
| 053 | Queue Sequence Scheduling | Implemented (iterated by 059, 060, 061) |
| 054 | Key Input and Swipe Primitive Actions | Implemented |
| 055 | Visual Command Recorder | Implemented |
| 056 | Simulate Recorded Step | Implemented |
| 057 | Authoring Backup & Restore | Implemented |
| 058 | Tap-Point Jitter | Implemented |
| 059 | Relative-Time Sequence Scheduling | Implemented |
| 060 | Queue-Start and After-Every-Step Scheduling | Implemented |
| 061 | Drag-and-Drop Scheduling Areas (Queue Template Editor) | Implemented |
| 062 | Queue Management Usability | Draft (active) |
| 063 | Execution Logs Reflect What Was Actually Executed | Implemented (iterated by 050) — renumbered from 049 |
| 064 | Command Editor Rework | Implemented (iterated by 054) — renumbered from 053 |
| 065 | Sequence Self-Rescheduling into the Originating Queue Run | Implemented (iterated by 075) |
| 066 | Break Step Success/Failure Execution Statuses | Implemented |
| 067 | If-Then-Else Conditions in Sequences | Implemented |
| 068 | OCR-Parsed Dynamic Offset for Reschedule-Self | Implemented |
| 069 | Go To Home Screen Action | Implemented |
| 070 | Ensure Emulator Running Action | Implemented |
| 071 | Connect-to-Game Emulator Pre-heal | Implemented |
| 072 | Live Queue Monitor View | Implemented (iterated by 239) |
| 073 | Idle-Pause the Game During Queue Gaps; Retire the MCP Server | Implemented (iterated by 240) |
| 074 | Start the Emulator From a Backend-Only, Session-Less State | Implemented |
| 075 | Deduplicate Self-Rescheduled Sequence Firings | Implemented |
| 077 | Enable/Disable Template Sequences | Implemented |
| 078 | Sequence & Command Parameters | Implemented (iterated by 116, 168) |
| 079 | Concurrent Queue Execution | Implemented |
| 080 | Fix Sequence & Session-Input API Bugs | Implemented |
| 081 | Loop Exit Reason & Nested Step-Outcome References | Implemented (iterated by 117) |
| 082 | Dry-Run / Validate-Only Sequence Mode | Implemented (iterated by 091) |
| 083 | Duplicate Queues | Implemented |
| 084 | Execution Log Retention Default & Long-Run Rotation | Implemented |
| 085 | Device-Scoped Image Detection | Implemented |
| 086 | Queue Cycle Observability | Implemented |
| 087 | Queue Failure Policy and Outbound Notification | Implemented (iterated by 096, 171, 239) |
| 088 | Composite Image Conditions | Implemented |
| 089 | Reference Image Transparency Masks | Implemented (iterated by 090) |
| 090 | Masked Match No-Information Rule | Implemented |
| 091 | Sequence Update Dry Run and Command Reference Existence | Implemented |
| 092 | Self-reschedule Keeps AtQueueStart-only Queue Running | Implemented |
| 093 | Cycling Queue With Nothing Due Waits Instead of Spinning | Implemented |
| 094 | Distinct Reporting of Sequence Time-Limit Cancellation | Implemented |
| 095 | Before-Each-Run Schedule Type | Implemented |
| 096 | Report Idle Pause in Queue Health | Implemented |
| 097 | Alternate Reference Images for One Detection Target | Implemented |
| 098 | Resume Queues After a Service Restart | Implemented (iterated by 226) |
| 099 | Publish Sequence Step Nesting Rules | Implemented |
| 100 | Make a Queue's Live Roster Discoverable | Implemented |
| 101 | Document detect vs detect-all coordinate units | Implemented |
| 102 | Publish primitive action types and payload shapes | Implemented |
| 103 | Retest the condition-model ceiling and document the outcome | Implemented |
| 104 | Queue sessions survive idle gaps between scheduled runs | Implemented |
| 105 | Per-sequence run statistics per queue and the `lastRun` condition | Implemented |
| 106 | Make a wedged emulator visible to the API | Implemented (iterated by 121, 197, 238, 240) |
| 107 | Log each command step under its own step ID | Implemented |
| 108 | Detect does not report a time-limited measurement as an absence | Implemented |
| 109 | A reschedule-self time of day that has passed books the next day | Implemented |
| 110 | A condition on a Loop step is a guard that the runtime obeys | Implemented |
| 111 | Press and hold at a detected point (anchored long press) | Implemented |
| 112 | Truthful tap outcome and an execution log for a single step | Implemented |
| 113 | Reject a malformed sequence step on create | Implemented |
| 114 | Let a parameter choose the reference image | Implemented |
| 115 | Resolve a placeholder in a step parameterBindings value | Implemented |
| 116 | Keep the parameter scope on a run that reschedule-self books | Implemented (iterated by 196) |
| 117 | A Break outcome when its If branch did not run | Implemented (iterated by 222) |
| 118 | One format for timerTimeOfDay | Implemented |
| 119 | Reject an unknown field in a reschedule-self payload | Implemented |
| 120 | Queue Sequence Notifications | Implemented (iterated by 126) |
| 121 | Device Not-Live Alert, Optional Recovery, and Capture Pile-Up Guard | Implemented (iterated by 199, 201) |
| 122 | Exclude Helper Sequences From Success Notifications | Implemented |
| 123 | Reschedule-Self Cancel | Implemented (iterated by 200) |
| 125 | Reschedule-Self Keep Earliest | Implemented |
| 126 | Failure Message Dedup By Last Sent Message | Implemented |
| 127 | Step-Through Sequence Execution | Implemented |
| 128 | OCR Read Endpoint | Implemented |
| 129 | Restart The Game From A Sequence (forceRestart) | Implemented |
| 130 | Region-Restricted Image Detection | Implemented |
| 131 | Auto-Update | Implemented |
| 132 | Persist The Listen Host And Port | Implemented (iterated by 162) |
| 133 | Reduce Build Time | Implemented |
| 134 | Reduce CI Run Duration | Implemented |
| 135 | Reject Unknown Command Step Fields | Implemented |
| 136 | Reject a Parameters Object in Command Requests | Implemented |
| 137 | Notify Alert Dedupe Window | Implemented (iterated by 159) |
| 138 | Document the command "parameters" list in OpenAPI | Implemented |
| 139 | Mobile-Friendly UI | Implemented (iterated by 140) |
| 140 | Phone UI Queue Activity and Navigation | Implemented (real-phone check pending) |
| 141 | Emulator Monitoring | Implemented (iterated by 239; real-emulator check pending) |
| 142 | Quiz Answer Service for Sequences | Implemented (real-emulator check pending) |
| 143 | Gamepack Install | Implemented (iterated by 230: the optional file member `games`) |
| 145 | Export and Import Queue Settings by Name | Implemented |
| 146 | Gamepack Signature Verify | Implemented |
| 147 | Gamepack Remote Catalog | Implemented (iterated by 230: the optional index member `gamePackages`; quickstart walk pending) |
| 148 | Managed Gamepack Update | Implemented (quickstart walk pending) |
| 149 | Gamepack Take-over of User Objects | Implemented (quickstart walk pending) |
| 150 | Gamepack Seed Queue Templates | Implemented (quickstart walk pending) |
| 151 | Fix Gamepack Action Step Command | Implemented |
| 157 | Fix Gamepack Install File Replace Failure | Implemented (quickstart walk pending) |
| 158 | OCR Text Condition for Sequences | Implemented (quickstart walk pending) |
| 159 | Notify Step Delivers to the Notification Targets | Implemented (iterated by 183) |
| 160 | Gamepacks Page Take-Over Option | Implemented (phone check pending) |
| 161 | Gamepack Install Failure Explanation | Implemented (phone check pending) |
| 162 | Installer Bind Address and Port Control | Implemented (production upgrade check pending) |
| 163 | Fix The Second Files In Use Dialog | Implemented (production upgrade check pending) |
| 164 | Digit Keys and Raw Key Codes in Key Input Steps | Implemented (phone check pending) |
| 165 | Sequence Parameters in ocrText Pattern and Expected | Implemented |
| 166 | Fix WaitForImage Timeout on an Image That Is on Screen | Implemented |
| 167 | Sequence Condition on a Step Outcome Inside a Command | Implemented (iterated by 225) |
| 168 | Friendly Sequence Parameters | Implemented |
| 169 | Command Editor Parameter Fields | Implemented |
| 170 | End a Run at Its Time Limit Without a Failure Status | Implemented |
| 171 | Apply Template Changes to a Running Queue | Implemented (iterated by 173, 217, 239) |
| 172 | Split the Largest CI Test Shard | Implemented |
| 173 | Clean Up the Queues Page on the Big Screen | Implemented (iterated by 185, 217, 239) |
| 174 | Wait for Still Step | Implemented |
| 175 | Wait Until an Image Is Gone | Implemented |
| 176 | Use Default Label | Implemented |
| 177 | Fix Installed WaitForImage | Implemented |
| 178 | Force Reinstall Gamepack | Implemented |
| 179 | List-Valued Sequence Parameters | Implemented |
| 180 | Any-of Image List Condition and WaitForImage | Implemented (iterated by 181, 186) |
| 181 | Report Which Image of a List Matched | Implemented (iterated by 186) |
| 182 | Revalidate an Image After an Overwrite | Implemented |
| 183 | Show the Queue Name in Notify Messages | Implemented |
| 184 | Run Next for Unscheduled Tasks | Implemented (iterated by 185, 239) |
| 185 | Sleeker Queue Entries and Parameters on the Phone | Implemented (iterated by 239) |
| 186 | Resolve Parameter Placeholders in Inline WaitForImage | Implemented |
| 187 | Single-Owner Sign-In for Internet Access | Implemented |
| 188 | Before Each Run Before Every Firing | Implemented |
| 189 | Smart Scheduling | Implemented |
| 190 | Trace Noise Cleanup | Implemented |
| 191 | Security Alerts Fix | Implemented |
| 192 | TextInput Command Step | Implemented (iterated by 195) |
| 193 | Parameter Condition | Implemented |
| 194 | Fix Disabled Tests | Implemented |
| 195 | Fix TextInput Characters | Implemented |
| 196 | Booked run uses the current entry parameter values | Implemented |
| 197 | Do not read a stale capture frame in a step | Implemented (iterated by 223, 232, 234) |
| 198 | Show the newest runs of a running queue in the execution log | Implemented |
| 199 | Device Recovery Option in the Queue Form | Implemented (iterated by 239) |
| 200 | Reschedule-Self Cancel step status in the execution log | Implemented |
| 201 | Recovery reboot keeps the queue Running and binds a new session | Implemented |
| 202 | Shared UI components and design tokens; Queues list | Implemented (iterated by 239) |
| 203 | Notifications area on the shared UI components | Implemented |
| 213 | Execution log retention cleanup applies the current period to all entries and removes stray files | Implemented |
| 214 | Run outcome "goal reached": a step ends the run, queue statistics, blue message, and UI | Implemented |
| 215 | Alerts event stream: a table of each alert message that the worker decides to send, with filters, sort, and retention | Implemented |
| 216 | Clear the alert list: a "Clear list" button on the Alerts page and `DELETE /api/alerts/events` | Implemented |
| 217 | Running queue edits save at once on the desktop, and the service applies template changes to the running queue by itself | Implemented |
| 218 | Keep the step log of a sequence run that ends early (time limit, stop, or exception) | Implemented |
| 219 | Read a countdown whose colons OCR reads as 7 (hh:mm:ss-lenient parser) | Implemented (iterated by 220) |
| 220 | Read more damaged countdown forms by position (hh:mm:ss-lenient parser) | Implemented (iterated by 221) |
| 221 | Read 3 or 4 digits before the last colon as hours and minutes (hh:mm:ss-lenient parser) | Implemented (iterated by 227) |
| 222 | A commandOutcome reference to a step that did not run reads as not_executed | Implemented |
| 223 | A screen condition reads a frame from after the previous step, and the guard trace shows each operand result | Implemented (iterated by 224, 234) |
| 224 | The condition trace shows operand results for requireDispatch failure steps, If steps, and Break steps | Implemented |
| 225 | commandStepOutcome reads image_detected for a WaitForImage step that found its image | Implemented |
| 226 | A resume after a service restart does not run again the work that is done | Implemented |
| 227 | Remove all white space from the OCR text in hh:mm:ss-lenient | Implemented (iterated by 233) |
| 228 | Standard and verbose execution logs: an always-on standard log, and a verbose log that a checkbox turns on | Implemented |
| 229 | Reduce the idle memory: log summaries in memory, workstation garbage collector, capture pause after idle time | Implemented |
| 230 | Game install in the emulator: Google Play wizard with the sign-in wait, install without Google (APKPure) with a certificate check and a risk override, Advanced (package folder, saved sources) | Implemented (the manual checks on a test emulator are pending) |
| 231 | Game account backups: back up the account files of a game from one LDPlayer emulator and restore them on the same or a different emulator, with a root change on request, an undo of a failed restore, and download and import | Implemented |
| 234 | When the frame is stale, get a new capture (B-053) | Implemented |
| 235 | Retry a failed watchdog restart, and give a watchdog stop its own reason (B-054, issue 474) | Implemented |
| 233 | Read a 9-character countdown by position, and N as 0, in hh:mm:ss-lenient | Implemented (iterated by 236) |
| 232 | Discard a fully transparent emulator capture and capture again (B-052) | Implemented (iterated by 234, 238) |
| 234 | Emulator management: list, settings, start and stop, create, copy, and delete (with an account backup), recommended settings, one provider contract for emulator types, and a grouped Settings navigation (folder `234-emulator-management`) | Implemented (manual test with a real LDPlayer open) |
| 204 | Monitoring area on the shared UI components | Implemented (iterated by 239) |
| 205 | Navigation (app bar, sub-tabs, bottom bar, More page) on the UI guidelines | Implemented |
| 206 | Commands and Games pages on the shared UI components | Implemented |
| 207 | Sequences list and form page on the shared UI components | Implemented |
| 208 | New step editor (rows, blocks, side panel) for Sequences and the command form | Implemented |
| 209 | Images and Backup & Restore pages on the shared UI components | Implemented |
| 210 | Queue detail and edit pages on the shared UI components (desktop and phone) | Implemented (iterated by 239) |
| 211 | Fields of the step side panels on the shared UI components | Implemented |
| 212 | Settings pages (Execution logs, Configuration, Gamepacks, Update, Execution) on the shared UI components | Implemented |
| 236 | Read O as 0 and I as 1 at a digit position in hh:mm:ss-lenient | Implemented |
| 237 | Keep the queue resume state on a watchdog restart, and wait for the queue runs on a service stop | Implemented |
| 238 | Make a long transparent capture a device fault that starts the queue recovery | Implemented |
| 239 | Clearer Monitor and Queues pages, and tabs that always open their main view | Implemented |
| 240 | Close the emulator during a long idle time | Implemented |

## Numbering notes

- **003** and **005** are early abandoned folders that never produced a `spec.md` (only
  `plan.md`/`tasks.md`/research). Left in place as history; not part of the active sequence.
- Folders **063** and **064** were **049** and **053** — duplicate numbers created on overlapping
  dates. The earlier-created spec of each pair kept the number; the later one was moved to the next
  free sequential slot. The original merged branch names are preserved in each spec's
  **Feature Branch** line.
