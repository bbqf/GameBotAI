# GameBot Architecture & Capability Map

**This document describes the system as it is *now*. It is living documentation and MUST be kept
current** (see the project constitution, *Living Documentation* principle). When a feature changes
the domain model, the capability set, the API surface, or the persistence layout, update this file
in the same PR.

For the *history* of how the system got here — one folder per feature, point-in-time — see
[`specs/`](../specs/) and its roll-up [`specs/STATUS.md`](../specs/STATUS.md). Specs are immutable
history; this file is the current-state source of truth. When the two disagree, this file wins and
the relevant spec should be marked superseded.

_Last reviewed: 2026-12-30 (feature 240: during a long idle time GameBot closes the emulator of the queue and starts it again for the due task, see "Idle close of the emulator (feature 240)" and "Feature 240: idle close". Earlier: feature 239: "Up next" keeps each due item, the monitor gives `hasDueWork` and `sessionId`, the queue shows the status "Idle" and "Paused after failures", the Monitor page shows the activity of the session, the Device value of a running queue opens its emulator, and each tab opens its main view. See "Clearer Monitor and Queues pages (feature 239)". Earlier: feature 238, issue 483: a step that fails with `capture_transparent` records a transparent fault, and the device is `not_live` with the new hard reason `capture_transparent` until the capture loop gives normal captures for longer than `TransparentClearMs` (60000 ms), so the queue holds its firings and starts the alert and the recovery, see "Transparent captures" in the frame freshness block. Earlier: feature 237: a watchdog restart keeps and reads the queue resume state, and a service stop waits for the queue runs, see "Service stop wait (feature 237)" in the feature 226 block. Earlier: feature 236, issue 480: the lenient parser reads `O` and `o` as `0`, and `I`, `l`, and `|` as `1`, at each digit position (no rule change; now documented and tested), see the `POST /api/ocr/read` text. Earlier: feature 235, issue 474: a restart of the device watchdog tries the emulator start again, and a watchdog stop has its own stop reason. See "Device watchdog restart (feature 235)" in the feature 226 block. Earlier: feature 234: the new page "Emulators" lists the emulator instances, changes their settings (resolution, DPI, CPU, memory, frame rate, lock window, auto rotate, root), starts and stops them, makes, copies, and deletes them, and applies the recommended settings. The service uses an emulator type only through the contract `IEmulatorProvider`; LDPlayer is the first type. The Settings tab has a side navigation with two groups. See "Emulator management (feature 234)" and "Feature 234: emulators". Earlier: feature 234, issue 465: a screen leaf now asks for a new capture and waits up to `StaleFrameWaitMs` (10000 ms) for a usable frame before it fails with `stale_frame`, see "Stale-frame wait" in the frame freshness block. Earlier: feature 233, issue 463: the lenient parser reads a 9-character countdown by position and an `N` at a digit position as `0`, see the `POST /api/ocr/read` text. Earlier: feature 231: the new page "Account backups" backs up the login data of a game account from one LDPlayer emulator and restores it on the same or a different emulator. GameBot reads the private game files with `su`, so it can turn on root access for the operation (with a confirmation each time) and sets it back after. The gamepack file has the new optional member `games[].accountData`, and the standard log has the kind `account-backup`. See "Game account backups (feature 231)" and "Feature 231: account backups". Earlier: feature 230: the new page "Game install" installs a game on one or more LDPlayer emulators, from Google Play (main path, with a wait for the Google sign-in), from APKPure ("Install without Google", with a check of the signing certificate against trusted fingerprints from gamepacks and an explicit risk acceptance), or from the package folder and saved sources (Advanced). The gamepack file has the new member `games`, the catalog index has `gamePackages`, and the standard log has the kind `install`. See "Game install in the emulator (feature 230)" and "Feature 230: game install". Earlier: feature 229: the execution log store keeps a small summary of each log in memory and reads the full log from disk on request. The standard log store uses a dictionary. A capture loop pauses after 60 s with no frame request and no activity lease (setting `GAMEBOT_CAPTURE_IDLE_STOP_SECONDS`). `GET /api/metrics/memory` gives the memory use. The service uses the workstation garbage collector. Earlier: feature 228: the execution log has two levels. The standard log is always on and has one entry for each sequence run, in `<data>/standard-logs/`. The verbose log is the earlier execution log, and the setting `verboseEnabled` turns it on or off for new runs; the default is off. See "Standard and verbose logs (feature 228)" in the domain model section; feature 227, issue 454: the lenient parser first removes all white space from the OCR text, see the `POST /api/ocr/read` text; feature 226: a resume after a service restart does not run again the work that is done; the run saves its schedule state in `<data>/queue-resume-state/<queueId>.json` and a resume restores it, see "Resume of done work (feature 226)" in the resume block of feature 098; feature 225, issue 457: a `WaitForImage` command step that found its image gives the `commandStepOutcome` state `image_detected`, not `executed`; see the `commandStepOutcome` paragraph; feature 224, issue 453: the condition trace shows operand results for If steps, conditional Break steps, and the subtree command node of a `requireDispatch` failure; see the "Guard operand results" item; feature 223, issue 453: a screen condition leaf reads only a frame captured at or after the end of the previous step, a check with no frame fails with `stale_frame`, and the condition trace of a step guard lists one operand result for each leaf; see the "Not-before rule" and "Guard operand results" items of the frame freshness block; feature 222, issue 450: a `commandOutcome` reference to a step that did not run and is not a `Break` reads `not_executed` and matches no state, so the run does not fail; see "Run rule for a step that did not execute"; feature 221, issue 447: the lenient parser reads 3 or 4 digits before the last colon as hours and minutes and gives no value for a minute field above 59, see the `POST /api/ocr/read` text; feature 220, issue 444: the lenient parser reads by position, see the `POST /api/ocr/read` text; feature 219, issue 442: the new OCR parser `hh:mm:ss-lenient` reads a countdown whose colons OCR reads as `7`, for example `00721720)` gives 00:21:20. `OcrDurationParsers` (Domain) holds the parser names. The `ocrOffset` object of `reschedule-self` has the new optional field `parser`; the `ocrText` condition and `POST /api/ocr/read` accept the new name. See "Self-reschedule action" and the OCR read block; feature 218, issue 440: a sequence run that ends early (time limit, stop, or exception) keeps the step records of the steps that ended before the end, in its own subtree and in the queue segment subtree. A `Loop` step that was in progress gets a `Failed` record with the passes that started. See "Execution Log" in the domain model section; feature 217: a template save asks for an automatic apply on each running queue that links to the template. `QueueAutoApplyService` and the auto-apply register of `QueueRunHandle` do the apply at the next point between two firing groups, and the template editor of a running queue saves each edit by itself. See "Automatic apply of template changes (feature 217)" in the 171 block; feature 216: `DELETE /api/alerts/events` removes all alert events, and the Alerts page has the button "Clear list". See "Alert event stream (feature 215)"; feature 215: the notification worker records each message that it decides to send as an alert event, and the Alerts tab shows them. See "Alert event stream (feature 215)"; feature 214, issue 434: the new sequence step `goal-reached` ends a run with the fourth run outcome `goalReached`. It is not a success and not a failure. See "Run outcome goal reached (feature 214)"; feature 213, issue: the retention cleanup of the execution log decides the age from `TimestampUtc` and the current retention period at the time of the cleanup, and keeps `running` entries. It also deletes old broken `.json` files and old `.tmp` files, and keeps an entry when its file delete fails, so the next cycle tries again (log lines 7104 and 7105). `RetentionExpiresUtc` stays in the JSON file, but the cleanup does not use it. See "Execution Log" in the domain model section; feature 204: web UI only. The Monitoring area uses the shared list and a detail page on the desktop and the phone, with a key-value card and the shared `ConfirmDialog` for the emulator restart. `ConfirmDialog` has the optional prop `details`; feature 203: web UI only. The Notifications area uses the shared parts. The new shared parts are `SidePanel`, `Toggle`, and `SectionHeader`, and the form field classes. See `docs/ui-guidelines.md` section 13; feature 202: web UI only. The shared UI components are in `src/web-ui/src/components/ui/` (`Icon`, `Button`, `IconButton`, `PageHeader`, `StatusChip`, `ListView`, `RowActionMenu`, `FooterBar`, `ConfirmDialog`). The design tokens of `src/web-ui/src/theme/tokens.ts` and `global.css` have the new color, size, and radius variables, and the font is `Segoe UI` with no web font. The Queues list on the desktop and the phone uses `ListView`. The Delete item of the row menu asks for confirmation in `ConfirmDialog`. See `docs/ui-guidelines.md` section 13; feature 201, issue 416: a recovery reboot that removes the session of a queue with `reboot-instance` no longer stops the queue. The queue holds its firings with the reason `transport_not_ready`, stays Running, and binds a new session when ADB lists the device again. See the "No bound session" item of the feature 121 block; feature 200, issue 414: a `reschedule-self` `Cancel` step node has the status `success` in the execution log for the outcomes `cancelled` and `noop`, also in the logs stored before. Other steps with the outcome `cancelled` keep `failure`. An error during the cancel gives a failed step, and the run continues. See "Self-reschedule Cancel"; feature 199: the queue form has the device recovery option. An update with no `deviceRecovery` member keeps the stored settings, and only an explicit `null` clears them. A saved change applies to a running queue at its next liveness check. See the Feature 121 API paragraph and the Feature 199 paragraph; feature 198, issue 408: the in-memory list of the execution log file store changes only under the write lock, also in the retention cleanup, so a root or child entry that a queue writes during a cleanup is not lost from the list. At service start, each `running` entry of an earlier service process gets `failure` with the summary "... run ended when the service stopped.". A queue log has no limit on the number of children. See "Execution Log" in the domain model section; feature 197, issue 407: a step of a sequence run does not use a stale frame of the capture loop. Each frame has a frame id, a stale repeat keeps the frame and is not a completed capture, the screenshot endpoint gives the frame id as `X-Capture-Id` and marks a stale frame, `WaitForImage` step details have the frame data and the pass counts, and an `imageVisible` or `ocrText` read on a frame that stays stale fails with `stale_frame`. See "Frame freshness" in the device liveness section; feature 196, issue 409: a booked run of `reschedule-self` uses the current parameter values of its template entry in the run plan, so an `apply-template` has an effect on pending bookings. See "Self-reschedule"; feature 195, issue 404: the `TextInput` step sends one ADB input command for each character, with the pause `GAMEBOT_TEXT_INPUT_CHAR_DELAY_MS` (default 100 ms) between two characters, and `typedLength` counts the characters that the device accepted. See "Text Input" after the key text rules; feature 193: the sequence condition `parameter` compares the run value of a declared sequence parameter with a fixed value. See "Parameter condition" after "Matched image"; feature 192: the `TextInput` command step types a text, or the value of a text or number parameter through the `fieldTemplates` key `textInput.text`, into the focused input field. The step outcome has `typedLength`, and `POST /api/commands` and `PATCH /api/commands/{id}` accept `dryRun`. See "Text Input" after the key text rules, and the Feature 192 API block; feature 189: smart scheduling of a queue merges near Timer bookings into one wake-up. See "Smart scheduling" after "Self-reschedule keep earliest", and the Feature 189 API block; feature 188, issue 393: the Before Each Run pass runs before each triggering firing, also when several firings are due in one scheduling-loop iteration. See the Sequence schedule block of the domain model section; feature 187, trusted proxy rule: with the sign-in function on and no trusted proxy, `RequestOriginClassifier` gives `Internet` for each address that is not loopback. See the Feature 187 block before the Legacy section; feature 187: single-owner passkey sign-in for internet access. An access gate replaces the token block, the service refuses the internet while the sign-in function is off, and the local command `auth` makes registration codes. See the Feature 187 block before the Legacy section; feature 186, issue 386: an inline WaitForImage step of a sequence resolves a placeholder in its image field against the scope of the step, before the wait. `SequenceRunner` calls `CommandStepResolver.TryResolveWaitForImage`. An unknown name fails the step with the unresolved-parameter message, also in a dry run. The step log `detailAttributes` has `matchedImageId`. See the Installed WaitForImage block; feature 185: the web UI only. A queue entry card of the template editor shows one slim row and one line of schedule text. The schedule controls and the parameter form are in the collapsible Entry settings panel. The phone has an entry page for the parameter values of one template entry. See the 185 block of the phone section; feature 184: Run next. `POST /api/queues/{id}/run-next` queues one run of one template entry of a running queue. The run handle keeps the requests in a register, and the run loop runs each one right after the running sequence. The monitor has `entryStates`. The template editor shows icon buttons. See the Run next block of the domain model section and the 184 block of the API surface; feature 183: the text that a `notify` step sends to the notification targets starts with the queue name and " : ". A run outside a queue has no label. See the Text send block of the notification section; feature 182: `GET /api/images/{id}` sends `Cache-Control: no-cache` and a strong `ETag`, and answers 304 for a matching `If-None-Match` or `If-Modified-Since`. See the REST API surface; feature 181: the `WaitForImage` result has `matchedImageId`, the new condition `matchedImage` (`stepRef`, `imageId`) and the placeholder `{{step.<stepRef>.matchedImageId}}` read the latest matched image of an earlier step. See the Matched image block of the parameter section; feature 180: `imageVisible` has `imageIds` and `match` (`any`), a WaitForImage detection target has `referenceImageIds`, and a whole `{{name}}` placeholder of a multi-value parameter expands to the list in those two image fields only. See the Image list block of the parameter section; feature 179: a declaration of kind `image` or `choice` can have `multiple`, `minItems`, and `maxItems`, and a binding can have `values`. See the List values block of the parameter section; feature 178: the option `force` installs the same gamepack version again, with a reinstall point, the lists `overwritten` and `hasReinstallPoint`, and a rollback that uses the point. See the Force install block of the gamepack section; feature 177: `WaitForImageConfigMapper` (Domain) is the one reader of the WaitForImage payload. The save path and the gamepack install path both use it, and an installed inline WaitForImage step keeps its configuration, also in nested steps. See the WaitForImage until-absent section; feature 175: the `WaitForImage` sequence step has the options `until` and `absentCaptures`. With `until` `absent`, the step ends with `image_absent` when the image is gone. See the WaitForImage until-absent section; feature 174: the `WaitForStill` sequence step waits until the screen stops changing. It ends with `still` or `timeout_elapsed`. See the WaitForStill step section; feature 173: the Queues page. The list has icon buttons and an Activity column. A running queue opens on the Edit page, and its editor changes the template only. The list response has operatorPause. See the 173 block of the API surface; feature 171: live template changes. A running queue can pause between sequences, and the operator can apply template changes to it with no restart. See the domain model section and `docs/live-template-changes.md`; feature 169: the command editor has a "Use a parameter" control on 12 step fields, with a lossless `fieldTemplates` round trip. See the domain model section; feature 168: friendly sequence parameters. A declaration can have a label, help text, and the kind `choice`, `image`, or `number` with a range, unit, and pattern. The value form shows an image picker, readable options, or a number field. See the domain model section; feature 167: the `commandStepOutcome` sequence condition reads the state of one step inside a command; feature 166: `POST /api/sessions` starts the capture loop of a session with a device, each removal of a session (`DELETE /api/sessions/{id}`, the idle sweep) stops it through `SessionRemoved` and `SessionCaptureCleanup`, a `WaitForImage` step starts no detection pass at or after its deadline, and a timeout writes one debug log line;
feature 165: `ocrText.pattern` and `ocrText.expected` resolve `{{name}}` sequence parameters, with the run reason `invalid_pattern` and the save code `invalid_resolved_pattern`;
feature 164: the key text of a key input accepts the digits `0` to `9`, the number pad names `NUMPAD_0` to `NUMPAD_9`, and a raw Android key code from 0 to 300, made by `AndroidKeyCodes`; a `KeyInput` step that the device does not accept has the status `not_accepted` with a reason code;
feature 162: the installer shows the interface and port choice on every interactive run, one resolver sets the binding and the shortcut address, `network.json` is the only saved location, the snapshot rows `GAMEBOT_BIND_HOST` and `GAMEBOT_PORT` show the source;
feature 161: the gamepack install answer has `summary`, `wouldInstallWithTakeOver`, and the problem fields `takeOverResolves` and `remedy`, made by `GamepackFailureExplainer`;
feature 159: a `notify` step with no `url` sends its message to the enabled notification targets through `INotificationDispatcher.SendText`;
feature 157: image, alternates, and registry file writes use `AtomicFile.ReplaceFile` (move with overwrite and a bounded retry), a failed write names the file, and the `partial_restore` response has `failedRestoreKeys`;
feature 150: seed queue templates in a gamepack, the file member `seedTemplates`, the result lists `seedTemplatesCreated` and `seedTemplatesSkipped`;
feature 149: take-over of same-named user objects on gamepack install, the option `takeOver`, `/api/gamepacks/takeover-backups/{backupId}/restore`, the folder `gamepacks/takeover-backups` in the data root;
feature 148: managed gamepack update, `/api/gamepacks/update`, the folder `gamepacks/backups` in the data root;
feature 147: gamepack remote catalog, `/api/gamepacks/catalog`, the file `gamepack-catalog.json` in the data root, the Gamepacks area;
feature 146: gamepack signature check, `/api/gamepacks/signature`, the file `gamepack-signature.json` in the data root;
feature 145: queue settings export and import by name, `/api/queue-settings`;
feature 143: gamepack install, `/api/gamepacks`, the read-only `owner` field, the folder `gamepacks` in the data root;
feature 142: the quiz answer service, the step types `quiz-lookup` and `quiz-learn`, `/api/quiz/records`, the folder `quiz` in the data root;
feature 141: the Monitoring area, the session list with a state, the emulator restart, the `Service:Monitoring` options;
feature 140: phone queue activity view and schedule list, in-app back navigation with the History API, the phone support level `hidden` for Execution;
feature 139: phone layout mode, phone support levels, web manifest, connection banner;
feature 137: the `notify` step sends an alert at most once for each queue
and key in a window, `dedupeKey` with `since` or `within`;
feature 136: a `parameters` type error in a command request gives 400
`invalid_request`, not 500;
feature 135: `POST /api/commands` and `PATCH /api/commands/{id}` answer
400 with every unknown field path, and store or change nothing;
feature 132 (iterated by 162): saved listen host and port, `config\network.json`;
feature 131: auto-update from the Web UI, `/api/update/*`, the `GameBot.Updater` program;
feature 130: optional pixel `region` on `imageVisible` conditions and detection targets;
feature 129: `forceRestart` on ensure-game-running and the `restarted` outcome;
feature 128: `POST /api/ocr/read`;
feature 127: step-through of a saved sequence;
feature 126: failure message dedup by last sent message;
feature 125: reschedule-self `keep: earliest`;
feature 123: reschedule-self option `Cancel`;
feature 122: sequence option to exclude success notifications;
feature 121: device not-live alert, optional recovery, capture gate;
feature 120: queue sequence notifications; feature 118: the queue-template
endpoint and the sequence validator accept `timerTimeOfDay` in the same two forms, `HH:mm` and
`HH:mm:ss`, #226)._

## What GameBot is

GameBot automates Android games running in emulators. It connects to an emulator over ADB,
continuously captures the screen, detects on-screen images/text, and drives input (taps, swipes,
keys) according to user-authored **commands** and **sequences**, organized into per-emulator
execution **queues** with scheduling. Authoring and execution are driven from a browser Web UI
backed by a REST API.

## Solution layout

| Project | Role |
|---------|------|
| `src/GameBot.Domain` | Core domain model and logic — commands, sequences, queues, templates, primitive actions, trigger evaluation, vision/OCR, execution logging, versioning. No web/ADB dependencies. |
| `src/GameBot.Emulator` | ADB client and session management; the background screen-capture service. |
| `src/GameBot.Service` | ASP.NET Core host: REST API (minimal-API `Endpoints/` + `SessionsController`), execution orchestration (`Services/QueueExecution`, `Services/SequenceExecution`), hosted background services, security, swagger. Serves the built Web UI. |
| `src/GameBot.Updater` | Small console program for the auto-update (feature 131). It waits for the bot to exit, runs `msiexec` silent, starts the bot again, and writes `update-result.json`. Framework-dependent. The installer puts it in `updater\` next to the service. |
| `src/web-ui` | React + TypeScript + Vite SPA. Queues, Monitor, Alerts, Authoring, and Settings (Execution logs, Execution, Configuration, Gamepacks, Update). Shared components are in `src/components/ui/`. |

Persistence is **file-based** under the `data/` directory (JSON documents + stored image files;
an image's alternates list lives beside the images as `.alternates\{id}.json`, feature 097);
there is no database. Queue *runtime* state (loaded entries, running status) is in-memory and does
not survive a service restart; queue *configuration* and templates are persisted.

The gamepack install path writes an image file, an alternates file, `registry.json`, and `previous\{name}.json`
with a temporary file and `AtomicFile.ReplaceFile` (feature 157). The helper moves the temporary file over the
target. It retries up to 5 times (50 ms to 800 ms) only when another handle holds the target. A failed write
throws `Cannot replace file '<full path>' for <kind> '<id>': <reason>`. If the restore fails too, the install
route answers `partial_restore` with `failedRestoreKeys` (`<kind>:<id> (<full file path>)`).

The auto-update (feature 131) keeps its files in `<data root>\updates\`. The folder has these items:

- `GameBot-<version>.msi`: the download. The bot deletes it after a successful update.
- `updater\`: a copy of the updater files.
- `update-result.json`: the result. The new bot renames it to `update-result.reported.json` after it reads it.
- `msiexec-<attemptId>.log`: the Windows Installer log. The bot keeps it for 30 days.

## Domain model (current)

- **Parameter** (feature 078) — a named, typed value a **Command** or **Sequence** accepts, so one
  entity can serve N emulator instances that differ only by a value. Lives in
  `GameBot.Domain/Parameters/`.
  - A **declaration** (`ParameterDeclaration`: name, type `text`/`number`, optional default, required
    flag, description) is what makes a parameter discoverable — the authoring UI renders it as a
    binding form on every call site and offers it in the insert-parameter picker.
  - **Friendly members** (feature 168): a declaration can also have a `label`, `helpText`, and a `kind`
    (`text`, `number`, `choice`, or `image`). A `choice` has 1 to 50 `options` (readable `label`, technical
    `value`). An `image` has 1 to 50 `allowedImages` (image IDs). A `number` can have `min`, `max`, `unit`,
    and a `pattern` with one `{value}` marker. All members are optional, and a declaration without them
    works as before. A binding stores the technical value, so there is no migration. `ParameterValueRules`
    checks a saved value, and a value that does not fit is the warning `invalid_parameter_value`, never an
    error and never a refused queue start. `ParameterScope.TryResolve` applies the pattern, and the
    `Mapped` flag of `ParameterValue` stops a second application. `ParameterScope.TryResolve` also sets
    `ParameterValue.Label` from the option of the innermost declaration, and a pass-through binding keeps
    it. The execution log shows the option `label` of a choice next to the technical value (not for a
    masked name). A subtree step node has the optional `parameters` list (`name`, `value`, `label`), which
    the log grid writes into the info text of the step. The step form has "Use a
    parameter of this sequence", which stores `{{name}}`. A text-typed friendly parameter in a numeric
    field is the error `text_parameter_in_numeric_field`. The guide for authors is `docs/parameters.md`.
  - **List values** (feature 179): a declaration of kind `image` or `choice` can set `multiple`, with optional
    `minItems` and `maxItems`. A binding then holds an ordered list of unique items in `values` (the system
    removes duplicates and keeps the first). `ParameterBinding.Value` holds the same items joined by `|`
    (`ParameterListRules.Separator`), so `ParameterScope`, `{{name}}` substitution, and pass-through bindings
    keep their text model. An empty list sets `Value` to null, which means no value. A plain `value` for a
    multi-value parameter reads as a list of one (`ParameterListRules.ReadAsList`). No allowed image ID and no
    option value of a multi-value parameter may contain `|`. A `default` may list several items joined by `|`.
    Resolution: in a text field the placeholder gives the items joined by `|`. In an image id field or a
    numeric field, a list of 2 or more items fails the step with the reason `list_in_single_field`
    (`CommandStepResolver`); one item works. A binding to another multi-value parameter passes the full list.
    Validation: the declaration errors use `invalid_parameter_declaration`. An empty list for a required
    parameter is the error `empty_parameter_list`, and a count outside the limits is the error
    `parameter_list_out_of_limits`, on the template save. A not-allowed item is the warning
    `invalid_parameter_value` for each item. The value form has a multi-select mode (check boxes of the image
    tiles and the option buttons). Old data and single-value parameters do not change.
  - **Image list** (feature 180): the `imageVisible` condition has the optional `imageIds` (1 to 50 unique items) and
    `match` (only `any`), and a `WaitForImage` detection target has the optional `referenceImageIds`. `ImageListRules`
    (Domain) holds the list rules. `imageId` and `imageIds` cannot be set together. A whole `{{name}}` placeholder that names
    a multi-value parameter expands to the list at run time in these two fields only (`SequenceStepConditionResolver`,
    `CommandStepResolver`, also for the overlay key `waitForImage.detectionTarget.referenceImageId`). The condition is true
    when any image is visible (`SequenceStepConditionEvaluator`). The WaitForImage step ends when any image is visible
    and the result has `matchedImageId`; `referenceImageId` holds the first image. An item that is not a stored image never
    matches; with no stored image, the step ends with `image_unavailable`. In any other field that needs one value, a
    whole placeholder of a multi-value parameter gives the save error `list_in_single_field` (`ParameterReference.AllowsList`
    marks the two list fields). The static check stays skipped (`static_check_skipped`). Old data does not change.
  - **Matched image** (feature 181): `StepImageMatchScope` (Domain, ambient for one run, same pattern as
    `CommandStepStateScope`) keeps the latest matched image of each step key. `SequenceRunner` writes it for a
    `WaitForImage` step that ends with `image_detected` (`WaitForImageStepResultDetails.MatchedImageId`, omitted when
    null) and for a step whose own condition is a top-level, not negated `imageVisible` that was true (the evaluator notes
    the item that matched). A new run of the step replaces or removes the older entry. The new condition
    `MatchedImageStepCondition` (`type` `matchedImage`, `stepRef`, `imageId`) is true when the entry of `stepRef` equals
    `imageId` (ordinal); no entry gives false with a log line, and the save rejects an empty field, an unknown step, and a
    step that is not prior (`CompositeConditionValidator`). `{{step.<stepRef>.matchedImageId}}` is a reserved namespace
    (`StepResultPlaceholderRules`); `ParameterScope` resolves it from the run, and `ParameterValidationService` checks the
    `stepRef` at save. The per-step run log entry shows `matchedImageId`. No matching logic changes. Old data does not change.
  - **Parameter condition** (feature 193): `ParameterStepCondition` (`type` `parameter`, `name`, `operator`, `value`,
    `negate`) compares the run value of a declared sequence parameter with a fixed value. It is permitted in each
    condition slot and as a child of `all`, `any`, and `none`. `ParameterConditionRules` (Domain) holds the four operators
    (`equals`, `notEquals`, `greaterThan`, `lessThan`), the shape rules, and the compare. `ParameterConditionValue` keeps
    the JSON kind of `value` (string or number) with its own converter, so a read gives the kind that the author wrote.
    The declared type selects the compare: a `number` parameter (also a `choice` of the type `number`) compares as a
    whole number (`long`); a `text` parameter (kinds `text`, `choice`, `image`) compares as text, ordinal and
    case-insensitive, with no trim. `SequenceStepConditionResolver` sets the run-time fields `ResolvedValue` and
    `CompareAsNumber` (not stored) from `ParameterScope.TryResolveEntered`, which walks the same layers as `TryResolve`
    but does not apply the number `pattern`. No value gives `ParameterUnresolved`; a run value that is not a whole number
    for a `number` parameter gives the reason `not_a_number` and `ParameterValueInvalid`. The evaluator writes one log
    line, for example `parameter(name=fighterBatch, operator=equals, value=0) actual=0 compare=number`. Save checks: the
    shape (`CompositeConditionValidator`, `FileSequenceRepository`), the JSON kind of `value` (`SequencesEndpoints`), and
    the declarations (`ParameterValidationService`: the new codes `unknown_condition_parameter` and
    `invalid_condition_value`, and `list_in_single_field` for a multi-value parameter). The OpenAPI schema is
    `ParameterCondition` (`ParameterConditionSchemaFilter`). The web UI condition fields have the kind `parameter`, with
    a select of the declared parameters. Old data does not change.
  - **Command editor fields** (feature 169, web UI only): the editor has a "Use a parameter" control
    (`ParameterSourceControl`) on 12 step fields: Swipe `startX`, `startY`, `endX`, `endY`, `durationMs`;
    Tap `confidence`, `offsetX`, `offsetY`, and the image; WaitForImage `timeoutMs` and the image;
    EnsureEmulatorRunning `instanceIndex`. The control writes and removes `{{name}}` in
    `CommandStep.FieldTemplates`. The editor keeps the whole `fieldTemplates` map when it saves a step,
    also keys that have no control. The list of paths is a copy of `CommandStepFieldPaths` in
    `fieldTemplatePaths.ts`. The test `FieldTemplatePathMirrorTests` fails when the copy and the C# class
    differ. A parameter that does not fit a field shows a hint, and the person can still select it. The
    service decides on save. The editor shows a service message at the field of the step that the message
    names (it reads the step order from `Step {order}:`). The service rules and the API do not change.
    The service refuses a tap step with an empty inline image, also with an image template, so the
    editor asks for a stored image before it offers the image parameter.
  - A **binding** (`ParameterBinding`) supplies a value at one call site: a queue-template entry binds
    a sequence's parameters, and a sequence's command step binds a command's. `Value == null` means
    *inherit*; the empty string is a deliberate real value.
  - A **`ParameterScope`** is the immutable, layered set of names visible to a step when it is
    dispatched: queue built-ins → template entry → sequence → command → loop iteration. Resolution
    walks innermost-first and takes the first match, so an explicit binding beats an inherited value,
    which beats a declared default; nothing supplying the name fails the step rather than
    substituting anything. Not persisted — it exists only for the duration of a firing.
  - **Queue built-ins** are read-only names derived from the executing queue's own configuration and
    exposed under the reserved `queue.` namespace: `queue.emulatorSerial`, `queue.instanceName`,
    `queue.instanceIndex`, `queue.gameId`. A field the queue has not set is *absent* from scope, not
    empty. Because a queue already stores its serial, N queues driving one shared sequence need no
    parameter configuration at all.
  - A queue-template entry may also supply **ad-hoc** names the referenced sequence does not declare;
    they reach any command beneath the entry at any depth, so an intermediate sequence never
    re-declares a pass-through value. A supplied name nothing consumes is a warning, never an error.
  - **Where placeholders may appear**: any string leaf field carries `{{name}}` inline (and may embed
    it in surrounding text); numeric fields are supplied through `CommandStep.FieldTemplates`, a
    dotted-path overlay (e.g. `swipe.startX`), because a placeholder cannot live in an `int`, and must
    be a whole-field reference so the result parses. Command and sequence **references** are
    deliberately NOT substitutable, which keeps the dangling-reference validation exact.
  - **Parametrized reference image** (feature 114): `FieldTemplates` also accepts two image keys,
    `primitiveTap.detectionTarget.referenceImageId` and `waitForImage.detectionTarget.referenceImageId`.
    The value must be one whole placeholder (else `400 invalid_field_template_value`). At dispatch the
    resolved value replaces the inline image id, and the inline value is not resolved. The text key
    `textInput.text` (feature 192) has the same rule: its value replaces the inline text of a
    `TextInput` step, and the inline text is not resolved or scanned. An
    `imageVisible.imageId` can hold an inline placeholder in each condition position (`condition`,
    `if.condition`, `loop.condition`, `breakCondition`, and each composite child).
    `SequenceStepConditionResolver` resolves it against the scope of the call site before each
    evaluation: the step scope for a step guard and an `If` condition, the next iteration for a
    while condition, the iteration that just ran for a repeat-until condition, and the current
    iteration for a break condition. An unresolved name fails the step (a break condition gives
    "No break"). A parametrized image field skips the save-time existence check and gives the
    warning `static_check_skipped`. A queue template save checks each known value (entry value or
    default) that goes to an image field, and gives `400 unknown_image_reference` when no image has
    that id. A non-null step binding of the name covers it, so the save does not check it.
  - **Parameters in `ocrText.pattern` and `ocrText.expected`** (feature 165, #347): these two fields
    also resolve `{{name}}` placeholders, with the same resolver, the same call sites and the same
    scopes as `imageVisible.imageId`. The value goes in with no regex escape. Write `{{{name}}}` to
    get the value between literal braces, for example `(Gathering.*){{{count}}}` gives
    `(Gathering.*){4}`. `{{3}}` is a placeholder with the name `3`, not a quantifier. The resolver
    makes a new condition; the stored condition keeps its `{{...}}` text. An unknown name, or a full
    field that resolves to empty or white space, gives the reason `unresolved`. A resolved `pattern`
    that is not a valid regular expression gives the reason `invalid_pattern`
    (`ConditionEvaluationFailureKind.ParameterValueInvalid`). Each failure fails the step, and a
    break condition gives "No break". The run log and the condition description show the resolved
    value. At save time, `ParameterReferenceScanner` reports the names of the two fields, so an
    unknown name gives `400 unresolvable_parameter_reference`. When each name of a `pattern` has a
    sequence default, the save checks the pattern with the defaults and gives
    `400 invalid_resolved_pattern` when it is not valid. The gamepack check does not change.
  - **Placeholder in a binding value** (feature 115): a `{{name}}` placeholder in a step
    `parameterBindings` value resolves against the scope outside the binding
    (`ParameterScope.TryBindChild`), never against the new binding layer. This applies to a sequence
    step and to a nested `Command` step. A value that is one whole placeholder keeps the origin layer
    of the resolved value. A value with text around placeholders gets the layer `command`, and the
    log adds one source item for each placeholder name after the used name. An unresolved name gives
    a `ParameterResolutionError` with the field path `parameterBindings.<bindingName>`. Its message
    tells how to supply the value. A sequence step then fails and the command does not run. A nested command step
    gives `skipped_parameter_unresolved`, and the calling command continues with its next step. Only
    `{{name}}` is a placeholder: `${name}` is literal text, and a `null` value inherits.
  - **Validation** splits three ways (`ParameterValidationService`): declaration well-formedness and
    statically-unresolvable references block a save (400); unsatisfied required parameters and unused
    ad-hoc values are reported as warnings on a template save; starting a queue is refused with
    `409 missing_required_parameters` before any device work. Resolution failures at dispatch fail the
    step and dispatch nothing.
  - Everything is additive and omitted from JSON when empty, so commands, sequences and templates
    stored before the feature load and re-serialize byte-identically. **No automatic migration
    exists** — conversion is manual, documented in `specs/078-sequence-parameters/quickstart.md`.
- **Game** — a target app (package) the bot can connect to.
- **Image (reference image)** — a stored bitmap used as a template for on-screen detection;
  disk-backed under `data/`. May carry a **transparency mask**: pixels at least half opaque
  (alpha >= 128) are compared, the rest are excluded from the score entirely, so a non-rectangular
  target is matched on its own pixels rather than on the scenery behind it (feature 089). Masking is
  a property of the image, not of the caller — every detection path honours it, and no sequence
  needs editing. An image with no alpha, or with an all-opaque alpha, is not masked and scores
  exactly as it did before feature 089. A masked comparison reports no match where the retained
  region — on either side — is too featureless to correlate (the no-information rule, below).
- **Command** — an ordered list of **steps**. Steps are **primitive actions** plus control
  structures (loops, per-step conditions). A command may carry a vestigial `TriggerId`.
- **Primitive Action** — the unit of input/effect. Current variants: **Tap**, **Swipe**,
  **Key**, **Wait for Image**, **Connect to Game**, **Ensure Game Running**, **Go to Home Screen**,
  **Ensure Emulator Running**.
  (These replaced the old first-class "Action" object — see *Legacy/removed* below.) Taps/swipes
  resolve coordinates from image detection + offset, with wait-and-retry and tap-point jitter
  applied automatically. A `PrimitiveTap` command step has an optional `holdMs` (0 to 5000, feature
  111). More than 0 gives a press and hold at the detected point for that duration: one ADB swipe
  with the same start and end point and a duration of `holdMs`. Absent or 0 gives the single tap (the
  same swipe with 200 ms). The step outcome and the execution-log `tap` detail show `holdMs` for a
  press and hold. The service rejects a value outside 0 to 5000 with 400. A "not executed" `PrimitiveTap` outcome (`skipped_*` or
  `cancelled`, `accepted: 0`) means that no input went to the device (feature 112). When an error or a
  cancellation occurs after the session accepted the tap, the outcome is `executed` with the reason
  `executed_then_error` or `executed_then_cancelled` and the accepted count of the session. When the
  session fails or is cancelled during the dispatch, the outcome is `dispatch_unknown` (`dispatch_error`
  or `dispatch_cancelled`), because the device can have the input. `POST /api/steps/execute` writes one
  execution-log entry of the type `step` (object id = session id) for each call that passes the session
  check, also for the 10-second timeout. The command executor owns that limit. The **key text** of a
  `KeyInput` command step, of the `key` argument of a session `key` action, and of the `key` payload of a
  sequence `key` action (feature 164) is one of: a key name (`HOME`, `BACK`, `ESCAPE`, `MENU`, `ENTER`,
  `SPACE`, `TAB`, `DEL`, `DELETE`, `UP`, `DOWN`, `LEFT`, `RIGHT`, `VOLUME_UP`, `VOLUME_DOWN`, `POWER`,
  `A` to `Z`), a digit name `0` to `9` (key codes 7 to 16), a number pad name `NUMPAD_0` to `NUMPAD_9`
  (key codes 144 to 153), or a raw Android key code (a whole number from 0 to 300). A name has priority
  over a raw key code, so `6` is the digit key (key code 13). `AndroidKeyCodes` (in `GameBot.Emulator`)
  owns this rule. A key that does not resolve is not sent. The session input route gives the reason
  `key: unknown key name '<text>'`, `key: key code <n> is outside 0 to 300`, or `key: key name is empty`.
  A `KeyInput` command step that the device does not accept has the status `not_accepted` (and not
  `executed`) with the reason `key_input_unknown_key`, `key_input_code_out_of_range`, or
  `key_input_not_accepted`. **Text Input** (`TextInput` command step, step type `text-input`, feature
  192) types the full text of `textInput.text` into the input field that has the focus on the device,
  as text and not as a key code (`250` types the characters `2`, `5`, and `0`). The text can have only
  the printable ASCII characters from U+0020 (space) to U+007E (`~`), 1 to 500 characters
  (`TextInputRules`). Game input fields drop characters of a burst, so the service sends the text
  one character at a time (feature 195). `AdbTextEncoder.SplitCharacters` splits the text into
  characters: each character goes as one `adb shell input text '<c>'` (single quotes for the device
  shell, `ProcessStartInfo.ArgumentList` for the Windows command line), and each space goes as key
  event 62 (`KEYCODE_SPACE`). Between two characters, `SessionManager` waits
  `GAMEBOT_TEXT_INPUT_CHAR_DELAY_MS` milliseconds (default 100, range 0 to 2000, 0 = no pause). There
  is no pause before the first character or after the last character. Each ADB command gets the ADB
  retries and the liveness records of a key input, and no new time limit. The send stops at the first
  character that fails. A cancellation stops the pause and the send. The step outcome has
  `typedLength`: the number of characters that the device accepted (the text length for `executed`,
  the characters before the failure for `not_accepted`, 0 when the check of the text fails). The
  reasons are
  `text_input_empty_text`, `text_input_too_long`, `text_input_unsupported_character`,
  `text_input_not_accepted`, and `text_input_missing_config` (`skipped_invalid_config`). The save checks
  a literal text; the run checks the resolved text. The `fieldTemplates` text key `textInput.text`
  (one whole placeholder) replaces the inline text at run time with the value of a text or number
  parameter. The execution-log detail item (kind `text-input`) holds the typed length, not the text.
  A step-through runs the step, and `POST /api/steps/execute` accepts it. The ad-hoc session input
  route has no text action. **Go to Home Screen** (`go-to-home-screen`, feature 069) is a parameterless
  action that presses Android HOME (keycode 3) so the device returns to its home/main screen,
  leaving the game running in the background — the leave-game counterpart to Connect to Game. It is
  usable both as a sequence action (dispatched through the session input pipeline) and a command
  step, and degrades to a stub success on non-Windows/non-ADB sessions.
  **Ensure Emulator Running** (`ensure-emulator-running`, feature 070) verifies a target **LDPlayer**
  instance is running AND responsive (not hanging) and starts a stopped instance or restarts a hung
  one, waiting for boot-complete before succeeding. It is parameterized (an instance name or index
  plus the adbSerial used for the probe) and is the emulator-lifecycle sibling of the app-lifecycle
  Ensure Game Running. Emulator control uses LDPlayer's `ldconsole` CLI (`GameBot.Emulator/Adb/LdConsoleClient`
  + `LdConsoleResolver`, mirroring `AdbClient`/`AdbResolver`), fronted by fakeable `IEmulatorControl`/
  `IEmulatorDeviceProbe` seams and orchestrated by `EnsureEmulatorRunningActionHandler`. Health = `isrunning`
  + device state `device` + `sys.boot_completed=1`. Timeouts are configurable via `GAMEBOT_EMULATOR_PROBE_TIMEOUT_MS`
  (10s), `GAMEBOT_EMULATOR_BOOT_WAIT_MS` (120s), `GAMEBOT_EMULATOR_POLL_INTERVAL_MS` (3s). It degrades to a
  neutral no-op on non-Windows hosts or when ldconsole/ADB is unavailable, and fails the step for a
  nonexistent instance or a recovery timeout.
  **Force restart** (feature 129): `ensure-game-running` has the optional boolean `forceRestart`
  (a sequence action payload key, and `EnsureGameRunningConfig.ForceRestart` on a command step). When true,
  `EnsureGameRunningActionHandler.RestartAsync` runs `adb shell am force-stop <package>` on the device of the
  session, waits 1 s, starts the game with the monkey launch, and polls the foreground for up to 30 s.
  Each ADB call has its own time limit (`EnsureGameRunningRestartOptions`), so the worst case is
  10 s + 1 s + 10 s + 30 s. The failure reasons are `restart_no_device`, `restart_stop_failed`,
  `restart_start_failed`, and `restart_foreground_timeout`. A sequence action step records the state
  `restarted`; the command step shows the reason `restarted` in its own outcome list. A bad value is
  rejected with 400 (`EnsureGameRunningPayload` is the one reader). A step-through previews a restart step
  and does not run it. Without the option, the step is unchanged.
  **Connect to Game** (`connect-to-game`, feature 021) starts/attaches a session for a game on a device
  (`gameId` + `adbSerial`) and then runs Ensure Game Running to foreground/launch the app. Feature 071
  added an OPTIONAL emulator pre-heal: when the connect action also carries an LDPlayer instance
  identifier (`instanceName`/`instanceIndex`), `DispatchConnectToGameAsync` first runs the feature-070
  `EnsureEmulatorRunningActionHandler` against that instance + the same `adbSerial` before attaching —
  a genuine emulator failure (recovery timeout / instance-not-found) fails the connect before any
  session start, while success or a neutral unsupported outcome proceeds; with no instance identifier
  the connect behaves exactly as before. (The separate interactive `/api/sessions/start` endpoint is
  unchanged.)
  The `ensure-game-running` **command step** has an OPTIONAL readiness gate: with no config it reports
  success as soon as the game package is foreground (legacy behavior), but when its
  `EnsureGameRunningConfig.ReadinessImage` is set the step, after best-effort launching the game, polls
  the live screen for that image (via `IGameReadinessProbe` → `ImageDetectionHelper`, the same
  template-match cycle as `waitForImage`) for up to `ReadinessTimeoutMs` (default 90s) before reporting
  `game_ready`; on timeout it fails the step with `readiness_timeout`. This prevents a cold-launched
  game that is still on its splash/loading screen from letting the queue's startup sweep run daily
  sequences prematurely. If the game/session cannot be resolved the step short-circuits to the handler
  failure without polling; the probe is Windows-only (the vision stack), so off Windows the step keeps
  its foreground-only behavior.
- **Sequence** — an ordered list of steps that run **commands**, with random inter-step delays,
  conditional steps, loop/flow blocks (`SequenceFlowGraph`, `Blocks/`), and **if blocks**
  (`SequenceStepType.If`, feature 067): a condition (same model as while-loop conditions —
  `imageVisible`/`commandOutcome`/composite with negation, `IfConfig`), a then branch (reuses
  `SequenceStep.Body`), and an optional else branch (`SequenceStep.ElseBody`; `null` = absent).
  If blocks may sit at the sequence top level or inside loop bodies; branches are flat (no loops,
  no nested ifs; breaks only when the if is inside a loop, where a branch break exits the
  enclosing loop). The condition is evaluated once per encounter; a condition error fails the
  step and sequence exactly like a while-loop condition error. A `condition` on a top-level
  `Loop` step is a guard with the same rules as the guard of an `Action` step (feature 110, #232):
  it is evaluated one time, before the first iteration. When it is false, the loop does not run,
  and its entry has status `Skipped`, no iterations and `conditionResult` `false`; a later
  `commandOutcome` reads the loop as `skipped`. The loop entry of the run result and of the
  execution log has `conditionType` and `conditionResult` when the loop has a guard.
- **Queue** — bound to exactly one emulator; holds ordered **entries** (sequences), a
  cycle-execution flag, and an optional **failure policy**. Runs entries against the emulator; can
  cycle. Each sequence firing runs under a **time bound** (the watchdog): the sequence's own
  `watchdogTimeoutMs` when set (1..1,800,000 ms), otherwise the default 240,000 ms
  (`SequenceTimeLimits`). A firing that exceeds it is cancelled and the run continues with its next
  entry. `GET /api/sequences/{id}` reports the stored override (`watchdogTimeoutMs`) and the bound
  that applies (`effectiveWatchdogTimeoutMs`, read-only) (feature 094). The sequence member
  `onTimeLimit` (`fail` by default, or `end`) sets the result at the bound. With `end`, the run gets the
  log status `success`, and the queue records the firing as `Success`: no failure message and no daily
  retry (feature 170). The bound, its default, and the cancel of the step in progress do not change.
- **Queue failure policy** (`QueueFailurePolicy`, feature 087) — optional persisted configuration on
  a queue: a consecutive-failed-cycle threshold, a `QueueFailureAction`
  (`Notify`/`Stop`/`Pause`/`NotifyAndStop`), and an optional destination URL. Null means no policy
  and no evaluation. Deliberately carries **no credential** — the auth header for a destination is
  service configuration, because a queue is persisted to a JSON file the backup/restore endpoints
  copy around. Evaluated at cycle granularity against the feature-086 ledger, never per sequence: a
  single flaky firing must not trip a policy.
- **Queue Template** — a named, persisted snapshot of a queue's ordered entries and their
  **schedules**. A queue links to 0..1 templates (auto-loaded when the queue opens); a template can
  be shared across queues.
- **Queue roster** — a queue's own ordered entries, read from `GET /api/queues/{id}` `entries`
  (always an array). It comes from the runtime store, so it can differ from the linked template's
  entries (a running queue keeps the entries it started with). There is no
  `GET /api/queues/{id}/entries`; the entries path only has POST/PUT/DELETE writes. The OpenAPI
  document describes `entries` and each entry's fields via `QueueRosterSchemaFilter`, and the write
  operations point at the read path (feature 100, issue #179).
- **Queue duplication** (feature 083, amended 2026-09-12) — `POST /api/queues/{id}/duplicate`
  creates a near-1:1 copy of an existing queue: every configuration field (cycle-execution,
  idle-pause, linked template reference, linked game reference) plus the source's *currently
  loaded* runtime entries are copied into a brand-new queue. The one exception is the emulator
  target (serial, instance name, instance index): the client resubmits these — typically pre-filled
  from the source, editable in the web-ui's Duplicate dialog — and the endpoint applies whatever
  the request contains, so a duplicate can be pointed at a different emulator; unlike the name, an
  unchanged emulator is accepted. The duplicate links to the **same** template record — no template
  copy is made. The new name is required and MUST differ from the source's current name (ordinal
  comparison); queue names are otherwise not required to be unique. The duplicate is always created
  `Stopped` with no execution history, since a brand-new queue ID has never been started — the
  source queue's own running/stopped state is untouched either way.
- **Sequence schedule** (within a template) — how/when an entry runs in a queue cycle:
  *Once per run*, *At queue start*, *After every step*, *Before each run*, and *Scheduled* (absolute or
  relative time). *Before each run* (wire value `BeforeEachRun`, feature 095) is the mirror of *After
  every step*: its entries run, in template order, immediately before each timed, live-scheduled, or
  self-rescheduled firing (time-of-day timers and their daily retries, relative timers, live schedules,
  self-reschedule Timer / At Queue Start / Once Per Run firings, next-cycle-start firings, and run-next
  requests). Feature 188 (#393): the pass also runs before each firing when several firings are due in
  one scheduling-loop iteration. The pass never runs before once-per-run, at-start, or every-step
  executions. It does not count toward executed, and its failures are non-fatal. It does not by itself
  keep a run alive or make a cycle count as work, and the monitor lists each entry once as "Before Each Run".
- **Entry enabled/disabled** (within a template, spec 077) — each `QueueTemplateEntry` carries an
  `Enabled` flag (bool, default `true`; absent in legacy JSON ⇒ enabled). A disabled entry stays in
  the template (position/schedule/reference intact) but is **excluded when a run is built**: the run
  reads `template.Entries.Where(e => e.Enabled)` in `QueueExecutionService.RunAsync`, so a disabled
  entry never fires and is absent from all schedule partitions and the monitor projection. The
  runtime store / `GET /queues/{id}` retains **all** entries (the template editor renders from them
  and merges each entry's schedule+enabled from the template detail by position), so disabled entries
  stay visible and re-enableable. Toggling takes effect on the next run start. Exposed as an on/off
  switch per card in the template editor; persisted via the normal template save.
- **Self-reschedule Cancel** (feature 123) — the `reschedule-self` option `Cancel` removes the pending
  Timer, Once Per Run and At Queue Start bookings of the owner sequence in the current queue run. It
  also stops a Once Per Run booking that the run loop already copied for firing but did not start (the
  handle keeps an in-flight list and a cancelled-id set). It keeps After Every Step registrations, live
  schedules, queue template entries and the bookings of other sequences. A booking made after Cancel
  stays (last booking wins). Cancel never fails the run: outcome `cancelled` with `removed` true, or
  `noop` with `removed` false (nothing pending, no queue, queue run not active). The execution log of
  the step has the `removed` field. Cancel with `timerTimeOfDay`, `timerRelativeOffset` or `ocrOffset`
  is a 400 on create, update and PATCH.
  Feature 200 (issue 414): the execution log gives a `Cancel` step node the status `success` for the
  outcome `cancelled` and for the outcome `noop` (`ExecutionLogService.ResolveStepStatus` reads the
  `option` of the stored step detail for `noop`). This rule is only for `reschedule-self` step nodes. Other
  steps with the outcome `cancelled` (a primitive or WaitForImage step that a stop cut off) keep the status
  `failure`. An error during the cancel gives the outcome `failed`, the message
  `cancel not performed: <error text>`, `removed` false, and the status `failure`. The run continues. The
  log calculates the status when it reads the log, so the logs stored before the fix also show it.
- **Self-reschedule keep earliest** (feature 125) — a Timer `reschedule-self` step can have
  `keep: earliest`. The register keeps one Timer booking for each sequence. Without `keep`, the last
  booking wins. With `keep: earliest`, a booking does not replace a pending booking of the same run when
  that booking fires at the same time or earlier. The step then succeeds with the result `scheduled`,
  the booking is dropped, and one Information log message gives both fire times. Every Timer booking
  stores a run id. The run id is the id of the sequence execution (the id of its execution log entry).
  A booking of another run, a booking with no run id, and a re-armed booking are always replaced.
  `RearmTimerFiring` stores the held booking with no run id. The check and the write are one step
  under the timer lock of `QueueRunHandle.AddTimerFiring`. `keep` is valid only with option `Timer`
  (400 on create, update and PATCH).
- **Smart scheduling** (feature 189) — an opt-in queue setting that merges near wake-ups. The stored
  members are `ExecutionQueue.SmartScheduling` (default false) and `ExecutionQueue.SmartSchedulingWindowMinutes`
  (default 15, 1 to 120, `SmartSchedulingLimits`), and `CommandSequence.IgnoreSmartScheduling` (default
  false, omitted from the file when false). The rule is the pure class `SmartSchedulingRule` in the domain:
  a Timer booking for the requested time T moves to the earliest candidate with a due time later than T and
  not later than T plus the window; with no such candidate it keeps T. The rule runs only in the `Timer`
  case of `SelfRescheduleCoordinator.ScheduleSelf`, between `ResolveTimerFireAt` and `AddTimerFiring`. The
  candidates are the pending Timer bookings, the template Timer entries and armed daily retries of the run
  (`QueueRunSchedule.SnapshotTimedEntryDueTimes`, the same helpers and lock as `ComputeNextDue`), and the
  pending live schedules, without each firing of the sequence that books. `SequenceExecutionService`
  reads the stored queue at each `reschedule-self` Timer step and gives a `SmartSchedulingRequest` only
  when the queue has it on and the sequence does not ignore it; a failed or empty read gives no request,
  so the booking keeps T. This read is the one exception to "a run reads the queue one time, at its start"
  (feature 173): a saved change of the two settings applies to the next booking. A postponed booking has
  `FireAt` equal to the booked time and a `Postponement` (`SmartPostponement`: requested time, target
  sequence, target kind). The run loop, `ComputeNextDue` and `keep: earliest` read only `FireAt`, and
  `RearmTimerFiring` keeps the `Postponement`. A booked time never changes, and the rule never moves the
  target. The coordinator writes log event 1162 for each postponement. The step of a postponed booking
  gets the message text `postponed from <requested> to the firing of '<target>' (smart scheduling, window
  <N> min)` and the execution log attributes `requestedFireAt`, `bookedFireAt`, `smartSchedulingTarget`,
  `smartSchedulingTargetKind` and `smartSchedulingWindowMinutes` (`ActionDispatchResult.SmartScheduling`,
  carried on the step record as `Removed` is). The monitor item of a postponed firing has `requestedAt`
  and the reason `Rescheduled by a sequence, postponed from HH:mm (smart scheduling)`, and the monitor
  snapshot has `smartScheduling` (`enabled`, `windowMinutes`) from the stored queue. User guide:
  `docs/smart-scheduling.md`.
- **Self-reschedule action** (within a sequence) — an authorable sequence action (`reschedule-self`,
  placeable under IF/conditional flow) that, when reached during a queue-driven run, schedules **one
  additional firing of the same sequence into the current run** using any of the schedule options
  above (At Queue Start / Once Per Run / Timer / After Every Step). It is **ephemeral** (current run
  only, never persisted) and a **success no-op** when the sequence was not started from a queue. The
  run's active-run state lives in a singleton `IQueueRunRegistry`; an `ISelfRescheduleCoordinator`
  injects the ephemeral firing, which the queue run loop drains at the matching boundary. The **Timer**
  option is **most-recent-wins per sequence** (feature 075): a new Timer firing replaces any pending
  Timer firing already queued for the same sequence in that run, so a self-rescheduling sequence never
  stacks duplicate future firings. The `ocrOffset` object (feature 068) has the optional field `parser`
  (`hh:mm:ss` by default, or `hh:mm:ss-lenient`, feature 219) that names the parser of the OCR read.
  `timerTimeOfDay` has one format in the queue-template endpoint and in
  the sequence validator: `HH:mm` or `HH:mm:ss` (24-hour). Both use `TimerTimeOfDayFormat` and reject
  all other forms (feature 118, #226). A Timer `timerTimeOfDay` that is not later than the local time
  now books that time on the next local day, with the offset of the local time zone for that day
  (feature 109, #227). The other options are unchanged — *Once Per Run* / *At Queue Start*
  accumulate, and *After Every Step* is idempotent per sequence. A pending booking (or pending live
  schedule) keeps the run's scheduling loop going **whatever schedule types the template uses** —
  including a template of only At Queue Start entries, whose start pass would otherwise end the run
  before its bookings fire (feature 092). A booking keeps the parameter scope of the run that
  booked it: the scope that the queue run loop gave that run (queue layer and entry layer), for all
  four booking options (feature 116, #249). The entry layer also has the key of its template entry.
  When the booking fires, the run loop finds the entry by this key in the current run plan (also a
  disabled entry, and also after a key rename of a template upgrade), and the booked run uses the
  current values of the entry. Thus an `apply-template` that changes the values of the entry has an
  effect on the pending bookings and on each booking of a chain, with no stop and start (feature 196,
  #409). The fire time, the register, and the `keep` rule of a booking do not change. When the entry
  is not in the run plan (the apply removed it), the booked run uses the kept scope. A booking with
  no scope uses the queue scope.
- **Notify action** (within a sequence, feature 087) — an authorable sequence action (`notify`) that
  raises an outbound alert carrying an author-written `message` (required, ≤1000 chars) and an
  optional per-step `url`. It touches no device, which is the point: a guard that has detected an
  unusable screen must still be able to say so. It **always succeeds** — a delivery failure is
  recorded on the run's health and in the application log but never fails the step or the enclosing
  sequence, so adding an alert to a guard cannot make that guard less reliable. Payload is validated
  at save time. Queue id/name/serial are populated when the sequence runs inside a queue and null for
  an ad-hoc run. Complements the queue-level failure policy (feature 087 below): the policy is service
  configuration, this keeps escalation inside a committed, reviewable sequence artifact.
- **Queue monitor** — a read-only "live plan" view of a *running* queue. `GET /api/queues/{id}/monitor`
  returns a pure projection (`IQueueMonitorService`) that folds the active `QueueRunHandle` (the
  sequence-level "now" indicator plus pending live schedules and self-reschedule firings) and the
  linked template with the current local clock into the sequence running **now** and the ordered
  **up-next** list — each with a schedule reason and a best-effort expected time (exact for
  live/self-reschedule/relative; next-eligible for time-of-day timers). Nothing is persisted; the
  snapshot is computed per request. When the queue is not running the endpoint returns
  `running:false` with the best-effort last outcome from the execution log. The web UI opens this
  monitor (polling ~2.5s) in place of the entry editor while a queue is Running (feature 072).
- **Queue cycle observability** (feature 086) — evidence that a *cycling* run is doing work.
  `QueueExecutionStatus` is only `Stopped | Running`: a start/stop flag that cannot distinguish a queue
  cycling healthily from one failing every cycle, which once let two production queues report `Running`
  while doing nothing for 44 hours. Each active `QueueRunHandle` now carries a `QueueCycleLedger` — an
  in-memory, run-scoped, lock-guarded record of completed cycles, bounded to the newest **50** (oldest
  discarded first, so a week-long run costs the same as a short one). The run loop drives it at the
  three points it already had: it opens a cycle at the top of each loop iteration (idempotently),
  records each sequence firing's outcome, and seals the cycle at the loop's existing cycle counter — so
  a published cycle is exactly a cycle the engine counted. A cycle is `failure` iff any entry in it
  failed; one interrupted by a stop is never published. A cycling run's loop iteration that runs no
  sequence at all (e.g. a template of only at-queue-start and timer entries between firings) is **not**
  a cycle: it is neither counted nor published, its open cycle is discarded, and the run waits for the
  next due firing — the idle-pause hold when enabled and the gap exceeds the threshold, otherwise one
  250 ms poll — instead of looping at once (feature 093, #200; previously ~450k empty cycles/s). The ledger is a **pure observer**: no
  scheduling decision reads it, and the execution log is untouched (still one root record per run plus
  one terminating record). Two read paths project it, both readable **while the run is in progress**:
  `GET /api/queues/{id}` gains a `health` block (`runStartedAt`, `cyclesCompleted`, `lastCycleStartedAt`,
  `lastCycleCompletedAt`, `lastCycleStatus`, `consecutiveFailedCycles`, `currentEntryIndex`,
  `currentSequenceId`), and `GET /api/queues/{id}/cycles?limit=n` returns recent cycles newest-first
  with their per-entry outcomes (`limit` defaults to 20, clamped to 1-50 rather than rejected; 404 for
  an unknown queue, `running:false` with an empty list for a known but stopped one, as with `/monitor`).
  Both gate on the **conjunction** of `GetStatus(id) == Running` *and* a registered run handle: those
  two stores are not updated together (the handle is added before `SetStatus(Running)` and removed
  after `SetStatus(Stopped)`), so keying off the handle alone would emit a populated `health` on a
  response whose `status` reads `Stopped`. `health` is `null` when not running, never a zeroed block.
  All values describe the **current run** and do not survive a service restart; the queue *list*
  response is unchanged. Exposing `consecutiveFailedCycles` was deliberate — feature 086 shipped it
  inert, and feature 087 is what acts on it.
- **Queue failure policy and outbound notification** (feature 087, issue #181) — the escalation path
  feature 086 left out. Observability made a failing queue *visible to anyone who asks*; this makes it
  *tell someone*. During the 2026-09-14 outage the per-entry guards on two rosters worked exactly as
  designed — they detected a bad screen and refused to act on it, every cycle, for 44 hours — and it
  changed nothing, because a guard can protect the account but cannot escalate.
  `ExecutionQueue.FailurePolicy` is optional persisted configuration: a consecutive-failed-cycle
  threshold plus a selectable action — `notify` | `stop` | `pause` | `notifyAndStop` — and an optional
  `notifyUrl` overriding `Service:Notifications:DefaultUrl`. **`notify` is the primary action, not
  `stop`**: a cycling roster can self-heal (during that outage it relaunched the game itself once the
  network returned), so an automatic halt is a liability where an alert is a guardrail.
  `QueueFailurePolicyEvaluator` is called from one line in the run loop, immediately after the ledger
  seals a cycle. It reads the ledger's existing `SnapshotHealth()` — **the ledger itself gains no
  policy knowledge and stays a pure observer**; keeping the decision in a separate type outside the
  observer's lock is what makes acting on a failing run safe. The policy trips at most **once per
  failure episode** (a tripped flag, cleared by any successful cycle, which also re-arms it), so a
  44-hour outage produces one alert rather than one per cycle. `IFailureNotifier` POSTs a versioned
  JSON payload (`schemaVersion: 1`) carrying queue id/name/serial, the failing entry and sequence, the
  failed-entry count, the consecutive count and the action; delivery runs **off the run loop's thread**
  with a 5s per-attempt timeout and 2 attempts, swallows every fault, and uses a token that is *not*
  the run's so a `notifyAndStop` alert survives the stop it announces. An optional static auth header
  (`Service:Notifications:AuthHeaderName`/`AuthHeaderValue`) is a secret — never returned by any
  endpoint or written to a log. **Pause is run state on `QueueRunHandle`, not a third
  `QueueExecutionStatus`** (still `Stopped | Running`): the gate is awaited at the top of the loop
  iteration *before* any due-ness evaluation, so on resume a firing that came due while parked is
  simply still due — no skip list, no catch-up bookkeeping. `POST /api/queues/{id}/resume` releases it
  (200 with `resumed: true|false` for every known queue, 404 for an unknown one) and clears the failure
  count; `POST {id}/stop` still works on a parked run. A policy stop records the new
  `QueueStopReason.StoppedByFailurePolicy` (and, since feature 235, a device watchdog stop records
  `QueueStopReason.StoppedByWatchdog` in the same way), distinguished from an operator stop by a marker on the
  handle — both cancel the same token, and reporting one as the other would say a person halted
  production when nobody did. `health` gains `failurePolicyConfigured`, `failurePolicyTripped`,
  `paused`, `pausedAt`, `pauseReason`, `lastNotificationAt`, `lastNotificationSucceeded` and
  `lastNotificationError`. Policy *state* is per-run and in-memory; only the configuration persists.
- **Idle-pause** (feature 073) — an opt-in per-queue behavior (`ExecutionQueue.PauseWhenIdle` +
  `IdleThresholdSeconds`, default 30s; exposed via the REST API and web-ui, not MCP). When a
  non-cyclic run has no sequence due and the gap to the next scheduled firing exceeds the threshold,
  the run loop backs the game out to the device home screen (Android HOME) and foregrounds it again
  (`IEnsureGameRunningActionHandler`) when the firing becomes due — re-checking the next-due instant
  each poll tick so an earlier-arriving live/self-reschedule firing shortens the pause. The pause runs
  **inline** in the wait tail, not as a scheduled sequence, so it is exempt from the 4-minute
  per-sequence watchdog and writes **no** execution-log entries; backgrounding/foregrounding are
  best-effort (a failure is non-fatal) and a stop takes effect within one poll interval. While paused,
  the `QueueRunHandle` carries an idle-pause register that the monitor projects as a synthetic current
  item (`ScheduleKind.IdlePause`, `SequenceName` "Idle Pause", with the resume time), so an idle queue
  never reads as hung. The same register, which also records when the hold began, feeds the queue
  detail's `health` block (feature 096): `paused: true`, `pausedAt`,
  `pauseReason: "idle pause: resumes at HH:mm"`, `pauseKind: "idle"`. Both pause kinds go through one
  `QueueRunHandle.SnapshotPause()`, which reports the failure-policy pause when both are in force.
  Disabled queues are byte-for-byte unchanged.
  - **Idle close of the emulator (feature 240)**: when the gap is also more than the close limit (default 20 minutes, see
    "Feature 240: idle close"), `QueueIdleEmulatorCloser` stops the emulator of the queue instead of the game. The queue
    keeps its device claim, removes its session, and shows the idle pause. It does not close when the queue has no
    emulator instance, the type cannot stop and start, a different session or an emulator job uses the instance, or a
    device recovery runs. A failed stop gives the usual idle pause. The idle pause starts only when the gap is more than
    the idle threshold of the queue, so a threshold above the close limit also delays the close.
  - **Start for a due task**: the first firing group that is due starts the emulator and binds a new session. Then
    GameBot brings the game to the front and waits up to 60 seconds. The task runs also when the game is not in front.
  - **Failed start**: one group of tries uses the count and the wait of the device watchdog start settings. When all
    tries fail, the due tasks stay due, the queue stays Running, and the next group starts 10 minutes later. One
    "recovery failed" alert goes out for each idle close. The API then shows the device as `not_live` with
    `transport_not_ready`. A stop of the queue leaves a closed emulator closed.
- **Live template changes** (feature 171, user guide `docs/live-template-changes.md`) — the operator can pause a running
  queue between sequences, apply the changes of its linked template to it, and resume the same run. The change is
  atomic. No schedule and no next due time changes, unless the operator selects a schedule change.
  - **Entry ID**: `QueueTemplateEntry.EntryId` is new. It is stored as `entryId`, and it is omitted when empty. The
    system creates it once, and it never changes. `QueueTemplate.NeedsUpgrade` is computed: it is true when an entry has no
    ID. An old template gets IDs only from the explicit upgrade (`POST /api/queue-templates/{id}/upgrade`,
    `QueueTemplateUpgrade`). A template save gives IDs to a new template and to an overwrite of a template that has IDs. It
    never gives IDs to a template that needs an upgrade. The runtime entries of a running queue use the same IDs
    (`IQueueRuntimeStore.ReplaceEntries`). A gamepack seed template and a template from a settings import get IDs when they
    are new.
  - **Run plan**: `QueueRunPlan` is immutable. It holds the entries of a run (`AllEntries`, also the disabled ones) and the
    partitions by schedule type that the run loop kept in locals before. `QueueRunSchedule` keys the consumed state
    (time-of-day timers fired today, relative timers fired, once-per-run entries done in this cycle, daily retries) by the
    entry key. The key is the entry ID, or `idx:<position>` for an entry of an old template. `SwapPlan` keeps the state of an
    entry that stays. It drops the state of a removed entry and of an entry with a selected schedule change. It renames
    keys when the upgrade gives IDs to a running queue.
  - **Operator pause**: a register on `QueueRunHandle` (`OperatorPauseState`: none, pausing, paused). It is separate from
    the idle pause and from the failure-policy pause. The run loop waits at its gate between two firing groups (a scheduled
    sequence and its before-each-run and every-step helper sequences) and at the top of each iteration. The pause belongs to
    the run: a run end or a service restart clears it. An idle hold (feature 073) ends early on a pause request, and the
    game stays backed out until the resume. The pause never changes the time limit of a sequence.
    `health.operatorPause` is `none`, `pausing`, or `paused`. `pauseKind` has the new value `operator`.
  - **Run next** (feature 184): an operator can queue one run of one idle template entry of a running queue, with no restart.
    The run handle keeps a register of `PendingRunNext` records (entry ID, sequence ID, parameter scope, request time), with at
    most one record for each entry. The scope is fixed at the request, so a later apply does not change it. One drain method of
    the run loop takes the records in order. The loop calls it at the live-schedule step and after each firing group of the
    once-per-run pass, so an entry runs right after the running sequence. The drain waits at the operator pause gate first, so a
    record stays queued while the queue is paused. A liveness hold puts a held record back at the front (feature 106 rule). A
    waiting record keeps a non-cycling run alive, and it ends the idle hold. The register is in memory, and the end of the run
    clears it. `QueueEntryStateReader` gives the state of each enabled entry that has an ID: `running`, `queued`, `scheduled`,
    or `idle`. The run-next call and the monitor both use it. `QueueRunSchedule` records an at-queue-start, before-each-run, or
    every-step entry that ran, because those entries have no other consumed state.
  - **Diff and apply**: `QueueTemplateDiff` computes the differences (`added`, `removed`, `enabled`, `disabled`, `parameters`,
    `schedule`, `order`) and a base token (a hash of the template content). `QueueLiveApplyService` applies the selected
    differences to a paused queue. It builds the new entries first and checks them. Then it swaps the plan and the runtime
    entries in one step. If a check fails, the queue stays as it was. One apply runs at a time for one run. The run loop
    reads the new plan on its next iteration, with the "held iteration" path of feature 106: an entry that ran in this cycle
    does not run again.
  - **Limits**: an `AtQueueStart` entry that the operator adds during a run does not run in this run. In a run that does not
    cycle, the once-per-run pass runs one time, so an entry that the operator adds after that pass does not run in this run.
  - **Automatic apply of template changes (feature 217)**: `POST /api/queue-templates` and a real `POST /api/queue-templates/{id}/upgrade`
    call `QueueAutoApplyService.RequestForTemplateAsync`. For each running queue that links to the template, the service sets the
    request flag of the run handle (`RequestAutoApply`, many saves give one flag). A run that waits in an operator pause or a
    failure-policy pause gets the apply at once. Any other run applies at the gate of the run loop (`WaitAtOperatorGateAsync`,
    before the pause wait), and an idle hold ends early when the flag is set. `QueueLiveApplyService.AutoApplyAsync` selects all
    differences and uses the same build, check, and swap as the manual apply, with no pause and no token. The result is in
    `QueueRunHandle.LastAutoApply` (`applied`, `nothing_to_apply`, `needs_upgrade`, `failed`). A busy apply lock puts the request back.
    The state is in memory, and the end of the run clears it.
    A template with entries that have no ID can be used as before, but it cannot be applied.
- **Resume after a service restart** (feature 098, #203) — an opt-in per-queue flag,
  `ExecutionQueue.ResumeOnServiceStart` (default `false`; absent in older JSON ⇒ off; on queue
  create/update/response, copied by duplicate, a checkbox in the web-ui queue form). Queue run state
  is otherwise in-memory, so before this a restart, upgrade or host reboot left every queue `Stopped`.
  `IQueueRunStateStore` (`FileQueueRunStateStore`, `<data>/queue-run-state.json`,
  `{ "runningQueueIds": [...] }`) is the one durable piece of run state: `QueueExecutionService.StartAsync`
  records the id after the device claim and before the run launches (so a crash still leaves it
  recorded), and the run's `finally` removes it **unless the host's `ApplicationStopping` token is
  cancelled** — an operator stop, completion, run-level failure and failure-policy stop all forget it,
  a service shutdown does not. `QueueResumeOnStartupService` (hosted) waits for `ApplicationStarted`,
  reads the record once, and for each id starts the queue through the normal `StartAsync` when it
  exists and opts in, otherwise drops the record; one attempt per queue per service start, no retry,
  each outcome logged (event ids 7300–7304). Since feature 226 the resumed run restores the schedule
  state of the previous run (see "Resume of done work (feature 226)" below). Store writes are serialized and atomic (temp file + replace); a corrupt record makes the
  resume pass log and resume nothing, while the next start/stop overwrites it. A store failure never
  fails a start or a run teardown (logged, event ids 1128/1129).
- **Resume of done work (feature 226)** — a resume after a service restart does not repeat work that is
  already done, and it still does the work that was missed. The start has a mode:
  `QueueStartMode.Manual` (default, used by the REST start), `QueueStartMode.Resume`
  (only `QueueResumeOnStartupService`), and `QueueStartMode.WatchdogRestart` (only the device watchdog, feature 235).
  **Device watchdog restart (feature 235, issue 474)**: `QueueDeviceWatchdogService` calls
  `IQueueExecutionService.RestartForWatchdogAsync`. The method marks the run handle, cancels the run, waits for it to
  end, and starts the queue in `WatchdogRestart` mode. The old run ends with the new stop reason
  `QueueStopReason.StoppedByWatchdog` and the summary "stopped by the device watchdog" (final status `success`).
  In `WatchdogRestart` mode, the run tries the emulator start step again when it fails, up to
  `GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_ATTEMPTS` attempts (default 3, range 1 to 10), with a wait of
  `GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_RETRY_DELAY_MS` (default 60000, range 0 to 600000) between two attempts. The run
  stays Running and keeps its device claim during the attempts. It does not try again after `instance_not_found`. When
  the last attempt fails, the run sends one `QueueAlertKind.RecoveryFailed` alert with the count of attempts and ends
  with `Failure`. A stop during the wait ends the run as stopped manually and sends no alert. Other start modes make
  one attempt. The watchdog skips a queue whose run still starts its emulator (`IsStartingEmulator`, log 7207). It also skips a queue whose emulator GameBot closed for a long idle time (`IsEmulatorIdleClosed`, log 7208, feature 240), and removes the strikes of that queue. The mode
  acts as `Resume` for the resume state (feature 237): the run reads the saved state and keeps the file. New log events: 1147, 1148, 1149 (`QueueExecutionService`) and 7207. **Save**: `IQueueResumeStateStore` (`FileQueueResumeStateStore`,
  `<data>/queue-resume-state/<queueId>.json`, `schemaVersion: 1`, temp file + replace) keeps one
  `QueueResumeState` for each running queue: the run start time, the consumed state of each entry (keyed by
  the stable entry key and a schedule signature), armed daily retries, and all pending bookings (Timer,
  once-per-run, next-cycle-start, every-step, live schedule, run-next). `QueueResumeStateWriter` merges the
  change signals of `QueueRunSchedule.Changed` and `QueueRunHandle.Changed` into few writes, and the loop writes
  at the start and at the end of each iteration. A booking that the loop fires now (`InFlightBooking`) stays in
  the saved state, so a crash during the firing runs it again. **Restore**: in `Resume` mode, after the
  at-queue-start pass (which always runs again), `QueueResumeStateMapper.Restore` puts the state into the new
  schedule and handle. The run start time is the saved one, so a relative-offset timer does not fire again.
  A state is dropped when its entry key is not in the plan or its schedule signature changed; a booking of an
  entry that is not in the plan is dropped. Work that is due fires one time. A pass that was in progress
  continues with the entries that are not done. **Fallback**: when the file is missing, damaged, has another
  version, queue, or template, `ResumeFallbackPlanner` reads the run records (`ISequenceRunStatisticsStore`):
  a time-of-day entry whose sequence ended with `success` or `goalReached` today at or after its time is
  fired today, and a once-per-run entry with such a record in the last
  `GAMEBOT_QUEUE_RESUME_FALLBACK_WINDOW_MINUTES` minutes (0 to 1440, default 60, 0 is off) is done. When the
  run records cannot be read, the run does the full catch-up. **End**: when the host stops, or when the watchdog stops the run for a restart (stop reason `StoppedByWatchdog`, feature 237), the writer saves
  one last time and the file stays; when a run ends and the host runs, a `Manual` start begins, or the queue is
  deleted, the file is deleted. Log events 7310 to 7316 (7311 has one line for each skipped entry with its next
  due time). Since feature 237 these events show the start mode (`Resume` or `WatchdogRestart`). **Service stop wait (feature 237)**: `QueueShutdownService` (hosted service, registered after `QueueResumeOnStartupService`, so it stops before the notification worker, the alert writer, and the watchdog) calls `IQueueExecutionService.StopAllForShutdownAsync`. It cancels each registered run and waits until each run ended, up to the host shutdown time limit (`HostOptions.ShutdownTimeout`, 30 s default), so each run writes its end entry and its last save, and the files and the running records stay. A service stop with no run does not build the queue engine. Log events 7320 (wait started), 7321 (a run did not end in the time limit), 7322 (the wait failed). The monitor reads the restored schedule, so it shows the restored next due times.
- **Notify alert dedupe** (feature 137) — a `notify` step with `dedupeKey` and `since` or `within`
  sends the alert at most once for each (queue, key) in the window. `ISentAlertStore`
  (`FileSentAlertStore`, `<data>/notify-alert-dedupe/sent-alerts.json`, `schemaVersion: 1`) keeps the
  time of the last delivered alert for each scope. A run outside a queue uses the scope `adhoc`.
  `DispatchNotifyAsync` claims the slot first (an in-memory claim that dies after 5 minutes), sends,
  then commits the record on success or releases the claim on failure. A second run in the window,
  or a run while a claim is live, reports the outcome `suppressed`; a sent alert reports `sent`.
  `since` uses `LastRunWindow.SinceStart`, the same math as the `lastRun` condition. A commit removes
  records older than 48 hours. A queue delete removes the records of the queue. The step-through
  preview reads the store and writes nothing. A step without `dedupeKey` sends every time.
- **Sequence run statistics** (feature 105, #224) — the queue records each sequence run that it
  starts (all schedule types, guard sequences too) in `ISequenceRunStatisticsStore`
  (`FileSequenceRunStatisticsStore`, `<data>/queue-sequence-stats/<queueId>.json`, `schemaVersion: 1`).
  For each (queue, sequence) pair the store keeps `SequenceRunStatistics`: the last-run start, end and
  status (`success` | `failure` | `cancelled`), the last success time, three total counters, and the
  100 most recent `SequenceRunRecord`s. `QueueExecutionService.RunOneSequenceAsync` takes the start
  time just before `ExecuteAsync` and records after it through `RecordRunAsync`. A Break end is
  `success`; a stop by hand, a failure-policy stop and the sequence time limit are `cancelled`; a run
  that a host shutdown interrupts, and a fault before the sequence starts, are not recorded. A store
  failure is logged (event 1132) and never changes the run. The store keeps an in-memory copy, writes
  atomically (temp file + replace), and reads a damaged file as empty with one warning. `DELETE
  /api/queues/{id}` deletes the file, and a record for a deleted queue is ignored. A queue stop waits
  for the run that is in progress, including its record.
- **Pre-session emulator cold-start** (feature 074) — an opt-in per-queue behavior
  (`ExecutionQueue.EmulatorInstanceName` / `EmulatorInstanceIndex`, both optional/null by default;
  exposed via the REST API and web-ui). When set, the queue run brings the target **LDPlayer**
  instance up **before** it binds its device session — reusing the feature-070
  `ensure-emulator-running` capability (`IEnsureEmulatorRunningActionHandler`) with the queue's
  `EmulatorSerial` as the responsiveness probe — so a queue can self-start from a backend-only cold
  state (a closed emulator would otherwise fail `CreateSession`). An already-healthy / started /
  restarted or neutral unsupported outcome proceeds to create the session as before; a genuine failure
  (recovery timeout / instance-not-found) fails the run with an actionable reason and creates **no**
  session. No new emulator-tuning configuration is introduced (feature-070 timeouts apply). Queues
  with the fields unset perform no emulator management (byte-for-byte unchanged).
- **Queue session lifetime** (feature 104, #217) — the session a queue run binds carries
  `EmulatorSession.OwnerQueueId` and is **exempt from the idle-timeout sweep**
  (`Service:Sessions:IdleTimeoutSeconds`, default 1800 s); it ends only when the run's teardown stops
  it. Ad-hoc API sessions are still idle-evicted. Before every firing the run checks its session; if
  it is missing it makes one attempt to bind a new owned session on the same serial (moving
  background capture to it, logged as event 1131 `SessionRebound`) and continues. Only a failed
  re-bind — serial not listed by ADB, no devices, or session capacity reached — fails the run with
  `emulator connection lost mid-run ('<serial>')`. Before this, a queue idle for over 30 minutes lost
  its own session to the sweep and failed its next scheduled firing.
- **Trigger** — an evaluation construct (image-visible / text-match / time / delay / schedule),
  used internally to decide whether a step executes. Still present in the domain and on the API,
  but **no longer authored as a standalone object in the UI**.
- **Execution Log** — persisted, hierarchical record of what actually ran (queue → sequence →
  command → primitive action) with outcomes, timings, detections, and condition traces. Entries are
  kept for **7 days by default** (configurable; an explicitly saved retention value is never
  overwritten by the default). A queue run open longer than **24 hours** is split into successive
  **run segments**: at the next firing boundary — never mid-sequence — the current queue-root entry
  is closed out and a fresh one opened, linked by `RotatedToExecutionId` /
  `RotatedFromExecutionId` so the chain can be walked in either direction. Later firings attach to
  the newest segment, and each segment expires independently under retention. The cleanup (feature 213) decides the age from `TimestampUtc` and the current retention period, keeps `running` entries, deletes old broken `.json` files and `.tmp` files, and keeps an entry when its delete fails (log lines 7104 and 7105). `RetentionExpiresUtc` stays in the JSON, but the cleanup does not use it. Status is only
  `running`/`success`/`failure`. When a queue firing's time bound cuts a sequence off, that sequence's
  entry stays `failure` and also carries `cancellationReason: "sequence_time_limit"` and
  `timeLimitMs`. This also applies when a step swallowed the cancellation and the run ended as an
  ordinary failure after the bound fired. When the sequence has `onTimeLimit` = `end` (feature 170),
  the entry gets the status `success` and keeps the reason and `timeLimitMs`, unless a step failed:
  a step fault keeps `failure`. The scope field `EndsRunAtLimit` carries the option to the finalize.
  A reader tells the two cases apart with the status and the reason, not with the summary text. User stops, ordinary failures, successes, ad-hoc runs and
  child command entries never carry it. The queue pushes an ambient `SequenceTimeLimitScope` with a
  timer-only token, so the finalize can tell the bound from a stop (feature 094).
  A sequence run that ends early (time limit, stop, or exception) keeps the step records of the
  steps that ended before the end. `SequenceRunner.ExecuteAsync` gives its result object to the
  caller through the optional `resultObserver`, and the abandoned finalize of
  `SequenceExecutionService` builds the step detail items from that result with the same method as
  the normal finalize. A `Loop` step that was in progress gets a `Failed` record with the passes
  that started. The root summary, status, reason, and `timeLimitMs` do not change (feature 218,
  issue 440).
  Feature 198: `FileExecutionLogRepository` keeps a cache of all entries in memory. Each change of
  this list occurs under the write lock, also the remove step of the retention cleanup, so a write
  during a cleanup is not lost from the list. There is no limit on the number of children of a queue
  log. At service start, `ExecutionLogRetentionCleanupService` closes one time each `running` entry
  with a timestamp before the start of the service process: the entry gets `failure` and the summary
  "Queue '<name>' run ended when the service stopped." (log line 7102).

## Capability map (what the product does today)

- **Authoring UI** (nav: Sequences, Commands, Games, Images): unified CRUD pages; image selector
  dropdowns with thumbnails; drag-and-drop step reordering in commands and sequences; visual
  command recorder with step simulation; emulator-screenshot cropping to create reference images;
  backup & restore as a downloadable zip.
- **Vision / OCR**: OpenCV-based template matching (bundled, no external binary) returning
  multiple detections with confidence; Tesseract OCR with TSV-based confidence.
- **Execution**: per-emulator queues with start/stop, cycle execution, scheduling areas
  (start / once-per-run / after-every-step / scheduled), live relative scheduling against a running
  queue, sequences that can **self-reschedule** into their originating queue run (ephemeral, any
  schedule option, IF-gated), a **live monitor** that shows a running queue's now/up-next plan
  (read-only, auto-refreshing) in place of the editor, a background screen-capture service reporting
  FPS, and "ensure game running" handling.
- **Concurrent queue runs** (feature 079): several queues run at the same time, **one per emulator**.
  Each run holds an exclusive, in-memory claim on its ADB serial (`IDeviceClaimRegistry`); starting a
  second queue on a claimed device is refused with `409 device_in_use` naming the device and the
  holding queue, distinct from `already_running`. The claim is released when the run ends for any
  reason and never survives a restart. See "Device-scoped observation" below for how each run's screen
  reads are kept to its own device.
- **Standard and verbose logs (feature 228)** — the execution log has two levels. The **standard log** is always on. It has one entry
  for each sequence run (kind `sequence`) and one entry for each queue run (kind `queue`), with the start time, the end time, the result
  (`running`, `success`, `failure`, `goalReached`, or `stopped`), and the last error message of a failed run (500 characters at most).
  `FileStandardLogRepository` (Domain) stores it in `<data>/standard-logs/`. The entry id of a sequence run is the sequence execution id.
  The entry id of a queue run is the first root id of the run, so it stays the same when the verbose log rotates. The **verbose log** is the
  execution log that this section describes. The setting `verboseEnabled` (`GET` and `PUT /api/execution-logs/settings`, stored by
  `ExecutionLogSettingsRepository`) turns it on or off. The default is off, and `Service:ExecutionLogs:VerboseDefault` sets the default of a
  new install. A run keeps the decision that it had at its start. `GET /api/execution-logs/standard` lists the standard entries.
  The retention period and the cleanup apply to both stores. The cleanup keeps `running` entries, and the service start closes each
  abandoned `running` standard entry with `failure`. A write to the standard log that fails does not stop a run (log event 7106).
  The retention sweep of the standard store has log event 7107.
- **Idle memory (feature 229)** — `FileExecutionLogRepository` keeps only an `ExecutionLogSummary` for each log in memory (id, time,
  status, object type, object id, object name, root id, parent id, origin), about 350 bytes for each log. The list filters and the sort
  use the summaries. The store then reads from disk only the files of the page items (at most 8 reads at the same time), of a subtree, or
  of a detail. At the start, the store reads only the summary fields of each file. A page file that is missing or damaged is not in the
  page, and its summary is removed. `FileStandardLogRepository` keeps its entries in a dictionary with the key id, so a write does not copy
  the full list. `IExecutionLogStoreStats` and `IStandardLogStoreStats` give the counts.
  The service project sets `ServerGarbageCollection` to `false`, so the service uses the workstation garbage collector.
  A background capture loop pauses after `GAMEBOT_CAPTURE_IDLE_STOP_SECONDS` (default 60, 0 turns the pause off) with no frame request
  (`GetCachedFrame`) and no activity lease (`AcquireActivity`). A sequence run, an open step-through, and the wait for "live" of a queue
  device recovery hold a lease. A paused loop releases its frame and tells the liveness tracker that no loop runs, so the liveness state
  is `unknown` (not `not-live`) and no restart or alert starts. The next frame request or lease starts the loop again (log events 5007
  and 5008). `GET /api/metrics/memory` (login necessary) gives the private memory, the working set, the managed heap, the garbage
  collector mode, the log counts in memory, and the counts of active and paused capture loops. The queue monitor queries the logs only for a
  queue that does not run (page size 20), and the web UI stops its poll at that answer, so the monitor stays below one log query each
  5 s for each queue.

- **Execution Logs** (separate tab; on the desktop the tabs Standard and Verbose; on the phone the standard log only): filterable/sortable grid, expandable hierarchy reflecting
  what actually executed, deep links into authoring, snapshots and step outcomes; non-technical
  presentation (no raw JSON).
- **Configuration**: dynamic backend-driven config editor (drag-and-drop reorder, filtering),
  runtime per-component logging level control, jitter/retry/delay parameters.
- **Packaging**: standalone Windows installer (EXE/MSI) with semantic-version upgrade flow
  (build auto-versioning, downgrade prohibition).

### Device-scoped observation (feature 079)

Every screen read is resolved against **one** device, so concurrent runs cannot observe each other:

- `IScreenSourceFactory.ForSession(sessionId)` returns a `SessionScopedScreenSource` bound to one
  session for its lifetime. Used wherever the caller already knows its session — `CommandExecutor`'s
  detect-and-tap and wait-for-image paths, and `GameReadinessProbe`.
- `IDeviceContextAccessor` (an `AsyncLocal<DeviceContext>`) carries "which device is this execution
  flow acting on". `SequenceExecutionService.ExecuteAsync` pushes it for the whole sequence when given
  a session, so nested sequences, commands, loops and trigger-based image/text conditions inherit it
  without `ITriggerEvaluator` needing a session parameter.
- The singleton `IScreenSource` (`BackgroundCaptureScreenSource`) resolves: **ambient context → the
  single running session → nothing**. It previously returned the frame of the *first* running session,
  which silently gave one queue run another run's screen.
- Device resolution for steps follows one rule (`SessionResolver`): an explicit session always wins;
  with none supplied, exactly one running session is used; several running sessions fail the step with
  `"N device sessions are active; specify a sessionId for '<step>'"` rather than guessing.
- `GET /api/emulator/screenshot` takes `sessionId` or `serial`; with several sessions and no selector
  it returns `409 ambiguous_session` instead of an arbitrary device. A `serial` with no bound session
  returns `404 session_not_found`, whose message says to start a session or a queue on that device.
- `POST /api/ocr/read` (feature 128) reads the text in a region of the live screen (`serial`) or of a stored
  capture (`captureId`). Set exactly one source. It returns the raw text and the confidence value. An optional
  `parser` (`hh:mm:ss` or `hh:mm:ss-lenient`) adds a parsed duration, or a reason when the text does not parse
  (still status 200). The lenient parser first removes all white space (`701: 24:27` gives 01:24:27; feature 227, issue 454). It reads `O` and `o` as `0`, and `I`, `l`, and `|` as `1`, also at each digit position of the rules below (`OIE22E26` gives 01:22:26; feature 236, issue 480). The lenient parser removes one character that is not a letter or a digit at each end.
  Then 8 characters in the form HH?MM?SS, where `?` is any character, give HH:MM:SS (`01206722)` gives
  01:06:22 and `01=06:22` gives 01:06:22). A digit before HH:MM:SS with real colons is ignored
  (`901:47:53` gives 01:47:53). Minutes and seconds must be 59 or less. Then 3 or 4 digits, one separator,
  and 2 digits give `H?HMM:SS` (`0156:11` gives 01:56:11). Letters and marks before the first digit are
  ignored for this form (`mmO300:26` gives 03:00:26). Other text uses the `hh:mm:ss` rules, but a value with a
  minute field above 59 gives no value (feature 221, issue 447; feature 220, issue 444).
  When no rule gives a value, an `N` at a digit position of HH?MM?SS is read as `0` (`ON207:41` gives 00:07:41).
  Then 9 characters give the value of the one window of 8 characters with two equal separators and a digit as
  the extra character (`007227317` gives 00:22:31; `012918737)` gives no value; feature 233, issue 463).
  The endpoint sends no input to the emulator and keeps no cache. It shares `OcrRegionReader` with the
  `ocrOffset` step, so both read the same text for the same frame and region. Errors use `{ code, message }`.
  The first fault wins in this order: request faults (400), lookup (404), capture (502 or 503), engine (503),
  region inside the frame (400).
- `GET /api/images/{id}` sends `Cache-Control: no-cache` and a strong `ETag` that depends on the image bytes
  (feature 182). The client keeps the image but asks the service before each use. A matching `If-None-Match`
  or `If-Modified-Since` gives 304 with no body. After `PUT /api/images/{id}`, the old ETag gives 200 with the new
  bytes. The 404 answer has neither header.
- `POST /api/images/detect` takes `captureId` or `sessionId` (mutually exclusive; blank counts as
  absent) and follows the same rule, reusing the same codes: `409 ambiguous_session` when several
  sessions are running and none is named, `404 capture_not_found` / `404 session_not_found` for an
  unresolvable named target, `503 emulator_unavailable` when no screen is obtainable at all. Until
  feature 085 it answered every one of these with `200 {"matches":[]}` — a fabricated "absent"
  indistinguishable from a real one, which silently disarmed absence probes as soon as a second
  emulator was started. **A 200 from this route now means a measurement was actually taken.** The
  unresolved case is detected from the screen source returning null, never from counting sessions
  first: stub hosts serve a fixed bitmap with zero sessions, so a pre-emptive count would break them.
- `POST /api/images/detect` has a time limit of `Service:Detections:TimeoutMs` (500 ms by default)
  for each reference that it scores: the image and each alternate that loaded. When the limit
  expires, the call fails with `504 detection_timeout`. Until feature 108 the call returned
  `200 {"matches":[],"limitsHit":true}`, and all references had one shared limit, so an image with
  alternates looked absent in some calls only (#223). In a `200`, `limitsHit` is true only when
  `maxResults` cut the list of matches. Sequence conditions, image-anchored taps and
  `POST /api/images/detect-all` do not use this limit.
- `POST /api/images/detect` additionally reports `masked` and `retainedPixelCount` (feature 089) —
  whether the reference image's transparency mask was used, and how many pixels the comparison kept.
  Both fields are additive; `retainedPixelCount` counts pixels **kept**, not pixels masked out.
  `POST /api/images/detect-all` honours masks too but keeps its response shape: a library-wide sweep
  has no single mask state.
- **The two detection routes use different coordinate units under the same field names.**
  `POST /api/images/detect` reports match `x`/`y`/`width`/`height` (repeated under `bbox`) as
  fractions 0..1 of the capture frame's width/height, clamped; `POST /api/images/detect-all` reports
  the same box in whole pixels. The reference image is `templateId` on detect and `imageId` on
  detect-all. This is stated in the OpenAPI document (`ImageDetectCoordinatesSchemaFilter` plus both
  operation descriptions) rather than changed, so existing callers that convert keep working
  (feature 101, issue #188).
- Matching itself is normalised cross-correlation (`TM_CCOEFF_NORMED`) on grayscale. A masked
  template is scored by the same measure restricted to its retained pixels, computed as three
  `TM_CCORR` correlations, so a masked score stays on the same 0..1 scale and an existing threshold
  keeps its meaning. **Unmasked templates still run through the untouched OpenCV call**, which is
  what guarantees no score drift for the images and thresholds already in production.
- Uploading a reference image whose mask retains fewer than 16 pixels is rejected with
  `400 invalid_image`: such a template correlates with almost any patch of screen, and refusing it at
  authoring time is the only point where the operator can act on it.
- **The no-information rule** (feature 090). A normalised correlation is undefined where the thing
  being correlated has no variation, and a masked comparison meets that case routinely: the dimmed
  backdrop a game draws behind a modal is flat. A retained region — of the screen at a candidate
  position, or of the reference image itself — carrying less than **1.0** shade level of standard
  deviation is treated as carrying no information: that position scores `0`, and a reference image
  below the cutoff reports no match at all. The cutoff is fixed and not configurable, is stated on
  the standard deviation rather than on the accumulated variance so it does not change with the
  retained-pixel count, and is the same number `ImageMatchEvaluator` uses to call a template
  constant. A masked score is also clamped into `[-1, 1]` where it is produced.
  This replaced a division that returned `±Infinity` on a flat region, which the boundary clamp
  then reported as a perfect `1.0` — a false positive that armed a tap on modal screens (issue #196).
  A detection suppressed by the rule is reported through the detect log (event `11006`), not in the
  response body, which is unchanged.
- **Alternate reference images** (feature 097, issue #192). A stored image may carry an ordered list
  of up to **8** alternates — other stored images that also count as a match for it, typically
  night-lit crops of daylight art. GET/PUT /api/images/{id}/alternates manage the list (PUT
  replaces it atomically, [] clears it; 400 invalid_alternates with offending ids for a
  self-reference, duplicate, unknown/invalid id or more than 8); GET /api/images/{id}/metadata lists
  them. Every detection that names the image — POST /api/images/detect, wait-for-image steps,
  image-anchored taps, image-match triggers, sequence image conditions (imageVisible, inline
  operands, break conditions) and the readiness gate — scores the image **and** each alternate with
  the same threshold. Matching fans out through ReferenceSetTemplateMatcher (an ITemplateMatcher
  decorator): the union of every reference's matches, ordered by score (ties: primary, then
  alternates in order), de-duplicated by the existing overlap rule and capped at maxResults.
  ImageMatchEvaluator takes the maximum similarity across references. Detect matches carry an
  additive matchedReferenceId; runtime detections log the winning alternate. Alternates are never
  expanded transitively; a deleted alternate is skipped with a warning and reads exists: false.
  **An image without alternates never goes through the decorator**, so its scores are unchanged.
  POST /api/images/detect-all is unaffected. Lighting normalisation was rejected: TM_CCOEFF_NORMED
  already normalises global brightness/contrast, and any change would move every calibrated score.
- **Region-restricted image detection** (feature 130, issue #272). An `imageVisible` condition and a
  `detectionTarget` have the optional field `region`: `{ "x", "y", "width", "height" }`, integers in
  capture pixels. The search runs only inside the region, and the whole image must be inside it.
  Without a region, the code path is the old one. The field is on `imageVisible` in each condition
  position (step, `if`, loop, break, and the children of `all`, `any`, `none`), and on
  `primitiveTap.detectionTarget`, `waitForImage.detectionTarget`, `ensureGameRunning.readinessImage`,
  the command-level `detection`, and the `detectionTarget` of a sequence `waitForImage` payload.
  `PixelRegion` (Domain) holds the one validation rule (`Validate`: x and y 0 or more, width and height
  more than 0, all four present) and the one clip rule (`ClipTo`). Every save path calls `Validate` and
  gives 400 with every invalid field named. A tap target crops in `DetectionCoordinateResolver`
  (both `ResolveCenter` overloads) before the match, then adds the region origin to each box, so a
  stronger match outside the region cannot take a result slot and the tap point is in full-capture
  pixels. A condition crops in `ImageMatchEvaluator.ComputeSimilarity`; `ImageMatchParams.PixelRegion`
  wins over the fraction `Region`. A region past the capture is clipped; an empty or too small clip
  gives "not found" and no error. `Describe` and `DescribeBreakCondition` add `, region=x,y,width,height`
  only when a region is set. OpenAPI lists `region` and the `PixelRegion` schema.
- `Service:Sessions:MaxConcurrentSessions` defaults to **8** (was 3); exceeding it fails a run with a
  message naming the limit and the setting.

### Break & loop execution and the execution-log status vocabulary

Loops (count / while / repeat-until step-loops, and while/repeat-until blocks) may end early via a
**break** — either a discrete break step in the loop body (`SequenceStepType.Break`) or a loop-level
`breakOn` condition on a while block. A break's *own* outcome (feature 066) is reported with a
canonical two-token vocabulary (`GameBot.Domain.Services.BreakOutcomes`), carried in the existing
`StepResult.ActionOutcome`:

- `break` — the break **fired** (unconditional, or its condition/`breakOn` evaluated true). A
  **success**; the loop ends at that point.
- `no_break` — the break **did not fire** (condition false, or the condition/`breakOn` could not be
  evaluated). A distinct, neutral **"No break"** — never `Skipped`, never the red `Failed`. Execution
  continues unchanged and the run's health is not affected: a break-condition (or `breakOn`)
  evaluation error is guarded and treated as `no_break`, so it never fails the run.

A `commandOutcome` condition may also name the state `restarted` (feature 129). A sequence action step
`ensure-game-running` with `forceRestart` true records `restarted`. A condition on `success` also matches
it (`StepOutcomeStates.Matches`), and a condition on `restarted` matches only a restart step.

`ExecutionLogService.MapStepStatus` maps these to node statuses (`break → success`,
`no_break → no_break`, `restarted → success`); the web-ui renders `no_break` as a neutral "No break" badge distinct from
`failure` and `skipped`.

**If steps** (feature 067) record their branch decision *before* the branch steps run:
`StepResult.ActionOutcome` is `then` / `else` (branch taken → node status `success`) or `none`
(no-op → `skipped`), with `ConditionResult` `true`/`false`/`error`. The step-outcome map records
the if step as `success` (branch completed), `skipped` (no branch steps ran), or `failed`
(condition error or branch failure). Detail items carry `stepType: "if"`, mapped to the execution
tree node kind `if` (web-ui grid label "If"). Branch steps log themselves like loop-body steps.

**Sequence step API schema** (`POST/PATCH /api/sequences`): if steps use
`stepType: "If"` with `if: { condition: {...} }`, `body: [...]` (then branch), and optional
`elseBody: [...]` (null/absent = no else; `[]` = present but empty). See
`specs/067-sequence-if-conditions/contracts/sequences-api.md`. The nesting rules the step validator
enforces — a Loop body may hold Action, If and Break steps but not another Loop; an If branch may hold
only Action steps, plus Break when the If sits in a Loop body (no If-inside-If, no Loop); a top-level
Break is rejected — are published on the OpenAPI `SequenceStep` schema and its `body`/`elseBody`
properties by `SequenceNestingRulesSchemaFilter` (feature 099, issue #178). The accepted
`primitiveAction.type` values — `SequenceActionTypes.All`: tap, swipe, key, command, connect-to-game,
WaitForImage, ensure-game-running, go-to-home-screen, ensure-emulator-running, reschedule-self, notify,
quiz-lookup, quiz-learn, WaitForStill,
matched case-insensitively — are the single list behind the step validator, `ActionPayloadValidationService`
and the OpenAPI `PrimitiveAction.type` enum. `PrimitiveActionSchemaFilter` describes each type's payload fields
on `PrimitiveAction.payload`, and an unsupported type is rejected with 400 whose message appends
`(expected one of ...)` (feature 102, issue #201).

**Loop exit reason** (feature 081): a `Loop` step's `StepResult` carries a structured
`ExitReason { BrokeVia: string?, ExhaustedMaxIterations: bool }` alongside the existing
`LoopIterations`, populated identically across all three loop kinds (count/while/repeat-until) and
correct even when the firing `Break` is nested inside an `If` body within the loop. `BrokeVia` is
the firing `Break` step's own `StepId` (never an enclosing `If`'s), or `null` if none fired.
`ExhaustedMaxIterations` reports whether the loop ran its full configured `MaxIterations` without
any `Break` firing, independent of `ExitOnMaxIterations` (so it stays `true` even when
`ExitOnMaxIterations: false` also fails the loop for that reason). Both are `false`/`null` when the
loop finished its body/condition normally. Purely additive on the existing `/api/sequences/{id}/execute`
response — no separate contract to update: that endpoint returns the domain `SequenceExecutionResult`
directly, so `exitReason: { brokeVia, exhaustedMaxIterations }` is serialized with no DTO in between.
The two causes are mutually exclusive, and a `Break` firing on the same iteration that reaches the
ceiling reports the break (`ExhaustedMaxIterations: false`).

Feature 103 added a second place to read the same value: the loop step's entry in the **persisted
execution log** carries `brokeVia` and `exhaustedMaxIterations` attributes beside the existing
`iterations`. This matters because a queue-driven firing has no caller to answer — its log is the only
record it leaves — so before feature 103 the exit reason was unreadable after the fact for precisely
the runs that matter, inferable only from the prose in `message`. A loop that fails early
(`AddLoopStep` on the early-stop path) still carries no exit reason at all.

**`commandStepOutcome` condition** (feature 167): a sequence condition that is true when one step inside
a command ended in an expected state. Fields: `stepRef` (a sequence step that runs a command),
`commandStepOrder` (1 or more, the order of the step in the command), `expectedState` (`executed`,
`skipped_detection_failed`, `completed_timeout`, or `image_detected`), and `negate`. The condition works
in each slot where `commandOutcome` works: the step guard, `If`, `Loop`, `breakCondition`, and the
children of `all`, `any`, and `none`. Data path: `CommandExecutor` marks each step outcome with a `Depth`
(0 for a step of the command, 1 or more for a nested command). `SequenceExecutionService` copies the
readable states of the depth 0 steps to `CommandDispatchOutcome.StepStates`. `SequenceRunner` keeps the
latest map for each sequence step and gives it to `SequenceStepConditionEvaluator`. A missing state gives
false (before `negate`) and the run log line `actual=none (no outcome recorded)`; the run does not fail.
Errors: a bad `stepRef`, order, or state gives an error at save, at save dry run, at run, and at load.
Only the save and the save dry run check the order against the command (`SequencesEndpoints`, through
`ICommandRepository`). A step-through run does not evaluate the condition. `commandOutcome` is not changed.
States for each command step type: a `WaitForImage` step with an image gives `image_detected` (the image
appeared) or `completed_timeout` (the time limit ended); a `WaitForImage` step with no image (a delay)
gives `executed`; a tap step with an image gives `executed` or `skipped_detection_failed`; other input steps
(key, swipe, text input, and others) give `executed`. A step that ends in another state (an image that does
not load, a failure, a cancel) has no recorded state. Feature 225: a `WaitForImage` step that found its
image has the status `executed` and the reason `image_detected`; `SequenceExecutionService` records the
state `image_detected` for it.

**Composite step conditions** (feature 088): `SequenceStepCondition` has a third form alongside
`imageVisible` and `commandOutcome` — a **composite** that owns an ordered list of child conditions
and a combining rule. The rule is the JSON `type` discriminator, so there is one sealed type per
rule: `AllStepCondition` (`all` — true when every child is true), `AnyStepCondition` (`any` — true
when at least one is), and `NoneStepCondition` (`none` — true when none is), all deriving from the
abstract `CompositeStepCondition`. A child may be any condition form, including another composite.
The inherited `negate` applies to the composite's combined result.

Why it exists: a single reference image cannot always identify a screen. Two unrelated dialogs can
draw an identical button at identical coordinates, so one template matches both at score 1.0 and no
threshold separates them; a guard built on that button alone acts on whichever dialog is up. A
composite lets a guard require a second, dialog-unique signal — "this button AND that title", or
"this button AND NOT that other dialog's title".

- **Evaluation** — `SequenceStepConditionEvaluator` (Domain/Services) owns the recursion and is
  shared by both of `SequenceRunner`'s condition sites (per-step guards and loop/break/while/
  repeat-until conditions), so the semantics cannot drift between them. Children are evaluated in
  author order and **short-circuit**: `all` stops at the first false child, `any` and `none` at the
  first true one. The evaluator performs no screen capture of its own, so a composite's children
  resolve against one screen observation from the screen source's capture cache and a two-image
  guard costs no more capture than a one-image guard. A child that cannot be evaluated (missing
  image evaluator, unresolvable `commandOutcome` ref) raises `ConditionEvaluationException` rather
  than answering `false`, preserving the existing "condition error fails the step" behaviour.
- **Limits** — at most 16 children per composite and at most 4 levels of condition nesting
  (`CompositeStepCondition.MaxChildren` / `MaxDepth`); an empty `children` list is rejected. A
  single-child composite is valid. These are enforced by `CompositeConditionValidator` on the save
  path, so violations are **400s** with `$`-rooted paths (`$.children[2].children[0]`) matching the
  convention `ConditionExpression.Validate()` already uses. `FileSequenceRepository` walks composites
  when applying its per-leaf checks, but as a backstop only.
- **Positions** — accepted in all five places a condition appears: step guard, break condition,
  `if` condition, `while` condition and `repeatUntil` condition. The last two were previously never
  validated at all (only a count loop's `Count` was); composites there are now validated, while
  *leaf* conditions in those positions deliberately remain unvalidated so no stored sequence changes
  status.
- **Reporting** — a skip caused by a composite reuses the existing per-step record: `ConditionType`
  carries the rule (`all`/`any`/`none`) and the message names the child that settled it. A composite
  break condition renders as `all(imageVisible(imageId=…), NOT imageVisible(imageId=…))`.
- **API and compatibility** — purely additive. The published schema gains `AllCondition`,
  `AnyCondition`, `NoneCondition` and the shared `CompositeCondition` base with its recursive
  `children` array. The two leaf forms are untouched in C# and in JSON, so stored sequences load,
  evaluate and re-save byte-identically; there is no migration and no version negotiation.
- **Not merged with `ConditionExpression`** — the block-style flow `Condition` step keeps its own
  separate `and`/`or`/`not` tree (`ConditionExpressionDto`, `nodeType` discriminator, ≥2 children per
  node). The two models remain distinct; converging them would change validation behaviour for
  existing flow steps.

**Widened `commandOutcome` `stepRef` scope** (feature 081): `SequenceStepValidationService`
resolves a `commandOutcome` condition's `stepRef` against every step reachable from the sequence
root — root steps plus every nested `Loop.Body` and `If.Body`/`ElseBody`, recursively — using the
sequence's authored (document) order to keep enforcing "must reference a prior step," rather than
only the condition's immediate sibling list as before. `expectedState` additionally accepts
`break`/`no_break` (alongside `success`/`failed`/`skipped`), and `SequenceRunner` now records a
`Break` step's fired/not-fired outcome into its runtime outcome map so such a reference actually
resolves at execution time (previously unset, so even an already-legal same-body reference to a
`Break` step's outcome always failed with "reference unavailable"). See
`specs/081-loop-exit-reason-and-nested-steprefs/contracts/loop-exit-reason-and-stepref-scope.md`.

Run rule for a step that did not execute (feature 117, issue #250, changes the feature 081 rule):
at the start of each run, `SequenceRunner.ExecuteAsync` calls `BreakStepIndex.SeedNoBreakOutcomes`.
This puts the default `no_break` into the run outcome map for each `Break` step of the definition
(root steps, each `Loop.Body`, each `If.Body`/`ElseBody`). Thus a `commandOutcome` reference to a
`Break` that did not run (an `If` branch that did not run, or a loop body that ran zero iterations)
evaluates as `no_break`. A `Break` that ran writes its own outcome over the default, so it keeps
the outcome that it recorded last. A reference to a step that is not a `Break` and that did not
run: see the feature 222 rule below. An id that names a `Break` and also a step of a different type
gets no `no_break` default. See `specs/117-break-outcome-untaken-branch/contracts/command-outcome-break-not-run.md`.

Feature 222 (issue #450) extends this rule: `SequenceRunner.ExecuteAsync` now calls
`BreakStepIndex.SeedStepOutcomeDefaults`. It calls the feature 117 seed first. Then each other step id
of the definition (at each depth) gets the default `not_executed`. This value is not an allowed
`expectedState`, so it matches no condition: the leaf is false, and true with `negate`. A step that
did not run because a `Break` ended the loop iteration first, because its `If` branch did not run, or
because its loop body ran zero iterations, no longer fails the run. A step that ran writes its own
outcome over the default. An id that names a `Break` and another step gets `not_executed`. An unknown
`stepRef` still fails the run with the "unavailable" error. The step-through `StepperState.Restart`
uses the same seed. See `specs/222-fix-unreached-action-outcome/contracts/command-outcome-step-not-run.md`.

**Where the reference rules apply, and the 2026-09-17 retest that established it** (feature 103,
issue #193): feature 081's widening was reported as delivered but never re-measured. Issue #193 asked
for either a confirmation that the whole ceiling was gone — nested `stepRef` in every condition
variant, plus a readable loop exit reason — or a precise statement of what remained. The retest found
both halves delivered in the API and domain and **neither gone end-to-end**, and closed the five gaps
it measured. Current state:

| Where a `commandOutcome` sits | Resolved + ordered? |
| --- | --- |
| Directly on a step guard | Yes (feature 081) |
| Directly on an `If` condition | Yes — **feature 103**; this slot validated a condition's shape and never checked a reference at all, so feature 081's own acceptance scenario for it passed vacuously |
| Directly on a `Break` condition | Yes (feature 081) |
| Directly on a `while`/`repeatUntil` condition | **No** — deliberate, see below |
| Inside an `all`/`any`/`none` composite, any slot the composite is validated in | Yes — **feature 103**; previously checked for non-emptiness only, so a dangling or forward reference saved with 201 and failed the run instead |

`CompositeConditionValidator.Validate` takes the authored-order index and the referencing step's
position as **optional** parameters; a caller that cannot supply them (notably
`FileSequenceRepository`, which validates a condition with no sequence around it, and where a
rejection would surface as a 500) keeps shape-only validation. A nested rejection reuses that
validator's `$`-rooted path convention, so one message format covers every rule and slot.

The `while`/`repeatUntil` exception is inherited from feature 088 research decision **D-006**:
validating *leaf* conditions in those two slots would newly reject sequences that save today. The
resulting asymmetry — a composite-wrapped reference there is checked while a bare one is not — is
deliberate, asserted by test, and published in the OpenAPI `stepRef` description rather than left for
a reader to discover.

Feature 103 also corrected the `If` slot's `expectedState` message, which named
`success|failed|skipped` while validating against all five values — issue #193's half-2 complaint
surviving verbatim as a message years after the behaviour was fixed.

**What remains**, stated so the row can be closed on evidence rather than assumption: the **web
authoring UI offers no way to author a composite condition at all** — its `PerStepConditionType` is
`imageVisible | commandOutcome`, with no `all`/`any`/`none` form. That is absent capability rather
than a client rule contradicting the service, so feature 103 recorded it instead of building it. The
UI's two *stale rules* were fixed: `validatePerStepConditions` now resolves a reference against the
flattened step tree (it previously searched the top-level array only and reported the original
"references unknown prior step" message for a legal nested reference) and accepts all five outcome
states.

The evidence is executable, not prose. `tests/unit/Sequences/ConditionReferenceScopeValidationTests.cs`
covers every variant and slot, including the D-006 boundary; `CompositeConditionContractTests` and
`SequenceLoopExitReasonContractTests` cover the HTTP boundary;
`ExecutionLogsLoopExitReasonContractTests` covers the log record;
`SequenceRunnerLoopTests`/`SequenceRunnerIfTests` cover the exit reason's three states, the
simultaneous break-and-ceiling iteration, and `brokeVia` attribution; and
`src/web-ui/src/lib/__tests__/perStepConditionValidation.spec.ts` covers the editor. Re-run them
rather than trusting this paragraph.

### The `lastRun` step condition (feature 105, #224)

`LastRunStepCondition` (discriminator `lastRun`; fields `sequence` = `self` or a sequence ID,
`status` = `success|failure|cancelled|goalReached`, exactly one of `since` = `HH:mm` or `within` =
`[d.]hh:mm:ss`, and `negate`) is true when the named sequence has a kept run record in the
**current queue** with that status, and the end time of that run is in the window. The window ends
now. `since` starts it at the most recent real occurrence of that service-local time of day
(`LastRunWindow.SinceStart`, daylight-saving safe); `within` starts it at now minus the duration
(`24:00:00` is 24 hours). It is permitted in every condition slot and as a child of `all`/`any`/`none`.

The queue context reaches the runner through the ambient `SequenceRunContext` (`AsyncLocal`, the same
pattern as the device context and `SequenceTimeLimitScope`). `SequenceExecutionService` pushes it only
for a queue run (`OriginatingQueueId` set, not a dry-run); its delegate calls
`LastRunConditionEvaluator` (store + `TimeProvider`). `SequenceStepConditionEvaluator` answers a
`lastRun` leaf with that delegate, and with `false` when there is no context (ad-hoc run, dry-run).
`LastRunConditionRules` holds the field rules and the strict parsers for both save-time validation
(`CompositeConditionValidator` walks a `lastRun` leaf at the root of all six slots, so each bad field
is a 400 with a `Step '<id>' condition at <path>:` message) and evaluation. The web UI does not know
this type: authors write `lastRun` conditions through the API.

### The `ocrText` step condition (feature 158, #338)

`OcrTextStepCondition` (discriminator `ocrText`; fields `region` (x, y, width, height in capture pixels),
exactly one of `expected` and `pattern`, optional `parser` (`hh:mm:ss` or `hh:mm:ss-lenient`), and `negate`) is true when the
text that OCR reads from the region matches. `expected` is an exact, case-sensitive compare of the trimmed
text. `pattern` is a regular expression that matches anywhere in the trimmed text, with a time limit of
1 second. A time-out is a plain mismatch. With a `parser`, the compare uses the parsed text. It is permitted
in every condition slot and as a child of `all`/`any`/`none`. The condition only reads the screen and sends no
input.

The screen reader reaches the evaluator through the ambient `OcrTextEvaluationScope` (`AsyncLocal`, the same
pattern as `SequenceRunContext`). `SequenceExecutionService.PushOcrScope` pushes it for each run that has an
emulator session (not a dry-run). Its delegate calls `OcrTextConditionReader`, which uses
`ISessionFrameSource.Capture`, `OcrRegionReader.Read` and `OcrTextParsers`, the same code as
`POST /api/ocr/read`. `SequenceRunner.ExecuteAsync` pushes a scope with no reader when none is present, so a
run with no session gives false with the reason `no-session` and still has a run log line. A step-through
reads no screen: the entry says `ocrText is not evaluated`.

A failure to read never fails the step. The leaf is false (before `negate`) with one reason code from a closed
list: `no-session`, `capture-failed`, `ocr-unavailable`, `region-outside-frame`, `region-invalid`,
`ocr-error`, `parse-failed`. A plain mismatch and a `pattern` time-out have no code. Each evaluation adds one
`OcrTextEvaluationRecord`. The runner drains the records after the condition and puts one line for each in
the step message, for example `ocrText: read='0' expected='0' result=true`, with `reason=<code>` for a failure.
`OcrTextConditionRules` holds the field rules (save-time: `CompositeConditionValidator` walks the leaf) and the
match rules. Since feature 165, the save does not compile a `pattern` that has a `{{name}}` placeholder.
`OcrTextConditionRules.TryValidatePattern` checks the resolved pattern at run time, and the parameter check
compiles it with the sequence defaults (see the sequence parameter section). A `pattern` with no placeholder
has the same save check as before. The gamepack check does not change. Only the sequence endpoint checks the `parser` name and stores the canonical name. The web UI does
not know this type: authors write `ocrText` conditions through the API.

### Queue sequence notifications (feature 120)

A queue can tell the operator when one of its entries ends. This is separate from the failure policy
of feature 087, which acts on failed cycles.

- **Level.** `ExecutionQueue.NotificationLevel` is `none` (default), `failure` or `successAndFailure`.
  It is a normal queue field, so every other queue change keeps it. Only the level route, and a create
  or update request that names a level, write it. The queue file stores the field with the other
  queue fields. A file with no field reads as `none`.
- **Hook.** `QueueExecutionService.RecordRunAsync` is the one place where a queue entry run ends with
  a known status. It hands one `QueueNotificationJob` to `INotificationDispatcher.Enqueue`. A nested
  step and a manual run never reach it. The run of the host stop returns before the hook, so a stop
  of the service sends no message. A queue stop while the service runs gives `cancelled`. The time limit
  (watchdog) gives `failure` for the message, and the statistics keep `Cancelled`. A time limit of a
  sequence with `onTimeLimit` = `end` gives `success` for the message and for the statistics (feature 170).
- **Dispatcher and worker.** `QueueNotificationDispatcher` writes to one unbounded channel and returns
  at once. `QueueNotificationWorker` is the one reader and the only owner of the failure streak state
  (`NotificationStreakState`, in memory, keys are queue ID and sequence ID). It reads the level of the
  queue when it handles a job and applies the state table. It starts one send task for each message
  and does not wait. The send task sends to all enabled targets in parallel with one 30 s limit. Above
  256 run jobs that wait, `Enqueue` drops the new job. Above 64 send tasks that run, the worker drops the
  message. Each drop writes one log line. `ResetStreaks(queueId)` writes a control message to the same
  channel. It is never dropped. The level route calls it after a save of `none`. The delete route calls
  it after a delete.
- **Text send (feature 159, issue #335).** A `notify` step with no `url` sends its plain `message` to
  all enabled targets. `DispatchNotifyAsync` calls `INotificationDispatcher.SendText`. The dispatcher
  writes a `TextSend` item to the same channel and returns a task. The worker reads the enabled targets
  and sends one `ChainSend` for each target (order key `notify:<sequenceId>`, no retry by the worker).
  Feature 183: `HandleTextAsync` adds the queue label. The text is `<queue name> : <message>`
  (`NotificationMessageFormatter.FormatNotifyText`). The worker reads the queue with the scope key. A blank
  name, a missing queue, or a failed read gives the queue ID as the label. A step that runs outside a
  queue (scope key `adhoc`) sends the plain message with no label and reads no queue. The webhook
  payload is not changed. The send ignores the queue level, the streaks, and the last-sent record. The
  task result is `Delivered` (at least one target accepted; the log names the count of failed targets),
  `Failed` (no target accepted), or `NoTarget` (no enabled target, or the list cannot be read). On
  `NoTarget` the step uses the old `IFailureNotifier` path with the default URL. The step waits at most
  `SendTimeout` + 5 s (35 s). The step outcome stays `success` also when the delivery fails. A `notify`
  step with `url` sends only to that URL. A step-through run only describes the step and sends nothing.
- **Streaks.** A failure at an allowed level opens a streak. A success after an open streak sends
  `recovered` and closes it, at both levels. Without an open streak, a success sends `success` at
  `successAndFailure` only. `cancelled` sends a message and changes no streak. Streaks are lost when
  the service restarts.
- **Failure dedup (feature 126).** The worker keeps the last message that it started to send to each
  target (`NotificationLastSentState`, in memory). It drops a failure message for a target only when
  that last message is the same (same queue, sequence, status, and text). Any other message that
  reaches the target, such as a success, a `cancelled` message, or an alert, makes the next failure new.
  A message that the level, the exclude option, or the send cap drops does not change the record. A
  failed send still counts as the last message. The records are lost when the service restarts.
- **Excluded sequences (feature 122).** `CommandSequence.ExcludeFromSuccessNotifications` (JSON
  `excludeFromSuccessNotifications`, default false, omitted from the file when false) hides the plain
  `success` message for one sequence, for example a helper that runs often. The worker reads the
  sequence one time for each job, before it applies the state table, so a change applies to the next
  job with no restart. The option hides only `success` that has no open streak. `failure`, `cancelled`
  and `recovered` are still sent. If the sequence read fails, the option is treated as off and the
  worker writes log event 12033. A stored streak is not changed by the option.
- **Targets.** `NotificationTarget` (type, name, enabled, `Settings` map) is stored in
  `data/notifications/targets.json` by `FileNotificationTargetStore`. The store reloads the file when
  the write time or the length changes. A corrupt or empty file keeps the last good list. A write goes
  to a temp file first. `INotificationChannel` is one target type (`Type`, `Fields`, `Validate`,
  `SendAsync`). `TelegramChannel` posts `chat_id` and `text` to the Bot API with no `parse_mode`. It
  makes 2 attempts of 10 s with a 1 s pause, and a 4xx answer is final. The token is never in a reason,
  a log line or a response. The response of a target shows `hasSecret` and `secretHint`. The backup
  archive does not hold the target file.
- **UI.** The page "Alert settings" (area `notifications`, under Settings) has a Telegram setup guide, the target list with add, edit, delete and
  "Save and test", and a table with the level of each queue.

### Device liveness (feature 106, #220)

A wedged emulator can answer `adb` but not apply the inputs, or stop its captures. Before feature 106,
the API reported such a device as healthy. Now the API shows the fault.

**Data.** `DeviceLivenessTracker` (`GameBot.Domain/Sessions`, a singleton, always registered) keeps
one record for each session ID behind one lock: the capture-loop state, the time of the last capture
and of the last frame change, the first input after the last frame change, and the last input with
its outcome (`pending`, `completed`, `timed_out`, `failed`, `cancelled`). The capture loop writes the
capture data. It compares the PNG bytes of each capture with the current frame (`SequenceEqual`), and
the first frame of a loop is a change. `SessionManager` writes the input data for each ADB input, in
both input paths. Stub mode records nothing. `StopSession` and the idle eviction remove the record.

**Rules.** `DeviceLivenessEvaluator` is pure. The first rule that applies gives the state:

1. No device serial: `unknown`.
2. The transport check failed: `not_live`, `transport_not_ready`.
3. The last input timed out, or it is pending for longer than `InputTimeoutMs`, and no frame change
   came after its start: `not_live`, `input_timeout`.
4. A capture loop runs, and no capture completed for longer than `CaptureStallLimitMs`:
   `not_live`, `capture_stalled`.
5. (Feature 238) A capture loop runs, a step failed with `capture_transparent`, and no continuous
   period of normal captures since then was longer than `TransparentClearMs`: `not_live`,
   `capture_transparent`.
6. A capture loop runs, the frame did not change for longer than `StaleLimitMs`, and the first input
   after the last change is older than `StaleLimitMs`: `not_live`, `no_change_after_input`.
7. A capture loop runs and has a capture: `live`.
8. All other cases: `unknown`. The health call then does one direct capture.

The `stale` flag is separate: a capture loop runs, and the frame did not change for longer than
`StaleLimitMs` or no capture completed for longer than `CaptureStallLimitMs`. A static screen is stale
but live.

**Configuration.** Section `Service:DeviceLiveness` (`DeviceLivenessOptions`, all values in ms; a
value below its minimum is set to the minimum): `StaleLimitMs` 300000, `CaptureStallLimitMs` 60000,
`InputTimeoutMs` 10000, `CaptureTimeoutMs` 10000, `TransportCheckTimeoutMs` 5000,
`QueueGracePeriodMs` 120000, `QueueCheckIntervalMs` 30000. Feature 121 adds `AlertAfterMs`,
`RecoveryStaggerMs` and `RebootReadyTimeoutMs` (see below). Feature 197 adds `FrameMaxAgeMs` 5000
(minimum 1000; see "Frame freshness"). Feature 232 adds `TransparentWaitMs` 10000 (range 0 to 60000;
0 turns off the wait; see "Transparent captures" in the frame freshness block). Feature 234 adds
`StaleFrameWaitMs` 10000 (range 0 to 60000; see "Stale-frame wait"). Feature 238 adds
`TransparentClearMs` 60000 (range 0 to 600000; 0 turns the rule `capture_transparent` off).

**Session API.** `GET /api/sessions/{id}/health` adds a `liveness` block. `SessionLivenessService`
runs `adb get-state` with `TransportCheckTimeoutMs`, evaluates the data, and, for rule 7, does one
direct capture with `CaptureTimeoutMs`. The worst time is the sum of the two limits. The screenshot and
snapshot responses add `X-Capture-Age-Ms`, `X-Capture-Unchanged-Ms` and `X-Capture-Stale`
(`CaptureHeaders`; CORS exposes them). A direct capture that does not complete in `CaptureTimeoutMs`
gives `504 capture_timeout`. `POST /api/sessions/{id}/inputs` gives each action the limit
`InputTimeoutMs`: a hung action gives `504 device_timeout`, and the service does not send the actions
after it. When the data-only report after the dispatch is `not_live`, the service gives
`503 device_not_live` and reports each result as not dispatched. Sequence inputs get no new time limit.

**ADB processes.** `AdbClient.ExecAsync` and `GetScreenshotPngAsync` register a kill of the `adb`
process tree on the token before the first read. A cancel or a time-out thus stops the process, also
when the read of the synchronous screenshot pipe is blocked. Each capture of the capture loop has the
limit `CaptureTimeoutMs`, so one hung `screencap` does not stop the loop.

**Capture loop lifecycle (feature 166, #350).** All three paths that make a session start the capture
loop of a session with a device: `POST /api/sessions`, `POST /api/sessions/start`, and the session of a
queue run. Before feature 166, `POST /api/sessions` started no loop. The session screen source then had
no frame, and a `WaitForImage` step timed out on an image that was on screen. A failure to start the
loop writes a warning and does not fail the create. Each removal of a session stops its loop:
`DELETE /api/sessions/{id}` calls `StopCapture` before `StopSession`. `SessionManager` implements
`ISessionRemovalNotifier` and raises `SessionRemoved` one time after each removal from its session
table (a stop or the idle sweep). `SessionCaptureCleanup.Attach`, called in the DI factory of
`BackgroundScreenCaptureService`, stops the loop on this event. A handler failure writes a warning and
does not fail the removal. A second stop of a loop does nothing. The idle sweep is lazy: it runs at the
start of a session manager call, so the loop stops at the first call after the idle timeout. Stub mode
(`GAMEBOT_USE_ADB=false`) has no capture service and starts no loop.

**WaitForImage poll schedule (feature 166).** `CommandExecutor` (step execute, command force-execute,
sequence command step) and `SequenceRunner` (inline sequence step) use one rule,
`WaitForImageSchedule.NextWait`. The first pass runs at once. While more time remains than the poll
interval (`CaptureIntervalMs`), the step waits one interval. When not more than one interval remains,
the last wait ends 50 ms before the deadline, and the step does one last pass. After each wait the
step reads the clock again, and no pass starts at or after the deadline. Thus the step completes in not
more than `timeoutMs` plus one pass. On a timeout, each path writes one debug log line with the pass
count, the frame state of the last pass, and the best score (three decimals, or `none`).
`ImageDetectionHelper.DetectPass` gives these values on the command path. On the sequence path,
`SequenceRunner` pushes an `ImageDetectionPassScope` for the wait, and `ImageMatchEvaluator` writes the
last pass into it. The frame state is `unknown` when no evaluator wrote a pass. With no scope, the
evaluator writes nothing, so triggers and `imageVisible` conditions do not change. The API response
does not change.

**Frame freshness (feature 197, #407, B-043).** After a capture time-out the device is `Suspect`, and the
capture loop starts no capture for up to `CaptureStallLimitMs`. Before feature 197, the steps of a run read
the old frame in memory with no age check, and a `WaitForImage` step could end with `image_detected` on
it. Now:

- **Frame id and stale repeat.** `CachedFrame` has `FrameId` (a new GUID for each new frame),
  `StaleRepeat`, and `StaleRepeatSince`. `SessionCaptureLoop` keeps `_lastCaptureFailed` (true after a
  time-out, an error, or no PNG). A capture with the same bytes as the current frame is a stale repeat
  when the capture before it failed or the current frame is already a stale repeat. The loop then keeps
  the frame, its id, and its capture time, sets the flag, and does not call `RecordCapture`. Thus a stale
  repeat is not a completed capture for `capture_stalled`. Different bytes, or a repeat run of the
  effective limit, give a normal new frame. The same bytes with no failure before them (a still screen)
  give a new frame, as before. The loop disposes an old bitmap only when the new frame has a different
  instance.
- **Rule.** `FrameFreshness` (Domain): a frame is stale when it is a stale repeat or its age is more than
  the effective limit `max(FrameMaxAgeMs, 2 × CaptureIntervalMs)`. `FrameMaxAgeMs` is in
  `Service:DeviceLiveness` (default 5000, minimum 1000).
- **Gate.** `SequenceExecutionService` pushes a `FrameReadScope` for a run that is not a dry-run, has a
  session, and has the capture service. `SessionScopedScreenSource.DecodeCachedFrame` and
  `BackgroundCaptureSessionFrameSource.Capture` call `FrameReadScope.Admit`: in a run, a stale frame is no
  frame, and `LastRead` keeps the frame id, the age, and the stale flag. With no scope (triggers,
  `POST /api/images/detect`), nothing changes. A command `WaitForImage`, `WaitForStill`, and the readiness
  probe of `EnsureGameRunning` thus also get no frame on a stale frame.
- **WaitForImage.** A pass on a stale frame has no frame, so the wait continues, and in absent mode the
  pass is never absent. The step details and the log `detailAttributes` have `captureId`, `frameAgeMs`,
  `bestScore` (of the last pass), `passCount`, `stalePassCount`, and `staleReason` (`stale_frame` when the
  step timed out and the last pass was stale). The timeout debug line has the stale count.
- **Conditions.** Before an `imageVisible` or `ocrText` leaf reads the screen, it waits up to the limit
  for a fresh frame (`FrameReadScope.EnsureFreshAsync`). A frame that stays stale, or that is stale at the
  read, fails the step: `Step '<key>' condition evaluation failed: stale_frame: the frame <id> is <n> ms old
  (limit <n> ms).` (`ConditionEvaluationFailureKind.StaleFrame`). A negated leaf is thus never true on a
  stale frame. Each image check adds the line `imageVisible(<id>) capture=<frameId> ageMs=<n> score=<s>`
  (`capture=none` with no frame data). The `ocrText` line ends with ` capture=<id> ageMs=<n>`, and a stale
  read has the reason `stale-frame`.
- **Not-before rule (feature 223, issue 453).** A frame that is fresh by age can be older than the end of
  the previous step. Thus `FrameReadScope` has `NotBefore`: the run service sets it at the start of the run,
  and `SequenceExecutionResult` sets it (`MarkStepEnded`) each time it adds a step record or a condition
  trace. `FrameReadInfo.CapturedAt` is the capture time of the frame. The wait delegate
  (`SequenceExecutionService.WaitForFreshFrameAsync`) also waits while the frame was captured before
  `NotBefore`, not longer than the limit. A leaf that still reads such a frame fails with `stale_frame: the
  frame <id> is <n> ms old (captured before the end of the previous step).` The rule applies only to the
  `imageVisible` and `ocrText` leaves of conditions, not to `WaitForImage` passes. In a run with a frame
  gate, an `imageVisible` check whose pass got no frame (`the frame none`) also fails with `stale_frame`
  and never reads as "absent".
- **Guard operand results (feature 223).** Each step guard (Action, command, and Loop steps, also in
  step-through) collects one operand result for each reached leaf in `ConditionOperandTraceScope`. The step
  record has `ConditionTrace`, the run service writes the step detail attribute `conditionTrace`, and
  `ExecutionLogService.TryGetConditionTrace` keeps `operandResults` and `operatorSteps` of a stored entry.
  The keys: `operandType`, `targetRef`, `expectedState`, `threshold`, `negate`, `rawResult`, `result`; for
  `imageVisible` also `score`, `captureId`, `frameAgeMs`; for `ocrText` also `region`, `parser`,
  `readText`, `captureId`, `frameAgeMs`, `ocrConfidence`, `failureReason`. The `ocrText` log line ends with
  ` confidence=<c>` when the engine gives one. See `specs/223-fix-stale-condition-frame/contracts/`.
  Feature 224 (issue 453): the condition of an If step and the condition of a conditional Break step also
  collect operand results (`SequenceRunner.ExecuteIfStepAsync` and the Break branch of `ExecuteLoopBodyAsync`
  push their own `ConditionOperandTraceScope`), and the step record has `ConditionTrace` with the branch
  `true`, `false`, or `error`. In the subtree, a command node with a linked child entry shows the
  `ConditionTrace` of the step of the parent sequence (`ExecutionLogService.BuildTreeNode`), so a
  `requireDispatch` failure node shows the operand results of its guard. The step messages do not change.
  See `specs/224-fix-missing-operand-results/`.
- **Screenshot.** For a frame of the capture loop, `X-Capture-Id` is the frame id
  (`CaptureSessionStore.GetOrAdd`), so two calls on the same frame give the same id, and the crop endpoint
  accepts it. `X-Capture-Stale` is also `true` when the frame is older than the effective limit or is a
  stale repeat.
- **Transparent captures (feature 232, issue 462, B-052).** Sometimes an emulator gives a screenshot in
  which each pixel has the alpha value 0. Each image check on it scored 0, so waits timed out and recovery
  steps pressed BACK on a correct screen. Now:
  - **Detector and loop.** `TransparentFrameDetector` (Domain) decides with the pixels (alpha format and each
    alpha byte 0; a normal frame ends the check at the first opaque pixel). `SessionCaptureLoop` checks each
    decoded capture. A transparent capture does not replace the current frame, does not change
    `_lastCaptureFailed`, does not add to the frame count, and is a capture with no change for the liveness
    tracker (`RecordCapture(changed: false)`), so the stall rule does not fire. The loop keeps a
    `TransparentCaptureState` (`TotalCount`, `CountSinceFrame`, `FirstAt`, `LastAt`). A normal capture and an
    idle pause (feature 229) reset the run, and a new loop starts empty.
    `BackgroundScreenCaptureService.GetTransparentState` reads it and is not a frame request. The log events
    5009 (warning, the first transparent capture of a period) and 5010 (information, the first normal capture
    after it, with the count and the duration) mark a period.
  - **Device fault (feature 238, issue 483).** A condition leaf that fails with `capture_transparent` makes
    the frame gate call `IDeviceLivenessTracker.RecordTransparentFault` (log event 1178). The tracker keeps
    the fault time and the longest continuous period of normal captures since then (the capture loop calls
    `RecordTransparentCapture` for each transparent capture). While no such period is longer than
    `TransparentClearMs`, the device is `not_live` with the hard reason `capture_transparent`. The queue gate,
    the liveness watch, the alert, and the device recovery act as for `capture_stalled`. A new capture loop
    (also after a recovery rebind) ends the fault. A `WaitForImage` step records no fault. See
    `specs/238-transparent-capture-device-fault/contracts/transparent-device-fault.md`.
  - **Gate.** `FrameReadScope` gets the transparent state and `TransparentWaitMs`. When no admissible frame
    exists and a transparent capture is the newest capture, `SequenceExecutionService.WaitForFreshFrameAsync`
    waits up to `max(MaxAgeMs, TransparentWaitMs)` for a normal frame (an admissible frame ends the wait at
    once). At the limit, the leaf fails with the `StaleFrame` kind and a message that starts with
    `capture_transparent:` and reports no score. `TransparentWaitMs` 0 fails at once. A `WaitForImage` step
    keeps its own timeout; at the timeout, its `staleReason` is `capture_transparent` when the step saw
    transparent captures and the last pass had no usable frame.
  - **Step records.** `SequenceExecutionResult.Record` takes the count and the wait sum of the step from
    `FrameReadScope.TakeStepTransparency`. The step attributes `captureEvent` (`capture_transparent`),
    `transparentCaptureCount`, and `transparentWaitMs` are in the execution log (omitted when no transparent
    capture occurred).
  - **Endpoints.** `GET /api/emulator/screenshot` never returns a transparent frame. It has the header
    `X-Capture-Transparent` (CORS exposes it): `true` when a transparent capture came after the returned
    frame. With no normal frame in `TransparentWaitMs`, it gives `503 capture_transparent`. The direct path
    and `GET /api/sessions/{id}/snapshot` use `TransparentCaptureRetry`: they capture again at each capture
    interval, each attempt with the limit `CaptureTimeoutMs`, and give `503 capture_transparent` when all
    captures stay transparent. See `specs/232-transparent-capture-retry/contracts/transparent-capture.md`.
- **Stale-frame wait (feature 234, issue 465, B-053).** A screen leaf (`imageVisible`, `ocrText`) used to
  fail with `stale_frame` after `max(FrameMaxAgeMs, 2 x capture interval)` when the loop gave no new frame
  in that time (for example at the start of a step, or after a slow capture). Now:
  - **Option.** `StaleFrameWaitMs` 10000 (range 0 to 60000; 0 keeps the age limit only). The wait limit of
    one check is `max(effective age limit, StaleFrameWaitMs)`. In a transparent period, it is
    `max(that limit, TransparentWaitMs)`, or 0 when `TransparentWaitMs` is 0.
  - **Capture request.** `BackgroundScreenCaptureService.RequestCapture(sessionId)` resets the idle time,
    starts a paused loop, and ends the interval delay of the loop (a `SemaphoreSlim` signal), so the next
    capture starts at once. The loop is one task, so two captures never run at the same time (feature 121).
    The call is false when the session has no loop.
  - **One budget for each check.** `FrameReadScope.BeginCheck()` starts the check (`CheckStartedAt`, wait
    sum 0, limit). `WaitForFreshFrameAsync` counts from `CheckStartedAt`, asks for a new capture one time at
    its first refused poll, and adds the time between refused polls to the wait sum (`FrameWaitMs`). With no
    frame, it waits when the session has a loop; with no loop, it ends at once (as before). After a read that
    is unusable, the leaf waits and reads again while the check has time left and the loop takes a request
    (`ShouldReadAgainAsync`); otherwise it fails with `stale_frame`. A frame that the gate refused is never
    used for a result.
  - **Trace.** When the check waited, the operand result has `frameWaitMs` and `frameWaitLimitMs`, the
    `imageVisible` log line has `waitMs=<w>`, and the `stale_frame` text ends with `; no new frame in <w> ms
    (limit <l> ms). Check the screen capture of the device, or increase Service:DeviceLiveness:StaleFrameWaitMs.`
    See `specs/234-stale-frame-recapture/contracts/stale-frame-wait.md`.
- **Liveness watch.** `QueueLivenessWatch` runs every `QueueCheckIntervalMs` for the whole run, also while
  a step runs.

**WaitForImage until absent (feature 175).** The sequence `WaitForImage` step takes the optional `until`
(`present`, the default, or `absent`) and `absentCaptures` (a whole number of 1 or more, default 2).
A step without them runs as before. In absent mode, `SequenceRunner` uses a second loop with the same
poll schedule and deadline (`WaitForImageSchedule.NextWait`). Each pass runs the image evaluator in
`Present` mode and reads `ImageDetectionPassScope.Current.LastPass`: an image that is not found on a pass
with a frame is an absent capture. A pass with no frame, and a pass that wrote nothing, is a failed
capture and is not proof of absence. `AbsentCaptureCounter` holds the count rule. Only an absent capture
adds one. A capture that sees the image, and a failed capture, set the count to zero. The step ends with
`image_absent` when `absentCaptures` consecutive captures lack the image, with `timeout_elapsed` at
`timeoutMs`, and with `image_unavailable` when no evaluator or no image is available (the step then waits
to the deadline). `image_absent` records `success` in `stepOutcomes` and maps to the log status
`success`. A stop signal cancels the wait and records no outcome. The save check rejects a bad `until` or
`absentCaptures` with a 400, and skips a `{{name}}` reference. Absent is also true when the screen
changed to something else, so a sequence needs its own arrival check after the wait. The editor has the
fields "Wait until" and "Absent captures" (desktop-only, as the rest of the `WaitForImage` form).

**Installed WaitForImage (feature 177, B-039).** `WaitForImageConfigMapper` (Domain, `Commands`) is the one
reader of the WaitForImage payload (`timeoutMs`, `until`, `absentCaptures`, `detectionTarget` with its
`region`). `SequencesEndpoints` (save) and `GamepackWaitForImageMapping` (install) both call it. A pack
read keeps only the action payload, and the runner reads only `SequenceStep.WaitForImage`. So
`GamepackValidator` calls `GamepackWaitForImageMapping.Apply` for each pack sequence after the command id
rewrite and before the take-over hash. The walk covers `Body` and `ElseBody` at every depth. An install
adds no new check, and the image-reference checks run on the steps as read. An update writes the
corrected steps. A sequence installed before the fix stays wrong until the operator updates the pack.

**WaitForImage placeholders (feature 186, issue 386).** `SequenceRunner.ExecuteSingleStepAsync` resolves
`SequenceStep.WaitForImage` with `CommandStepResolver.TryResolveWaitForImage`, with the scope of the step. It
uses the same rules as a WaitForImage command step. A single-value placeholder gives one image. A whole
placeholder of a multi-value parameter gives `referenceImageIds`. The step resolves before the dry-run check. An
unknown name fails the step with `ParameterResolutionError.ToMessage` and stops the sequence. The step does not
wait and does not give `image_unavailable`. `referenceImageId` in the log is the first resolved id. The
`detailAttributes` of a WaitForImage step in the execution log has the optional field `matchedImageId`
(`WaitForImageDetailAttributes`, `ExecutionLogWaitForImageDetailAttributesDto`), omitted when null.

**Queue gate.** `QueueExecutionService` evaluates the data-only report one time for each firing
group (the main firing, its before-each-run pass and its every-step pass; a standalone every-step pass
is a group too). It holds the group only for `not_live` with a hard reason (`capture_stalled`,
`capture_transparent`, `input_timeout`, `transport_not_ready`). `no_change_after_input` does not hold, because the inputs of
the firing can clear it. A held firing does not run and does not fail. It stays due:

- A time-of-day or relative timer is not marked fired. A daily retry keeps its attempt number.
- A self-reschedule Timer firing goes back with its original `FireAt` (`RearmTimerFiring`).
- A live schedule goes back with `TryAdd`, so a newer schedule from the API wins.
- Next-cycle-start and once-per-run self-reschedule entries go back into their registers. Their order
  can change.
- A held at-queue-start entry and the at-start entries after it move to the next-cycle-start register
  (`at-queue-start:<index>`), so the run enters the loop and does not end.
- A held once-per-run pass continues later with the first entry that did not run.

After the first hold of a loop iteration, the other due firings of the iteration are held with the
same report (hold-only mode). A held iteration completes no cycle, does no idle pause and does not end
a non-cycling run. It waits `QueueCheckIntervalMs`. Only the first held firing of each sequence in a
fault episode writes one failed sequence entry (`device_not_live: <reason>`, depth 1 under the current
root segment) and one `failure` run in the statistics. Known limit: a time-of-day firing held past
midnight is lost for that day.

**Queue watch.** `QueueLivenessWatch` runs with each queue run (started after the session binds,
stopped before the session stops). Every `QueueCheckIntervalMs` it evaluates the device and updates
`QueueLivenessEpisode`. When the device stays `not_live` (each reason) for longer than
`QueueGracePeriodMs`, it writes one failed `queue` entry, seals one failed cycle
(`QueueCycleLedger.RecordFaultCycle`) and calls the failure policy evaluator, one time for each
episode. `QueueRunHandle.TryMarkPolicyTripped` makes the policy act one time also when the watch and
the run loop call it at the same time. The liveness code never stops the run; a failure policy that
the operator configured can. Since feature 121, the device is repaired only when the queue has
`deviceRecovery` (see below). `QueueDeviceWatchdogService` does not change.

**Closed emulator (feature 240).** While GameBot keeps the emulator of a queue closed for a long idle time, the closed
emulator is not a fault. The liveness watch does no evaluation, no bind, no alert, and no recovery. The read of
`health.deviceLiveness` does not evaluate. The device watchdog skips the queue.
Detection limit: during an idle pause the queue sends no input, so a wedged device whose captures
still complete is found only when the captures stop or after the next firing.

**Alert, recovery and capture gate (feature 121, #261).** The detection rules above do not change.
Three parts are added:

- **Alert.** `QueueLivenessWatch.CheckOnceAsync` sends one "device not live" message when the episode is
  older than `AlertAfterMs` (default 300000). It sends one "device live again" message when the device
  is live after an alert. `QueueLivenessEpisode` keeps the claims (`TryClaimAlert`, `TryClaimLiveAgain`,
  `TryClaimRecoveryFailed`), so each message is sent one time for each episode. The message goes through
  `INotificationDispatcher.SendAlert` to every enabled notification target. It does not need a failure
  policy and it ignores `notificationLevel`. The worker never drops it. The result sets
  `health.lastNotificationAt`, `lastNotificationSucceeded` and `lastNotificationError`.
- **Recovery.** `ExecutionQueue.DeviceRecovery` (`action` `none` or `reboot-instance`, `afterMs`,
  `maxAttempts`, `cooldownMs`; `QueueDeviceRecoveryValidator`) is optional and persisted. When the
  action is `reboot-instance`, the watch starts `QueueDeviceRecoveryRunner` in the background after
  `afterMs`. One attempt has four steps: `IDeviceRecoveryCoordinator.RebootInstanceAsync`, a wait for the
  device (`IEmulatorDeviceProbe`), `QueueExecutionService.RebindSessionAsync` (new session, the run loop
  follows `handle.SessionId`), and a wait for the state `live`. `DeviceRecoveryCoordinator` is the one
  recovery slot of the service. It starts one reboot at a time, at least `RecoveryStaggerMs` apart (default
  180000), and queues of one instance share one reboot. After `maxAttempts` failures, the runner sends
  one "recovery failed" alert and the queue stays Running. `IEmulatorControl.RebootAsync` returns
  `true` only for exit code 0 of `ldconsole.exe reboot`. `health.deviceLiveness` has three more read-only
  members: `alertSent`, `recoveryAttempts` and `recoveryState` (`idle`, `running`, `exhausted`).
- **No bound session (feature 201, B-047, #416).** A reboot can remove the session of the queue while ADB
  does not list the device. `RebindSessionAsync` then sets `handle.SessionId` to null before the bind, so a
  failed bind leaves "no session". `QueueExecutionService.TryBindLostSession` is the one place that binds a
  session again for a lost session. It holds `QueueRunHandle.SessionBindLock` (one session for each queue)
  and does not bind while a recovery attempt runs. A queue with `reboot-instance`
  (`QueueRunHandle.DeviceRecoveryReboots`) that has no bound session holds its firings with the reason
  `transport_not_ready` (`NoSessionReport`), tries a bind before each firing and at each watch check, and
  stays Running. The watch continues the alerts, the next attempts, the "recovery failed" alert and the
  fault cycle, and `health.deviceLiveness` shows the episode. A queue with `none` keeps the current end of
  the run: "emulator connection lost mid-run".
- **Capture gate.** `DeviceCaptureGate` (`GameBot.Emulator`) allows at most one unfinished capture for each
  device serial. A capture that times out puts the device in state `Suspect`: the `screencap` process of
  the device can still run, and the old code started a new one after each time-out (960 processes in the
  incident). While the device is `Suspect`, the capture loop waits. Every `CaptureStallLimitMs` it asks
  `adb shell pidof screencap` (`AdbClient.HasRunningScreencapAsync`). No process clears the state. A new
  capture loop for the serial (a session rebind) also clears it. `AdbSessionDirectCapture` returns false at
  once for a `Suspect` device, so a health call adds no process.

Service settings `AlertAfterMs` (300000, minimum 1000), `RecoveryStaggerMs` (180000, minimum 0) and
`RebootReadyTimeoutMs` (180000, minimum 1000) are in the same section `Service:DeviceLiveness`.

### Dry-run / validate-only sequence mode (feature 082)

`dryRun: true` on the per-step `POST /api/sequences` create request and on
`POST /api/sequences/{id}/execute` lets a sequence author check structural
validity or exercise runtime branching without ever touching a real emulator.

- **Create**: runs the same enrichment (`commandId` → `commandName`) and
  full structural/reference validation a real create runs, but never calls
  `ISequenceRepository.CreateAsync`. Success returns `200 OK` with
  `{ valid: true, dryRun: true, errors: [] }` (mirroring the sibling
  `POST /api/sequences/{id}/validate` response shape); failure returns the
  identical `400` error a non-dry-run create would give for the same body.
  Since feature 113 (issue #242), the service reads `dryRun` from the raw body
  for each body shape (per-step, old string-id list and `blocks`), so a create
  dry run never stores a sequence.
- **Body shape and malformed steps** (feature 113, issue #242): when one or
  more items of `steps` is an object, `POST`, `PUT` and `PATCH` read the body
  as the per-step shape (for a body with `blocks`, only when a step object has
  `stepType` or `primitiveAction`). The reader rejects a top-level Action step
  without a `primitiveAction` object with `400`, and each shape error starts
  with `steps[<index>] (stepId '<id>')`. A step with only `commandReference`
  is not a command step: `commandReference` is only a name label, and the
  command id comes from `primitiveAction.payload.commandId`. The old
  string-id shape applies only when each item of `steps` is a string. It
  rejects an item that is not a string and a `parameters` value that is not
  `null`, so the service never stores fewer steps or parameters than the
  request declares. Before, a first step without `stepType` and
  `primitiveAction` selected the old shape, and the service stored the
  sequence with zero steps and no parameters.
- **Update / patch** (feature 091): `dryRun: true` on `PUT` or `PATCH
  /api/sequences/{id}` runs every check a real update runs and returns before
  the version bump and `ISequenceRepository.UpdateAsync`, so the stored
  sequence is untouched. Same envelope on success; the same `400`/`404`/`409`
  a real update would give on failure. Read from the raw request root, so it
  applies to every body shape, legacy ones included. (It used to be silently
  ignored, applying the update for real — issue #177.)
- **Command references must exist** (feature 091): create, update and patch —
  with or without `dryRun` — reject a `command` step at any depth whose payload
  `commandId` names no existing command, with one `400` error per missing id:
  `Command reference '<id>' does not exist (used by: <stepIds>).` On update and
  patch, an id the stored sequence already references is tolerated even if its
  command has since been deleted, so such a sequence (shown as
  `isResolved: false`) can still be re-saved. Backup restore writes through the
  repository and is not affected.
- **Execute**: walks the sequence's real step tree — `Loop`/`If`/`Break`
  control-flow (iteration counting, `exitReason`, branch selection) executes
  exactly as a real run — but every step that would dispatch input to the
  emulator, start/use a session, or read live capture state (primitive tap/
  swipe/key, connect-to-game, ensure-game-running, ensure-emulator-running,
  go-to-home-screen, wait-for-image, reschedule-self, notify, and a command-referencing
  step's inner dispatch) is skipped and reported with a new
  `actionOutcome: "skipped_dry_run"` (`SequenceRunner.DryRunOutcomes`),
  `Status: "Succeeded"` — never tripping a `requireDispatch: true` step's
  miss-check. No session is ever required. An `imageVisible`- or text-sourced
  condition (per-step gate, `If` condition, `Loop` `breakOn`) resolves to
  `false` without reading live capture state, wherever the injected
  `conditionEvaluator` is invoked; this applies even when the referenced image
  no longer exists — unlike a stale `commandId` below, that case is not
  specially detected under `dryRun`.
- **`commandId` existence is still checked**: a command-referencing step's
  `commandId` is looked up against the command repository even under
  `dryRun` — a resolvable one is skipped like any other step, but one that
  does not resolve still fails the step and the run with the same
  "references a missing command" error a real execution reports. This check
  never reaches `CommandExecutor`/the real dispatch machinery either way.
- **Queue execution is unaffected**: `dryRun` is a parameter on
  `ISequenceExecutionService.ExecuteAsync`/`SequenceRunner.ExecuteAsync`
  defaulting to `false`; `QueueExecutionService` never passes it, so every
  scheduled queue run is byte-for-byte unchanged.
- See `specs/082-dry-run-sequences/contracts/dry-run-sequences.md` for the
  full request/response contract and invariants.

### Step-through of a saved sequence (feature 127)

An author runs a saved sequence one step at a time on a game session and watches the emulator. The
author selects any step as the next step. The view shows the history of the step runs. A step-through
changes no queue schedule and no daily record.

- **Stepper** (`GameBot.Domain/Services/StepThrough`): `SequenceStepper` keeps a cursor over the step
  tree and runs one step that is not a container for each call. `StepPath` gives each step a path
  (`2`, `1/body/0`, `3/else/1`), and flattens the tree into rows for the view. `StepperState` holds the
  cursor, the frame stack (open loops and open if branches), the author values, the step outcomes, and
  the history (at most 1,000 entries). The stepper runs a leaf step with
  `SequenceRunner.ExecuteLeafAsync`. A real run uses the same code for the guard, the delay, the
  gate, the wait-for-image, and the action and command dispatch. The helpers for conditions, loop
  checks, and break checks are shared and `internal`. A parity test runs 18 fixtures through the real
  runner and through the stepper. It compares the order of the commands and the order of the condition
  checks.
- **When it evaluates**: the stepper evaluates a loop or an if step when the author runs the next step,
  not before. The cursor can therefore be on a header row. A manual selection into a loop body or an if
  branch opens the frames for all parents at iteration 1. After a step, the cursor goes to the next step
  by the normal order. A failed step does not stop the step-through. A break with no loop does not stop
  it. The history entry of a step that a real run would end the sequence at has the note
  `sequence would end here`.
- **Differences from a real run**: a `lastRun` condition is always false, and the entry says
  `lastRun is not evaluated`. The sequence time limit does not apply. Each step keeps its own timeout.
  The time between steps is not limited. The inter-step delay of the sequence is not applied.
- **No outside effects**: `reschedule-self` and `notify` do not run. The history entry shows the intended
  effect (`would reschedule at 14:30`) and the outcome `previewed`. `ExecutionOptions.PreviewEffects` is an
  optional argument of `ICommandExecutor.ForceExecuteDetailedAsync`. Today no command step type has an
  outside effect, so `PreviewEffectRules` lists each `CommandStepType` as `runs`. A unit test fails for a
  new command step type that is not listed. A contract test fails for a sequence action type that is not
  listed as `runs` or `previews`.
- **Service** (`GameBot.Service/Services/StepThrough`): `StepThroughService` owns the sessions in memory.
  A session has one game session, one version hash (SHA-256 of the stored sequence JSON), a lock, and a
  lease of 90 seconds. Each call renews the lease. A step runs in a background task on a copy of the
  state, and the service adopts the copy when the step ends. The call that starts a step returns `202`.
  `StepThroughLeaseSweeper` checks the leases every 10 seconds. An expired lease cancels the running
  step, resumes a queue that the step-through paused, and removes the session. The wiring is the set of
  command, action, gate, and condition callbacks. It comes from
  `SequenceExecutionService.CreateStepWiring`. A step therefore reaches the device in the same way as
  a step of a real run.
- **Queue safety**: `StepThroughSessionGuard` finds the queue that owns the device with
  `IDeviceClaimRegistry` and `IQueueRunRegistry`. `run-next` answers `409 queue_running` while that queue
  runs and is not paused. The author can pause the queue (`POST .../pause-queue`). The guard uses the
  policy pause of the queue run with the reason `step-through`. It does not pause a queue while a firing
  runs (`409 queue_run_active`). It resumes only a pause with its own reason, so a queue that was paused
  before stays paused. A restart keeps the pause. The end of the step-through resumes the queue, after
  the cancelled step stops.
- **Saved sequences only**: the Sequences page enables **Step through** only for a saved sequence with no
  unsaved edits, and shows the reason otherwise. The service compares the version hash on `run-next` and
  `select` and answers `409 sequence_changed`. A restart takes the new stored version. A flow-graph
  sequence and a sequence with blocks give `400 unsupported_sequence_kind`.
- **Execution log**: each step run writes one sequence entry with the new field `origin: "step-through"`,
  and the commands of the step are its children. `GET /api/execution-logs` accepts `?origin=`. The Web UI
  shows a badge and an origin filter.

### Auto-update (feature 131)

The user clicks **Check for Update** in the **Update** area of the Web UI and confirms. The bot installs the
new version and starts again. Windows shows no SmartScreen and no UAC prompt in this path.

- **Release source**: the `release-installer` workflow publishes a GitHub Release `v<major>.<minor>.<patch>.<build>`
  only when the owner starts it by hand on `master` with `publish_release: true`. A push to `master` does not start the workflow, so it creates no
  release. The release has `GameBot.msi`, `GameBotInstaller.exe`, and `update-manifest.json` (version, size,
  SHA-256; made by `scripts/new-update-manifest.ps1`).
- **Check**: `UpdateCheckService` reads `GET /repos/{Update:Repository}/releases/latest` through
  `GitHubReleaseClient` (no token; settings `Update:Repository` and `Update:ApiBaseUrl`). The installed version
  is the `InformationalVersion` of the service assembly without a `+` suffix. `UpdateVersionSelector` offers
  an update only when the release version is greater (no downgrade). A failed check is a result
  (`checkFailed` with a code and a hint), not an HTTP error.
- **Install**: `UpdateCoordinator` is a singleton with one gate. It runs these steps in order:
  1. `UpdateDownloader` downloads the MSI with HttpClient, so the file has no Mark of the Web. It accepts https
     on `github.com` and `*.githubusercontent.com` only. It checks each redirect step.
  2. The downloader checks the SHA-256 of the file.
  3. The coordinator writes `update-result.json` with the state `installing`.
  4. It starts a copy of `GameBot.Updater` in `<data root>\updates\updater`.
  5. It asks the host to stop, then it stops all queues at once. The host stops first, so queues with
     `resumeOnServiceStart` start again after the restart (feature 098).
- **Updater**: the program waits for the bot to exit. It runs `msiexec /i ... /qn /norestart` (per-user MSI with
  `MajorUpgrade`). It starts the new bot and writes the final state. A failed install rolls back through
  Windows Installer, and the old bot starts again.
- **Result**: `UpdateResultReportingService` reads `update-result.json` at start. `lastResult` in
  `GET /api/update/status` shows it.
- **Guard**: an install needs one thing. The bot must run from the installed folder
  (`InstallLocationGuard` reads the `HKCU\...\Run` value `GameBot`). The status route returns `canInstallHere`
  and `installBlockedReason` (`notInstalled` or null). The service does not check where the request comes from:
  any PC that reaches the service can start an update, as for every other route.
- **Limit**: the manifest and the MSI come from the same release. The checksum finds damaged downloads. It gives no
  protection if an attacker controls the release. Only code signing fixes that, and the build is not signed.

### Saved listen host and port (features 132 and 162)

The installer saves the listen host and port, so an update and a reinstall keep them (issue #65).
Feature 162 made the file the only saved location, shows the choice on every interactive run, and makes the
Start-Menu shortcut follow the host and port in use.

- **File**: `<data root>\config\network.json` with the fields `bindHost` and `port` (both text). Only the
  installer writes it. The installer and the service read it. The MSI does not track the file, so an uninstall keeps it.
- **Older registry values**: `HKCU\Software\GameBot\Network` `BindHost` and `Port` (written by versions before
  feature 162) are read once by the installer. The commit action deletes them after the file is written. The rollback
  action keeps them. The service does not read the registry. The MSI still writes `Protocol` there.
- **Data directory**: `DATAROOTFOLDER` is `<install folder>\data` (a child of `APPLICATIONFOLDER`). A given
  `APPLICATIONFOLDER` stays (`SetApplicationFolder` runs only when it is empty), so an update finds the
  data directory of the existing install.
- **Names in the service**: `GAMEBOT_BIND_HOST` and `GAMEBOT_PORT` are the main names. `Service:Network:BindHost` and
  `Service:Network:Port` (and `Service__Network__*`) are aliases.
- **Address priority in the service** (`GameBotServiceSetup.ResolveListenAddress`, each value on its own):
  configuration alias, environment variable, `network.json`, default (`127.0.0.1`, `8080`). The result has
  `HostSource` and `PortSource` (`Configuration`, `Environment`, `NetworkFile`, `Default`). `PersistedNetworkSettings`
  reads and checks the file. A value that is not valid is ignored and `NetworkSettingsProblemLogger` writes a warning.
- **Configuration snapshot**: `ConfigSnapshotService` shows one row for each value (`GAMEBOT_BIND_HOST`,
  `GAMEBOT_PORT`) with the active value and its source. The rows are read-only. An update of them gives 400
  `invalid_request` with a message about the installer. The service drops stale copies of these keys from `config.json`.
- **Bind failure**: if the address is in use, `Program` writes an error with the host, the port, and their sources
  (`NetworkBindFailure`) and ends with exit code 98.
- **Resolver in the installer**: `ResolveNetworkBinding` (in `PortResolver.jscript`) sets `BIND_HOST`, `PORT`, and
  `SHORTCUT_URL`. The priority for each value is: explicit option, `network.json`, older registry value, first-install
  default (first free of `8080,8088,8888,80`). `BIND_HOST` and `PORT` are empty by default, so empty means "not given".
  A value that equals the value that an earlier run pre-filled is not explicit.
- **Port check**: `netstat -ano -p tcp` (listening lines, local address) and WMI `Win32_Process` for the owner. The
  installed `GameBot.Service.exe` does not count as "in use".
- **Install sequence**: `ResolveNetworkBinding` runs after `CostFinalize` in the UI sequence, on the **Next** click of
  the folder page, and once in the execute sequence (the data path is valid only after `CostFinalize`). The
  immediate rows `Set*PersistedNetworkFileData` run after it. `CreateShortcuts` runs later, so the shortcut uses the
  final `SHORTCUT_URL`. `ValidateNetworkBinding` runs on the **Next** click of the network page.
  The deferred actions `WritePersistedNetworkFile`, `RollbackPersistedNetworkFile`, and `CommitPersistedNetworkFile`
  write the file with an undo marker (`.bak` or `.none`), so a failed or cancelled install leaves the file as it was.
- **Dialogs**: every interactive run shows the folder page and then the network page, also an upgrade.
- **Shortcut**: `url.dll,FileProtocolHandler [SHORTCUT_URL]` with `PROTOCOL://host:port/`. The host is `localhost`
  for `127.0.0.1` and the computer name for all other values.
- **Silent run with the port in use**: the installer keeps the port, writes `WARNING: port <n> is in use. The saved
  port is kept.` to its log, and ends with success.
- **Update from the Web UI or the API**: `UpdaterLauncher` passes no `--port` and no `--bind-host`, and
  `MsiexecArguments` adds no `PORT` and no `BIND_HOST`. A runtime override is therefore not saved. The updater
  parser accepts and ignores the older options.
- **Test copy of the MSI**: `scripts/installer/new-test-variant.ps1` makes an isolated copy (own upgrade code,
  component GUIDs, registry root, folders) for install tests. The property `NETWORK_REGISTRY_ROOT` holds the
  registry key of the older values.

### Phone layout (feature 139)

The web UI has two layout modes. One React code base serves both. The service API does not change.

- **Layout mode**: `useLayoutMode()` reads the media query `PHONE_MEDIA_QUERY` = `(max-width: 768px), (max-height: 500px)`.
  A match gives `phone`. Other screens give `desktop`. The mode changes with the window size, without a reload.
  `App.tsx` keeps one `<main>` element in both modes, so the area content does not remount on a change.
- **Phone shell**: `PhoneHeader` (area title and a back arrow for the pages that More lists) and `PhoneTabBar` (bottom bar:
  Queues, Monitor, Alerts, More). The `more` area shows `MorePage`: rows for Configuration, Gamepacks, and Update, and
  dimmed rows for the desktop-only areas (feature 205). In phone mode with no `area` URL
  parameter, the app opens Queues. Desktop opens Authoring > Sequences.
- **Desktop shell**: `AppBar` (5 top tabs and the connection state) and the shared `SubTabs` row for Authoring and
  Settings. The group functions in `types/navigation.ts` (`mainTabOf`, `phoneTabOf`, `hasMoreBack`, `desktopArea`) map an
  area to its tab (feature 205).
- **Phone support levels**: each `NavigationArea` has the field `phone`: `full`, `reduced`, `desktop-only`, or `hidden`.
  Queues and Execution Logs are `reduced`. Authoring is `desktop-only`. Execution is `hidden` (feature 140): no phone list
  shows it, and a phone link to it shows Queues. Other areas are `full`. In phone mode a
  `desktop-only` area renders `DesktopOnlyNotice` and never mounts its content. The rules and the review checklist
  are in [mobile-ui-principles.md](mobile-ui-principles.md).
- **Phone Queues**: `PhoneQueuesView` replaces `QueuesPage` in phone mode. It shows cards with Start or Stop. The detail
  shows one switch for each entry of the linked template. A switch saves the template with `overwrite: true`
  (`lib/queueEntryToggle.ts`). The change applies when the queue starts again. Create, edit, schedule, reorder,
  duplicate, and delete are not available on a phone.
- **Phone queue activity (feature 140)**: the detail also shows a "Now" block (state, running sequence, last result) and a
  schedule list. `components/queues/queueActivity.ts` builds the rows from the queue template and
  `GET /api/queues/{id}/monitor` (enabled rows by next run time, then enabled rows with no time, then disabled rows).
  Each card shows a one-line summary. `hooks/usePolling.ts` refreshes the data every 5 s while the page is visible
  and the connection is up. A failed refresh keeps the last data with an "Old data" mark.
- **Phone history (feature 140)**: in phone mode `App.tsx` uses the History API. `lib/phoneHistory.ts` adds one entry for
  each new screen (`pushState`) and stores `idx` in `history.state`. A `popstate` listener restores the screen. The
  address holds `area` and `queue`. The open queue id lives in `App.tsx` and `PhoneQueuesView` gets it as a prop.
  The desktop layout keeps `replaceState` only.
- **Entry settings panel and phone entry page (feature 185)**: the web UI only. No service, API, or stored data changes.
  - *Big screen*: `SchedulingSequenceCard` shows a slim main row (drag handle, enable switch, name with badges, the text of
    `scheduleSummary`, Run next, the **Entry settings** button, Remove). `EntrySettingsPanel` holds the Schedule part (type,
    timer mode, time or offset) and the Parameters part (`ParameterBindingForm`). `QueueSchedulingAreas` holds the set of open
    entry IDs. A card moves to another `SchedulingArea` when its type changes, and React creates it again, so the open state
    must live above the cards. A sequence with no declared parameter and no value shows the button **Add a value**.
  - *Phone*: a schedule row with an entry ID opens `PhoneEntryPage` (phone support: full for the values, desktop-only for the
    schedule editor). The page reads the sequence once (`getSequence`) and saves with `saveQueueTemplate`
    (`lib/queueEntryParameters.ts`, the same call path as the enable switch). `lib/phoneHistory.ts` has the optional `entryId`
    and the address `?area=queues&queue=<id>&entry=<entryId>`. `App.tsx` holds `selectedEntryId`.
  - *Unsaved values*: the page registers with `lib/leaveGuard.ts` (feature 239). The `popstate` handler goes forward one
    step again when the guard blocks. The page then asks "Keep editing" or "Drop changes".
  - `components/queues/scheduleSummary.ts` gives the schedule text to the card and to the phone rows. For a Timer entry the
    timer mode decides which field it reads.
- **Connection**: `useConnectionState()` uses `navigator.onLine` and a `GET /health` call every 10 s while the page
  is visible. When the state is `lost`, `ConnectionBanner` shows "Connection lost" and the control buttons turn off.
  The UI never sends an action again. It loads the data again when the state returns to `online`. A 401 answer
  (`lib/unauthorized.ts`) shows "Access token needed. Open Configuration."
- **Install**: `public/manifest.webmanifest` (standalone display, icons) and the Apple meta tags in `index.html`.
  There is no service worker, because the service uses plain HTTP. The service returns the manifest with the content
  type `application/manifest+json`. See [phone-access.md](phone-access.md) for the network setup.
- **Phone CSS**: all phone rules sit inside the phone media query (`components/phone/phone.css`,
  `pages/Execution.phone.css`). Hover rules sit inside `@media (hover: hover)`. Tests check both rules.
### Emulator monitoring (feature 141)

The Monitoring area (desktop navigation order 1, after Queues, phone level `full`) shows all sessions, a live picture of the
selected session, and a restart of the whole emulator. The web UI shows a list page and a detail page (feature 204).

- **Session list**: `GET /api/sessions/monitoring` (`Endpoints/SessionMonitoringEndpoints.cs`) lists all sessions from
  `ISessionManager.ListSessions()` with no status filter. Each item has `state` (`restarting`, then `no_answer` from
  `ISessionLivenessService.Evaluate`, then `stopping`, else `live`), the owner queue, and `restartAvailable`. The call
  does not probe the device. The route is a literal segment, so it wins over `GET /api/sessions/{id}`. Contract tests
  prove this.
- **Screenshot**: the UI reuses `GET /api/sessions/{id}/snapshot`. The hook `useSequentialPolling` sends one request at a
  time, 2 s after the start of the last request, only for the selected session. It pauses when the page is hidden.
  Each failed snapshot request writes one log entry (`MonitoringLog`, event 7505) with the session id and the result.
  A successful request writes none.
- **Emulator restart**: `POST /api/sessions/{id}/restart` answers 202 at once (404 unknown session, 409
  `restart_in_progress`, 422 `restart_unavailable`). `GET /api/sessions/{id}/restart` returns the last record (404
  `not_found` or `no_restart`). `SessionRestartService` runs in the background and does not use the request token. Steps:
  `ldconsole reboot` through `IEmulatorControl`, wait until `IEmulatorDeviceProbe` reports the device (every
  `RestartPollIntervalMs`), `ISessionReconnector` stops and starts the capture loop of the session (same session id),
  one direct capture. The run ends in at most `RestartTimeoutMs`. The record is in memory, and one restart can run for
  each session. The service does not stop the queue that owns the session; the queue recovers by its normal rules.
- **Instance index**: `LdInstanceMapper` (`GameBot.Emulator/Adb`) maps a serial such as `emulator-5558` to the LDPlayer
  index (`(port - 5554) / 2`, here 2). Other serials give 422 `restart_unavailable` and the emulator is not changed.
  The index comes only from the serial of the requested session, and `isrunning` must report `running`.
- **Options** (section `Service:Monitoring`, default values apply when the section is missing): `RestartTimeoutMs`
  (120000) and `RestartPollIntervalMs` (3000, the wait between device checks; the screenshot interval is fixed at 2 s).
- **OpenAPI**: `SessionMonitoringSchemaFilter` describes the DTOs and the enum values.

### Clearer Monitor and Queues pages (feature 239)

- **Due items**: the run loop records each firing that it takes (a due-time marker on the run handle). `QueueUpcomingBuilder`
  keeps each due item that did not start in "Up next", in the order in which the run loop takes it. An item stays in the list
  until the run loop starts it. The list also holds the daily retries.
- **Monitor fields**: `GET /api/queues/{id}/monitor` has `hasDueWork` (false when the queue only waits for a later time) and
  `sessionId` (the session of the run). Each queue response has `failurePolicyPaused` while the queue runs. The three fields
  are additive.
- **Queue status in the web UI**: the chip "Idle" shows for a running queue that has no due work and no running sequence.
  A failure-policy pause shows the activity "Paused after failures" and the action **Resume**. A queue with a failed device
  check shows the mark "Not live" in the Activity column.
- **Monitor page**: the list has the columns Name (with the queue name below it), State, and Activity. The mark "Queue check
  failed" replaces the Device column. The detail page shows the row "Queue" only when the title does not contain the queue
  name, and the row "Queue check" only when the device check failed.
- **Device link**: the Device value of a running queue is a link to `?area=monitoring&session=<id>&fromQueue=<queueId>`.
  The back arrow of the monitor opens that queue.
- **Navigation**: each tab, sub-tab, and Settings entry opens its main view (`navigateTo` in `App.tsx`). Before a move, the
  page asks the leave guard (`lib/leaveGuard.ts`), so edits that are not saved are not lost. The order of the Authoring
  sub-tabs is Sequences, Commands, Games, Images, Backup & Restore.

### Quiz answer service (feature 142)

A sequence can answer a quiz from a stored answer and can learn a new answer. Two service-level step types do this.
Neither step taps. The author reads the outcome with a `commandOutcome` condition and taps the answer.

- **`quiz-lookup`**: parameters `game`, `category`, `store` (all required, not blank), `question` (region),
  `answers` (two or more regions), and `similarity` (0 to 1, default 0.85). The step reads one frame
  (`ISessionFrameSource`) and reads the regions with `OcrRegionReader` and `ITextOcr`, the same code as `ocrOffset` and
  `POST /api/ocr/read`. `IQuizScreenReader` wraps this (`NullQuizScreenReader` on a host with no capture). The step
  normalizes the text (`QuizTextNormalizer`: form KC, lower case, runs of other characters become one space) and
  looks up the best record (`QuizSimilarity`: `1 - levenshtein / max length`). A known question gives the position of
  the stored answer text (found by the same similarity). An unknown question, or a stored answer that no current answer
  matches, gives a random position (`IQuizRandom`). Outcomes: `pick_N` (N from 1), `unreadable` (a region has no text,
  or the OCR engine failed; no pick), `service_unavailable` (the store cannot be used).
- **`quiz-learn`**: parameters `lookupStepId` (an earlier `quiz-lookup` step) and one of `correctPosition` or
  `correctRegion`. The correct text must reach the similarity limit of the lookup for exactly one answer. Outcomes:
  `stored`, `skipped_no_match` (also when the lookup kept no result), `skipped_ambiguous`, `service_unavailable`. The
  same key with a new answer replaces the answer and logs "replaced". A guess is never stored.
- **Lookup result**: `QuizLookupResultKeeper` keeps the result of each lookup step for the run (key: the execution id).
  It is in memory only. The slot is removed when the run ends. The runner sets the step id for the handler with
  `QuizStepScope`.
- **Outcomes in conditions**: the runner records the outcome of a quiz step as the step state, so a `commandOutcome`
  condition can name `pick_2`, `unreadable`, and so on. `StepOutcomeStates.IsExpectedStateAllowed` accepts these names
  (the fixed list `StepOutcomeStates.All` does not change). `success` matches `pick_N` and `stored`. A quiz step never
  stops the sequence.
- **Storage**: `<data root>/quiz/<hash>.json`, one file for each store. The hash is the first 32 hex characters of
  SHA-256 of the lower-case store name. The file holds `{ name, records[] }`. A record has `id` (GUID, "N" format),
  `store`, `game`, `category`, `question`, `answer` (normalized), `createdAt`, and `updatedAt`. The key is (store, game,
  category, question). `game` is an exact match. `store` and `category` ignore case. `FileQuizAnswerRepository` uses a
  gate for each store and a temporary file with a replace. A damaged file makes only its store unavailable.
- **API**: `GET /api/quiz/records` (filters `store`, `game`, `category`), `GET /api/quiz/records/{id}`, and
  `DELETE /api/quiz/records/{id}` (tag `Quiz`, `Endpoints/QuizEndpoints.cs`). A bad or unknown id gives 404. No route
  creates or changes a record. Only `quiz-learn` does.
- **Six sites**: the type list (`SequenceActionTypes.All`), the repository allow-list (`FileSequenceRepository`), the
  step validator (`SequenceStepValidationService`), `SequenceRunner.IsServiceLevelAction`, the dispatcher
  (`SequenceExecutionService.DispatchActionAsync`), and `StepThroughActionPreview`; plus the OpenAPI text
  (`PrimitiveActionSchemaFilter.PayloadDescriptions`). The test `SequenceActionTypeSyncTests` fails when a type misses
  a site. A step-through only describes a quiz step.
- **Web UI**: the sequence editor adds the buttons "Add quiz lookup step" and "Add quiz learn step" and a field form
  (`QuizActionFields`) with the text fields and the region inputs. There is no new page. The phone support level does
  not change.
- **Log**: one line for each step with the step id, the outcome, `known` or `guess`, the normalized question, and the
  position. The log never has a secret.

### WaitForStill step (feature 174)

A sequence step of type `WaitForStill` waits until the screen, or a part of it, stops changing. It replaces a fixed
wait after a pan or a scroll. It is a service-level action (`SequenceRunner.IsServiceLevelAction`). It has no image
and no command form.

- **Payload** (`WaitForStillPayload`): `region` (optional; `x`, `y`, `width`, `height`; the rules of `PixelRegion`),
  `stableMs` (integer, 1 or more, default 300), `maxDiff` (number from 0 to 1, default 0.01), `timeoutMs` (integer,
  1 or more, default 5000). `stableMs` must not be greater than `timeoutMs`. An unknown field is an error. A
  `{{name}}` reference is not checked at save time.
- **Compare**: `FrameDifference.Compute` gives the mean absolute R, G, B difference of two frames (0 to 1) in the
  region. Frames of different sizes give 1. `WaitForStillTracker` holds the stable time. Each frame is compared with
  the previous frame, not with the first stable frame.
- **Poll**: `WaitForStillHandler` takes a frame with `ISessionFrameSource.Capture` each `AppConfig.CaptureIntervalMs`
  and uses `WaitForImageSchedule.NextWait`, so both waits share one schedule. The step cannot see a still time that is
  shorter than one capture interval. A frame that cannot be read (null, or an exception that is not a stop signal) is
  skipped: the tracker is reset and the wait goes on, as it does for `WaitForImage`. With no session the handler waits
  for the time limit. A stop signal passes up as `OperationCanceledException` and records no outcome.
- **Outcomes**: `still` and `timeout_elapsed` (also when no frame can be read). Both give the step status
  `Succeeded`. A region fully outside the screen gives the result `failed` (message "region is outside the screen"),
  which fails the step and stops the sequence. `failed` is not an outcome name of the step. A dry run records
  `skipped_dry_run`. A step-through shows a preview and reads no frame.
- **Conditions**: the runner records the outcome as the step state. `StepOutcomeStates.IsExpectedStateAllowed` accepts
  `still` and `timeout_elapsed`, and `success` matches `still`. The fixed list `StepOutcomeStates.All` does not change.
- **Log**: the execution log has one entry for the step with the outcome, the time, and the last difference.
- **Web UI**: the sequence editor has the button "Add wait for still step" and the field form `WaitForStillFields`.
  The phone support level is desktop-only, the same as the `WaitForImage` form.
- **Contract**: `specs/174-wait-for-still-step/contracts/wait-for-still-step.md`.

### Run outcome goal reached (feature 214)

A sequence step of type `goal-reached` ends the run at once with the outcome "goal reached". Use it when the
sequence has found what it looks for. It is an inline action with one required text.

- **Step**: `{ "type": "goal-reached", "message": "<text>" }` (`GoalReachedPayload`). The text is not blank and has at
  most 1000 characters. No other field is allowed. The text can have `{{name}}` and `{{step.<stepRef>.matchedImageId}}`
  placeholders (`docs/parameters.md`). A placeholder with no value at run time stays as written and the service writes
  one warning. The step can be at the top level, in a loop body, and in an `if` branch, and it can have a step
  condition.
- **Runner**: `SequenceRunner.RecordGoalReachedStep` records the step entry (`Succeeded`, outcome `goal_reached`, the
  resolved text) and calls `SequenceExecutionResult.ReachGoal`. The run result status is `GoalReached` and
  `GoalMessage` has the text. No later step runs. A loop or an `if` step that holds the goal step is recorded as
  `Succeeded`, not `Failed`. A dry run also ends with `GoalReached`. A step-through ends after the step, and the
  session is complete.
- **Four outcomes**: `success`, `failure`, `cancelled`, and `goalReached` (`SequenceRunStatus.GoalReached`).
  The run statistics of a queue sequence have `goalReachedCount`, `lastGoalReachedAt`, and `lastGoalMessage`. The cycle
  entries have the status `goalReached`. The `lastRun` condition accepts `status: goalReached`, and `success` does not
  match a goal run. The execution log entry has `finalStatus` `goalReached`, the step outcome `goal_reached`, and the
  detail attribute `goalMessage`.
- **Failure logic**: a goal is not a failure. It does not open or close a failure streak, it sends no "recovered"
  message, it does not count for the failure policy, and it plans no daily retry. The queue goes on with the next
  entry. A time limit that fires after the goal step does not change the goal.
- **Queue message**: at the levels `failure` and `successAndFailure`, a goal sends
  `<queue> : <sequence> : 🔵 goal reached : <text>` (blue circle U+1F535). Level `none` sends nothing. The option
  "exclude from success notifications" and the repeated-failure filter do not apply.
- **Web UI**: the sequence editor has the button "Goal reached" and the field form `GoalReachedFields`. The execution
  log shows the blue chip "Goal reached" (`StatusChip` state `goal`) and the status filter has the same option.
  Phone support level: full.
- **Contract**: `specs/214-goal-reached-outcome/contracts/goal-reached-contract.md`.
### Alert event stream (feature 215)

- **Record points.** `QueueNotificationWorker` records an `AlertEvent` in `IAlertEventStore` for each message that it
  decides to send, also when no target exists. A run message is recorded in `StartSend`, after the send cap check and
  before the target list read. A device alert is recorded in `HandleAlertAsync`. A notify text is recorded in
  `HandleTextAsync`, after the label. The test message of a target is not recorded. Each record method catches all
  exceptions and writes log 12050, so a store fault never stops a send.
- **Virtual last-sent rule.** The worker field `_lastRecorded` acts as one extra target that gets all run messages and
  all device alerts. A failure that is the same as `_lastRecorded` is not recorded, the same as for a Telegram target.
  A notify text does not change it.
- **Store and writer.** `FileAlertEventStore` (Domain) keeps all events of the retention period in memory and swaps
  an immutable array under a lock, so a read never waits for a write. `Append` also writes the event to an unbounded
  channel. The hosted service `AlertEventWriter` reads the channel and appends one JSON line to
  `<data>\alert-events\alert-events-YYYYMMDD.jsonl` (UTC day). Log 12051 reports a failed write, and log 12052 reports
  lines that cannot be read at load.
- **Retention.** `ExecutionLogRetentionCleanupService` calls `DeleteOlderThanAsync` after the execution log cleanup
  when the policy is on, with the cutoff `UtcNow - max(1, RetentionDays)` days. Day files before the cutoff day are
  deleted, and the file of the cutoff day is rewritten. Log 12053 gives the count, and log 12054 reports a failure.
- **API.** `GET /api/alerts/events` (tag `Alerts`) takes `sortBy`, `sortDirection`, five column filters, `q`, `page`,
  `pageSize` (default 25), and `tzOffsetMinutes`. `AlertEventQuery` filters, sorts, and pages a snapshot. The time text
  is `yyyy-MM-dd HH:mm:ss` in the client offset.
- **Clear (feature 216).** `DELETE /api/alerts/events` (operation `ClearAlertEvents`) calls `ClearAsync`. The store
  deletes all day files under the file lock, then empties the memory list and keeps the clear time. An event with a
  time at or before the clear time is not added and not written later, so an event that waits in the channel does not
  come back after a restart. The answer is `{ "removed": N }`. Log 12055 gives the count. A file fault gives 500 with
  the code `clear_failed` and log 12056, and the memory does not change.
- **Web UI.** The area `alerts` (`/alerts`) is the top tab "Alerts". The page of the targets keeps the area
  `notifications` and the address `/notifications`, and is "Alert settings" under Settings and More.

### Gamepack install (feature 143)

A gamepack is one JSON file: a manifest and lists of sequences, commands, and images. The service installs it as one atomic
unit, records the owner of each object, lists the installed gamepacks, rolls one back, and checks a file with a dry run. The
user guide is `docs/gamepacks.md`. The code is in `src/GameBot.Domain/Gamepacks/`.

- **API** (tag `Gamepacks`, `Endpoints/GamepacksEndpoints.cs`): `POST /api/gamepacks/install` (query `dryRun`; 200, 400, 413,
  422, 500), `GET /api/gamepacks`, and `POST /api/gamepacks/{name}/rollback` (200, 404, 409, 422, 500), and `DELETE /api/gamepacks/{name}` (204, 404, 500), which removes the record and the owner
  entries and keeps the objects. A request has at most 100 MB (the handler reads the body with a size cap and gives a 413 problem response).
- **Owner**: reads of a sequence, a command, and an image (metadata) add a read-only `owner`: `{ "kind": "user" }` or
  `{ "kind": "gamepack", "name", "version" }`. A conflict report uses text (`user`, or `<name> <version>`). An object with no
  owner entry belongs to the user. The owner is found by object type and stored id (`GamepackOwnerResolver`), so a hand
  rename keeps the owner. The read checks that the object exists.
- **One check**: `GamepackValidator` is the check for the dry run, the install, and the rollback. It collects all problems
  (structure, reference, conflict) and builds the `GamepackPlan` (writes, removals, counts). Identity is object type plus name
  (image: the id), compared without case. The same gamepack is an update that keeps the stored id and rewrites the command
  references in the file. A new object never takes the id of a stored object.
- **One apply path**: `GamepackApplier` serves the install and the rollback. It takes an undo snapshot of each object it
  touches, writes images, commands, and sequences, deletes the dropped objects, writes the previous-version file, and writes
  the registry last. On any exception it restores the snapshot in reverse order. If the restore fails too, it logs the object
  and the route gives 500 with `result: partial_restore`. `GamepackService` holds one `SemaphoreSlim`, so only one install or
  rollback runs at a time. The hand-edit routes do not take it.
- **Test seam**: `IGamepackWriteGate.BeforeWrite(operation, key)` runs before each write (`create`, `update`, `delete`,
  `previous-file`, `registry`) and each restore step (`restore`). Production uses `NoOpGamepackWriteGate`. A test gate throws
  at the Nth call (fault injection).
- **Storage**: `<data root>/gamepacks/registry.json` (installed gamepacks and owner entries keyed by `type:name` in lower case)
  and `<data root>/gamepacks/previous/<name>.json` (full content of the kept previous version, captured from the live objects
  before an install of a different version). Writes use a temporary file and a replace. The object stores do not change.
- **Hand routes**: the delete routes of the three stores call `GamepackService.RemoveOwner`. The create routes call
  `GamepackOwnedNameGuard` and give 409 when the name belongs to a gamepack object. Edit routes do not change.
- **OpenAPI**: `Swagger/GamepackSchemaFilter` describes the new schemas and the `owner` member.
- **API version (feature 144)**: `ApiVersion` in `src/GameBot.Domain/Gamepacks/` is the one source of the API version.
  `GET /api/version` (tag `Version`) shows it. The validator refuses a `requiredApiMajor` that differs from the running
  major version. The rollback skips this check. The rule is in the section "API version and compatibility" of
  `docs/gamepacks.md`.
- **Failure explanation (feature 161)**: `GamepackFailureExplainer` (`src/GameBot.Domain/Gamepacks/`) is a pure class with the rules and the text for `takeOverResolves`, `remedy`, and the `summary` of an install answer. `GamepacksEndpoints.ToInstallResult` adds `summary`, `wouldInstallWithTakeOver`, and the two problem fields for the manual and the catalog install routes. `GamepackService.InstallAsync` sets `WouldInstallWithTakeOver` with a second validator run (`takeOver: true`, same inputs, no write) when a check without take-over is not valid. The Gamepacks page shows the summary lines from a dry run answer or from `CatalogInstallRejectedError`.
- **Seed templates (feature 150)**: the optional file member `seedTemplates` (`GamepackFile.SeedTemplates`, type `QueueTemplateDoc`). `GamepackValidator` checks the structure of each seed with `QueueTemplateRules` (`src/GameBot.Domain/QueueSettings/`, shared with the queue template route) on every install. Only on a first install (no registry record) does it check the sequence references and build the `SeedPlan` (`create` or `skip_exists`, in `Gamepacks/Seeds/`). `GamepackApplier` creates the seed templates after the object writes and before the registry write. It checks the name again before each write and deletes the created templates by id if the install fails. A seed has no owner entry. The result carries `seedTemplatesCreated` and `seedTemplatesSkipped`. `GamepackContentHasher` hashes the seeds (type `seedTemplate`). The user guide is the section "Seed templates" of `docs/gamepacks.md`.
- **Remote catalog (feature 147)**: `GET` and `PUT /api/gamepacks/catalog/settings`, `GET /api/gamepacks/catalog`, and `POST /api/gamepacks/catalog/install` (tag `Gamepacks`, `Endpoints/GamepackCatalogEndpoints.cs`). The code is in `src/GameBot.Domain/Gamepacks/Catalog/`. `HttpCatalogSource` and `FolderCatalogSource` sit behind `IGamepackCatalogSource`. `GamepackCatalogSourceFactory` picks the source from the current settings on each request. `GamepackCatalogService` lists and installs. The install calls `GamepackService.InstallAsync` with the signature text. The index is read on each list request (no cache). No hosted service, no timer, and no poll use the catalog types. The token is never in a response or a log. The web page is `src/web-ui/src/pages/GamepacksPage.tsx` (area `gamepacks`, phone support `full`).
- **Managed update (feature 148)**: `POST /api/gamepacks/update`, `POST /api/gamepacks/catalog/update`, and `POST /api/gamepacks/{name}/rollback?managed=true` (tag `Gamepacks`, `Endpoints/GamepackManagedEndpoints.cs`). The flow is `GamepackUpdateOrchestrator` in `src/GameBot.Domain/Gamepacks/Managed/`. It uses `GamepackService` (check, install, rollback, snapshot and restore of the registry record), `QueueSettingsExporter` and `QueueSettingsImporter` (backup and restore of the affected templates), and the queue template store. The port `IManagedQueueControl` hides the internal `IQueueExecutionService`. `ManagedQueueControl` in `Services/QueueExecution/` implements it with a stop limit of 60 seconds. `ManagedBackupStore` writes `<data root>/gamepacks/backups/<id>.json`. The orchestrator is a singleton with one flag for the whole instance, so only one managed call runs at a time. It does not hold the gate of `GamepackService`, because the gate is not reentrant. `GamepackCatalogService.FetchAsync` gives the file text of a catalog entry. `ManagedUpdateSchemaFilter` describes the schemas. The user guide is the section "Managed update" of `docs/gamepacks.md`.
- **Take-over (feature 149)**: the option `takeOver` (query on `POST /api/gamepacks/install` and `POST /api/gamepacks/update`, body field on `POST /api/gamepacks/catalog/install` and `POST /api/gamepacks/catalog/update`) lets an install take over user objects of the same type and name. `GamepackValidator.ValidateAsync(..., takeOver)` marks the write as `PlannedObject.IsTakeOver` (the stored id stays). `GamepackPlan.Updated` counts same-gamepack updates only. `TakenOver` and `TakeOvers` (with the mark `identical` from `GamepackContentComparer`) count and list the take-overs. `GamepackApplier` writes one backup through `ITakeOverBackupStore` (`TakeOverBackupStore`, `<data root>/gamepacks/takeover-backups/<id>.json`, id `to-<time>-<8 hex>`, no retention) before the first object write. A failed apply restores the snapshots and deletes the backup. `POST /api/gamepacks/takeover-backups/{backupId}/restore` (`GamepackService.RestoreTakeOverAsync`, under the install gate) puts the old content back after the checks `object_missing`, `object_changed`, and `owner_changed`. The orchestrator of feature 148 passes the option on and, after a failure that follows the install, calls the forced restore (`RestoreTakeOverForcedInGateAsync`, owner check skipped, inside `RunExclusiveAsync`) before the gamepack rollback. The managed rollback has no such option. The user guide is the section "Take-over" of `docs/gamepacks.md`.
- **Force install (feature 178)**: the option `force` (query on `POST /api/gamepacks/install` and `POST /api/gamepacks/update`, body field on `POST /api/gamepacks/catalog/install` and `POST /api/gamepacks/catalog/update`) installs the same version again. Managed mode is a mode of the two update routes, not a fifth route. `GamepackService.InstallAsync` finds a forced reinstall when `Force` is true and the registry version equals the file version. Else the option has no effect. The validator then sets the live content of each update write and fills `GamepackPlan.Overwrites` with the objects whose stored content differs from the file (`CompareOverwritesAsync`). The applier writes a reinstall point (`ReinstallPointHandling.Capture`): the file `<data root>/gamepacks/reinstall/<name>.json` and the registry member `reinstall`. The write order is objects, previous file, reinstall file, registry. A failure restores all of them. The reinstall point is separate from the kept previous version. `RollbackAsync` uses the reinstall point first, keeps the version and the previous version, and deletes the point. An install of a different version, `RemoveAsync`, and `RemoveInstalledAsync` delete it. The install and managed responses have `reinstalled` and `overwritten`. The list has `hasReinstallPoint`. A forced dry run changes nothing. The managed update with `Force` does not end at `IsSameVersion`.
- **Queue settings export and import (feature 145)**: `GET /api/queue-settings/export` and `POST /api/queue-settings/import`
  (tag `QueueSettings`, `Endpoints/QueueSettingsEndpoints.cs`; import gives 200, 400, 413, 500). The code is in
  `src/GameBot.Domain/QueueSettings/`. The export writes one document with the queues, the queue templates, and the sequences
  and commands that no gamepack owns. All links use names, and the document has no id and no time stamp. A gamepack-owned
  object is only a name reference. The import checks the document first, then writes by name in the order commands,
  sequences, templates, queues. It never writes a gamepack-owned object, never deletes, and never stops or starts a queue. The
  "unchanged" test and the export use one normalized form (`SettingsNormalizer`), so a second import writes nothing. The import
  runs inside `GamepackService.RunExclusiveAsync`, the gate of install and rollback. A store failure gives 500 with a partial
  report (applied, failed, not applied). `Swagger/QueueSettingsSchemaFilter` describes the types. The user guide is the section
  "Back up and restore settings" of `docs/gamepacks.md`.
- **Gamepack signature check (feature 146)**: the code is in `src/GameBot.Domain/Gamepacks/Signing/`. The install route
  accepts `application/json` (no signature) or `multipart/form-data` with the parts `gamepack` and `signature`.
  `GamepackService.InstallAsync` runs `GamepackSignatureChecker` after the parse and before the gate, the validator, and any
  write. The checker reads the settings on each call (`GamepackSignatureSettingsStore`, file `<data root>/gamepack-signature.json`,
  atomic write, no restart) and runs `IGamepackSignatureVerifier` only when the policy is not `off`. The verifier uses ECDSA P-256
  with SHA-256 over the canonical JSON (`CanonicalJson`, `GamepackContentHasher`, `SignatureFile`). The status order is
  `missing`, `invalid`, `content_mismatch`, `untrusted`. Trust is only "the fingerprint is on the trusted list". Under `required`,
  a status other than `valid` gives 422 (`signature_rejected`); a dry run gives 200 with `wouldReject`. The routes
  `GET` and `PUT /api/gamepacks/signature/policy`, `GET` and `POST /api/gamepacks/signature/keys`, and
  `DELETE /api/gamepacks/signature/keys/{fingerprint}` are in `Endpoints/GamepackSignatureEndpoints.cs` and use the API token
  rule. Rollback and list run no check. Each check writes one log message (event 1461) with the status and the policy. The user
  guide is the section "Signed gamepacks" of `docs/gamepacks.md`.

### Game install in the emulator (feature 230)

The service installs a game (an Android package) on one or more LDPlayer emulators. The user starts the install by hand from
the web UI page "Game install" (Settings, and More on the phone) or from the API. There is no automatic install and no
background update check. The code is in `src/GameBot.Service/Services/GameInstall/` (service, runners, verify step),
`src/GameBot.Domain/Installs/` (jobs, runs, stores, trusted certificates, saved sources), `src/GameBot.Emulator/PlayStore/`
(Play Store screen parser), and `src/GameBot.Emulator/ApkPure/` (APKPure API and answer parser).

- **Sources.** `IInstallSourceRunner` has one runner for each source type. `PlayStoreInstaller` (`googlePlay`, the main path)
  checks the Play Store and a Google account, opens the store page of the game, taps Install, and reads the screen every 2 s.
  When no Google account is signed in, the job waits in `awaitingSignIn` and continues when the account is present. When the
  service cannot find the button and the emulator language is not English, the job fails with
  `play_store_language_not_supported`. The service keeps no Google credentials. `ApkPureInstaller` (`apkPure`, "Install without
  Google") gets the newest file from the APKPure API with no sign-in. A game installed this way does not update itself.
  `LocalPackageInstaller` (`local`) and `SavedSourceInstaller` (`savedSource`) are the Advanced sources. They read the package
  folder (setting `GAMEBOT_PACKAGES_DIR`, default `<data>\packages`) and the saved sources. The saved source client follows no
  redirect and accepts only the saved HTTPS address.
- **Certificate check.** `PackageVerifyAndInstall` reads the package name, the version, and the signing certificate with the
  C# package reader (`ApkReader`, `ArchiveExtractor` for `.apkm` and `.xapk`). No Android tool is necessary on the service
  computer. `CertificateTrustEvaluator` compares the fingerprint with the trusted fingerprints of the game. A fingerprint is
  trusted when it comes from a gamepack with a valid signature or from a gamepack of the configured catalog
  (`config\trusted-game-certificates.json`; the gamepack member `games` and the catalog index member `gamePackages`). When the
  fingerprint is missing or different, the job waits in `awaitingRiskDecision` for an explicit risk acceptance, for 30 minutes
  at most. Android itself refuses a different certificate than the installed game; there is no override for that, for a wrong
  package, or for an older version. The service never removes a game or its data.
- **Runs.** One request is one run of 1 to 10 jobs, one job for each emulator, one after the other. The jobs of a run share one
  download, one answer to the catalog gamepack offer, and one risk answer (`InstallRunShared`). An emulator that is not running
  is started first through `ldconsole`. An install claims the device in the device claim registry, so a queue cannot start on
  that emulator during the install. A busy emulator fails only its own job with `emulator_busy`.
- **Persistence.** `installs\jobs\<id>.json` and `installs\runs\<id>.json` (the newest 100 are kept), `installs\installed-games.json`
  (the source of the last install for each emulator and game; the **Update** action uses it), `installs\tmp\` (deleted at the
  end of each job and run), `config\trusted-game-certificates.json`, and `config\install-sources.json`. After a restart, a job
  that did not end gets `interrupted`.
- **Logs.** Each job writes one standard log entry of the kind `install`, with the risk acceptance when there is one. The
  execution log page shows the kind with the filter "Install".

### Game account backups (feature 231)

The service backs up the login data of a game account from one LDPlayer emulator and restores it on the same or a different
emulator. The user starts each backup and restore by hand, from the web UI page "Account backups" (Settings, and More on the
phone) or from the API. The code is in `src/GameBot.Service/Services/AccountBackups/` (job service, runners, device shell, root
control, recovery) and `src/GameBot.Domain/AccountBackups/` (declarations, path rules, backups, jobs, stores, download file).

- **Declarations.** A declaration names the account files of one game package: 1 to 20 paths, each with a location
  (`private` = `/data/data/<package>/`, `shared` = `/sdcard/Android/data/<package>/`), a relative path (a file, a folder that
  ends with `/`, or a file name pattern with `*`), and `optional`. `BuiltInAccountDataDeclarations` has the declaration of
  Puzzles & Survival (`com.global.ztmslg`). A gamepack can give a declaration with the member `games[].accountData`; it replaces
  the built-in one. `FileAccountDataDeclarationStore` keeps the gamepack declarations in `config\account-data-declarations.json`
  and follows apply, rollback, and remove of the gamepack.
- **Root access.** The private files need `su`. `adb root` does not work on LDPlayer. `LdPlayerRootControl` reads
  `basicSettings.rootMode` from `vms\config\leidian<index>.config`. When `su` is missing and the old value is known, the job
  turns root on with `ldconsole quit`, `modify --root 1`, and `launch`, and after the operation sets the old value back (two
  restarts). The job needs the confirmation `rootRestart` for this. Before each change, the service writes a record to
  `account-backups\root-changes.json`. With no LDPlayer index (a request with a serial only) or an unreadable configuration
  file, the service offers no root change, and the job fails with `root_not_available`.
- **Copy.** `AdbAccountDeviceShell` copies a private file with `su -c` to a staging folder
  (`/data/local/tmp/gamebot-account/<jobId>`) and pulls it with `adb pull`. A restore pushes to the staging folder and copies
  with `su -c`, then sets the owner to the uid of the game on the target, `chmod 660`, and `restorecon`. Shared files use
  `adb pull` and `adb push` directly. The game stops before the copy, and starts again after it when it ran before.
- **Restore and undo.** A restore keeps no backup of the target account. Before it writes, it copies the old declared files of
  the target to `account-backups\tmp\<jobId>\old\` with `old.json`. It removes the declared files that are not in the backup,
  writes the backup files, and checks each SHA-256 value. When a write or a check fails, or the user cancels during the write,
  it puts the old files back (`restore_failed_undone`, or `restore_undo_failed` when the undo also fails; then the old files
  stay in the temporary folder).
- **Start of the service.** `AccountRecoveryHostedService` marks the jobs that did not end as `interrupted`, undoes the
  restores that stopped during the write, sets root back for each record of `root-changes.json`, and deletes the temporary
  folders.
- **Device claim.** A job claims the device in the device claim registry with the prefix `account-backup:` and the name
  "Account backup", so a queue or an install cannot start on that emulator during the job. One job at a time runs on an
  emulator.
- **Persistence.** `account-backups\<id>\backup.json` and `account-backups\<id>\files\<location>\<path>` (kept until the user
  deletes them), `account-backups\jobs\<id>.json` (the newest 100 are kept), `account-backups\restore-records.json` (the last
  restored backup for each emulator and package), `account-backups\root-changes.json`, and `account-backups\tmp\`.
- **Download file.** `AccountBackupArchive` writes a zip file (`.gbaccount.zip`) with `backup.json` and `files/`. The file has
  no encryption; the web UI shows a warning first. The import checks the size (50 MB), the file count (200), each path (no
  zip slip), and each SHA-256 value, and makes a new backup with the reason `import`.
- **Logs.** Each job, rename, note change, delete, and import writes one standard log entry of the kind `account-backup`. The
  entry has no file contents and no SHA-256 values.

### Emulator management (feature 234)

- **Provider contract.** `IEmulatorProvider` (`GameBot.Emulator.Management`) is the only way that the service uses an emulator type. It
  has the members for the list, the run state, start, stop, reboot, read and write of the settings, create, copy, a new identity,
  delete, root, and the device serial. `Capabilities` (`EmulatorCapabilities` flags) tells which members a type supports, and
  `Limits` (`EmulatorLimits`) gives the allowed values. `IEmulatorProviderRegistry` finds a provider by type ID or by device serial.
  The class `LdPlayerEmulatorProvider` (type ID `ldplayer`) uses `ldconsole.exe` (through `ILdConsoleRunner`) and the files
  `vms\config\leidian<N>.config` (read in `LdInstanceConfigReader`; only the frame rate is written to a file, in
  `LdInstanceConfigWriter`). The test `NoDirectLdConsoleUseTests` keeps the LDPlayer types out of `GameBot.Service`.
- **Settings.** `EmulatorSettings` has width, height, DPI, CPU cores, memory, frame rate, lock window, auto rotate, and root. A value
  that is `null` is not known. A frame rate of 0 means the global value `framesPerSecond` of `leidians.config`. A change stops a
  running instance (only after a confirmation), writes the values, reads them again to check them, and starts the instance again.
  One instance is changed at a time: `EmulatorSettingsApplier` takes a device claim with the prefix `emulator-management:` and the
  name "Emulator management".
- **Recommended settings.** `<data>\emulators\recommended-settings.json` has one set for each type. The defaults are 540 x 960,
  240 DPI, 4 CPU cores, 4096 MB, 30 FPS, lock window on, auto rotate on, root off. The list shows the differences of each instance.
- **Jobs.** Create, copy, delete (with an account backup first), and apply-recommended are jobs. `EmulatorJobWorker` runs one job at
  a time; `EmulatorJobRunners` does the work. Each job is a file in `<data>\emulators\jobs\<id>.json` (the newest 100 are kept). A
  job that did not end when the service stopped is set to `failed` with `service_stopped`. A failed job can be retried or dismissed.
- **Delete.** A delete refuses an instance that a queue uses (`emulator_used_by_queues`). The runner makes an account backup of each
  game that has account data (feature 231) with the name "Before delete <name> <time>". A failed backup stops the delete; "Delete
  without a backup" is then allowed for that instance.
- **Identity.** A copy gets a new identity through `ldconsole modify` (IMEI, IMSI, SIM serial, Android ID, MAC). The service never
  reads these values to the API or the log; it only keeps a hash prefix to check that they changed.
- **Alerts and logs.** Each change writes one standard log entry of the kind `emulator`. A failure also gives an alert event of the
  kind `emulator` and a message to the notification targets (`INotificationDispatcher.SendSystemAlert`, an alert with no queue).
- **Refactor.** `ProviderEmulatorControl` (for `IEmulatorControl`), `ProviderRootConsole` (for the account backup root control),
  `ProviderEmulatorInventory`, and `SessionRestartService` use the registry. The class `LdConsoleEmulatorControl` is removed.
- **Web UI.** The page `EmulatorsPage` (Settings, Emulators; More, Emulators on the phone) uses `components/emulators/`. The Settings
  tab has the shared `SideNav` with the groups "Emulators and games" and "System". The More page has the same groups. The Game
  install page accepts the address parameter `instanceIndex`.
- **Close limit (feature 240).** `<data>\emulators\idle-close.json` (`idleCloseMinutes`, `updatedAtUtc`) holds the close
  limit of the idle close. A missing or damaged file, or a file with no read access, gives 20. The value 0 turns the
  function off. The API changes it (`IdleCloseSettingsService`, log event 1184). The web UI and `/api/config` do not
  show it. See "Idle-pause" for the behavior.

## REST API surface

Minimal-API endpoint groups under `src/GameBot.Service/Endpoints/` (all under `/api`):
adb, backup/restore, commands, config (+ files, logging), coverage, emulator-image,
execution-logs, gamepacks, games, image-detections, image-references, metrics, notifications, queues,
queue-settings, queue-templates, quiz, sessions, step-through, steps, triggers, update. Plus `SessionsController`. Swagger groups these into sections.

Feature 131 added three routes, tag `Update` (errors use `{ "error": { code, message, hint } }`):

- `GET /api/update/status`: installed version, last check, the active attempt, the last result, `canInstallHere`,
  and `installBlockedReason`.
- `POST /api/update/check`: always `200` (`upToDate`, `updateAvailable`, `checkFailed`), or `409 update_in_progress`.
- `POST /api/update/install` (body `targetVersion`, `confirmStopQueues: true`): `202`, or
  `409 update_not_installed`, `400 update_confirmation_required`, `400 update_not_available`,
  `409 update_in_progress`, `422 update_disk_space`. Later failures show in the status (`update_download_failed`,
  `update_checksum_mismatch`, `update_install_failed`, `update_restart_failed`).

> Note: `TriggersEndpoints` still exists on the backend even though the Triggers authoring UI was
> removed (spec 020). Treat the API as broader than the current UI.

Feature 078 added, all additively (absent members mean pre-feature behaviour):

- `parameters` on command create/update/response and on sequence upsert/patch/response.
- `fieldTemplates` and `parameterBindings` on a command step; `parameterBindings` on a sequence step.
- `parameterValues` on a queue-template entry save; `parameterValues`, `hasParameterOverrides` and
  `effectiveParameters` on the entry in the template detail response.
- `POST /api/commands` and `PATCH /api/commands/{id}` answer `400 invalid_request` when the body has a
  field that the schema does not list. The message names each unknown path (for example
  `steps[0].primitiveTap.bogusField`). Nothing is stored or changed. The undocumented root alias
  `detectionTarget` on create stays accepted.
- `GET /api/commands/{id}/parameter-scope` and `GET /api/sequences/{id}/parameter-scope` — read-only,
  serving the names an editor may offer (plus, for sequences, each command step's callee
  declarations). Served from the backend so the resolution rules have exactly one implementation.
- `POST /api/sequences/{id}/execute` accepts an optional `parameters` body for an ad-hoc run and
  answers `409 missing_required_parameters` when a required parameter has no value and no default.
- `POST /api/queues/{id}/start` answers `409 missing_required_parameters`, listing the offending
  entries and parameter names, before any session or device work.
- Execution-log step details gain a `parameters` item recording each resolved value and the scope
  layer it came from; a parameter whose *name* looks like a secret has its value masked.

Feature 114 added, all additively:

- Two image keys in a command step `fieldTemplates`: `primitiveTap.detectionTarget.referenceImageId`
  and `waitForImage.detectionTarget.referenceImageId`. The value must be one whole placeholder, else
  `400 invalid_field_template_value`. The message of `unknown_field_template_path` is now "is not a
  parametrizable field."
- A placeholder in `imageVisible.imageId` in each condition position of a sequence.
- `POST`, `PUT` and `PATCH /api/sequences` with a per-step body add a `warnings` member (for example
  `static_check_skipped`) when the parameter check gives warnings. The member is not present
  otherwise, and a dry run does not change.
- `POST /api/queue-templates` answers `400 unknown_image_reference` when a known value goes to an
  image field and no image has that id. The service saves nothing.

Feature 192 added, all additively:

- The command step type `TextInput` with the config `textInput` (`text`, required) and the text key
  `textInput.text` in a command step `fieldTemplates`. The value of the text key must be one whole
  placeholder, else `400 invalid_field_template_value`.
- `typedLength` on a step outcome of a `TextInput` step (not written for other steps).
- `dryRun: true` in the body of `POST /api/commands` and `PATCH /api/commands/{id}`: the service runs
  all save checks and stores nothing. A valid body gives `200 { valid: true, dryRun: true, errors: [] }`.
  A failed check gives the same 400 (or 404) as a real save. An unknown placeholder in a step field
  (for example `textInput.text`) gives `400 unresolvable_parameter_reference` with the field path.

Feature 165 added, all additively:

- A placeholder in `ocrText.pattern` and `ocrText.expected` in each condition position of a sequence.
- `POST`, `PUT` and `PATCH /api/sequences` (also with `"dryRun": true`) answer
  `400 unresolvable_parameter_reference` for an unknown name in these fields, and
  `400 invalid_resolved_pattern` when a `pattern` with the sequence defaults is not a valid regular
  expression. A `pattern` with a placeholder is not compiled at save time.

Feature 080 fixed three platform bugs, additively/tightening only (no route removed or renamed):

- `POST /api/sequences` and `PUT /api/sequences/{id}` now reject, at creation/replace time, a
  `command`-typed action step (top-level or nested in a `Loop`/`If` body) whose payload has no
  non-empty `commandId` — it used to be accepted silently and default the dispatch target to the
  step's own `stepId`, failing confusingly only when the sequence ran.
- `requireDispatch: true` on a step nested inside a `Loop` or `If` body is now honored — it used to
  be silently dropped in transit (`SequencesEndpoints.MapBodySteps` never copied it), so such a
  step could never fail its enclosing run even when nothing dispatched.
- `POST /api/sessions/{id}/inputs` no longer reports `409 not_running` for a session that is
  actually running just because posted action(s) couldn't be parsed/dispatched. It now reports
  `400 invalid_input_actions` when none of the actions dispatched, or keeps the existing
  `202 Accepted` (extended with a per-action `results` array) when some/all did; `409` is reserved
  for a session that genuinely isn't found/running.

Feature 081 added, additively (see "Loop exit reason" / "Widened `commandOutcome` `stepRef` scope"
above for detail):

- A `Loop` step's execution result gains `exitReason: { brokeVia, exhaustedMaxIterations }`.
- `POST /api/sequences` / `PUT /api/sequences/{id}` now accept a `commandOutcome` condition's
  `stepRef` naming any structurally prior step reachable from the sequence root, not only an
  immediate sibling, and accept `break`/`no_break` as `expectedState` values.

Feature 082 added, additively (see "Dry-run / validate-only sequence mode" above for detail):

- `dryRun` on the per-step `POST /api/sequences` create request: validates without persisting.
- `dryRun` on `POST /api/sequences/{id}/execute`: walks the real step tree without dispatching to
  the emulator, starting a session, or reading live capture state, reporting a new
  `actionOutcome: "skipped_dry_run"` for each step it skips.

Feature 091 fixed, tightening only (see "Dry-run / validate-only sequence mode" above; issue #177):

- `dryRun` on `PUT`/`PATCH /api/sequences/{id}`: validates without persisting (previously ignored).
- `POST`/`PUT`/`PATCH` sequence writes reject a nonexistent command reference with `400`, except an id
  the stored sequence already references.

Feature 113 fixed, tightening only (see "Dry-run / validate-only sequence mode" above; issue #242):

- A sequence write with a malformed object step gets `400` that names the step. Before, `POST`
  stored the sequence with zero steps, and `PUT`/`PATCH` kept the stored steps.
- `dryRun` on `POST /api/sequences` applies to each body shape and never stores a sequence.
- The old string-id create shape rejects an item that is not a string and a non-null `parameters`.

Feature 086 added, additively (see "Queue cycle observability" above):

- A `health` block on `GET /api/queues/{id}`, present only while the queue is Running.
- `GET /api/queues/{id}/cycles?limit=n` — recent cycles newest-first with per-entry outcomes.

Feature 121 added (see "Device liveness" above): `deviceRecovery` (`{ action, afterMs, maxAttempts,
cooldownMs }`) on the queue create and update requests and on the queue responses, copied by
`POST /api/queues/{id}/duplicate`. Feature 199 changed the rule on `PUT`: an absent member keeps the stored
settings, and an explicit `null` clears them. `POST` keeps its rule (no member means no recovery). A saved
change applies to a running queue at its next liveness check (1 minute or less): the watch reads the stored
queue at each check, and the episode keeps its attempt count. A bad value gives `400`, and
`reboot-instance` without `emulatorInstanceName` gives `400`. The `health.deviceLiveness` block has three
more read-only members: `alertSent`, `recoveryAttempts` and `recoveryState` (`idle` | `running` |
`exhausted`).

Feature 120 added (see "Queue sequence notifications" above): `notificationLevel` on the queue
responses and on the create and update requests, `PUT /api/queues/{id}/notification-level`,
`GET` and `POST /api/notifications/targets`, `PUT` and `DELETE /api/notifications/targets/{id}`,
`POST /api/notifications/targets/{id}/test` and `GET /api/notifications/types`. A bad body gives 400.

Feature 122 added (see "Excluded sequences" above): the boolean member `excludeFromSuccessNotifications`
on the sequence create, update and patch requests and on the sequence get and list responses. An absent
member on `POST` means false. An absent member on `PUT` and `PATCH` keeps the stored value. A value that
is not `true` or `false` gives `400`. The sequence editor has a checkbox, and the list shows a badge.

Feature 199 added, additively: `deviceLiveness` (`live` | `not_live`) on each item of `GET /api/queues`, only for a
running queue whose liveness episode has a report (it can be up to one check old), and `ownerQueueDeviceLiveness`
(`live` | `not_live` | null) on each session of `GET /api/sessions/monitoring`. Both read the episode snapshot of the
run. The web UI has the option "Reboot the instance when the device is not live" in the queue form (with the wait,
the maximum attempts, and the time between attempts), a device state line in the edit view of a running queue, and a
"Not live" mark on the Monitoring list and header, the phone queue card, and the phone queue detail. Since feature 239 the
Monitoring pages show "Queue check failed", and the Queues list shows the mark in the Activity column.

Feature 189 added (see "Smart scheduling" above): `smartScheduling` and `smartSchedulingWindowMinutes` on the
queue create and update requests (optional; an absent member gives false and 15 on create and keeps the
stored value on update; a window out of 1 to 120 gives `400 invalid_request`), on each queue response, on the
duplicate copy, and in the queue settings document (format version stays 1). The boolean member
`ignoreSmartScheduling` on the sequence create, update and patch requests and on the sequence get and list
responses (an absent member on `PUT` and `PATCH` keeps the stored value; a value that is not `true` or
`false` gives `400`). The queue monitor response has `smartScheduling` (`enabled`, `windowMinutes`) and, on a
postponed item, `requestedAt`.

Feature 087 added, additively (see "Queue failure policy and outbound notification" above):

- `failurePolicy` (`{ consecutiveFailedCycles, action, notifyUrl }`) on queue create/update/response
  and carried by `POST /api/queues/{id}/duplicate`. Absent or null ⇒ no policy, no evaluation, and
  behaviour identical to before the feature. Rejected with 400 naming the offending value when the
  threshold is < 1, the action is outside `notify|stop|pause|notifyAndStop`, `notifyUrl` is not an
  absolute http/https URL, or a notifying action has no destination from either the policy or
  `Service:Notifications:DefaultUrl`.
- Eight fields on the `health` block: `failurePolicyConfigured`, `failurePolicyTripped`, `paused`,
  `pausedAt`, `pauseReason`, `lastNotificationAt`, `lastNotificationSucceeded`,
  `lastNotificationError`. Feature 096 widened `paused`/`pausedAt`/`pauseReason` to cover the idle
  pause too and added `pauseKind` (`idle` | `failurePolicy` | null); their meaning is published on the
  `QueueHealthResponse` schema by `QueueHealthSchemaFilter`.
- `POST /api/queues/{id}/resume` — releases a policy pause. 200 with `resumed: true|false` for every
  known queue (not 409 for "running but not paused"), 404 for an unknown one. Idempotent.
- A `notify` action type on sequence steps (`{ message, url? }`), validated at save time.
- A new `Service:Notifications` configuration section (`DefaultUrl`, `AuthHeaderName`,
  `AuthHeaderValue`, `TimeoutSeconds`, `MaxAttempts`). `AuthHeaderValue` is a secret and is never
  returned by any endpoint nor written to a log.
- An **outbound** contract: `POST <configured url>` with a versioned JSON payload
  (`schemaVersion: 1`). Documented in
  `specs/087-queue-failure-policy/contracts/notification-payload.md` — a receiver is written against
  it, so it is a published contract, not an internal shape.

Feature 098 added, additively (see "Resume after a service restart" above):

- `resumeOnServiceStart` (bool) on queue create/update/list/detail responses, carried by
  `POST /api/queues/{id}/duplicate`. Absent ⇒ `false`.
- A new persisted folder, `<data>/alert-events/` (feature 215), has one JSON Lines file for each UTC day. A new persisted file, `<data>/queue-run-state.json`, recording the ids of queues with a live run.

Feature 105 added, additively (see "Sequence run statistics" and "The `lastRun` step condition" above):

- `sequenceStats` on every queue detail response (`GET /api/queues/{id}`, `PUT .../entries`,
  `PUT .../template`, `PUT .../game`): an object keyed by sequence ID (ordinal order), `{}` when the
  queue has no recorded run. Each value is `QueueSequenceStatsResponse` (`sequenceName`,
  `lastRunStartedAt`, `lastRunEndedAt`, `lastRunStatus`, `lastSuccessAt`, `successCount`,
  `failureCount`, `cancelledCount`), described by `QueueSequenceStatsSchemaFilter`. The list, monitor
  and cycles reads do not change, and a duplicate does not copy the statistics.
- The `lastRun` step condition on sequence create/update/PATCH/`dryRun`, with the schema
  `LastRunCondition` described by `LastRunConditionSchemaFilter`.
- A new persisted folder, `<data>/queue-sequence-stats/`, with one `<queueId>.json` for each queue.
- A new persisted folder, `<data>/queue-resume-state/`, with one `<queueId>.json` for each running queue (feature 226).

Feature 106 added and changed (see "Device liveness" above; issue #220):

- `liveness` on `GET /api/sessions/{id}/health` (`state`, `reason`, `frameAgeMs`, `unchangedMs`,
  `stale`, `lastInputAt`, `lastInputOutcome`), described by `DeviceLivenessSchemaFilter`.
- `X-Capture-Age-Ms`, `X-Capture-Unchanged-Ms` and `X-Capture-Stale` on `GET /api/emulator/screenshot`
  and, when the session has capture data, on `GET /api/sessions/{id}/snapshot`. Feature 197: for a frame
  of the capture loop, `X-Capture-Id` is the frame id, and `X-Capture-Stale` is also `true` for a frame
  older than `max(FrameMaxAgeMs, 2 × capture interval)` or a stale repeat.
- `504 capture_timeout` on the screenshot and snapshot endpoints.
- `503 device_not_live` and `504 device_timeout` on `POST /api/sessions/{id}/inputs`.
- `health.deviceLiveness` on `GET /api/queues/{id}` (`state`, `reason`, `notLiveSince`, `stale`,
  `frameAgeMs`, `unchangedMs`, `gatedFirings`).
- A new configuration section, `Service:DeviceLiveness`. No new persisted file.

Feature 127 added, additively (see "Step-through of a saved sequence" above):

- Routes under `/api/step-through`:
  - `POST /api/step-through` starts a step-through (`201`).
  - `GET /api/step-through/{id}` reads it and renews the lease. It has the optional `?afterSeq=`.
  - `POST .../run-next` runs the next step (`202`).
  - `POST .../select` sets the next step.
  - `POST .../cancel` cancels the step (`202` when a step ran, else `200`).
  - `POST .../restart`, `PUT .../values`, and `POST .../pause-queue`.
  - `DELETE .../{id}` ends it (`204`, idempotent).
- An error has the usual envelope
  `{ error: { code, message, hint, details } }`. The codes are `sequence_not_found`,
  `step_through_not_found`, `unsupported_sequence_kind`, `sequence_empty`, `unknown_step`,
  `not_selectable`, `unknown_parameter`, `session_unavailable`, `session_in_use`, `step_running`,
  `sequence_complete`, `sequence_changed`, `queue_running` (with `queueId`, `queueName`, `canPause` in
  `details`), `no_owning_queue`, and `queue_run_active`.
- The member `origin` on the execution log entry (`step-through` or absent), and the query parameter
  `origin` on `GET /api/execution-logs`.
- No new persisted file. A step-through lives in memory and ends with the view or the lease.

Feature 171 added, additively (see "Live template changes" above):

- `POST /api/queues/{id}/pause` asks a running queue to pause between sequences. It answers 200 with `operatorPause`
  (`pausing` or `paused`) and `requestedAt`, 409 `not_running` for a queue that does not run, and 404 for an unknown queue. A
  repeat call is safe.
- `POST /api/queues/{id}/resume` ends the operator pause first, and cancels the request while the state is `pausing`. A
  second call ends a failure-policy pause. The response has the new member `kind` (`operator` or `failurePolicy`; absent when
  nothing changed).
- `health.operatorPause` (`none`, `pausing`, `paused`), and the value `operator` for `health.pauseKind`. When more than one
  pause is in force, `pauseKind` reports `failurePolicy` first, then `operator`.
- `GET /api/queues/{id}/template-diff` returns the differences between a running queue and its linked template, a
  `baseToken`, and (feature 217) the object `autoApply` (`pending`, `requestedAt`, `sequenceRunning`, `lastResult`). `POST /api/queues/{id}/apply-template` (`{ baseToken, selectedKeys }`) applies the selected differences to a
  paused queue. The codes of a refusal are `not_running`, `no_template`, `needs_upgrade`, `not_paused`, `template_changed`,
  `apply_in_progress`, and `invalid_request`.
- `entryId` on each entry of a queue template (request, summary, and detail), and `needsUpgrade` on a template. The
  settings document (feature 145) carries `entryId` too.
- `POST /api/queue-templates/{id}/upgrade` (`dryRun`, `confirm`) gives an ID to each entry that has none. It also gives the
  same IDs to the running entries of a queue that uses the template, with no change to any schedule. A repeat call
  changes 0 entries. The codes of a refusal are `confirm_required` and `unmatched_entries`.
- Log events 1103, 1104 (request and release of the pause), 1134, 1135 (the run loop reaches the gate and leaves it), and
  1136 (an apply, with the list of applied differences).
- No new persisted file. The pause and the run plan live in memory with the run.

Feature 173 added, additively (see `docs/live-template-changes.md`):

- `operatorPause` (`none`, `pausing`, `paused`) on each item of `GET /api/queues`. The field is present only while the queue
  runs. An old client that ignores it keeps working. The list route reads it from the run handle, as the detail does.
- `PUT /api/queues/{id}` works for a running queue. It saves the name, the cycle setting, the idle settings, the resume flag,
  the notification level, and the failure policy. The queue keeps its emulator. A run reads its settings when it starts, so the
  saved settings apply at the next start. The old answer `409 queue_running` is gone for this call.
- `POST /api/queues/{id}/entries` and `DELETE /api/queues/{id}/entries/{entryId}` answer `409 queue_running` for a running
  queue. A running queue changes only through its template, with the pause, review, and apply steps of feature 171.
- The web UI no longer calls `POST /api/queues/{id}/live-schedule`. The service keeps the call.
- No new persisted file.

Feature 184 added, additively:

- `POST /api/queues/{id}/run-next` (`{ entryId }`) queues one run of a template entry of a running queue. The entry runs once,
  right after the running sequence, with its own parameter values. It answers 200 with `entryId`, `sequenceId`,
  `alreadyQueued`, and `state` (`queued`). A repeat call for a queued entry answers 200 with `alreadyQueued: true` and adds
  nothing. The call works while the queue is paused. The codes of a refusal are `invalid_request` (400), `not_found` (404),
  `not_running`, `entry_not_available`, `entry_running`, and `entry_scheduled` (409).
- `entryStates` on `GET /api/queues/{id}/monitor`: a map from the entry ID to `running`, `queued`, `scheduled`, or `idle`. It
  has the enabled entries that have an ID. It is empty when the queue does not run. The new `scheduleKind` value `RunNext`
  shows a queued request first in `upcoming`.
- Log events 1138 and 1139 of the queue run (a request is accepted, a request is fired). The execution log has no new field.
- The web UI template editor shows its action buttons as icon buttons (Run next, Parameters, Remove, Add, Save Template,
  Reload Template, Unlink, Link template). The phone queue detail has a Run next icon button on each idle row.
- No new persisted file.

### Feature 185: entry settings (web UI only)

- The button `Parameters for <name>` of feature 184 is now `Entry settings for <name>`. It opens a panel with the schedule
  controls and the parameter form. The phone has an entry page. No API, log event, or persisted file is new.

### Feature 187: single-owner sign-in (security model)

- **Access gate.** `AccessGateMiddleware` (`src/GameBot.Service/Security/`) replaces the old token block of `Program.cs`. It
  runs after the static files and before Swagger and the endpoints. `RequestOriginClassifier` gives each request one of
  three sources: `LocalMachine`, `HomeNetwork`, or `Internet`. A remote address in `Service:Auth:TrustedProxies` is always
  `Internet`. A forward header only lowers the trust. A doubt gives `Internet`. With the sign-in function on and no
  trusted proxy, only a loopback address is not `Internet`: the `Host` header cannot raise the trust, and the startup log
  has a critical entry (event 18712).
- **Sign-in function off (default).** `Internet` gets `403` `remote_access_refused` (refusal A-2) and a record. The other
  sources use the token rule as before. `/health` and `OPTIONS` always pass. Swagger stays open for the other sources.
- **Sign-in function on.** The access token passes only for `LocalMachine` and `HomeNetwork`. All other requests need a
  session cookie `__Host-gamebot-session`. All other cases get `401` with one fixed body (refusal A-1). The open paths are
  `/health`, the web UI shell (a GET outside `/api` and `/swagger`), and `GET /api/auth/status` and the four sign-in and
  registration calls.
- **Passkeys.** The NuGet package `Fido2` does the WebAuthn checks behind `IPasskeyVerifier`. Only
  `Fido2PasskeyVerifier` uses the package. All checks use `Service:Auth:PublicOrigin`, not the request headers.
- **Registration.** Only the local command `GameBot.Service.exe auth new-code|list|remove|end-sessions` makes a one-time
  registration code. `Program.cs` starts the command mode before the web host. No endpoint makes a code.
- **Sessions.** A session token is 32 random bytes. The file keeps its SHA-256 hash. A session ends 30 days after its last
  use. The file write for a use happens at most one time in each hour for each session.
- **Limits.** `FailedAttemptLimiter` blocks a source for 15 minutes after 5 failed attempts in 5 minutes.
  `PendingCeremonyCache` keeps at most 5 challenges for each source and 100 in total. `ClientAddressResolver` gives the
  source address (the last `X-Forwarded-For` entry that is not a trusted proxy, for a request from a trusted proxy or from loopback).
- **Persistence.** `data/auth/` has `passkeys.json`, `sessions.json`, `registration-code.json`, and
  `sign-in-records.jsonl` (rolls at 1 MB). `AuthFileStore` shares these files between the service and the command with a file
  lock and a reload when the file time changes. Backup, restore, and the configuration file endpoints do not touch this directory.
- **Settings.** `GAMEBOT_AUTH_ENABLED`, `GAMEBOT_AUTH_PUBLIC_ORIGIN`, `GAMEBOT_AUTH_TRUSTED_PROXIES`, and
  `GAMEBOT_AUTH_TOKEN`. They are read-only rows in the configuration snapshot. `PUT /api/config/parameters` rejects the three new keys.
- **API.** `GET /api/auth/status`, `POST /api/auth/sign-in/options`, `POST /api/auth/sign-in/complete`,
  `POST /api/auth/register/options`, `POST /api/auth/register/complete`, `POST /api/auth/sign-out`,
  `POST /api/auth/sessions/end-all`, `GET /api/auth/passkeys`, `PATCH|DELETE /api/auth/passkeys/{id}`.
- **Web UI.** `AccessGate` (in `main.tsx`) shows the sign-in page, the registration page `/register`, the refusal text, the
  public address text with a token prompt, or the content. The Configuration area has a "Sign-in devices" section when the
  sign-in function is on. Phone support level: `full`.
- See `docs/internet-access.md` for the owner guide.

### Feature 230: game install

- `POST /api/installs` starts a run (body: `gameId`, `instanceIndexes` or `deviceSerials`, `sourceType` = `googlePlay`,
  `apkPure`, `local`, or `savedSource`, and `timeoutMinutes`, `fileNames`, or `savedSourceId`). It gives 202 with the run and
  its jobs, or a problem with `title` = the error code, `detail`, `fixSteps`, and `actions`.
- `GET /api/installs`, `GET /api/installs/{id}`, `GET /api/installs/{id}/screen` (the live emulator screen during the sign-in wait), `GET /api/installs/runs/{runId}`, `POST /api/installs/{id}/cancel`,
  `POST /api/installs/runs/{runId}/cancel`, `POST /api/installs/{id}/accept-risk`, `POST /api/installs/{id}/gamepack-decision`.
- `GET /api/installs/status` (emulators, installed version, `installSource`), `GET /api/installs/emulators` (LDPlayer
  instances, running or not), `GET /api/installs/trusted-certificates`.
- Advanced: `GET /api/installs/package-files` (409 `packages_folder_missing`), `GET` and `POST /api/installs/sources`,
  `PUT` and `DELETE /api/installs/sources/{id}`.
- `GET /api/execution-logs/standard` has the new query parameter `kind` (`sequence`, the default, or `install`) and the new
  item member `kind`.
- The full contract is `specs/230-emulator-game-install/contracts/game-install-api.md`.

### Feature 231: account backups

- `POST /api/account-backups` starts a backup (body: `gameId`, `instanceIndex` or `deviceSerial`, optional `name`, and
  `confirmations`). `POST /api/account-backups/restores` starts a restore (body: `backupId`, the target, and `confirmations`:
  `rootRestart`, `replaceAccount`, `newerVersion`). Both give 202 with the job, or a problem with `title` = the error code,
  `detail`, `fixSteps`, `actions`, and `jobId` for `account_job_in_progress`.
- `POST /api/account-backups/precheck` gives the confirmations that a job needs and a `blockingError`.
  `GET /api/account-backups/jobs`, `GET /api/account-backups/jobs/{jobId}`, `POST /api/account-backups/jobs/{jobId}/cancel`.
- `GET /api/account-backups` (`items` and `lastRestores`; filters `gameId`, `packageName`, `instanceName`), `GET`, `PATCH`, and
  `DELETE /api/account-backups/{id}` (`confirm=true`; 409 `account_backup_in_use`), `GET /api/account-backups/{id}/download`,
  `POST /api/account-backups/import` (multipart, field `file`).
- `GET /api/account-backups/declarations`, `GET /api/account-backups/emulators` (with `rootMode`). Swagger tag "Account
  backups".
- The full contract is `specs/231-game-account-backup/contracts/account-backups-api.md`.

### Feature 234: emulators

- `GET /api/emulators` (`anyTypeAvailable`, `items` with `key` = `<typeId>:<index>`, `state`, `settings`, `differences`, `queues`,
  `busyBy`, `rootLocked`, `lastJob`, and the counts), `GET /api/emulators/{key}`, `GET /api/emulators/types` (capabilities, limits, and
  the host CPU and memory).
- `PUT /api/emulators/{key}/settings` (body: `settings` and `confirmRestart`). Problems: 400 `emulator_settings_invalid` with
  `fields`, 409 `emulator_restart_required`, `emulator_busy`, `emulator_root_locked`, `emulator_settings_unknown`.
- `POST /api/emulators/{key}/start`, `POST /api/emulators/{key}/stop?confirm=true`.
- `POST /api/emulators` (create or copy; body: `name`, `copyFromKey`, `applyRecommended`) and
  `DELETE /api/emulators/{key}?confirm=true&skipBackup=true` give 202 with a job. `POST /api/emulators/apply-recommended` (body:
  `keys`, `confirmRestart`) gives 202 with `batchId` and the jobs.
- `GET /api/emulators/jobs` (filter `batchId`), `GET /api/emulators/jobs/{id}`, `POST /api/emulators/jobs/{id}/retry`,
  `POST /api/emulators/jobs/{id}/dismiss`.
- `GET` and `PUT /api/emulators/recommended` (`typeId`, `settings`). Swagger tag "Emulators". The standard log accepts `kind=emulator`.
- The full contract is `specs/234-emulator-management/contracts/emulators-api.md`.

### Feature 240: idle close

- `GET /api/emulators/idle-close` gives `idleCloseMinutes`, `defaultMinutes` (20), `minMinutes` (0), and `maxMinutes`
  (1440). `PUT` with `{ "idleCloseMinutes": 45 }` changes the limit. The next idle pause uses the new value. A value
  that is not a whole number from 0 to 1440, or a missing body, gives 400 `validation_error` with `fields`.
- `health.emulatorClosed` on `GET /api/queues/{id}` is always present. It is true from the close until the emulator is
  ready again.
- `deviceLiveness` on `GET /api/queues/{id}/monitor` (`live`, `not_live`, or null) is always present.
- Service log events: 1180 (closed), 1181 (close failed), 1182 (started), 1183 (start failed), 1184 (limit changed),
  and the watchdog debug event 7208 (queue skipped).
- The full contract is `specs/240-idle-close-emulator/contracts/api.md`.
## Legacy / removed (don't be misled by old specs)

- **Actions** as a first-class data model were **removed (spec 039)** and replaced with **Primitive
  Actions**. Old specs (017, 021, 028, parts of 016) describe the former model.
- **Triggers UI** was **deleted (spec 020)**. Trigger *evaluation* lives on internally; the API
  endpoints remain. There is no trigger-authoring page.
- **Orphaned dead code** (present but not routed, deletion candidates):
  `web-ui/src/pages/TriggersPage.tsx`, `web-ui/src/services/triggers.ts`,
  `web-ui/src/components/TriggerPicker.tsx`.

## Where to look next

- Current behaviour of a feature → this file, then the relevant code under `src/`.
- Why a feature was built a certain way → its `specs/NNN-*/spec.md` (check the `Status` line first;
  see [`specs/STATUS.md`](../specs/STATUS.md)).
- Quality gates and the upkeep rules for this document → `.specify/memory/constitution.md`.
