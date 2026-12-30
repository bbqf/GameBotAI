# Changelog

All notable changes to this project will be documented in this file.

## [Unreleased]

### Added
- Queues: GameBot now closes the emulator of a queue during a long idle time and starts it again for the due task (feature 240). It applies to a queue with "pause when idle" on, when the next task is more than 20 minutes away. **This is on by default after the update.** To turn it off, send `PUT /api/emulators/idle-close` with `{ "idleCloseMinutes": 0 }`. After a start, GameBot brings the game to the front and waits up to 60 seconds. When the emulator does not start, the tasks wait, GameBot tries again every 10 minutes, and sends one "recovery failed" alert. A closed emulator is not a device fault. New routes: `GET` and `PUT /api/emulators/idle-close`. New API fields: `health.emulatorClosed` of a queue and `deviceLiveness` of the queue monitor. New service log events 1180 to 1184. The patch version is now 1.13.19.

### Security
- Web UI: three development packages with known denial-of-service problems now use a corrected version: `minimatch` 11.0.31 (GHSA-p9q2-3w37-w9wr), `parse5` 8.1.1 (GHSA-wp8c-jm64-5g84), and `semver` 6.3.2 (GHSA-rfgr-cjwv-66j6). Only the build and test tools use these packages, so the installed application does not change. The patch version is now 1.13.18.

### Fixed
- Queues: "Up next" now keeps each due item until it starts, in the order of the run (feature 239). Before, a due item could leave the list while it still waited.
- Web UI: each tab, sub-tab, and Settings entry now opens its main view. Before, a tab could show the last detail page again. Also, an old item address (for example `/commands/<id>/edit`) no longer opens the item again on a reload after a tab click, and a tab click now leaves the "Not Found" page of the old Triggers address (feature 239).
- Web UI: a move to another page no longer loses edits that are not saved. The page asks first.
- Queues: a device whose capture stays fully transparent for minutes now counts as a device fault. Before, each step failed with `capture_transparent`, but the device stayed `live`, so the queue started the next entry on the same device and nothing recovered it. Now, a step that fails with `capture_transparent` makes the device `not_live` with the new reason `capture_transparent`, until the capture loop gives normal captures for longer than the new option `Service:DeviceLiveness:TransparentClearMs` (default 60000 ms, range 0 to 600000; 0 turns the rule off). The queue holds its firings, writes the fault entry, sends the "device not live" alert, and starts the device recovery, as for `capture_stalled`. A new capture loop ends the fault. A `WaitForImage` step records no fault. New log event 1178. The reason `capture_transparent` is in the `reason` enum of the session health and the queue health. Closes #483 (feature 238). The patch version is now 1.13.16.
- Queues: a restart by the device watchdog no longer starts the queue schedule from the beginning. The restart now keeps the resume state file and reads it, so a once-per-run entry that is done, a time-of-day entry that fired today, a booking, and the relative timer anchor stay as they were. Also, a service stop now waits for the queue runs to end (up to the host shutdown time limit), so each run writes its end entry and its last resume state, and the queues with the resume option start again after the service start. New log events 7320 to 7322; the resume log events 7310 to 7316 now show the start mode (feature 237). The patch version is now 1.13.15.
- Queues: a restart of the device watchdog no longer leaves the queue stopped with no alert when the emulator start fails. A restart that the watchdog starts now tries the emulator start again, up to the new setting `GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_ATTEMPTS` (default 3), with a wait of `GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_RETRY_DELAY_MS` (default 60000 ms) between two attempts. The queue stays Running during the attempts. When all attempts fail, GameBot sends the "recovery failed" alert, and the queue stops. Also, the run log of a watchdog stop now says "stopped by the device watchdog" (new stop reason `StoppedByWatchdog`), and not "stopped manually". The watchdog does not restart a run that still starts its emulator (feature 235, issue 474). The patch version is now 1.13.13.
- Emulators: a delete after the account backup failed with "The emulator tool gave an error." and left a half-removed instance. The backup started the instance again for the root restore. `isrunning` gave "stop" while the instance booted or just after `quit`, but the VM process still held the disk files, so `remove` removed only a part. A stop now also stops an instance that still boots, and waits until `list2` shows no process for it. A delete runs `remove` only after that, and tries it up to 3 times. Also, a new emulator with the recommended settings opened a borderless window with a wrong size at its first start, which also broke the windows of the other emulators, and Android stopped at 50%. `ldconsole modify --resolution` writes -1 into the window size keys (`basicSettings.width`, `height`, `realWidth`, `realHeigh`), and the emulators that work have 0. GameBot now sets these keys back to 0 after each resolution change (feature 234). The patch version is now 1.13.12.
- Emulators: **New emulator** showed "Create: failed. The emulator tool gave an error.", but the emulator was made. LDPlayer 9 gives the index of the new instance as the exit code of `add` and `copy`, and GameBot read this as an error. GameBot now finds the new instance in the instance list and does not use the exit code. Also, a new LDPlayer instance has ADB debugging off, so GameBot could not reach it: a delete of such an instance waited 5 minutes for the backup and then failed. GameBot now turns ADB debugging on for a new instance, and before each start of a stopped instance (feature 234). The patch version is now 1.13.11.
- Sequences: a condition that reads the screen (`imageVisible`, `ocrText`) no longer fails with `stale_frame` at once when the newest frame is old. The leaf now asks the capture loop for a new capture and waits up to the new option `Service:DeviceLiveness:StaleFrameWaitMs` (default 10000 ms, range 0 to 60000) for a usable frame. A frame that the gate refused is never used for a result, so a negated leaf is never true on a stale frame. When no new frame comes, the step fails with `stale_frame` and the text now shows the wait and the option. When a check waited, the execution log shows `frameWaitMs` and `frameWaitLimitMs` in the operand result, and the `imageVisible` log line shows `waitMs=` (feature 234, issue 465). The patch version is now 1.13.9.
- OCR: the parser `hh:mm:ss-lenient` now reads a 9-character countdown by position (`007227317` gives 00:22:31, not the 1 h fallback) and reads an `N` at a digit position as `0` (`ON207:41` gives 00:07:41) (feature 233, issue 463). The new rules apply only when no other rule gives a value, so each value of today stays the same. Garbled reads such as `012918737)` and `OORI8AT8)` stay unread. The parser `hh:mm:ss` and the raw OCR text do not change. The patch version is now 1.13.8.
- Game install: **Install without Google** failed with "The selected files do not belong together" for Puzzles & Survival. GameBot read the `compileSdkVersion` of the base file as its `versionCodeMajor`, so the version of the base file did not agree with the version of its split files. GameBot now reads the correct attribute. The full error text in **Details** is no longer cut off, and the emulator list on the Game install page now has the check box row style. The patch version is now 1.13.6.
- Account backups: a click on **Restore** in the backup list seemed to do nothing. The restore dialog, the progress and the errors opened at the top of the page, out of view. The restore dialog is now a pop-up window in the middle of the screen, and the page scrolls the progress and the errors into view. The patch version is now 1.13.5.

### Changed
- Queues (feature 239): a running queue with no due work shows the status **Idle**, and the status filter has this value. A pause by the failure policy shows "Paused after failures" and the action **Resume**.
- Monitor (feature 239): the list shows the activity of each session with its queue name. The mark "Queue check failed" replaces the Device column.
- Queues (feature 239): the Device value of a running queue opens the monitor of its emulator, and the back arrow opens the queue again.
- Authoring (feature 239): the sub-tabs have the order Sequences, Commands, Games, Images, Backup & Restore.
- API (feature 239): the queue monitor has `hasDueWork` and `sessionId`, and a running queue has `failurePolicyPaused`.
- **Version**: the patch version is now 1.13.17.

### Added
- GameBot can manage the emulators (feature 234). The new page "Emulators" (Settings on the desktop, More on the phone) lists the emulator instances with their state, their settings, and the queues that use them.
  - **Settings**: change the resolution, DPI, CPU cores, memory, frame rate, lock window, auto rotate, and root for one emulator. GameBot checks the values, asks before it restarts a running emulator, writes the values, reads them again to check them, and starts the emulator again. An emulator that a queue, an account backup, or an install uses is not changed.
  - **Recommended settings**: the page shows which emulators do not use the recommended settings (default 540 x 960, 240 DPI, 4 CPU cores, 4096 MB, 30 FPS). You can change the recommended settings and apply them to all emulators with one click, one emulator at a time.
  - **Start, stop, create, copy, delete**: start and stop an emulator from the list. Create a new emulator, or copy an emulator that is stopped (the copy gets a new identity). Delete an emulator after a confirmation; GameBot first backs up the game account (feature 231), and a failed backup stops the delete. A queue that uses the emulator stops the delete.
  - **Alerts**: a failed change writes a log entry of the new kind `emulator` and sends an alert to the notification targets.
  - **Changed**: the Settings tab has a side navigation with two groups ("Emulators and games" and "System"), and the More page has the same groups. The Settings tab opens Emulators first. The Game install page accepts the address parameter `instanceIndex`.
  - **Changed (inside)**: the service uses an emulator type only through one provider contract. LDPlayer is the first type, so a new type needs no change in the service.
  - **Not changed**: GameBot never shows the identity values (IMEI and others) in the API or the logs.
  - **Version**: the patch version is now 1.13.10.
- GameBot can back up and restore game accounts (feature 231). The new page "Account backups" (Settings on the desktop, More on the phone) backs up the login data of the game account on one LDPlayer emulator, and restores it on the same or a different emulator. The Games page has a **Backups** action in the row menu of each game that GameBot can back up.
  - **Puzzles & Survival**: GameBot knows the account files of the game (`com.global.ztmslg`). A gamepack can give the account files of other games with the new optional member `games[].accountData` (see `docs/gamepacks.md`, "Account data of a game").
  - **Root access**: GameBot needs root access to read the private game files. When root access is off, GameBot asks each time before it turns root access on. It restarts the emulator, does the operation, sets root access back to off, and restarts the emulator again. After a crash, GameBot sets root access back when the service starts.
  - **Restore**: the restore replaces the account on the target emulator. GameBot keeps no copy of the old account; the dialog warns you and offers **Back up first**. When a write fails, GameBot puts the old files back.
  - **Manage**: rename a backup, add a note, delete it, download it as a `.gbaccount.zip` file (with a warning, because the file gives access to the account), and import it on a different GameBot computer.
  - **Execution logs**: the standard log has the new kind `account-backup`. The entries have no file contents.
  - **Not changed**: GameBot never makes a backup or a restore by itself. A queue cannot start on an emulator during a backup or a restore.
  - **Version**: the patch version is now 1.13.4.
- GameBot can install a game on the LDPlayer emulators. The new page "Game install" (Settings on the desktop, More on the phone) is a wizard: select the game and one or more emulators, then click **Install the game**. The Games page has an **Install** action on each game with a package name. An emulator that is not running starts first.
  - **Google Play** (the main path): GameBot opens the Play Store page of the game and taps Install. When no Google account is signed in, the wizard shows the live emulator screen and waits until you sign in. After the install, the game updates itself from Google Play. GameBot keeps no Google credentials. When the Play Store is not in English and GameBot cannot find the button, the install stops with a clear message.
  - **Install without Google**: GameBot gets the newest game file from APKPure. It compares the signing certificate of the file with the trusted fingerprints of the game. When the fingerprint is missing or different, the wizard shows a warning and installs only when you accept the risk. A game installed this way does not update itself. Use the **Update** action.
  - **Advanced** (closed by default): install `.apk`, `.apkm`, or `.xapk` files from the package folder of the service computer (new setting `GAMEBOT_PACKAGES_DIR`, default `<data>\packages`), or from a saved HTTPS source.
  - **Gamepacks**: the gamepack file has the new optional member `games` (the trusted certificate fingerprints of a game), and the catalog index has the new optional member `gamePackages`. A fingerprint is trusted when the gamepack has a valid signature or came from the catalog. A removal of a gamepack removes its fingerprints.
  - **Execution logs**: the standard log has the new kind `install`, with the filter "Install". `GET /api/execution-logs/standard` has the query parameter `kind`.
  - **Changed**: the Settings sub-tab bar has 7 tabs. In a narrow desktop window (769 px), the bar scrolls and the page does not scroll sideways.
  - **Not changed**: GameBot never removes a game or its data. A queue cannot start on an emulator during an install. There is no automatic install and no background update check.
  - **Version**: the patch version is now 1.13.3.

### Changed
- OCR: the parser `hh:mm:ss-lenient` reads `O` and `o` as `0`, and `I`, `l`, and `|` as `1`, at each digit position of the 8-character rule and of the 9-character windows (`OIE22E26` gives 01:22:26). The parser did this before; the rule is now in the API description and the docs, and tests lock it. Other letters, for example `D`, `n`, `Q`, `E`, and `S`, stay letters, so `OIE2DE22` and `(Onm22m49` stay unread (feature 236, issue 480).
  - **Version**: the patch version is now 1.13.14.
- The service uses much less memory when it is idle. Before this change, an installed service with 100,000 execution logs used about 4.4 GB of private memory after 2 days with no work.
  - **Change**: the execution log store keeps only a small summary of each log in memory (about 350 bytes) and reads the full log from disk when the page, a subtree, or a detail needs it. The standard log store does not copy its full list on each write. The service uses the workstation garbage collector.
  - **Change**: the background screen capture of a session pauses after 60 s with no frame request and no sequence run. A sequence run, an open step-through, or a frame request starts it again. The first frame after a pause has a short delay. The setting `GAMEBOT_CAPTURE_IDLE_STOP_SECONDS` sets the idle time (default 60, 0 turns the pause off).
  - **Added**: `GET /api/metrics/memory` gives the memory use of the service, the number of log items in memory, and the number of active and paused capture loops. It needs a login. `/health` does not show these values.
  - **Not changed**: the log API, the filters, the sort, the web UI, the retention, and the log files on disk.
  - **Version**: the patch version is now 1.13.2.

### Added
- The execution log has two levels (#461). The standard log is always on. It has one entry for each sequence run, with the start time, the end time, the result, and the last error message of a failed run. The Execution logs page shows the runs in one group for each queue. The phone shows the standard log too.
  - **Changed on purpose**: the verbose log is the earlier execution log. It is off by default. The checkbox "Verbose log" on the Execution logs page turns it on or off for new runs. The desktop has the tabs Standard and Verbose.
  - **Added**: `GET /api/execution-logs/standard`, `GET /api/execution-logs/settings`, and `PUT /api/execution-logs/settings`. The standard entries are in `<data>/standard-logs/`.
  - **Not changed**: the retention period and the cleanup. They apply to both logs.
  - **Version**: the patch version is now 1.13.1.

### Fixed
- The `hh:mm:ss-lenient` OCR parser first removes all white space from the OCR text. For example, `701: 24:27` gives 01:24:27, not the fallback (#454). Before this change, the parser removed white space only at the two ends, so a space inside the text made the lenient rules fail.
  - **Changed on purpose**: `2158: 20` gives 21:58:20, and `03200: 27` gives 03:00:27. Before this change, they gave no value.
  - **Not changed**: the parser `hh:mm:ss` and the raw OCR text in answers, traces, and messages.
  - **Version**: the minor version is now 1.13.0.
- A resume after a service restart does not run again the work that is done. Before this change, each restart started the queue again with an empty schedule, so each time-of-day timer whose time was earlier today fired again, the once-per-run pass ran again, and all bookings were lost. This cost 20 to 30 minutes of emulator time for each restart.
  - **Change**: the run saves its schedule state in `<data>/queue-resume-state/<queueId>.json`. A resume restores the state: done time-of-day, relative-offset, and once-per-run work does not run again, and pending bookings, daily retries, live schedules, and run-next requests stay. Work that is due fires one time, and the at-queue-start entries run again. When the file is missing or damaged, the run records decide: a time-of-day entry that ended with `success` or `goalReached` today, and a once-per-run entry that ended that way in the last 60 minutes, count as done. The log has one line for each skipped entry (events 7310 to 7316).
  - **Added**: the setting `GAMEBOT_QUEUE_RESUME_FALLBACK_WINDOW_MINUTES` (0 to 1440, default 60; 0 turns off the once-per-run rule of the fallback).
  - **Not changed**: a manual start, the REST API, and the web UI. A manual start does not read the saved state.
  - **Version**: the patch version is now 1.12.64.
- A `commandStepOutcome` condition with `expectedState: image_detected` reads true for a `WaitForImage` step that found its image. Before this change, it always read false, because the state map held `executed` for such a step. A sequence that used the condition to stop a failure step then failed the run and booked a retry (#457).
  - **Change**: a `WaitForImage` step with the status `executed` and the reason `image_detected` gives the state `image_detected`. The API description of `expectedState` and `docs/architecture.md` list the states of each command step type.
  - **Not changed**: the command step status, the dispatch classification, `requireDispatch`, the retry booking, the execution log, and the allowed state names.
  - **Version**: the patch version is now 1.12.63.
- The condition trace shows operand results for all nodes of a run (#453, reopened after the fix of feature 223).
  - **Change**: the subtree command node with a linked child entry keeps the `conditionTrace` of its step, so a `requireDispatch` failure node shows the operand results of its guard. An If step and a conditional Break step now collect the operand results of their condition. Their `conditionTrace` has `selectedBranch` `true`, `false`, or `error`.
  - **Not changed**: the step messages, the frame rules, the conditions of while-Loop and `repeatUntil`, and the web UI.
  - **Version**: the patch version is now 1.12.62.
- A guard with `imageVisible` or `ocrText` after a step reads a frame from after the end of that step. Before this change, a frame that was fresh by age but older than the end of the previous step could read as "image absent", and a `requireDispatch` step failed the run (#453).
  - **Change**: the frame gate has a not-before time. It is the end of the previous step, or the start of the run. The guard waits for a newer frame, for not more than the existing limit, or fails with `stale_frame`. An `imageVisible` check that gets no frame in a run with a frame gate also fails with `stale_frame`.
  - **Added**: the `conditionTrace` of a step guard has one operand result for each evaluated leaf (`operandType`, `targetRef`, `expectedState`, `threshold`, `negate`, `rawResult`, `result`; for `imageVisible` also `score`, `captureId`, `frameAgeMs`; for `ocrText` also `readText`, `ocrConfidence`, `captureId`, `frameAgeMs`). The `ocrText` log line shows the confidence.
  - **Not changed**: template matching, thresholds, the OCR engine, `WaitForImage` passes, and the step messages.
  - **Version**: the patch version is now 1.12.61.
- A `commandOutcome` condition on a step that did not run reads as `not_executed` and matches no state. A step does not run when a Break ended the loop iteration first, when its If branch did not run, or when its loop has zero iterations. Before this change, the guarded step failed with "reference is unavailable" (#450).
  - **Not changed**: save and `dryRun` validation. An unknown `stepRef` still fails the run.
  - **Version**: the patch version is now 1.12.59.
- The `hh:mm:ss-lenient` OCR parser reads 3 or 4 digits before the last colon as hours and minutes. For example, `0156:11` gives 01:56:11 and `mmO300:26` gives 03:00:26. The parser never gives a value with a minute field above 59. For example, `03200: 27` and `2158: 20` stay unread, so the booking uses its fallback (#447).
  - **Not changed**: the parser `hh:mm:ss`.
  - **Version**: the patch version is now 1.12.58.
- The contract test shards are balanced again. The `Alerts`, `Quiz`, `GamepackSeed` and `GamepackTakeOver` tests move to `contract-1`, and the `OcrText` tests move to `contract-3`. Before this change, `contract-5` and `contract-6` were above the time limit of the shard check. This change was on the branch of #444 but came after the merge of PR #445.
  - **Version**: the patch version is now 1.12.57.
- The `hh:mm:ss-lenient` OCR parser reads a countdown where OCR reads a colon as a digit, where one character that is not a letter or a digit is at an end, and where one more digit is before the hours. For example, `01206722)` gives 01:06:22 and `901:47:53` gives 01:47:53. The read `01=06:22` now gives 01:06:22, not 00:06:22 (#444).
  - **Version**: the patch version is now 1.12.56.

### Added
- The `hh:mm:ss-lenient` OCR parser reads a countdown whose colons OCR reads as `7` (for example `00721720)` gives 00:21:20). Use it with the new `parser` field of `ocrOffset`, with the `ocrText` condition, and with `POST /api/ocr/read` (#442).
  - **Not changed**: the parser `hh:mm:ss` and the default of each place.
  - **Version**: the patch version is now 1.12.55.

### Fixed
- Step log of a sequence run that ends early (218-cancelled-run-step-log)
  - **Change**: a run that ends at its time limit, by a stop, or by an exception keeps the step nodes, the step ids, and the condition traces of the steps that ended before the end. This is true in the own subtree of the run and in the queue segment. A loop that was in progress shows a failed record with the passes that started.
  - **Not changed**: the root message, the time limit, and the log of runs that end normally.
  - **Version**: the patch version is now 1.12.54.
- Flaky test of the cancelled sequence log entry
  - **Change**: the integration test `CancelledRunClosesItsEntryInsteadOfLeavingItRunning` cancelled the run after a fixed 200 ms. On a slow CI machine, the cancel came before the run opened its log entry, and the test failed. Now the test cancels the run only after the entry is in the log.
  - **Not changed**: the product code.
  - **Version**: the patch version is now 1.12.53.

### Changed
- Running queue edits save at once and apply by themselves (217-running-edit-auto-apply)
  - **Change**: the template editor of a running queue saves each edit to the linked template with no click. A switch, an order change, an add, or a remove saves at once. A text, number, or time field saves 800 ms after the last input. The button "Save to template" is gone. The card shows "Saving…", "All changes saved.", or the error with "Try again". The page asks before it leaves with a failed save. The service applies the saved changes to the running queue at the next point between two sequences, with no pause by the operator. Many saves give one apply. The notice says "Changes apply after the current sequence.", then "N changes applied to the running queue." for 10 seconds. The phone shows the same notice. The manual review stays for a template that needs an upgrade and for a failed apply.
  - **API**: `GET /api/queues/{id}/template-diff` has the new object `autoApply`. `POST /api/queue-templates` and `POST /api/queue-templates/{id}/upgrade` ask for an automatic apply on each running queue that links to the template. The apply lock of a manual apply makes the automatic apply wait.
  - **Not changed**: `POST /api/queues/{id}/apply-template`, `pause`, and `resume`.
  - **Version**: the patch version is now 1.12.52.

### Added
- Clear the alert list (216-clear-alert-events)
  - **Change**: the Alerts page has the button "Clear list". A confirm dialog shows the count of all alert events. "Clear" removes all events from the list and from the disk. The new API is `DELETE /api/alerts/events`. It gives the count of removed events.
  - **Not changed**: the messages that Telegram gets, the targets, the levels, and the retention.
  - **Version**: the patch version is now 1.12.51.

### Added
- Alerts event stream (215-alerts-event-stream)
  - **Change**: the Alerts top tab shows a table of each alert message that the notification worker decides to send: run results, device alerts, and notify texts. The table also has the messages when no Telegram target exists. A repeated failure is not recorded, the same as for a Telegram target. The table has the columns Time, Status, Queue, Sequence, and Text. It updates every 5 seconds, has 25 rows on each page, and has a filter for each column and a sort on each header. The phone shows two-line rows with one filter field. The events are in JSON Lines day files in `<data>\alert-events`. The execution log retention cleanup removes old events with the same policy. The new API is `GET /api/alerts/events`, with server-side sort, filter, and pages.
  - **Web UI**: the old Alerts page with the targets is now "Alert settings" under Settings (desktop) and More (phone). It keeps the address `/notifications`. `ListView` has optional sort headers.
  - **Not changed**: the messages that Telegram gets, the targets, and the levels.
  - **Version**: the patch version is now 1.12.50.

### Added
- Run outcome "goal reached" (214-goal-reached-outcome, closes #434)
  - **Change**: a new sequence step `goal-reached` ends the run at once with the fourth run outcome `goalReached`. The step has a required text (at most 1000 characters) with the placeholders `{{name}}` and `{{step.<stepRef>.matchedImageId}}`. A goal is not a success and not a failure. The run statistics have `goalReachedCount`, `lastGoalReachedAt`, and `lastGoalMessage`. The cycle entries, the `lastRun` condition (`status: goalReached`), and the execution log (`finalStatus` `goalReached`, step outcome `goal_reached`) have the new value. At the levels `failure` and `successAndFailure`, a queue sends the blue message `<queue> : <sequence> : 🔵 goal reached : <text>`. A goal does not change the failure streaks, sends no "recovered" message, and does not count for the failure policy or the daily retry. A dry run and a step-through end at the step.
  - **Web UI**: the sequence editor has the button "Goal reached". The execution log has the blue chip "Goal reached" and a status filter option.
  - **Not changed**: the meaning of `success`, `failure`, and `cancelled`. Old statistics files and old execution logs load with no change.
  - **Version**: the patch version is now 1.12.49.

### Fixed
- Old execution logs did not go away (213-log-retention-cleanup-fix)
  - **Change**: the retention cleanup decides the age from the time of the entry and the current retention period. An entry with an old time is deleted in the next cycle, also when its stored end date is far away. An entry with the status "running" stays. The cleanup also deletes old broken `.json` files and old `.tmp` files in the log folder. When a file delete fails, the entry stays and the next cycle tries again. The service writes the log lines 7104 (removed files) and 7105 (failed deletes). At the start of a test run, the integration tests delete the data folders in `%TEMP%\GameBotTests` of test processes that stopped, and the folders that are older than one day. Nothing runs when the test process stops, so the coverage collector can write its data.
  - **Not changed**: the API and the format of the stored data. `RetentionExpiresUtc` stays in the JSON file, but the cleanup does not use it.
  - **Version**: the patch version is now 1.12.48.

### Added
- Move the Settings pages to the shared UI components (212-settings-pages-shared-ui)
  - **Change**: Execution logs has a filter bar (name, Status, Origin, time, and the time display), 56 px run rows, 48 px step rows with an indent, status chips, and chevron buttons. Configuration has the cards Connection, Parameters, and Policy files. A parameter is a list row, and "Edit <name>" opens a side panel that changes one value. A value from the environment is read-only (lock). The "Apply All" button is removed. Gamepacks is a list with one main action per row ("Update" or "Install"), a menu with the other versions and "Show changes", switches for the install options, and a catalog form card. Update has a key-value card, header actions (footer bar on the phone), a list for the release notes, and the shared confirm dialog. Execution has the cards Session, Run a command, and Run a sequence. A click on a session row selects its game and device. The "SessionId" field is removed. The extra white card around the five pages is removed.
  - **Web UI**: the new parts are `ConfigEditPanel`, `InfoDialog`, the `lock` icon, and `pages/settingsText.ts`. The old inline value inputs, the text glyph icons, the collapsible bars, the own confirm dialog, and the unused CSS are removed.
  - **Not changed**: the API and the stored data. A configuration update sends one key.
  - **Version**: the patch version is now 1.12.45.
- Move the fields of the step side panels to the shared UI components (211-step-panel-fields)
  - **Change**: each field of "Edit if", "Edit loop", "Edit break", and "Edit step" has a label above it. The raw values have readable texts, for example "Image shows", "Result of a step", "Ran", and "Not found". NOT is a switch with a help text. "Expected result", "Operator" (=, ≠, >, <), and "Stop the loop" are segmented controls. "Step" is a select of the steps before the edited step ("Step 2 · Wait for image: toast"); a stored value that is not in the list stays. A count loop has "Repeat count". A while or repeat-until loop has the sections "Condition" and "Limit", "Maximum repeats", and the switch "Continue at the maximum". The break panel uses the shared condition fields. "Minimum similarity" is full width. The wait step labels are "Image", "Minimum similarity", and "Timeout (ms)". The rows show the same state names in lower case. The image field looks like a select (40 px, name on the left, arrow on the right).
  - **Web UI**: `SegmentedControl` accepts an empty value (no option selected), an option `ariaLabel`, and `testId`; `Toggle` has `testId`. The new parts are `conditionText.ts` and `conditionSteps.ts` (`ConditionStepsContext`). The old badges, the old break fields, and the old CSS of the loop header and the break row are removed.
  - **Not changed**: the API, the stored data, and the payloads.
  - **Version**: the patch version is now 1.12.44.
- Move the queue detail and edit pages to the shared UI components (210-queue-detail-shared-ui)
  - **Change**: a queue opens as a detail page. The header has the state chip, "Settings", "Start" (or "Pause" and "Stop"), and a menu (Duplicate, Reload from template, Unlink game, Delete). The page has the cards "Now running" (a running queue), "Sequences", "Queue", and "Template". The five groups are titled sections of 56 px rows with a switch, a detail line, Run next, Edit, and a menu (Move to a group, Remove). "Edit" opens the entry in the side panel with Cancel and Apply. The settings are a form page ("Settings" and "New queue") with the cards General, Run, and Emulator instance and recovery, switches, and a footer bar. The phone queue detail and entry page use the same cards, the app bar back arrow, and footer bars.
  - **Web UI**: the new parts are `QueueDetail`, `QueueSettingsPage`, `QueueSummaryCard`, `NowRunningCard`, `EntryEditPanel`, and the helpers `queueSummary`. The old inline form, the badges, the gear button, the text back buttons, and the old template buttons are removed.
  - **Not changed**: the API, the stored data, and the payloads.
  - **Version**: the patch version is now 1.12.43.
- Move the Images and Backup & Restore pages to the shared UI components (209-images-backup-shared-ui)
  - **Change**: the Images list uses the shared list with a filter bar, a 40 px thumbnail column, Open, and a menu with Delete. "Upload image" opens a "New image" form page with the cards "Upload a file" and "Capture from emulator". The image detail page has a grid with the cards Preview, Details, Replace image, and Detect, and Delete uses the shared dialog. Backup & Restore has the modes Backup and Restore, checkbox lists with "Select all", footer bars, and the shared restore dialog.
  - **Web UI**: the new parts are `SegmentedControl` and `CheckboxList`, the row thumbnail style `.ui-thumb`, and the page `NewImagePage`. `ImageThumbnail` shows the `image` icon in its placeholder. The capture component uses the shared buttons. `window.confirm`, the old table, and the inline restore dialog are removed.
  - **Not changed**: the API, the stored data, and the payloads.
  - **Version**: the patch version is now 1.12.42.
- Add the new step editor for Sequences and the command form (208-step-editor-shared-ui)
  - **Change**: each step is one 56 px row with a handle, a number, a type icon, a title, a detail line, and the icon buttons Edit and Duplicate and a menu (Move up, Move down, Delete). A loop or an if is a block with a colored left border and indented child steps. Edit opens a 480 px side panel with a draft, Cancel, and Apply. Delete asks first with the shared dialog. The command form uses the same rows and opens its step panels in the side panel.
  - **Web UI**: the new parts are `StepRow`, `StepBlock`, `StepEditorPanel`, the tree helper `stepTree`, and the step summaries. The block color tokens and the icons `loop`, `branch`, `tap`, `timer`, and `image` are new. The inline step editors, the text buttons in rows, and `window.confirm` are removed.
  - **Not changed**: the API, the stored data, and the payloads of sequences and commands.
  - **Version**: the patch version is now 1.12.41.
- Move the Sequences list, form page, and delete to the shared UI components (207-sequences-shared-ui)
  - **Change**: the Sequences list uses the shared list with a filter bar, the columns Name, Options (360 px), and Steps (96 px), Edit, and a menu with Delete. The create form and the edit form are now one form page with a back arrow, "Step through" in the page header, an 880 px card form, and a footer bar (Delete, Cancel, Save). Delete uses the shared dialog and shows the items that use the sequence after a 409 answer. The button is "Create sequence". The messages are shorter, for example "Sequence created.".
  - **Web UI**: `Button` has the new optional prop `ariaDescribedBy`, `useDeleteFlow` accepts the kind `sequence`, and `ui-form--wide` and `ui-muted` are new styles. The step rows and their editors do not change. The old table, the old modal, and the copy of the form are removed.
  - **Not changed**: the API, the stored data, and the payloads of create and update.
  - **Version**: the patch version is now 1.12.40.
- Move the Commands and Games pages to the shared UI components (206-commands-games-shared-ui)
  - **Change**: the Games and Commands lists use the shared list with a filter bar, Edit, and a menu with Delete. The Games list has the columns Name and Package name (320 px). The Commands list has the columns Name and Steps (96 px); the Game column is removed. A form page has a back arrow, a 720 px card form, and a footer bar (Delete, Cancel, Save). Delete uses the shared dialog and shows the items that use the target after a 409 answer. The buttons are "Create game" and "Create command". The messages are shorter, for example "Game created.".
  - **Web UI**: `ConfirmDialog` has the new optional prop `confirmDisabled`, `Button` has the new optional prop `ariaLabel`, and the new helpers are `useDeleteFlow` and `DeleteReferences`. `CommandForm` renders the footer bar and has the new props `onDelete` and `deleting`. The old table and modal styles of these pages are removed.
  - **Not changed**: the API and the stored data.
  - **Version**: the patch version is now 1.12.39.
- Move the app navigation to the UI guidelines (205-navigation-shared-ui)
  - **Change**: the desktop has one app bar with the brand "GameBot", 5 top tabs with icons (Queues, Monitor, Alerts, Authoring, Settings), and the connection state. Authoring and Settings have one row of sub-tabs. Settings holds Execution logs, Execution, Configuration, Gamepacks, and Update. The phone has a bottom bar with 4 icon tabs (Queues, Monitor, Alerts, More) and a More page with menu rows. A page that More lists has a back arrow to More.
  - **Web UI**: the new parts are `AppBar`, `SubTabs`, `MorePage`, the area `more`, and 8 icons. `Navigation`, `Nav`, and the More sheet are removed. The page titles are now "Monitor", "Alerts", and "Execution logs". The browser title is "GameBot".
  - **Not changed**: the API, the stored data, the area ids, and the addresses.
  - **Version**: the patch version is now 1.12.38.
- Move the Monitoring area to the shared UI components (204-monitoring-shared-ui)
  - **Change**: Monitoring uses the shared list and a detail page on the desktop and the phone. The detail page shows the live picture and a card with the session data. The emulator restart uses the shared confirmation dialog.
  - **Web UI**: the list has the columns Name, State (132 px), Device (120 px), Queue (220 px), and Sequence (260 px). `ConfirmDialog` has the new optional prop `details`.
  - **Not changed**: the API and the stored data.
  - **Version**: the patch version is now 1.12.37.
- Move the Notifications area to the shared UI components (203-notifications-shared-ui)
  - **Change**: the Notifications page uses the shared list, icon actions, and one Delete dialog. The target form opens in a side panel on the desktop and as a full page on the phone. The form shows an error under an empty Name or Chat ID.
  - **Web UI**: the new shared parts are `SidePanel`, `Toggle`, `SectionHeader`, the icon `send`, and the form field classes. The target list has the columns Name, Type (120 px), Enabled (132 px), Chat ID (200 px), Bot token (160 px), and Actions (148 px). The level list has the columns Queue and Level (240 px).
  - **Not changed**: the API, the stored data, and the other pages.
  - **Version**: the patch version is now 1.12.36.
- Add shared UI components and design tokens, and use them in the Queues list (202-ui-shared-components)
  - **Change**: the web UI uses one design for lists, buttons, icons, and status chips. The Queues list has fixed column widths and row heights on the desktop and the phone. Delete asks for confirmation in one dialog.
  - **Web UI**: the new folder `src/web-ui/src/components/ui/` has `Icon`, `Button`, `IconButton`, `PageHeader`, `StatusChip`, `ListView`, `RowActionMenu`, `FooterBar`, and `ConfirmDialog`. The desktop Queues list has the columns Name, Cycle (96 px), Status (132 px), Activity (320 px), and Actions (184 px), and rows of 56 px. Each row has Start (or Pause or Resume), Stop, Edit, and a menu with Duplicate and Delete. The phone list has rows of 64 px, one main icon, and a menu. The button "Create Queue" is now "Create queue".
  - **Theme**: the font is `Segoe UI` and the page loads no web font. The theme has new color, size, and radius variables. Buttons are flat, and a hover rule applies only to a pointer that can hover.
  - **Not changed**: the API, the stored data, the other pages, and the old `IconButton` and `StatusChip` of the other pages.
  - **Version**: the patch version is now 1.12.35.
- Add the device recovery option to the queue form (199-device-recovery-ui)
  - **Change**: the queue form has the option "Reboot the instance when the device is not live". When it is on, the form shows the wait before the first reboot (minutes), the maximum attempts (1 to 5), and the time between attempts (minutes). The form checks each value and shows a message at the field. A new queue has the option off, with the defaults 5, 2, and 3.
  - **API**: `PUT /api/queues/{id}` keeps the stored `deviceRecovery` when the member is absent. Only an explicit `null` clears it. `GET /api/queues` has the new member `deviceLiveness` (`live` or `not_live`) for a running queue, and `GET /api/sessions/monitoring` has `ownerQueueDeviceLiveness`.
  - **Running queue**: a saved change of `deviceRecovery` applies to a running queue within 1 minute, with no stop. The not-live episode keeps its attempt count.
  - **Web UI**: the edit view of a running queue has a device state line. The Monitoring list and header, the phone queue card, and the phone queue detail show a "Not live" mark.
  - **Fix**: a save from the web UI no longer clears `deviceRecovery`.
  - **Not changed**: the stored queue format, the rule of `POST /api/queues`, and the validation texts of feature 121.
  - **Perf note**: one queue file read each minute for each running queue. The web UI makes no new request.
  - **Version**: the patch version is now 1.12.31.
- Add the parameter condition (193-parameter-condition, #401, FR-046)
  - **Change**: the new sequence condition `parameter` compares the run value of a declared sequence parameter with a fixed value: `{ "type": "parameter", "name": "fighterBatch", "operator": "equals", "value": 0 }`. The operators are `equals`, `notEquals`, `greaterThan`, and `lessThan`. `negate` works as for the other conditions. The condition works in each condition slot and as a child of `all`, `any`, and `none`.
  - **Compare**: a `number` parameter compares as a whole number (also a `choice` parameter of the type `number`, and a number with a `pattern`: the compare uses the entered number). A `text` parameter (kinds `text`, `choice`, `image`) compares as text, ordinal and case-insensitive, with no trim.
  - **API**: the save, the update, the patch, and their `dryRun` refuse an unknown name (`unknown_condition_parameter`), an unknown operator, no value, a value that is not a string or a number, a value that is not a whole number for a `number` parameter (`invalid_condition_value`), and a multi-value parameter (`list_in_single_field`). A read returns `value` with the JSON kind that the author wrote. The OpenAPI document has the schema `ParameterCondition`.
  - **Run**: no run value fails the step with the parameter resolution failure. A run value that is not a whole number for a `number` parameter fails the step with `ParameterValueInvalid`. The execution log has one line for each evaluation, for example `parameter(name=fighterBatch, operator=equals, value=0) actual=0 compare=number`.
  - **Web UI**: the condition fields of the sequence editor have the kind `parameter`, with a select of the declared parameters, a select of the operators, and a value field.
  - **Not changed**: the other condition kinds, the `imageVisible` parameter behaviour, and stored sequences.
  - **Perf note**: no performance effect on other conditions. One evaluation is one lookup in the parameter scope and one compare.
  - **Version**: the patch version is now 1.12.25.
- Add the TextInput command step (192-text-input-step, #400)
  - **Change**: the new command step type `TextInput` types the full text of `textInput.text` into the input field that has the focus on the device. The text `250` types the three characters 2, 5, and 0, not the key code 250. The text can have only the printable ASCII characters from space to `~`, 1 to 500 characters.
  - **Parameter**: the `fieldTemplates` key `textInput.text` (one whole placeholder, for example `{{fighterBatch}}`) gives the text from a text or number parameter. An inline placeholder in `textInput.text` also works.
  - **Result**: the step outcome has `typedLength`. A text that the device cannot type gives `not_accepted` with `text_input_empty_text`, `text_input_too_long`, `text_input_unsupported_character`, or `text_input_not_accepted`. The execution log records the length, not the text.
  - **API**: `POST /api/commands` and `PATCH /api/commands/{id}` accept `"dryRun": true`. The service runs all save checks and stores nothing. A dry run reports an unknown placeholder in `textInput.text`.
  - **Web UI**: the command editor has the step type "Text Input", with "Use a parameter" for the text.
  - **Not changed**: the `KeyInput` step, the other templated fields, and the session input route.
  - **Perf note**: no performance effect on other steps. A number is one ADB command, the same as one `KeyInput` step.
  - **Version**: the patch version is now 1.12.24.

### Security
- Remove the vulnerable `minimatch` 9.x from the web UI tools (191-security-alerts-fix)
  - **Change**: an npm override (`"minimatch@9": "^11.0.1"` in `src/web-ui/package.json`) replaces `minimatch` 9.0.9 below `@typescript-eslint/typescript-estree` 7.18.0 with 11.x. This fixes GHSA-g3hv-75wg-m249 (Dependabot alert #79). `npm audit` in the web UI now reports 0 vulnerabilities (before: 6 moderate).
  - **Not changed**: the runtime dependencies of the web UI, the shipped web UI, the service, and the `minimatch` 3.1.5 copies. Lint, the tests, and the build give the same result as before.
  - **Test**: the leave guard tests in `PhoneEntryNavigation.test.tsx` now wait until the guard has undone the back step. Before, on a slow CI machine, the test could check the address too early.
  - **Perf note**: no performance effect.
  - **Version**: the patch version is now 1.12.23.

### Changed
- Run phase 2 of the spec-kit pipeline in a Sonnet sub-agent (tooling)
  - **Change**: after the design commit, the `speckit-pipeline` skill starts phase 2 (implement, commit, push, CI, PR) automatically in a new sub-agent with the Sonnet model and an empty context. Phase 2 always uses Sonnet, whatever model ran phase 1. The new input `--phase-2-here` tells the sub-agent to do the phase 2 work itself. A "phase 1 only" run, or a run with no Agent tool, still stops at the end of phase 1.
  - **resolve-github-issue**: the phase 1 sub-agent runs "phase 1 only", and the phase 2 sub-agent uses the Sonnet model with `--phase-2-here`. The resume path finds the next phase itself.
  - **Test fix**: two tests in `ConcurrentQueueRunTests` read `lastOutcome` from the monitor one time after the status changed to Stopped. The run leaves the registry a short time after that change, and in that time the monitor returns the running view with no `lastOutcome`. The tests now wait until the monitor reports that the run is not running.
  - **Not changed**: the product code and the steps of each phase.
  - **Version**: the patch version is now 1.12.34.
- Remove noise from the service traces (190-trace-noise-cleanup)
  - **Change**: the service does not write the "Slow image match" Warning. It came for almost each image-match evaluation and told of no fault. The "target not detected after N retry cycles" message of a PrimitiveTap step (event 6012) is now Debug, not Warning. The execution log records this normal result. Events 6002, 6006, and 6007 are removed, because no code wrote them.
  - **Not changed**: all other trace messages, the execution log, the image-match results, and the logging policy file.
  - **Perf note**: each image-match evaluation does one time measurement less and writes no console line.
  - **Version**: the patch version is now 1.12.22.
- Run the Before Each Run pass before each triggering firing (188-before-each-entry, #393)
  - **Change**: the Before Each Run entries now run immediately before each timed, live-scheduled, or self-rescheduled firing, also when several firings are due in one wake-up. Before this change, only the first firing of a wake-up got a pass. Thus a task that ends on a wrong screen does not make the next tasks of the same wake-up fail.
  - **Not changed**: the set of firings that get a pass, the template order of the entries, the failure accounting (each pass counts its own failures, and they are not fatal), the run log nodes, the liveness hold, and the queue monitor text. No new flag or template option. Stored templates load with no change.
  - **Perf note**: a wake-up with N triggering firings takes (N - 1) more passes. A wake-up with one firing does not change.
  - **Version**: the patch version is now 1.12.20.
- Enforce the trusted proxy setting when the sign-in function is on (187-single-user-auth)
  - **Change**: with the sign-in function on and `GAMEBOT_AUTH_TRUSTED_PROXIES` empty, the service trusts only the service machine (loopback address). It treats each other request as an internet request. Such a request needs a session, and the access token does not work in the home network.
  - **Log**: the startup log entry for this condition (event 18712) is now critical and tells the owner to set `GAMEBOT_AUTH_TRUSTED_PROXIES`.
  - **What to do**: if you use the sign-in function, set `GAMEBOT_AUTH_TRUSTED_PROXIES` to the address of the reverse proxy. Use `127.0.0.1,::1` for a gateway on the service machine.
  - **Docs**: `SECURITY.md`, `ENVIRONMENT.md`, `docs/internet-access.md`, and `docs/architecture.md` state the rule.
  - **Not changed**: with the sign-in function off, local and home network use works as before. With a trusted proxy set, all rules are the same as before.
  - **Version**: the patch version is now 1.12.19.

### Fixed
- A recovery reboot no longer stops the queue (201-fix-recovery-reboot-session, #416, B-047)
  - **Problem**: a recovery reboot (`deviceRecovery` `reboot-instance`) no longer stops the queue with 'emulator connection lost mid-run'. Before, the rebind of the recovery stopped the old session, and the bind of the new session failed because ADB did not list the device during the reboot. Before the next firing, the run loop tried one bind, the bind failed again, and the run ended. No second attempt started and no "recovery failed" alert was sent.
  - **Change**: the queue stays Running, holds its firings, and binds a new session when the device is available again (#416). While no session is bound, each held firing has the reason `transport_not_ready`. The first held firing of each sequence writes one failed entry `device_not_live: transport_not_ready`. The queue tries a bind before each firing and at each liveness check. One lock makes sure that a queue never has two sessions.
  - **Alerts and recovery**: while no session is bound, the liveness check continues. It sends the "device not live" alert, starts the next recovery attempt, and sends one "recovery failed" alert after the last attempt. `GET /api/queues/{id}` shows `health.deviceLiveness` with `reason` `transport_not_ready` and `recoveryState`.
  - **Logs**: the first failed bind of a period gives the warning 1145. The next failed binds give the debug line 1146. A bind that succeeds gives the warning 1131.
  - **Not changed**: a queue with `deviceRecovery` `none` (or no `deviceRecovery`) still ends its run with "emulator connection lost mid-run". The API schema, the `deviceRecovery` schema, the not-live rules, the manual start, and the stop are the same.
  - **Perf note**: a bind try runs only while no session is bound, at most one time for each liveness check and each firing.
  - **Also fixed**: a step-through step stays `running` until its execution log entry is final. Before, a client could read the state `idle` with no `executionLogId` in the history (a CI test failed on this race).
  - **Version**: the patch version is now 1.12.33.
- A reschedule-self Cancel step that runs has the status success in the execution log (200-fix-cancel-step-status, #414, B-046)
  - **Problem**: a `reschedule-self` step with the option `Cancel` removed the pending bookings of its sequence, but the execution log gave the step node the status `failure`. The status calculation did not know the outcome `cancelled`. A `Cancel` step that found no booking had the outcome `noop` and the status `skipped`.
  - **Change**: the execution log gives the status `success` to a `reschedule-self` step node with the outcome `cancelled`, and to a `reschedule-self` step node with the outcome `noop` and the option `Cancel` (no booking, no originating queue, or a queue run that is no longer active). The log calculates the status when it reads the log, so the logs stored before the fix also show it.
  - **Error**: an error during the cancel gives the step outcome `failed`, the message `cancel not performed: <error text>`, `removed` `false`, and the status `failure`. The run continues. Before, the error ended the run with the status `failure`. The service writes the warning 1137.
  - **Not changed**: the message text of a `Cancel` step that runs, the stored outcome, `actionOutcome`, `reasonCode`, the removal of bookings, the `commandOutcome` value of a `reschedule-self` step, and the status of the other options. A primitive or WaitForImage step that a stop cut off keeps the status `failure`.
  - **Perf note**: the option look-up runs only for a `reschedule-self` node with the outcome `noop`.
  - **Version**: the patch version is now 1.12.32.
- The execution log shows the newest runs of a running queue (198-fix-queue-log-children, #408, B-044)
  - **Problem**: after a service start, the list of execution logs did not show the new root entry of a queue run, and the newest sequence runs of the queue were not visible. The entries were on disk. The retention cleanup read the in-memory list, deleted the expired files, and then set the list to its first copy. It did this without the write lock, so each root or child entry that a queue wrote between the read and the set was lost from the list until the queue stopped or the service started again. The root of the run before the service update kept the status `running`, so it looked like a log that stopped.
  - **Change**: the retention cleanup holds the write lock for its full remove step. It removes the expired entries from the current list and deletes their files. No write during a cleanup is lost from the list.
  - **Start sweep**: one time at service start, each entry with the status `running` and a timestamp before the start of the service process gets the status `failure` and the summary `Queue '<name>' run ended when the service stopped.` (`Sequence '<name>' ...` for a sequence). The service writes the log line 7102 with the number of closed entries, or the warning 7103 when the sweep fails. The sweep runs also when the retention policy is off.
  - **API**: the OpenAPI description of `GET /api/execution-logs` and `GET /api/execution-logs/{id}/subtree` states the queue log rules: there is no limit on the number of children, the 24-hour rotation links the roots with `rotatedToExecutionId` and `rotatedFromExecutionId`, and the start sweep closes the `running` entries of an earlier service process.
  - **Not changed**: the response shapes of the execution log endpoints, the rotation rule, the delete rule, the file format, and the queue engine.
  - **Perf note**: a log write waits at most for the remove step of one cleanup. In production this is about 200 file deletes every 30 minutes, less than 1 s. The start sweep runs one time and writes only the `running` entries of an earlier process.
  - **Version**: the patch version is now 1.12.30.
- A step does not read a stale capture frame (197-fix-stale-capture-frame, #407, B-043)
  - **Problem**: after a capture time-out, the capture loop starts no capture for up to 60 s, and the frame in memory does not change. The steps of a run read this old frame with no age check. A `WaitForImage` step could end with `image_detected` on it, and a negated `imageVisible` condition could be true on it. The screenshot endpoint gave a new `X-Capture-Id` for each read of the same frame, so a probe could not see that the frame was old.
  - **Change**: each frame in memory has a frame id. After a failed capture, the same bytes again are a stale repeat: the frame keeps its id and its capture time, and the repeat is not a completed capture for `capture_stalled`. A frame is stale when it is a stale repeat or older than `max(FrameMaxAgeMs, 2 × capture interval)`. The new option `Service:DeviceLiveness:FrameMaxAgeMs` has the default 5000 and the minimum 1000. In a sequence run, a step gets no frame when the frame is stale. A `WaitForImage` pass on a stale frame does not end the wait. An `imageVisible` or `ocrText` read waits for a fresh frame, else the step fails with `stale_frame`.
  - **Log**: the `WaitForImage` step details and `detailAttributes` have `captureId`, `frameAgeMs`, `bestScore`, `passCount`, `stalePassCount`, and `staleReason`. Each `imageVisible` check writes `imageVisible(<id>) capture=<frameId> ageMs=<n> score=<s>`. The `ocrText` line ends with ` capture=<id> ageMs=<n>`, and a stale read has the reason `stale-frame`.
  - **API**: for a frame of the capture loop, `X-Capture-Id` of `GET /api/emulator/screenshot` is the frame id, so two calls on the same frame give the same id, and `POST /api/images/crop` accepts it. `X-Capture-Stale` is also `true` for an old frame or a stale repeat. The OpenAPI text says that the queue liveness watch runs every `QueueCheckIntervalMs`, also while a step runs.
  - **Not changed**: the `WaitForImage` outcome rule (a timeout stays `timeout_elapsed` with status `success`), triggers, `POST /api/images/detect`, a still screen with no failed capture, and the direct capture path of the screenshot endpoint.
  - **Perf note**: no measurable change on a fresh frame. A frame read does one subtraction and one compare. A condition read waits only on a stale frame, at most the effective limit.
  - **Version**: the patch version is now 1.12.29.
- A booked run uses the current parameter values of its template entry (196-fix-reschedule-params, #409)
  - **Problem**: a `reschedule-self` booking kept the parameter values of the run that made it (feature 116). After `apply-template` changed the values of the template entry, the pending bookings and each booking of their chain still used the old values. A value with a different type (for example `pns-troop-tier-max` in place of `0`) made each booked run fail, until a stop and a start of the queue.
  - **Change**: the entry layer of the scope has the key of its template entry. When a booking fires, the run loop finds the entry in the current run plan (also a disabled entry, and also after a key rename of a template upgrade), and the booked run uses the current values of the entry. This applies to all four booking registers, to the bookings of a run-next run, and to an at-queue-start entry that a liveness hold moved. No stop and start is necessary.
  - **Not changed**: the fire time, the register, and the `keep` rule of a booking. A booking of an entry that the apply removed, and a booking with no entry, use the kept scope as before. A template edit with no apply does not change a run. The run-next run itself keeps the values of the request (feature 184).
  - **Perf note**: each booking firing does one key lookup in the run plan and allocates one scope node. Not measurable.
  - **Version**: the patch version is now 1.12.28.
- The TextInput step types all characters (195-fix-text-input-chars, #404)
  - **Problem**: a `TextInput` step sent a number such as `250` as one ADB command. Many game input fields accepted only the first character of this burst and dropped some of the others (for example `20` or `2` in place of `250`). But the step result was `executed` with `typedLength` 3.
  - **Change**: the step sends one input command for each character, with a pause between two characters. A space stays key event 62. The new setting `GAMEBOT_TEXT_INPUT_CHAR_DELAY_MS` sets the pause (default 100 ms, range 0 to 2000, 0 = no pause). A change of the setting applies at run time. The fix applies to a literal text and to a text from a placeholder (`{{fighterBatch}}` or the `fieldTemplates` key `textInput.text`).
  - **Result**: `typedLength` counts the characters that the device accepted. The step stops at the first character that the device does not accept. Then the result is `not_accepted` with `text_input_not_accepted`. The ADB retries apply to each character, with no pause between two retries.
  - **Not changed**: the `KeyInput` step, the OCR endpoint, the placeholder resolution, the stored command format, and the web UI.
  - **Perf note**: a text of n characters takes n ADB commands and n - 1 pauses. For `250` with the default pause: 350 to 650 ms (before: 50 to 150 ms). No effect on other step types.
  - **Version**: the patch version is now 1.12.27.
- Turn on and repair the disabled tests (194-fix-disabled-tests)
  - **Tests turned on**: `WaitForImageCaptureLoopTests.StepTimesOutWhenImageNotOnScreen` and `ConcurrentQueueRunTests.ARunBlockedByTheSessionLimitRecordsAnActionableReason` had a `Skip` marker. Both pass now with no product change. `TextMatchEvaluatorImagePipelineTests.CropsRegionToExpectedPixelSize` was in comments. Its 2 log assertions tested a log entry that the evaluator no longer writes. A size assertion (the OCR image is at least 100 pixels wide) replaces them.
  - **Gamepack type check**: the type member check of a gamepack install found no problem when it ran before the first typed read in the process, because its JSON options had no type info resolver yet. Thus a bad type member could give 422 and not 400, and the result changed with the test order. The check now adds the default resolver first. A new unit test (`GamepackTypeCheckOrderTests`) covers it.
  - **Device recovery tests**: the wait of the device recovery tests now fails with a message that names the condition on a time-out. Before, the wait ended with no error, and the next assertion failed with an unclear message.
  - **CI**: the new job `web-ui-e2e` runs the 69 Playwright browser tests on each push that changes the web UI. `ci-gate` requires it. The new guard `scripts/ci/find-disabled-tests.ps1` runs in the `changes` job. A skip marker with no condition, a focus marker, or a test in comments fails the run.
  - **Not changed**: the API, the web UI, and stored data.
  - **Version**: the patch version is now 1.12.26.
- Resolve parameter placeholders in an inline WaitForImage step (186-fix-waitforimage-placeholder, #386)
  - **Cause**: `SequenceRunner` did not resolve `{{name}}` in the image field of an inline WaitForImage step. The step kept the text and ended with `image_unavailable`. The step log also had no `matchedImageId`.
  - **Fix**: the step now resolves the placeholder against the scope of the step before the wait. A multi-value placeholder works as `referenceImageIds`. An unknown name fails the step with the unresolved-parameter message, also in a dry run. `detailAttributes` of the step log now has `matchedImageId`.
  - **Not changed**: the `imageVisible` condition, steps with a literal image id, and the web UI.
  - **Version**: the patch version is now 1.12.16.
- Show the new picture after an image overwrite (182-revalidate-overwritten-image, #377)
  - **Cause**: `GET /api/images/{id}` had no `Cache-Control` and no `ETag`. The browser kept the old picture after `PUT /api/images/{id}`.
  - **Fix**: `GET /api/images/{id}` now sends `Cache-Control: no-cache` and a strong `ETag` that depends on the image bytes. A matching `If-None-Match` or `If-Modified-Since` gives 304 with no body. After an overwrite, the old ETag gives 200 with the new bytes.
  - **Docs**: the OpenAPI document and `docs/architecture.md` state the headers and the 304 answer.
  - **Not changed**: `PUT /api/images/{id}`, the 404 answer, other endpoints, and the web UI.
  - **Version**: the patch version is now 1.12.12.

### Added
- Smart scheduling of a queue (189-smart-scheduling)
  - **Queue setting**: "Smart scheduling" (default off) and "Window (minutes)" (default 15, 1 to 120). With smart scheduling on, a `reschedule-self` Timer booking moves to the earliest pending firing of a different sequence that is later than the requested time and not more than the window later. The two sequences then run in one wake-up. A booked time is never earlier than the requested time and never later than the requested time plus the window. The logs of 2026-11-06 to 2026-11-13 give 85 wake-ups for each queue-day. A window of 15 minutes gives an estimated 44% fewer.
  - **Running queue**: a saved change of the two settings applies to the next booking. A booking that exists keeps its time. The note of a running queue says "Settings apply at the next start. Smart scheduling applies to the next booking."
  - **Sequence setting**: "Ignore smart scheduling" (default off) for a time-critical sequence. Its bookings always keep the requested time.
  - **API**: `smartScheduling` and `smartSchedulingWindowMinutes` on the queue create, update, and response bodies, on the duplicate copy, and in the queue settings document. A window out of range gives `400 invalid_request`. `ignoreSmartScheduling` on the sequence routes (an absent member on `PUT` and `PATCH` keeps the stored value). The queue monitor has `smartScheduling` and, on a postponed item, `requestedAt`. All changes are additive.
  - **Log and monitor**: the step of a postponed booking shows `postponed from <requested> to the firing of '<target>' (smart scheduling, window <N> min)` and has the attributes `requestedFireAt`, `bookedFireAt`, `smartSchedulingTarget`, `smartSchedulingTargetKind`, and `smartSchedulingWindowMinutes`. The monitor shows the booked time, the reason `Rescheduled by a sequence, postponed from HH:mm (smart scheduling)`, and the header line `Smart scheduling: N min`. The schedule rows of the large screen and the phone show ` · postponed from HH:mm`.
  - **Not changed**: with smart scheduling off, the booked times, the execution order, and the log text are as before. Template Timer entries, live schedules, run-next requests, and the other `reschedule-self` options never move.
  - **Perf note**: one Timer booking reads one queue file and scans the pending firings of the run (approximately 20 to 40 items). The run loop, the poll, and `ComputeNextDue` do not change.
  - **Docs**: `docs/smart-scheduling.md` (user guide) and `docs/architecture.md`.
  - **Version**: the patch version is now 1.12.21.
- Single-owner passkey sign-in for use from the internet (187-single-user-auth)
  - **Sign-in function**: off by default (`GAMEBOT_AUTH_ENABLED`). While it is off, the service refuses each request from the internet with `403` `remote_access_refused` and writes a record that tells the owner how to turn the function on. Requests from the service machine and the home network work as before.
  - **Sign-in**: with the function on, a request needs a session. A session starts with a passkey sign-in at the public address (`GAMEBOT_AUTH_PUBLIC_ORIGIN`) and lasts 30 days after its last use. The access token (`GAMEBOT_AUTH_TOKEN`) then works only on the service machine and in the home network. One fixed `401` body hides the cause of each refusal.
  - **Registration**: the local command `GameBot.Service.exe auth new-code` makes a one-time code. A new device registers a passkey at `/register` with that code. The commands `auth list`, `auth remove <id>`, and `auth end-sessions` manage devices. No web endpoint makes a code.
  - **Proxy**: `GAMEBOT_AUTH_TRUSTED_PROXIES` names the reverse proxies (a proxy on a different host, or a gateway on the service machine). Each request from them is an internet request. The guide `docs/internet-access.md` has a Traefik example, an nginx example, and a mandatory check from a mobile network.
  - **Web UI**: a sign-in page, a registration page, and a "Sign-in devices" section in Configuration (rename, remove, sign out, sign out all devices).
  - **API**: `GET /api/auth/status`, the sign-in and registration calls, `POST /api/auth/sign-out`, `POST /api/auth/sessions/end-all`, and `GET|PATCH|DELETE /api/auth/passkeys`. Files are in `data/auth/` and the backup does not include them.
  - **Not changed**: with the sign-in function off, the web UI and the API work as before for local and home network use.
- Sleeker queue entries on the big screen, and entry parameters on the phone (185-queues-params-mobile)
  - **Big screen**: the main row of a queue entry is short. It shows the drag handle, the enable switch, the name, and one line of schedule text (for example "Daily at 14:30"). It also shows Run next, **Entry settings**, and Remove. The schedule controls and the parameter values are in the Entry settings panel. The panel opens under the row. It stays open when the operator changes the schedule type or drags the card. A closed row is 50 px high at 1024 px.
  - **Phone**: a tap on a schedule row of the queue detail opens the entry page (phone support: full for the parameter values, desktop-only for the schedule editor). The page shows the schedule as text and the parameter form. **Save** writes the values to the linked template. A running queue keeps its run, and the notice "N changes wait in the template." shows the change. The page has its own history entry and the address `?area=queues&queue=<id>&entry=<entryId>`.
  - **Unsaved values**: **Back** and the phone back step ask "Keep editing" or "Discard changes" when the page has unsaved values.
  - **Not changed**: the service, the API, and the stored template data.
  - **Docs**: `docs/architecture.md` and `docs/mobile-ui-principles.md` describe the panel and the entry page.
  - **Version**: the patch version is now 1.12.15.
- Run next for idle entries, and icon buttons in the template editor (184-showdown-run-next)
  - **Run next**: an operator can queue one run of any enabled template entry that has no pending run, while the queue runs or is paused. No queue restart is needed. The entry runs once, right after the running sequence, with its own parameter values. A repeat request adds no second run. A stop ends a waiting request.
  - **API**: `POST /api/queues/{id}/run-next` with `{ entryId }`. The codes of a refusal are `not_running`, `entry_not_available`, `entry_running`, and `entry_scheduled`. `GET /api/queues/{id}/monitor` has the new field `entryStates` (`running`, `queued`, `scheduled`, `idle`) and the new `scheduleKind` value `RunNext`.
  - **Web UI**: the template editor of a running queue and the phone queue detail show a Run next icon button for each idle entry (phone support: full). The template editor shows Run next, Parameters, Remove, Add, Save Template, Reload Template, Unlink, and Link template as icon buttons with a name and a tooltip. A sequence row uses one line at 1024 px (50 px instead of 114 px).
  - **Docs**: `docs/architecture.md` and `docs/mobile-ui-principles.md` state the call, the register, and the phone rule.
  - **Not changed**: the template file, the schedule of other entries, the queue list, and the pause and failure-policy controls.
  - **Version**: the patch version is now 1.12.14.
- Show the queue name in notify messages (183-notify-queue-name, #387)
  - **Change**: the text that a `notify` step with no `url` sends to the notification targets starts with the queue name and " : ". For example, `Farm A : Daily reward ready`.
  - **Rules**: a run outside a queue sends the plain text with no label. A blank name, a missing queue, or a failed queue read gives the queue ID as the label.
  - **Docs**: `docs/architecture.md` states the label rule.
  - **Not changed**: the webhook payload (`sequence.notify`), the step schema, and the step outcome.
  - **Version**: the patch version is now 1.12.13.
- Report which image of a list matched (181-report-matched-image, #380)
  - **Result**: the `WaitForImage` step result has `matchedImageId` (the id of the image that matched) when the exit condition is `image_detected`. It is omitted when no image matched. `referenceImageId` and `confidence` do not change.
  - **Condition**: the new condition `matchedImage` with `stepRef` and `imageId` is true when the latest matched image of that earlier step is `imageId`. A step with no matched image gives false, with a reason in the run log. The save rejects an empty field, an unknown step, and a step that is not prior.
  - **Placeholder**: `{{step.<stepRef>.matchedImageId}}` gives the matched image id in a later step. A missing match gives the usual unresolved-placeholder error.
  - **Guard**: a step whose own condition is a top-level, not negated `imageVisible` gives its matched image under the name of that step.
  - **Run log**: the entry of an image check step shows `matchedImageId`.
  - **Web UI**: the condition editor has the type `matchedImage` with two fields (phone support: reduced).
  - **Not changed**: the matching logic, old sequences, and old results.
  - **Version**: the patch version is now 1.12.11.
- Any-of image list for a condition and WaitForImage (180-any-of-image-list, #379)
  - **Condition**: `imageVisible` has `imageIds` (a written list, 1 to 50 items) and `match` (only `any`). The condition is true when any image of the list is visible. `imageId` and `imageIds` cannot be set together.
  - **WaitForImage**: the detection target has `referenceImageIds`. The step ends when any image of the list is visible. The result has `matchedImageId`, and `referenceImageId` holds the first image of the list.
  - **Parameter**: a `{{name}}` placeholder of a multi-value parameter, as the whole value of `imageVisible.imageId` or of the WaitForImage image field (inline and in `fieldTemplates`), expands to the list at run time. The save keeps the `static_check_skipped` warning.
  - **Check**: a multi-value parameter as a whole placeholder in a field that needs one value gives 400 `list_in_single_field` with the parameter name and the field path.
  - **Not changed**: conditions and steps with one image id, other match modes, and other condition types.
  - **Version**: the patch version is now 1.12.10.
- List-valued sequence parameters (179-list-valued-parameters, #378)
  - **Declaration**: a parameter of kind `image` or `choice` can have `multiple`, `minItems`, and `maxItems`. No allowed image ID and no option value may contain `|`.
  - **Value**: a binding can have `values`, an ordered list of unique items. `value` holds the same items joined by `|`. A plain `value` reads as a list of one item.
  - **Run**: in a text field, `{{name}}` gives the items joined by `|`. In an image id field or a numeric field, a list of 2 or more items fails the step with the reason `list_in_single_field`.
  - **Check**: new errors `empty_parameter_list` and `parameter_list_out_of_limits`. A not-allowed item is the warning `invalid_parameter_value`.
  - **Web UI**: the value form selects several images or options. The parameter editor has "Select several" with a minimum and a maximum.
  - **Not changed**: single-value parameters, the `text` and `number` kinds, and stored data.
  - **Version**: the patch version is now 1.12.9.
- Install the same gamepack version again (178-force-reinstall-gamepack, #374)
  - **Option**: `force` on `POST /api/gamepacks/install`, `POST /api/gamepacks/update`, `POST /api/gamepacks/catalog/install`, and `POST /api/gamepacks/catalog/update` (query on the first two, body field on the others). The managed update of the same version then runs the full flow.
  - **Result**: the response has `reinstalled` and `overwritten`. `overwritten` lists the objects whose stored content differs from the file. A dry run with `force` shows the list and changes nothing.
  - **Undo**: a forced install keeps a reinstall point. `POST /api/gamepacks/{name}/rollback` uses it first. `GET /api/gamepacks` has `hasReinstallPoint`.
  - **Not changed**: a call without `force`, the update and downgrade rules, and the web UI.
  - **Version**: the patch version is now 1.12.7.
### Fixed
- Installed inline WaitForImage ran as a 1 s delay (177-fix-installed-waitforimage, B-039, #373)
  - **Cause**: a gamepack install stored the action payload of a `WaitForImage` step only. The step had no `waitForImage` configuration, and the runner reads only that configuration.
  - **Fix**: the install sets the configuration for each inline `WaitForImage` step at every depth, with the same mapper as the save path (`WaitForImageConfigMapper`). Update the pack to repair a sequence that was installed before.
  - **Not changed**: the API, the runner, and the install checks.
  - **Version**: 1.12.6.

- WaitForImage timeout on an image that is on screen (166-fix-waitforimage-timeout, #350)
  - **Cause**: a session from `POST /api/sessions` had no capture loop. The session screen source then had no frame, and each detection pass of a `WaitForImage` step found nothing. The step timed out also when the image was on screen. `POST /api/images/detect` with a `captureId` worked, because it reads a stored capture.
  - **Fix**: `POST /api/sessions` starts the capture loop of a session with a device. `DELETE /api/sessions/{id}` and each other removal of a session (for example the idle sweep) stop the loop. A `WaitForImage` step starts no detection pass at or after its deadline, and its last wait ends 50 ms before the deadline. A timeout writes one debug log line with the pass count, the frame state, and the best score of the last pass.
  - **Not changed**: the `imageVisible` condition, `POST /api/images/detect`, the image lookup, and the API shape.
  - See `docs/architecture.md`.
  - The patch version is now 20, so the next build is `1.11.20.<run number>`.
- Second "Files in use" dialog in an interactive upgrade (163-fix-files-in-use-dialog)
  - **Cause**: the bot (a program with no window) did not answer the close request of the Windows Installer Restart Manager, for example while a queue runs. The uninstall of the old product then checked the locked files again and showed the dialog a second time.
  - **Fix**: the MSI sets `MSIRMSHUTDOWN=1`. After you choose **Close the applications**, the Restart Manager ends the bot also when it does not answer. The upgrade shows the dialog one time and starts the bot again. The rollback of a failed upgrade (feature 162) is not changed.
  - **Test help**: `scripts/installer/test-files-in-use-dialog.ps1` starts a locking bot on an isolated test copy and counts the dialogs in an installer log.

### Changed
- "Use default" label in the parameter value form (176-use-default-label)
  - **Label**: the box that was named "Inherit" is now named "Use default". The accessible name is `Use default <name>`.
  - **Default value**: each row shows the declared default next to the box, or "No default" when the parameter has none. An empty default shows "(empty)". A choice shows the option label.
  - **Not changed**: the resolve rules, the saved data, and the API.
  - **Version**: 1.12.5.

### Added
- Wait until an image is gone (175-wait-for-image-gone)
  - **New option**: the sequence `WaitForImage` step takes `until`. The value `present` (the default) ends the wait when the image shows. The value `absent` ends the wait when the image is gone. Use it for a toast or a banner that you must wait out before the next input.
  - **Flicker guard**: `absentCaptures` (a whole number of 1 or more, default 2) sets the number of consecutive captures without the image that end the wait. A capture that sees the image, and a failed capture, set the count to zero. A failed capture is never proof of absence.
  - **Outcomes**: `image_absent` (the image is gone), `timeout_elapsed` (`timeoutMs` passed first), and `image_unavailable` (no capture source or image). `image_absent` succeeds the step and maps to the log status `success`. `detectionTarget` and `region` work in absent mode.
  - **Save check**: a bad `until` or `absentCaptures` gives a 400 with a clear error. A step without the options is not changed.
  - **Editor**: the sequence editor has the fields **Wait until** and **Absent captures** (desktop-only).
  - **Note**: absent is also true when the screen changed to something else. Add your own arrival check after the wait.
  - **Version**: the patch version is now 4, so the next build is `1.12.4.<run number>`.
  - See `docs/architecture.md` and `specs/175-wait-for-image-gone/contracts/wait-for-image-until.md`.
- Wait for Still step (174-wait-for-still-step, #368)
  - **New step**: a sequence step of type `WaitForStill` waits until the screen, or a part of it, stops changing. Use it after a pan or a scroll, in place of a fixed wait. The step takes a frame each capture interval and compares it with the previous frame (mean absolute R, G, B difference, 0 to 1).
  - **Fields**: `region` (optional, the whole screen if absent), `stableMs` (default 300), `maxDiff` (default 0.01), and `timeoutMs` (default 5000). `stableMs` must not be greater than `timeoutMs`. The save check rejects a bad value with a 400 and a clear error.
  - **Outcomes**: `still` (the region stayed the same for `stableMs`) and `timeout_elapsed` (`timeoutMs` passed, or no frame could be read). Both succeed the step. A later `commandOutcome` condition can use `expectedState` `still` or `timeout_elapsed`. A condition on `success` also matches `still`. A region fully outside the screen fails the step.
  - **Editor**: the sequence editor has the button **Add wait for still step** and a field form with the default values.
  - **Not changed**: the `WaitForImage` step, the fixed wait, and the existing outcome names.
  - See `docs/architecture.md` and `specs/174-wait-for-still-step/contracts/wait-for-still-step.md`.
- Clean-up of the Queues page, and Edit for a running queue (173-queues-ui-cleanup)
  - **Edit a running queue**: **Edit** and the queue name now open the Edit page of a running queue. The page shows the pause controls, the notice of waiting template changes, the live monitor, the settings, and a template editor. The editor changes the linked template only. The run does not change and does not stop. The changes reach the run only when you pause the queue, review the changes, and apply them. A running queue with no linked template shows its entries read-only, and the page tells you to link a template.
  - **Review of template changes**: the **Review changes** button is no longer in the list row. The Edit page shows the notice "N changes wait in the template." with **Review changes**. The notice shows only when the template differs from the running queue. The review explains in one sentence what it compares, what **Apply** does, and that the queue must be paused first. The apply behavior of feature 171 is the same.
  - **Icon buttons**: the row actions are icons with a tooltip and an accessible name: Start, Stop, Pause, Resume, Cancel pause, Edit, Duplicate, and Delete. The Actions column is 182 px wide at a 1280 px window. It was 418 px.
  - **Activity column**: the Emulator column is gone. The new Activity column shows what the queue does now, or when it runs next. The text is "Running: <sequence>", "Next run at <time>", "Nothing scheduled", "Waiting", "Pausing", "Paused", or "Stopped". The list reads the monitor of each running queue every 5 s.
  - **No Schedule button**: the **Schedule** button and the live-schedule form are gone from the list. The service call `POST /api/queues/{id}/live-schedule` stays.
  - **Phone**: the queue card shows the same activity text as the list, including "Paused" and "Pausing". The detail of a running queue shows the same notice and the same review words as the big screen. A switch on a running queue changes the template only. The notice then shows the waiting change, and you pause, review, and apply it.
  - **API**: `GET /api/queues` has the new member `operatorPause` for a running queue. `PUT /api/queues/{id}` now works for a running queue, and the saved settings apply at the next start. `POST /api/queues/{id}/entries` and `DELETE /api/queues/{id}/entries/{entryId}` answer `409 queue_running` for a running queue.
  - See `docs/architecture.md`, `docs/mobile-ui-principles.md`, and `docs/live-template-changes.md`.
  - The patch version is now 2, so the next build is `1.12.2.<run number>`.
- Split of the largest contract test shard, and a shard balance rule (172-ci-test-shard-split)
  - **Cause**: the shard `contract-4` was the complement shard of the contract tests. It ran about 3 times longer than the other shards (350 s of test time against 75 to 123 s), and it set the CI time.
  - **Change**: the contract tests now run in 6 shards. `contract-4` and the new `contract-5` have named class prefixes. `contract-6` is the complement. Locally, the longest shard is now 123 s, the average is 112 s, and the limit is 134 s. Each test class still runs in exactly one shard.
  - **Rule**: a shard whose local run time is more than 20% above the average of the shards of its own project MUST be split again. See "Shard balance rule" in `docs/ci-time.md` and the constitution (version 1.6.0).
  - **New**: `scripts/ci/measure-shards.ps1 -Project <unit|contract|integration>` runs each shard on your PC, prints the times, and names each shard that you must split. CI does not run it. The new pull request template asks for the result.
  - The patch version is now 1, so the next build is `1.12.1.<run number>`.
- Apply template changes to a running queue (171-live-template-changes)
  - **New**: you can pause a running queue between sequences, apply the changes of its linked template, and resume the same run. The run does not restart. You can enable, disable, add, and remove entries, change their parameter values, and change their order. No schedule and no next due time changes, unless you select a schedule change.
  - **Pause**: `POST /api/queues/{id}/pause` lets the sequence that runs finish. Then the queue starts no new sequence until `POST /api/queues/{id}/resume`. The state shows as `health.operatorPause` (`none`, `pausing`, `paused`), and `pauseKind` has the new value `operator`. A restart or a stop ends the pause. The pause is not the "Pause when idle" setting.
  - **Review and apply**: `GET /api/queues/{id}/template-diff` lists the differences. `POST /api/queues/{id}/apply-template` applies the selected ones to a paused queue. All selected changes go in, or none. The web UI has **Pause**, **Resume**, and **Review changes** on the queue list and on a phone.
  - **Entry ID (needs an upgrade)**: each template entry now has a stable `entryId`. A template that an older release saved has no IDs. It works as before, and the page marks it **Needs upgrade**. To apply changes from it to a running queue, upgrade it first: **Upgrade template** in the web UI, or `POST /api/queue-templates/{id}/upgrade`. The upgrade changes no other field, and a repeat changes nothing. The steps are in `docs/live-template-changes.md`.
  - **Not changed**: how a queue runs when you do not use the new controls, the time limit of a sequence, and the restart rules. A new template, a gamepack seed template, and an import get IDs by themselves.
  - See `docs/architecture.md` and `docs/live-template-changes.md`.
  - The minor version is now 12 and the patch version is 0, so the next build is `1.12.0.<run number>`.
- End a run at its time limit without a failure status (170-end-run-at-time-limit, #354)
  - **New**: a sequence has the option `onTimeLimit` with the values `fail` (default) and `end`. With `end`, a run that reaches its time limit gets the log status `success`. The entry keeps the reason `sequence_time_limit` and the limit value. The queue counts the run as successful: it sends no failure message and makes no daily retry.
  - **Where**: the API (POST, PUT, PATCH, GET, and the list), the OpenAPI text, and a select "When the time limit is reached" in the sequence form of the web UI. An unknown value gives the error `onTimeLimit must be one of: fail, end.`.
  - **Not changed**: the limit value, the default of 240000 ms, and the cancel of the step in progress. A step that fails keeps the status `failure`. A sequence without the option behaves as before. The update of a sequence in the web UI now always sends `onTimeLimit`.
  - See `docs/architecture.md` and `docs/parameters.md`.
  - The patch version is now 29, so the next build is `1.11.29.<run number>`.
- Command editor parameter fields (169-command-editor-parameter-fields, #358)
  - **New**: the command editor has a "Use a parameter" button on 12 step fields: Swipe (start X, start Y, end X, end Y, duration), Tap (confidence, offset X, offset Y, image), Wait for image (timeout, image), and Ensure emulator running (instance index). You select a parameter of the command or a queue value. The editor writes `{{name}}` in `fieldTemplates`. You can remove it again.
  - **Round trip fix**: the editor did not keep `fieldTemplates` before. A save in the editor removed the templates of a command. Now it keeps all of them, also the keys that have no control.
  - **Hints**: a parameter that does not fit a field shows a hint. You can still select it. The service decides on save. A template that names a parameter that is not declared shows "Parameter not found".
  - **Errors**: a service message for a field shows at the field of the step that the message names. The form shows the message too.
  - **Not changed**: the service rules for `FieldTemplates` and the API. The service still refuses a tap step with an empty image. So the tap image control asks for a stored image first.
  - The patch version is now 25, so the next build is `1.11.25.<run number>`.
  - See `docs/architecture.md`.
- Friendly sequence parameters (168-friendly-sequence-parameters)
  - **New**: a parameter declaration can have a `label`, `helpText`, and a `kind`: `choice` (readable `options` with technical values), `image` (a short list of `allowedImages`), or `number` (with `min`, `max`, `unit`, and a `pattern` with one `{value}` marker). A person fills the value with an image picker, buttons or a list of readable options, or a number field. The sequence gets the technical value.
  - **No migration**: all new members are optional. A saved binding stores the technical value, so old commands, sequences, and queue templates run as before.
  - **Warnings, not errors**: a saved value that does not fit its declaration (for example a number out of range or an option that was removed) gives the warning `invalid_parameter_value` at save. It never stops a queue start or a run.
  - **Errors**: a text-typed friendly parameter (a text choice, an image, or a number with a pattern) in a numeric field of a command step gives `text_parameter_in_numeric_field`. A declaration with a bad member gives `invalid_parameter_declaration` with a hint.
  - **Log**: the execution log shows the option label of a choice next to the technical value. The label comes from the declaration of the sequence too, when the command only passes the value through. The log grid shows the parameter values of a step in its info text (`Parameters: name = value (label)`). The log tree node has a new optional `parameters` list.
  - **Web UI**: the parameter editor has cards, an options editor, an allowed-images dialog, number settings, name suggestions, and a live preview. A step form has "Use a parameter of this sequence". The value form works at phone width. The editor is desktop-only and shows "Use a larger screen" on a phone.
  - **Gamepack**: an allowed image counts as an image reference of the pack.
  - The patch version is now 22, so the next build is `1.11.22.<run number>`.
  - See `docs/architecture.md`.
- Sequence condition on a step outcome inside a command (167-command-step-outcome-condition, #352)
  - **New condition**: `commandStepOutcome` is true when one step inside the command of a sequence step ended in an expected state. Fields: `stepRef` (a prior sequence step that runs a command), `commandStepOrder` (1 or more), `expectedState` (`executed`, `skipped_detection_failed`, `completed_timeout`, or `image_detected`), and `negate`. It works in each position where `commandOutcome` works: the step guard, `If`, `Loop`, `breakCondition`, and the children of `all`, `any`, and `none`.
  - **Use**: a sequence can end the run after a recall, or fail by name, when a step inside the command was skipped. The command is not changed.
  - **Missing state**: when no state is recorded, the condition is false (before `negate`) and the run log shows `actual=none (no outcome recorded)`. The run does not fail. A step of a nested command does not change the result.
  - **Save errors**: a bad `stepRef`, order, or state gives `400` at save and at save dry run. The save and the save dry run also check that the command has a step with that order. The run and the run dry run check only the `stepRef`, order, and state rules.
  - **Web UI**: the condition editor and the break row have the new type.
  - **Not changed**: `commandOutcome`, the command run, and saved sequences.
  - See `docs/architecture.md`.
  - The patch version is now 21, so the next build is `1.11.21.<run number>`.
- Sequence parameters in `ocrText.pattern` and `ocrText.expected` (165-ocr-pattern-params, #347)
  - **Placeholders**: the `pattern` and `expected` fields of an `ocrText` condition accept `{{name}}` placeholders of sequence parameters. The run puts each value in the field before the OCR check. This works in each condition position: the step guard, `If`, `Loop`, `breakCondition`, and the children of `all`, `any`, and `none`.
  - **Pattern rules**: the value goes into the pattern with no regex escape. Write `{{{name}}}` to get the value between literal braces, for example `(Gathering.*){{{marchTarget}}}` with `marchTarget` = `4` gives `(Gathering.*){4}`. `{{3}}` is a placeholder with the name `3`, not a quantifier.
  - **Run errors**: an unknown name, or a full field that resolves to empty text, fails the step with the unresolved-parameter message. A resolved pattern that is not a valid regular expression fails the step with the new message "resolved to the pattern '...', which is not a valid regular expression". A break condition with one of these errors gives "No break".
  - **Save errors**: a save and a save dry run give `400 unresolvable_parameter_reference` for an unknown name in the two fields. When each name of a pattern has a sequence default, a pattern that is not valid with the defaults gives `400 invalid_resolved_pattern`. The save does not compile a pattern that has a placeholder.
  - **Log**: the run log shows the resolved value, not the placeholder. The stored sequence keeps its placeholder text.
  - **Not changed**: the gamepack check, and the `imageVisible.imageId` behavior.
  - See `docs/architecture.md`.
  - The patch version is now 19, so the next build is `1.11.19.<run number>`.
- Digit keys and raw key codes in key input steps (164-key-input-digits)
  - **Digit keys**: a key input step accepts the key names `0` to `9` and `NUMPAD_0` to `NUMPAD_9`. For example, `6` presses the digit key 6 (key code 13). Before, the step failed with "Unknown key name".
  - **Raw key code**: the key text can be a whole number from 0 to 300, for example `85`. The device gets that Android key code. A name in the key list has priority, so `6` is the digit key and not key code 6.
  - **Where it works**: the `KeyInput` command step, the `key` argument of a session `key` action, and the `key` payload of a sequence `key` action. The numeric `keyCode` argument does not change.
  - **Clear reasons**: the session input route gives `key: unknown key name '<text>'`, `key: key code <n> is outside 0 to 300`, or `key: key name is empty`. No key goes to the device in these cases.
  - **Changed step outcome**: a `KeyInput` command step that the device does not accept now has the status `not_accepted` with the reason `key_input_unknown_key`, `key_input_code_out_of_range`, or `key_input_not_accepted`. Before, the status was `executed`.
  - **Docs**: the Swagger docs of `KeyInputConfigDto.key`, the `key` payload of a primitive action, and the key action definition show the rule with a digit example and a raw key code example. The hint text of the key field in the web UI shows the same.
  - See `docs/architecture.md`.
  - The patch version is now 18, so the next build is `1.11.18.<run number>`.
- Installer bind address and port control (162-installer-bind-address-port)
  - **Choice on every run**: every interactive install and upgrade shows the interface and port page, also an upgrade. The page checks the port when you click **Next**. A port that another program uses gives an error. The installed GameBot service does not count as another program.
  - **Upgrade keeps the binding**: an upgrade keeps the saved interface and port, also an upgrade from the Web UI or the API. A silent upgrade keeps the saved port, also when another program uses it, and writes a warning to the installer log. The service then logs the bind failure and ends with exit code 98.
  - **Shortcut address**: the `GameBot` Start-Menu shortcut opens `PROTOCOL://host:port/` with the host and port in use (`localhost` for `127.0.0.1`, the computer name for other hosts). It is made again on every install and upgrade.
  - **One saved location**: `config\network.json` is the only saved location. The installer moves the older registry values `BindHost` and `Port` into the file and deletes them. The updater command line has no `--port` and no `--bind-host`. The names are `GAMEBOT_BIND_HOST` and `GAMEBOT_PORT` (aliases `Service:Network:*`). The configuration page shows one read-only row for each value with its source.
  - **Test copy of the MSI**: `scripts/installer/new-test-variant.ps1` makes an isolated copy for install tests.
  - See `INSTALL.md` and `docs/architecture.md`.
  - The patch version is now 16, so the next build is `1.11.16.<run number>`.
- Gamepack install failure explanation (161-gamepack-install-failure-explanation, #337)
  - **New fields**: the install answer has `summary` (counts and remedies for each problem category) and `wouldInstallWithTakeOver`. Each problem has `takeOverResolves` and `remedy`. The Gamepacks page shows the summary when a dry run, an install, or an update fails.
  - See `docs/gamepacks.md`.
  - The patch version is now 15, so the next build is `1.11.15.<run number>`.
- The Gamepacks page has a take-over check box (160-gamepacks-page-take-over, #336)
  - **New option**: the Gamepacks page has a check box to take over existing items when you install a gamepack. The page sends the option with the install request.
  - See `docs/gamepacks.md`.
  - The patch version is now 14, so the next build is `1.11.14.<run number>`.
- The `ocrText` sequence condition (158-ocr-text-condition, #338)
  - **New condition**: a step condition that reads text from a screen region with OCR and compares it with `expected` or `pattern`, with an optional `hh:mm:ss` parser. It works in `If`, `Loop`, `breakCondition`, the step guard, and `all`, `any`, `none`.
  - A failure to read gives false with a reason code in the run log. The run log shows the text that was read. The condition sends no input to the emulator.
  - See `docs/architecture.md`.
  - The patch version is now 12, so the next build is `1.11.12.<run number>`.
- Remove a gamepack record (156-remove-gamepack-record)
  - **New route**: `DELETE /api/gamepacks/{name}` removes the record and the owner entries of an installed gamepack. The sequences, commands, and images stay and belong to the user.
  - See `docs/gamepacks.md`.
  - The patch version is now 10, so the next build is `1.11.10.<run number>`.

### Changed
- A gamepack image can carry its alternates list (153-gamepack-image-alternates). An unknown image member is now an error at the dry run and at the install.
- The version rule is exact now. Before a PR, the patch number is the patch on `master` plus 1. It is 0 when the minor or major number changed. The rule is in the constitution (1.5.1), `CLAUDE.md`, and the `speckit-pipeline` skill. The patch version is now 3, so the next build is `1.10.3.<run number>`.
- The navigation order changed (141-emulator-monitoring)
  - **Desktop**: Queues, Monitoring, Authoring, Execution, Execution Logs, Configuration, Update, Notifications.
  - **Phone**: the bottom bar shows Queues, Monitoring, and More. Notifications is now in the More sheet.
  - The patch version is now 2, so the next build is `1.10.2.<run number>`.

### Fixed
- The `notify` step sends to the notification targets (159-notify-step-delivers-targets, #335)
  - **Default destination**: a `notify` step with no `url` now sends its message to each enabled notification target. Before, the message went only to `Service:Notifications:DefaultUrl`, and the log said "no destination configured" when no default URL existed.
  - **`url` override**: a step with `url` still sends only to that URL. If no target is enabled, the old default URL path is used. The step outcome stays `success` also when the delivery fails. A send that does not end stops at a guard time limit of 35 s.
  - The OpenAPI text of `notify` names the enabled notification targets as the default destination.
  - See `docs/architecture.md`.
  - The patch version is now 13, so the next build is `1.11.13.<run number>`.
- Gamepack install and take-over (157-fix-gamepack-install-replace-file)
  - **Replace file**: the install no longer fails when it replaces a data file. A write error now gives a clear error, and a partial restore is reported.
  - The patch version is now 11, so the next build is `1.11.11.<run number>`.
- Gamepack command references (155-gamepack-command-reference-check)
  - **Report unresolved references**: the gamepack dry run now reports a command reference that does not resolve. Before, the dry run did not find this error.
  - See `docs/gamepacks.md`.
  - The patch version is now 9, so the next build is `1.11.9.<run number>`.
- Gamepack member order (154-gamepack-any-member-order)
  - **Any order**: a gamepack file now loads when the `type` member of a polymorphic object is not the first member. Before, such a file failed to load.
  - **Clear error**: a missing, unknown, or duplicate `type` gives a 400 error with the JSON path.
  - See `docs/gamepacks.md`.
  - The patch version is now 8, so the next build is `1.11.8.<run number>`.
- Gamepack dry run placeholder image ids (152-gamepack-dry-run-placeholder-image)
  - **Skip placeholders**: the gamepack dry run now skips an image id that is a whole placeholder, for example `{{image}}`. Before, the dry run reported a false error for the placeholder.
  - The patch version is now 6, so the next build is `1.11.6.<run number>`.
- Gamepack Action step command (151-fix-gamepack-action-command)
  - **Keep the command**: a gamepack install now keeps the command of an Action step. Before, the install lost the command action and the step did nothing.
  - See `docs/gamepacks.md`.
  - The patch version is now 5, so the next build is `1.11.5.<run number>`.

### Added
- Gamepack seed templates (150-gamepack-seed-templates)
  - **Seed**: a gamepack can include queue templates. The first install of the pack creates them. A later install does not change a template that the user already has.
  - **Safe**: a dry run shows the seed plan and changes nothing. Undo removes only the templates that the install created.
  - See `docs/gamepacks.md` and `docs/architecture.md`.
  - The patch version is now 4, so the next build is `1.11.4.<run number>`.
- Gamepack take-over of user objects (149-gamepack-takeover-user-objects)
  - **Take over**: a gamepack install can take over a user object with the same name as a pack object. The install shows the plan and the differences first. It changes nothing in a dry run.
  - **Managed update**: the managed update and the catalog update use the same take-over option.
  - See `docs/gamepacks.md` and `docs/architecture.md`.
  - The patch version is now 3, so the next build is `1.11.3.<run number>`.
- Managed gamepack update (148-managed-gamepack-update)
  - **One call**: `POST /api/gamepacks/update` (file) and `POST /api/gamepacks/catalog/update` (catalog) stop the affected queues, store a backup, install, book disabled entries for new sequences, and restart only the queues that the call stopped. `POST /api/gamepacks/{name}/rollback?managed=true` does the same for a rollback.
  - **Safe**: new entries are always disabled. A failed step restores the previous version and the templates from the backup and restarts the stopped queues. `dryRun=true` returns the plan and all problems and changes nothing. Only one managed call runs at a time.
  - See `docs/gamepacks.md` ("Managed update") and `docs/architecture.md`.
  - The patch version is now 1, so the next build is `1.11.1.<run number>`.
- Gamepack remote catalog (147-gamepack-remote-catalog)
  - **Settings**: `GET` and `PUT /api/gamepacks/catalog/settings` set one catalog (a web address or a folder), the allow insecure flag, and a token. The token is never in a response or a log.
  - **Browse and install**: `GET /api/gamepacks/catalog` lists the versions with the change text and the installed marker. `POST /api/gamepacks/catalog/install` installs one listed version, or checks it with `dryRun`. It uses the same flow and signature policy as the manual install. Nothing installs by itself.
  - **Web interface**: the new "Gamepacks" area (`/gamepacks`) has the list, an Update button, a "Dry run" check box, and a "Refresh" button.
  - See `docs/gamepacks.md` and `docs/architecture.md`.
  - The patch version is now 9, so the next build is `1.10.9.<run number>`.
- Gamepack signature check (146-gamepack-signature-verify)
  - **Policy**: the instance has the policy `required`, `optional`, or `off`. The default is `off`. Read and set it with `GET` and `PUT /api/gamepacks/signature/policy`. A change applies to the next install with no restart.
  - **Keys**: `GET` and `POST /api/gamepacks/signature/keys` and `DELETE /api/gamepacks/signature/keys/{fingerprint}` manage the trusted ECDSA P-256 keys. The list does not show key text.
  - **Install**: send `multipart/form-data` with the parts `gamepack` and `signature`. The response has a `signature` block with `status`, `policy`, and `wouldReject`. Under `required`, a status other than `valid` gives 422 and changes nothing. Under `off`, the signature is not read. A dry run shows `wouldReject`. A request with raw `application/json` still works.
  - See `docs/gamepacks.md` ("Signed gamepacks") and `docs/architecture.md`.
  - The patch version is now 8, so the next build is `1.10.8.<run number>`.
- Export and import of queue settings by name (145-export-import-queue-settings)
  - **Routes**: `GET /api/queue-settings/export` writes one JSON document with all queues, queue templates, and your own sequences and commands. `POST /api/queue-settings/import` puts it back by name.
  - **Safe import**: it checks the whole document first, never changes a gamepack-owned object, never deletes, and a second import changes nothing. A missing target is listed in the report. A store failure gives status 500 with a partial report, and you send the same document again to finish.
  - See `docs/gamepacks.md` and `docs/architecture.md`.
  - The patch version is now 7, so the next build is `1.10.7.<run number>`.
- API version and gamepack compatibility. The service has an API version, and a gamepack can say which API major version it needs (144-api-version-compat)
  - **Route**: `GET /api/version` returns the API version of the service.
  - **Check**: a gamepack for another API major version is refused at install, and in the dry run, with a clear report.
  - See `docs/gamepacks.md` and `docs/architecture.md`.
  - The patch version is now 6, so the next build is `1.10.6.<run number>`.
- Gamepack install. A gamepack is one JSON file with a manifest and lists of sequences, commands, and images. The service installs it as one unit: all objects, or none (143-gamepack-install)
  - **Install**: `POST /api/gamepacks/install`. Query `dryRun=true` checks the file and changes no data. The check finds all problems of three kinds: `structure`, `reference`, and `conflict`. An install with problems gives 422 and changes nothing. A write failure gives 500, and the service restores the state from before the request. If the restore also fails, the body has `"result": "partial_restore"`.
  - **Owner**: the service records the gamepack name and version as the owner of each object. A read of a sequence, a command, or an image (metadata) shows a read-only `owner` (`{ "kind": "user" }` or `{ "kind": "gamepack", "name", "version" }`). The image list adds `items` next to `ids`. A gamepack never overwrites or removes an object of the user or of another gamepack. A conflict report names the type, the name, and the owner.
  - **Update**: an install of the same gamepack keeps the stored id of each object with the same type and name, and removes the objects that the new version drops.
  - **List and rollback**: `GET /api/gamepacks` lists name, version, and changelog. `POST /api/gamepacks/{name}/rollback` returns a gamepack to the kept previous version, after the same conflict and reference check as an install. The kept version is the live content before the install of the newer version, with your hand edits.
  - **Hand routes**: edit works as before. A hand create with the name of an owned object gives 409. A hand delete of an owned object removes its owner entry at once. A write request ignores the `owner` field (the command routes now accept it).
  - **Limits**: a request has at most 100 MB (413 above). An image has at most 10,000,000 bytes. The gamepack name has 1 to 64 characters from letters, digits, `_`, `-`, and `.`.
  - **Compatibility**: no change to stored objects. The new folder `gamepacks` is made on the first install. See `docs/gamepacks.md`.
  - The patch version is now 5, so the next build is `1.10.5.<run number>`.
- A quiz answer service for sequences. A sequence can answer a quiz from a stored answer and can learn a new answer (142-quiz-answer-service)
  - **Step `quiz-lookup`**: it reads the question and the answers from the screen (one frame, the same OCR code as `ocrOffset`). It looks the question up in a store for one game and one category. The outcome is `pick_N` (the position to tap, N from 1), `unreadable`, or `service_unavailable`. A known question gives the stored answer. An unknown question gives a random pick (a guess). The step never taps. A later `commandOutcome` condition can read the outcome, for example `pick_2`.
  - **Step `quiz-learn`**: it stores the correct answer of an earlier lookup step, by position or by screen region. The outcome is `stored`, `skipped_no_match`, `skipped_ambiguous`, or `service_unavailable`. A guess is never stored.
  - **Store**: one JSON file for each store in the folder `quiz` of the data root. `game` is an exact match. `store` and `category` ignore case. A damaged file makes only its store unavailable.
  - New routes, tag `Quiz`: `GET /api/quiz/records` (filters `store`, `game`, `category`), `GET /api/quiz/records/{id}`, `DELETE /api/quiz/records/{id}`. No route creates or changes a record.
  - A `commandOutcome` condition now also accepts `pick_N`, `unreadable`, `service_unavailable`, `stored`, `skipped_no_match`, and `skipped_ambiguous`. The list of the six other states does not change.
  - **Web UI**: the sequence editor has the buttons "Add quiz lookup step" and "Add quiz learn step" and a field form with the region inputs.
  - A test now checks that each type in `SequenceActionTypes.All` is in all six backend sites. See `docs/architecture.md`.
  - **Compatibility**: no change to stored data. The new folder `quiz` is made on the first learn.
  - The patch version is now 4, so the next build is `1.10.4.<run number>`.
- A Monitoring area in the Web UI. The operator sees a live picture of each session and can restart a whole emulator (141-emulator-monitoring)
  - **Monitoring area**: it is in the desktop navigation and in the phone More sheet (phone level `full`). It lists all sessions with a state: live, no answer, restarting, or stopping. The selected session shows a screenshot that updates every 2 s. The UI sends one screenshot request at a time, only for the selected session, and pauses when the page is hidden. A failed request keeps the last picture and shows "No live picture".
  - **Restart emulator**: a confirm dialog starts the restart. The dialog warns when a queue uses the emulator. The page shows each step and the result. The restart stops and starts the LDPlayer instance with `ldconsole reboot`, waits for the device, and connects the session again with the same session id. It ends in at most 2 minutes.
  - New routes, tag `Sessions`: `GET /api/sessions/monitoring`, `POST /api/sessions/{id}/restart` (202, 404, 409 `restart_in_progress`, 422 `restart_unavailable`), `GET /api/sessions/{id}/restart` (404 `not_found` or `no_restart`). The route for the existing snapshot is unchanged. A failed screenshot request now writes one log entry with the session id and the result.
  - New settings in the section `Service:Monitoring`: `RestartTimeoutMs` (default 120000) and `RestartPollIntervalMs` (default 3000). The poll interval is the wait between two device checks during a restart.
  - A restart works only for an LDPlayer serial such as `emulator-5558` (instance index 2). Other serials give 422. See `docs/architecture.md`.
  - **Sequence name**: the session list item currentSequenceName gives the name of the sequence that the owner queue runs now. It is null when no sequence runs. The detail shows the sequence name instead of the queue id. The session name of a queue session shows the queue name and the emulator serial, for example PNS Daily (emulator-5560). It shows the serial alone when the queue name is not known, and never the queue id. The patch version is now 1, so the next build is 1.10.1.<run number>.
  - **Compatibility**: no change to stored data. The order of the navigation areas changes: The later areas move down by one. See the Changed entry above for the final order.
- A phone layout for the Web UI. The operator can monitor and control GameBot from a phone (139-mobile-friendly-ui)
  - The UI uses the phone layout on a screen 768 px wide or less, or 500 px high or less. It changes layout with no reload. The phone layout has a header, a bottom tab bar (Queues, Execution, Notifications, More), and a More sheet.
  - **Queues**: cards with Start and Stop. The detail shows one switch for each entry of the linked template. A switch saves the template, and the change applies when the queue starts again. Create, edit, schedule, reorder, duplicate, and delete need a larger screen.
  - **Other areas**: Execution, Notifications, Configuration, and Update are usable on a phone. Authoring and Execution Logs show the notice "Use a larger screen for this area."
  - A banner shows "Connection lost" and turns the controls off. The UI never sends an action again after the connection returns. A 401 answer shows "Access token needed. Open Configuration."
  - A web manifest and icons let the operator add the UI to the home screen. There is no service worker, because the service uses plain HTTP.
  - See `docs/phone-access.md` for the network setup and `docs/mobile-ui-principles.md` for the rules. The service API does not change. The minor version is now 10, so the next build is `1.10.0.<run number>`.
- Auto-update from the Web UI. The user clicks **Check for Update** in the new **Update** area of the Web UI and confirms. The bot installs the new version and starts again (131-auto-update)
  - **Release**: the owner starts the `release-installer` workflow by hand on `master` with `publish_release: true`. The workflow creates the GitHub Release `v<version>` with `GameBot.msi`, `GameBotInstaller.exe`, and `update-manifest.json` (version, size, SHA-256). A push to `master` creates no release.
  - **No Windows prompts**: the bot downloads the MSI itself, so the file has no Mark of the Web and SmartScreen does not start. The MSI is per-user, so there is no UAC prompt. The first manual install can still show one SmartScreen warning, because the build is not signed.
  - **Safety**: the bot checks the SHA-256 checksum of the download. It accepts only https URLs on `github.com` and `*.githubusercontent.com`. It never installs an equal or a lower version. It needs free disk space of 3 times the MSI size. A failed install rolls back through Windows Installer, and the old version starts again. The checksum comes from the same release as the MSI. It gives no protection if an attacker controls the release.
  - **Queues**: all active queues stop at once when the user confirms. Queues with `resumeOnServiceStart` start again after the restart.
  - **Who can install**: only a request from the bot PC can install. The bot reads the socket address, and a header has no effect. The bot must also run from the installed folder. A remote PC can check but cannot install.
  - New routes, tag `Update`: `GET /api/update/status`, `POST /api/update/check`, `POST /api/update/install`. New settings `Update:Repository` (default `bbqf/GameBotAI`) and `Update:ApiBaseUrl`. New program `GameBot.Updater` in the `updater` folder of the install. See `docs/architecture.md`.
  - **Compatibility**: no change to stored data. The first update to a version with this feature must be a manual install.
- Optional `region` for an `imageVisible` condition and for a detection target. The image search runs only inside the region (130-region-restricted-image-detection, issue #272)
  - `region` is `{ "x", "y", "width", "height" }` in capture pixels. The whole image must be inside the region. Tap points and returned coordinates stay in full-capture pixels. Without `region`, nothing changes.
  - Where it works: `imageVisible` in a step condition, an `if`, a loop, a break condition and the children of `all`, `any` and `none`; and `primitiveTap.detectionTarget`, `waitForImage.detectionTarget`, `ensureGameRunning.readinessImage`, the command-level `detection`, and the `detectionTarget` of a sequence `waitForImage` payload.
  - A bad region (x or y below 0, width or height of 0 or less, a missing field) returns 400. The message names every invalid field and nothing is stored. A region past the capture is clipped. A region with no usable area gives "not found" and no error.
  - The condition text in execution logs, trees and step-through shows `region=x,y,width,height`, only when a region is set. The OpenAPI document lists `region` and the `PixelRegion` schema.
  - **Compatibility**: no new endpoint or step type. Stored data without `region` reads and writes as before.
- Option `forceRestart` for the `ensure-game-running` step. It stops the game, starts it again, and waits for the foreground (129-restart-game-force-restart, issue #277)
  - Set `forceRestart: true` in the payload of a sequence action step, or in `ensureGameRunning.forceRestart` of a command step. The step uses `adb shell am force-stop` on the device of the session only. A step with no option, or with `false`, works as before.
  - The step has the new outcome `restarted`. A `commandOutcome` condition accepts the new `expectedState` value `restarted`; a condition on `success` matches a restarted step too. A command step shows the reason `restarted` in its own outcome list.
  - A restart that fails has its own reason: `restart_no_device`, `restart_stop_failed`, `restart_start_failed` or `restart_foreground_timeout`. Each device call has a time limit, so the restart ends in at most 51 s.
  - A value that is not `true` or `false` returns 400 for a sequence and for a command. A step parameter binding cannot set `forceRestart`. A step-through shows a restart step and does not run it.
  - The Web UI has a **Force restart** check box in the Ensure Game Running panel. The OpenAPI text lists the option.
  - **Compatibility**: no new endpoint, step type, or stored-file change. A stored step without the key reads as false.
- `POST /api/ocr/read` reads the text in a region of the live screen or of a stored capture (128-ocr-read-endpoint)
  - Set exactly one of `serial` and `captureId`, and a `region` in pixels. The answer has `text`, `confidence`, and the frame size. An optional `parser` (`hh:mm:ss`) adds a parsed duration. A text that does not parse gives status 200 with a `parseFailureReason`.
  - The endpoint sends no input to the emulator and keeps no cache. Errors use `{ code, message }`: 400, 404, 502 and 503 (never 500 for an input error or a host fault). The first fault in a fixed check order wins.
  - The endpoint and the `ocrOffset` step share one crop and read code, so both read the same text for the same frame and region. The step behavior, fallback logic, and log line do not change.
- Step-through of a saved sequence. The author runs the sequence one step at a time on a game session and watches the emulator (127-step-through-sequence-execution)
  - The Sequences page has a **Step through** button. It is on for a saved sequence with no unsaved edits. Otherwise it is off and shows the reason. The panel has a step list with the nesting, a marker on the next step, **Run next step**, **Cancel step**, **Restart**, and a history list with status, message, time, and iteration. The author can click any step to make it the next step.
  - One step is one action. Each action in a loop iteration and in an if branch is a separate step. The next step follows the same rules as a real run (guards, loops, `maxIterations`, if branches, break). A failed step does not stop the step-through.
  - **Differences from a real run**: a `lastRun` condition is always false, and the entry says so. The sequence time limit does not apply. `reschedule-self` and `notify` do not run. The history shows the intended effect, for example `would reschedule at 14:30`. A step-through changes no queue schedule and no daily record.
  - **Queue safety**: a step is refused while a queue runs on the same device (`409 queue_running`). The panel can pause that queue. The queue resumes when the author closes the panel, or 90 seconds after the last read of the view. A queue that was paused before stays paused.
  - New routes under `/api/step-through`: start, read, `run-next`, `select`, `cancel`, `restart`, `values`, `pause-queue`, and `DELETE`. See `docs/architecture.md`.
  - The execution log entry of a step run has the new member `origin: "step-through"`. `GET /api/execution-logs` accepts `?origin=step-through`, and the Execution Logs page shows a badge and a filter. An older entry has no `origin`.
  - **Compatibility**: no change to a real run, to the API of a sequence, or to the stored files. The new optional argument of `ICommandExecutor.ForceExecuteDetailedAsync` defaults to the old behavior.
- Option `keep: earliest` for the Timer `reschedule-self` step. A booking does not replace an earlier pending booking of the same run (125-reschedule-self-keep-earliest, issue #257)
  - Without `keep`, the last booking wins, as before. With `keep: earliest`, a later booking of the same run is dropped and the step still succeeds with the result `scheduled`. A booking of another run always replaces the pending booking.
  - `keep` with an option other than `Timer`, or with a value other than `earliest`, returns 400. The OpenAPI text of the `reschedule-self` payload describes `keep`.
- Option `Cancel` for the `reschedule-self` step. It removes the pending Timer, OncePerRun and AtQueueStart bookings of its sequence in the current queue run, also a OncePerRun booking that the queue already copied for firing (123-reschedule-self-cancel, issue #264, FR-015)
  - The step gives outcome `cancelled` with `removed` true, or `noop` with `removed` false. It never fails the run. `Cancel` with `timerTimeOfDay`, `timerRelativeOffset` or `ocrOffset` returns 400. The Web UI lists "Cancel pending booking".
- Queue sequence notifications. A queue can send a short message when one of its entries ends (120-sequence-queue-notifications)
  - Each queue has a `notificationLevel`: `none` (default), `failure` or `successAndFailure`. Set it with `PUT /api/queues/{id}/notification-level` or on the new Notifications page of the Web UI. `POST` and `PUT /api/queues` accept an optional `notificationLevel`. Both queue responses show it. Every other queue change keeps the level. A duplicate gets `none`.
  - The message is plain text: `<queue> : <sequence> : <circle> <status>`. The circle is green for `success` and `recovered`, red for `failure` and yellow for `cancelled`. A manual run and a nested step send no message.
  - A failure streak sends one `failure` message, then no more, until the next success. That success sends one `recovered` message. A level change to `none` and a queue delete close the open streaks with no message. A stop of the service sends no message. A time-limit stop is a `failure`. A stop of the queue while the service runs is `cancelled`.
  - Telegram is the first target type. Targets are in `data/notifications/targets.json`. Routes: `GET` and `POST /api/notifications/targets`, `PUT` and `DELETE /api/notifications/targets/{id}`, `POST /api/notifications/targets/{id}/test` and `GET /api/notifications/types`. The bot token is never in a response, a log line or an error text. The API shows `hasSecret` and `secretHint`. A `PUT` with an empty token keeps the stored token.
  - The send never blocks a queue run. One worker reads one channel and sends to all targets in parallel with a 30 s limit. Above 256 jobs that wait, the new job is dropped and one log line is written. A hand edit of `targets.json` applies with no restart. The backup archive does not hold the file.
  - **Compatibility**: a queue file with no level reads as `none`. A new target type needs one `INotificationChannel` class and one DI registration.

### Changed
- The OpenAPI document now shows the command `parameters` list in the create request, and its example. The `fieldTemplates` text now states the rule: you must declare each `{{placeholder}}` in the `parameters` list. This is a documentation change only. The minor version is now 9, so the next build is `1.9.0.<run number>` (138-document-command-parameters-openapi)
- The `release-installer` workflow no longer runs on a push to `master`. Start it by hand (`workflow_dispatch`). A merge no longer builds the installer twice. The minor version is now 8, so the next build is `1.8.0.<run number>`.

### Fixed
- A `reschedule-self` payload with an unknown top-level field is now rejected on save with a 400 that names each unknown field (119-reject-unknown-reschedule-field, #228)
  - Known fields are `option`, `timerTimeOfDay`, `timerRelativeOffset` and `ocrOffset`. Field names match without regard to letter case. Before, a mistyped field (for example `nextDay`) was ignored and the step did the wrong thing without an error.
  - **Compatibility**: a stored sequence with an unknown field still loads and runs. The next PUT or PATCH of that sequence gets a 400 until the author removes the unknown field.
- `timerTimeOfDay` has one format in the queue-template endpoint and in the sequence validator (118-unify-timer-time-format, #226)
  - Both accept `HH:mm` and `HH:mm:ss` (24-hour) and reject all other strings. Before, the template endpoint accepted only `HH:mm`. The sequence validator accepted `HH:mm:ss` and also forms such as `11:00 PM` and `9:30`.
  - Both error messages name the accepted format: `HH:mm or HH:mm:ss (24-hour)`. The OpenAPI text and the doc comments state the same rule.
  - A template response writes `HH:mm` when the seconds are zero. It writes `HH:mm:ss` when they are not zero.
  - **Compatibility**: a stored `HH:mm` value keeps working. A sequence with a not-strict `timerTimeOfDay` (for example `9:30`) is now rejected on save. `timerRelativeOffset`, the other schedule fields and the run behavior do not change.
- A `commandOutcome` condition that names a Break in an If branch that did not run (or in a loop body that ran zero iterations) now evaluates as `no_break`. Before, it failed with `condition-evaluation-error` (117-break-outcome-untaken-branch, #250)
  - A Break that ran keeps the outcome that it recorded last. A reference to a step that is not a Break and that did not run, and an unknown reference, still fail as before. The save rules, the API shapes and the execution log do not change.
- A `{{name}}` placeholder in a step `parameterBindings` value now resolves against the sequence scope at run time. Before, the command received the placeholder as literal text (115-binding-placeholder-scope, #246)
  - The placeholder resolves against the scope outside the binding. This applies to a sequence step and to a nested `Command` step. A value that is one whole placeholder keeps the origin layer of its value, for example `entry`.
  - A value with text around placeholders (for example `nova-{{option}}`) gets the layer `command`. The `parameters` log item also shows each placeholder name with its value and origin layer.
  - When no scope supplies the name, a sequence step fails and the command does not run. The message names the field `parameterBindings.<bindingName>` and tells how to supply the value. A nested command step gets `skipped_parameter_unresolved`, and the calling command continues with its next step.
  - **Compatibility**: a literal binding value, a `null` binding value and a step with no bindings keep their behavior. `${name}` stays literal text. The stored JSON, the API shapes and the save rules do not change.
- `POST /api/sequences` rejects a malformed step, and a create dry run never stores a sequence (113-reject-malformed-sequence-step, #242)
  - A step without `stepType` and without `primitiveAction` (for example, a step with only `commandReference`) now gets 400. The error names the step: `steps[0] (stepId 'a'): each action step must include primitiveAction object.` Before, the service returned 201 and stored the sequence with zero steps and no parameters. It also dropped the valid steps of the same request.
  - When one or more items of `steps` is an object, the service reads each step as a step object. Before, the service looked only at the first step. `PUT` and `PATCH /api/sequences/{id}` use the same rule, so a malformed step gets the same 400 and the stored sequence does not change.
  - Each shape error of a step starts with `steps[<index>]`, and with `(stepId '<id>')` when the step has a string `stepId`.
  - `dryRun: true` on `POST /api/sequences` now applies to each body shape. A create dry run never stores a sequence.
  - The old create shape (`steps` as a list of command id strings) rejects an item that is not a string, and a `parameters` value that is not `null`, with 400.
  - **Compatibility**: a valid per-step body, an old body with string ids, and a `blocks` body keep their results. Only bodies that the service stored with data loss now get 400. The Swagger description of `POST /api/sequences` tells the rules.
- A "not executed" tap outcome is true, and a single step call writes an execution-log entry (112-truthful-tap-outcome-log, #222)
  - A `PrimitiveTap` step reports `skipped_detection_failed`, `skipped_invalid_config` or `cancelled` with `accepted: 0` only when the service sent no input to the device. Before, an error or a cancellation after the dispatch (for example, when the service read back the executed point) gave `accepted: 0` with a "not executed" status, although the tap went to the device.
  - After a completed dispatch, the outcome is now `executed` with the reason `executed_then_error` or `executed_then_cancelled`, and `accepted` is the count that the session returned. The outcome has the resolved point, and the executed point when the service can read it.
  - When the session fails or is cancelled during the dispatch, the new status is `dispatch_unknown` with the reason `dispatch_error` or `dispatch_cancelled`, `accepted: 0` and the resolved point. The device can have the input.
  - `POST /api/steps/execute` now writes one execution-log entry for each call that passes the session check: execution type `step`, object type `step`, object id = the session id. The entry has the step type, the status, the reason, the points, the `accepted` count, the start time and the duration. A timeout, a cancellation and an error also write an entry. Read the entries with `GET /api/execution-logs?objectType=step&objectId=<sessionId>` and the time filter.
  - **Compatibility**: the response shape of `POST /api/steps/execute` does not change. The timeout response does not change. The Swagger description of the route states the contract.

### Added
- A parameter can choose the reference image (114-parametrized-reference-image, #243)
  - A command step accepts two new `fieldTemplates` keys: `primitiveTap.detectionTarget.referenceImageId` and `waitForImage.detectionTarget.referenceImageId`. The value must be one whole placeholder, for example `{{novaOption}}`. At run time the resolved value replaces the inline `referenceImageId`, and the inline value is not resolved. The save gives the warning `static_check_skipped` for each image key.
  - A value of an image key that is not one whole placeholder (for example `nova-{{option}}` or `option-a`) gets `400 invalid_field_template_value`. To build an id from text and a parameter, use the inline form `"referenceImageId": "nova-{{option}}"`.
  - An `imageVisible.imageId` in a sequence can hold a placeholder in each condition position: `condition`, `if.condition`, `loop.condition` (while and repeat-until), `breakCondition`, and each child of `all`, `any` and `none`. The save skips the image existence check for it and gives `static_check_skipped`. The run resolves the id against the scope of the step before each evaluation. The log text of the condition shows the resolved id.
  - A name with no value fails the step, and no input goes to the device. A step guard gives the message `Step '<key>': parameter '<name>' used by field 'condition.imageId' could not be resolved from any scope.` A while, repeat-until or `If` condition keeps its current message prefix. A break condition gives "No break" with the error in the log (feature 066). An id with no image gives the current missing-image result of each step type.
  - `POST`, `PUT` and `PATCH /api/sequences` with a per-step body now return a `warnings` member when the parameter check gives warnings. The member is not present when there are no warnings. A dry run does not change.
  - `POST /api/queue-templates` checks each known value (entry value or declared default) that goes to an image field of the sequence or of a reachable command. When no image has that id, the save gets `400 unknown_image_reference`, for example `Entry 0: parameter 'novaOption' gives the image id 'no-such-image' to field 'condition.imageId', but no image has that id.`, and stores nothing. A non-null `parameterBindings` entry for the name on the call path covers it, so the save does not check it. A binding to `{{otherName}}` is not followed.
  - **Compatibility**: the stored JSON does not change. The numeric `fieldTemplates` keys and the inline placeholders keep their behavior. The message of `unknown_field_template_path` is now "Step N: '<path>' is not a parametrizable field." A template save that names a missing image through an image field now gets 400; before, it failed only at run time. The OpenAPI document and `specs/openapi.json` describe the new rules.
- Press and hold at a detected point (111-anchored-long-press, #235)
  - A `PrimitiveTap` command step has a new optional field, `primitiveTap.holdMs` (integer, 0 to 5000). The service keeps it on `POST /api/commands`, `PATCH /api/commands/{id}` and `POST /api/steps/execute`, and returns it on read. Before, the service dropped the field. A value outside 0 to 5000 gets a 400 with "primitiveTap.holdMs must be between 0 and 5000". `holdMs` does not take a parameter placeholder.
  - With `holdMs` more than 0, the step finds its image as before and then presses and holds at the detected point (plus the offsets) for `holdMs`: one ADB swipe with the same start and end point and a duration of `holdMs`. The tap-point jitter applies as for a tap.
  - The step outcome of the execute responses has `holdMs` for a press and hold. The execution-log `tap` detail tells "Press and hold at (x,y) for N ms." (or "Press and hold targeted (x,y), executed at (x2,y2) for N ms.") and has the attribute `holdMs`.
  - The OpenAPI document shows `holdMs` on `PrimitiveTapConfigDto` (minimum 0, maximum 5000) and on `StepExecutionOutcomeDto`. The tap editor of the web UI has a "Hold duration (ms)" input.
  - **Compatibility**: a step without `holdMs`, or with `holdMs: 0`, sends the same single tap as before, and its stored JSON, response and log do not change.
- The API shows a wedged emulator (106-wedged-device-liveness, #220)
  - `GET /api/sessions/{id}/health` has a new `liveness` block: `state` (`live`, `not_live`, `unknown`), `reason` (`capture_stalled`, `input_timeout`, `no_change_after_input`, `transport_not_ready`), `frameAgeMs`, `unchangedMs`, `stale`, `lastInputAt` and `lastInputOutcome`. The call has a time limit: `adb get-state` has `TransportCheckTimeoutMs`, and one direct capture, when necessary, has `CaptureTimeoutMs`. The `adb` block does not change.
  - `GET /api/emulator/screenshot` and `GET /api/sessions/{id}/snapshot` have three new headers: `X-Capture-Age-Ms`, `X-Capture-Unchanged-Ms` and `X-Capture-Stale`. The snapshot has them only when a capture loop runs, or ran, for the session. CORS exposes them.
  - `GET /api/queues/{id}` has a new `health.deviceLiveness` block: `state`, `reason`, `notLiveSince`, `stale`, `frameAgeMs`, `unchangedMs` and `gatedFirings`.
  - A queue holds each due firing when its device is `not_live` with the reason `capture_stalled`, `input_timeout` or `transport_not_ready`. A held firing does not run and does not fail: it stays due, keeps its daily retry attempt and its self-reschedule due time, and runs when the device is live again. The first held firing of each sequence in a fault episode writes one failed execution-log entry (`device_not_live: <reason>`) and one `failure` run in `sequenceStats`. When the device stays not live for longer than `QueueGracePeriodMs`, the queue writes one failed `queue` entry and records one failed cycle, so `consecutiveFailedCycles` and the failure policy act (also for a queue that does not cycle). The queue never stops or recovers the device by itself. Known limit: a time-of-day firing held past midnight is lost for that day.
  - A new configuration section, `Service:DeviceLiveness`: `StaleLimitMs` (300000), `CaptureStallLimitMs` (60000), `InputTimeoutMs` (10000), `CaptureTimeoutMs` (10000), `TransportCheckTimeoutMs` (5000), `QueueGracePeriodMs` (120000) and `QueueCheckIntervalMs` (30000). A value below its minimum is set to the minimum.
- Run statistics of each sequence in a queue, and the `lastRun` step condition (105-sequence-run-statistics, #224)
  - The queue records each sequence run that it starts: start time, end time and status (`success`, `failure` or `cancelled`). A run that a Break step ends is a success. A stop by hand, a failure-policy stop and the sequence time limit are `cancelled`. A run that a service stop interrupts is not recorded. The values stay after a queue restart and a service restart, in `<data>/queue-sequence-stats/<queueId>.json`.
  - `GET /api/queues/{id}` (and the other queue detail responses) has a new field, `sequenceStats`, keyed by sequence ID: `sequenceName`, `lastRunStartedAt`, `lastRunEndedAt`, `lastRunStatus`, `lastSuccessAt`, `successCount`, `failureCount` and `cancelledCount`. It is `{}` when the queue has no recorded run. `DELETE /api/queues/{id}` deletes the statistics; a duplicate does not copy them.
  - A new step condition, `{ "type": "lastRun", "sequence": "self", "status": "success", "since": "11:00" }`, is true when the named sequence has a completed run with that status in the current queue since the last 11:00 service-local time. Use `within` (`hh:mm:ss` or `d.hh:mm:ss`; `24:00:00` is 24 hours) in place of `since` for a window of a fixed length. It is permitted in every condition slot and in `all`/`any`/`none`. In an ad-hoc run or a dry-run it is false, and the run does not fail. A daily task can now skip its work when it already succeeded today, also after a queue restart.
  - A bad `lastRun` condition gets a 400 that names the field. The OpenAPI document describes the condition (`LastRunCondition`) and `sequenceStats`.
  - **Web UI limit**: the web sequence editor does not know the `lastRun` type. Write `lastRun` conditions through the API. If you save such a sequence in the web UI, the condition can be lost.
- Condition-model ceiling retested, gaps closed and outcome documented (103-condition-model-retest-docs, #193)
  - A `commandOutcome` condition's `stepRef` is now resolved and ordered wherever it sits, not only where it was written directly on a step guard. Reached through an `all`/`any`/`none` composite it was previously checked for non-emptiness alone, so a reference to a nonexistent or later step saved with 201 and then failed the run with "reference is not available"; it is now a 400 at save time, naming the offending child by its `$`-rooted path. The same rules now also apply to a reference written directly in an `If` condition, a slot that validated a condition's shape and never checked a reference at all.
  - A loop's exit reason is now recorded in the persisted execution log: the loop step's entry carries `brokeVia` and `exhaustedMaxIterations` beside the existing `iterations`. It was already on the `POST /api/sequences/{id}/execute` response, but a queue-driven firing has no caller to answer, so its log is the only record it leaves — and it dropped the exit reason entirely.
  - The `If` condition slot's rejection message named `success|failed|skipped` while accepting all five outcome states, telling an author that `break` and `no_break` were invalid in a slot that has accepted them since feature 081. It now names all five.
  - The web sequence editor no longer rejects what the service accepts: it resolves a `stepRef` against the whole step tree (it previously searched top-level steps only and reported "references unknown prior step" for a legal reference into a `Loop` body or `If` branch) and accepts `break`/`no_break`. It also now validates conditions on nested steps, which it skipped entirely.
  - The OpenAPI document now states the reference resolution scope, the authored-order rule, all five `expectedState` values, the loop `exitReason` shape, and the one documented exception: a bare leaf reference in a `while`/`repeatUntil` condition is deliberately not checked (feature 088 decision D-006), while a composite-wrapped one there is.
  - **Compatibility**: a stored sequence whose composite-nested or `If`-condition reference is dangling or forward-pointing will be rejected on its next save. Such a sequence already fails at run time when that condition is reached; this turns a run-time failure into a save-time error. No new condition variant or outcome state was added, no field renamed, and the run response's `exitReason` keeps its shape.
  - No change to how conditions are evaluated against the screen, and a bare leaf reference in a `while`/`repeatUntil` condition is still accepted as before.
- Primitive action types published in the OpenAPI document (102-primitive-action-types-docs, #201)
  - `PrimitiveAction.type` is now an enum of all eleven accepted values: `tap`, `swipe`, `key`, `command`, `connect-to-game`, `WaitForImage`, `ensure-game-running`, `go-to-home-screen`, `ensure-emulator-running`, `reschedule-self`, `notify`. It is described as case-insensitive, with a note that `POST /api/sessions/start` accepts only `connect-to-game`. The enum comes from the same domain list the step validator uses, so the two cannot drift. `reschedule-self` was previously only discoverable by probing validator errors.
  - `PrimitiveAction.payload` now describes each type's fields, including `reschedule-self`'s `option` values, the Timer rule (exactly one of `timerTimeOfDay` or `timerRelativeOffset`, or an `ocrOffset`), its ranges, and that it has effect only inside a queue run. The sequence create/update/get examples include a `reschedule-self` Timer step.
  - An unsupported or missing action type is still rejected with 400, and the message now ends with `(expected one of ...)`, listing the supported values; the leading text is unchanged.
  - No action type's acceptance, payload rules or runtime behaviour changed.
- Detection coordinate units documented in the OpenAPI document (101-detect-coordinate-units-docs, #188)
  - `POST /api/images/detect` match `x`/`y`/`width`/`height` and `bbox.*` are now described as fractions 0..1 of the capture frame's width/height (clamped, not pixels), and `bbox` as repeating the top-level box. `POST /api/images/detect-all` match `x`/`y`/`width`/`height` are described as pixels. Both operation descriptions state the difference and warn against comparing values from the two routes directly.
  - `templateId` (detect) and `imageId` (detect-all) are described as the same reference image identifier. The detect example now shows the top-level coordinates it really returns.
  - Documentation only: response values, field names and status codes are unchanged.
- Queue roster documented in the OpenAPI document (100-queue-roster-openapi-docs, #179)
  - `QueueDetailResponse.entries` now says it is the queue's current roster in run order, always an array and never null, and the queue's own entries rather than its linked template's. It also says that `GET /api/queues/{id}` is how the roster is read (there is no `GET /api/queues/{id}/entries`). It is no longer published as nullable.
  - The `QueueEntryResponse` fields are described: `entryId` for `DELETE /api/queues/{id}/entries/{entryId}`, and `sequenceName` null / `stale` true when the sequence no longer exists. The `POST`/`PUT /api/queues/{id}/entries` operations now point to the read path.
  - `GET /api/queues/{id}/monitor` no longer carries the single-queue summary, description and example it wrongly shared before.
  - Documentation only: routes, response bodies and status codes are unchanged.
- Sequence step nesting rules in the OpenAPI document (099-sequence-nesting-rules-docs, #178)
  - The `SequenceStep` schema and its `body`/`elseBody` properties now state the nesting rules the service enforces: a Loop body may hold Action, If and Break steps but not another Loop, an If branch may hold only Action steps plus Break when the If sits in a Loop body (an If inside an If branch is rejected), and a top-level Break is rejected. These were previously learned only from a 400 on save.
  - Documentation only: validation, its error messages and execution are unchanged.
- Resume queues after a service restart (098-resume-queues-on-restart, #203)
  - New per-queue option `resumeOnServiceStart` ("Resume after service restart" in the queue form), off by default. A queue that has it on and was Running when the service stopped is started again automatically once the service is back up. That covers a graceful restart, an upgrade, a host reboot and a crash.
  - Only queues that were really running come back. An operator stop, a run that completed or failed on its own, and a failure-policy stop all keep the queue Stopped, and queues without the option stay Stopped as before.
  - The resumed run is an ordinary fresh start from the linked template: At Queue Start and Timer entries behave as on any start, and the previous run's self-reschedules, live schedules and daily retries are not restored. One attempt per queue per service start, with each outcome in the service log (events 7300–7304).
  - The service keeps the ids of running queues in `<data>/queue-run-state.json`, written when a run starts and cleared when it ends outside a shutdown.
  - Perf note: one small file write per queue start and per run end, and one read at service start.
- Alternate reference images (097-multi-reference-image-target, #192)
  - A stored reference image can now carry up to 8 alternates: other stored images that also count as a match for it, such as night-lit crops of the same daylight art. Manage them with GET/PUT /api/images/{id}/alternates. PUT replaces the whole list and [] clears it. GET /api/images/{id}/metadata lists them too.
  - Every detection that names the image also scores its alternates, with the same threshold and without any change to the sequence. That covers sequence image conditions, wait-for-image steps, image-anchored taps, image-match triggers, the readiness gate and POST /api/images/detect. One image can therefore cover both day and night renderings, replacing hand-OR'd Break steps.
  - POST /api/images/detect matches gain an additive matchedReferenceId; 	emplateId keeps the requested id. With several references, matches are merged by score, with ties going to the image itself and then to alternates in order, and de-duplicated by overlap. Runtime detections log the alternate that matched.
  - Deleting an alternate never breaks detection: it is skipped with a warning and reported as exists: false. Deleting an image removes its own alternates list. Backups include alternate images and their lists, and restore re-applies them.
  - Unchanged: images without alternates (same scores, never routed through the new matcher), POST /api/images/detect-all, and thresholds.
  - Perf note: an image without alternates costs one extra sidecar-file existence check per detection. With N alternates, detection takes about N+1 single matches: measured 43.8 ms for one reference and 173.2 ms for four on a 1280×720 frame.
- "Before Each Run" queue schedule type (095-before-each-run-schedule, #202)
  - New queue-template schedule type `BeforeEachRun`, shown as "Before Each Run". Its entries run immediately before every timed, live-scheduled or self-rescheduled firing: time-of-day timers and their daily retries, relative timers, live schedules, and self-reschedule Timer / At Queue Start / Once Per Run firings. Each task that wakes a queue therefore starts from a known state, even if something changed during an idle pause.
  - Several firings due at one wake-up share a single pass, which runs before the first of them. Entries run in template order. Once-per-run steps, at-queue-start entries and after-every-step executions never trigger the pass.
  - Accounting matches After Every Step: these runs do not count as executed, a failure is counted and is non-fatal, and the task still runs. The entries appear in the execution log and are listed once in the queue monitor as "Before Each Run".
  - The template API accepts and returns `BeforeEachRun`, case-insensitively. The template editor has a new "Before each run" area.
  - Perf note: a template without Before Each Run entries adds only an empty-list check per firing. Otherwise the cost is the configured sequences' own run time, once per wake-up.
- Sequence time-limit cancellation reported distinctly (094-sequence-time-limit-reporting, #182)
  - A queue firing cut off by its time bound still reads `finalStatus: "failure"`, but its sequence's execution-log entry now also carries `cancellationReason: "sequence_time_limit"` and `timeLimitMs`. The fields appear in the list, detail and subtree responses. A timeout can now be told apart from a sequence that reached its own failure, and that includes a step that swallowed the cancellation. User stops, ordinary failures, successes, ad-hoc runs and older entries carry neither field.
  - `GET /api/sequences/{id}` adds read-only `effectiveWatchdogTimeoutMs`: the sequence's `watchdogTimeoutMs` when set, otherwise the 240000 ms default. It is ignored on writes.
  - The OpenAPI document now describes `watchdogTimeoutMs` (default 240000 ms, minimum 1, maximum 1800000 ms), the effective read-out and the new execution-log fields.
- Duplicate queues (083-duplicate-queues)
  - A new "Duplicate" action on the Queues page creates a copy of an existing queue: cycle-execution/idle-pause settings, linked template, linked game, and the queue's currently loaded entries are all copied over. The only required input is a new name, which must differ from the source queue's current name; the confirm button and the API both reject a resubmitted unchanged name.
  - The dialog also pre-fills the source queue's emulator (serial, instance name, instance index) but — unlike the name — lets it be changed or left as-is, so a duplicate can target a different emulator, which a normal edit does not allow.
  - The duplicate links to the *same* template as the source (no template copy) and is always created stopped with no execution history, regardless of whether the source was running at the time. The source queue itself is never modified.
  - API: `POST /api/queues/{id}/duplicate` with `{ "name": string, "emulatorSerial": string, "emulatorInstanceName"?: string, "emulatorInstanceIndex"?: number }`, returning `201 Created` with the new queue (same shape as `POST /api/queues`).
- Tap-point jitter (058-tap-point-jitter)
  - Every tap and swipe sent to the device now lands within a small random offset of its target instead of always hitting the exact same pixel, making repeated executions look more natural. Each axis offset is drawn independently from `[-radius, +radius]`; swipe start and end points are jittered independently; results are clamped so coordinates are never negative.
  - Applied automatically and centrally in the session input dispatch path, so it covers all origins: authored steps, image-detection-resolved primitive taps, recorder replays, and the raw `POST /sessions/{id}/inputs` API. No per-step opt-in/opt-out and no new authoring/execution UI controls.
  - New configuration parameter `GAMEBOT_TAP_JITTER_RADIUS_PX` (default `5`): `0` disables jitter entirely (pixel-exact input); negative/invalid values fall back to the default. Follows the standard precedence (default → saved config file → environment variable), appears in the generic UI Configuration variables list, and is documented in `ENVIRONMENT.md`.
  - Execution logs and step outcomes now report both the pre-jitter target and the post-jitter executed coordinates: tap details read "Tap targeted (X,Y), executed at (X',Y')" and step outcome payloads gain additive `executedPoint`, `targetSwipe`, and `executedSwipe` fields alongside the existing `resolvedPoint`.

### Changed
- Device errors of the session endpoints (106-wedged-device-liveness, #220)
  - `POST /api/sessions/{id}/inputs` can now return `504 device_timeout`: one action did not complete in `InputTimeoutMs`, and the service did not send the actions after it. The `results` before it keep their `dispatched` value.
  - `POST /api/sessions/{id}/inputs` can now return `503 device_not_live`, with `error.reason`: the service sent the inputs, but the device is not live, so each result is `dispatched: false`. A request with no dispatched action still gets `400 invalid_input_actions`.
  - `GET /api/emulator/screenshot` and `GET /api/sessions/{id}/snapshot` can now return `504 capture_timeout` when a direct capture does not complete in `CaptureTimeoutMs`.
  - The service now kills an `adb` process when its call is cancelled or times out. Before, a hung `adb shell input` or `screencap` process stayed alive. Each capture of the background capture loop now has the limit `CaptureTimeoutMs`, so one hung capture does not stop the loop.
- Break step success/failure execution statuses (066-break-step-status)
  - A break that **does not fire** (its condition evaluated false) now shows a distinct, neutral **"No break"** state in the execution logs instead of the old `Skipped` label — clearly signalling that the loop simply continued, and never the alarming red "Failed".
  - A break whose condition **cannot be evaluated** (a runtime error) is now treated exactly like a false condition — a non-influential "No break" — so execution continues and the run no longer fails. This reverses the previous behavior where a break-condition error aborted the run. The same guarantee applies to a loop-level `breakOn` condition on a while block, whose evaluation errors are now guarded.
  - A break that **fires** is reported as a success (fixing a latent miscolor where a fired break could fall through to the red "failure" styling). A non-firing break never marks the enclosing loop, sequence, or run as failed and is excluded from failure counts. No change to break authoring, break firing behavior, or the persisted log format — only the reported *outcome* of a break changes.

### Fixed
- A `condition` on a `Loop` step is a guard that the runtime obeys (110-loop-step-condition, #232)
  - `POST /api/sequences` (also with `dryRun: true`) accepted a `condition` on a top-level `Loop` step, but the service did not keep it, and the runner did not evaluate it. The loop ran when its condition was false, and the execution log showed no condition result for the loop.
  - Now the save endpoints keep the `condition` of a `Loop` step and return it on read. The runner evaluates it one time, before the first iteration, with the same rules as the guard of an `Action` step. When it is false, the loop body does not run, the loop entry has status `Skipped` with no iterations, and a later `commandOutcome` reads the loop as `skipped`. When the evaluation fails, the step fails and the sequence stops.
  - The loop entry of the run result and of the execution log has `conditionType` and `conditionResult` (`true`, `false` or `error`) when the loop has a guard.
  - Save-time validation checks the guard of a `Loop` step with the rules for the guard of an `Action` step. An incorrect guard gets a 400 that names the step. A `commandOutcome` reference to a body step of the same loop is not a prior step.
  - The OpenAPI description of the sequence step tells the guard rule.
  - **Web UI limit**: the web sequence editor does not show the guard of a `Loop` step. Write it through the API. If you save such a sequence in the web UI, the guard is removed.
- A `reschedule-self` time of day that has passed books the next day (109-reschedule-timeofday-nextday, #227)
  - A `reschedule-self` step with `option: Timer` and a `timerTimeOfDay` that had passed today booked the sequence for the current moment. The queue then ran the sequence again immediately, and again after each run, until the operator stopped the queue.
  - Now a time of day that is not later than the local time now books that time on the next local day, as the template `Timer` entry does. The offset is the offset of the local time zone for that day. A time of day that is still ahead today books today, as before.
  - `GET /api/queues/{id}/monitor` shows the `SelfReschedule` item at the next-day instant. `timerRelativeOffset`, `ocrOffset`, the other options and the template `Timer` entry do not change.
- `POST /api/images/detect` does not report a time-limited measurement as an absence (108-detect-timeout-alternates, #223)
  - When the time limit of a call (`Service:Detections:TimeoutMs`, 500 ms by default) expired, the call returned a `200` with an empty `matches` array and `limitsHit: true`. A caller read this as a real absence. An image with alternates met the limit in some calls only, because the image and all its alternates had one shared limit.
  - Now each reference (the image and each alternate that loaded) gets the full `TimeoutMs`. An image without alternates keeps the same limit.
  - When the limit expires, the call fails with `504` and `{ "code": "detection_timeout", "message": "..." }`. A `200` with an empty `matches` array is now always a real absence, and `limitsHit` is true only when `maxResults` cut the list of matches. Sequence conditions, image-anchored taps and `POST /api/images/detect-all` do not use this limit and do not change.
- The execution log names each command step by its own step ID (107-command-step-log-attribution, #221)
  - When two or more steps of a sequence ran the same command, each command node in the execution log had the `stepId` of the first step that uses that command. This occurred in `message`, `stepId`, `stepLabel` and `deepLink.stepId`. A step that did not run (for example, the body of an `If` whose condition was false) thus appeared to run.
  - Now each command node has the `stepId` of the step that ran it. This applies at the top level and in `If` bodies, `If` else branches and `Loop` bodies. `If` and `Loop` nodes do not change. The API shape and the message format do not change.
- A queue idle for over 30 minutes no longer fails its next scheduled run (104-queue-session-idle-eviction, #217)
  - A running queue holds one emulator session, and the service retired any session idle for longer than `Service:Sessions:IdleTimeoutSeconds` (1800 s by default), including that one. A queue waiting between self-booked firings touched nothing for the whole gap, so its own session was evicted, and at the next wake-up the run failed with `emulator connection lost mid-run ('<serial>')`. The queue stopped, lost its pending bookings, and its `BeforeEachRun` entries never ran. ADB still listed the device the whole time. `pauseWhenIdle` made no difference.
  - Sessions bound by a queue are now exempt from the idle sweep and end only when the queue's run ends. Ad-hoc sessions are still evicted exactly as before.
  - Defense in depth: if a queue finds its session missing before a firing, it binds a new session on the same serial once, moves background capture to it, logs a `SessionRebound` warning (event 1131), and carries on, so the `BeforeEachRun` entries and the due firing run. It fails with the unchanged `emulator connection lost` message only when the device cannot be bound again (not listed by ADB, no devices, or session capacity reached).
  - `GET /api/emulator/screenshot?serial=` for a serial with no bound session still returns 404 `session_not_found`, but the message now says to start a session (`POST /api/sessions/start`) or a queue on that device, so it no longer reads as "no such device".
  - Perf note: the idle sweep does one extra null check per session, and the pre-firing check is unchanged unless a session is actually missing.
- Queue health now reports an Idle Pause (096-idle-pause-health-paused, #199)
  - While a running queue was in an idle pause, `GET /api/queues/{id}` returned `health.paused: false` with a null `pausedAt` and `pauseReason`, even as `/monitor` reported `IdlePause` for the same queue. `health.paused` now covers both kinds of pause. During an idle pause, `pausedAt` is when the hold began, and `pauseReason` reads `idle pause: resumes at HH:mm`.
  - Added `health.pauseKind` (`idle` | `failurePolicy` | null), so a routine idle pause can be told apart from a failure-policy park that needs `POST /api/queues/{id}/resume`. If both were in force at once, the failure-policy pause is reported. Failure-policy pause values are unchanged, and `/resume` still releases only a failure-policy pause.
  - The OpenAPI document now describes `paused`, `pausedAt`, `pauseReason` and `pauseKind`.
  - Perf note: a health read takes at most two extra uncontended locks. The idle-pause poll loop is unchanged.

## [0.7.0] - 2026-06-02

### Added
- Queue execution runtime (051-queue-execution-runtime)
  - Starting a queue now runs it for real: the linked template is loaded server-side, a session is opened to the queue's bound emulator, and the template's sequences run in order — replacing the previous placeholder that only flipped status.
  - "Cycle execution" gains its runtime meaning: when enabled, the run repeats from the first sequence (reusing the template snapshot loaded at start) until stopped or a run-level failure; an empty template completes without busy-looping.
  - Stopping a queue aborts the run promptly, disconnects the emulator session, and records a "stopped manually" entry; the session is disconnected on every end path.
  - Every run writes exactly one terminating queue-run execution-log entry with its stop reason (completed full run / stopped manually / failure). Individual sequence failures are non-fatal — recorded per sequence while the run continues — whereas no resolvable linked template, an unreachable emulator at start, or a lost connection mid-run end the run as a failure.
  - Concurrency: one run per queue (a second start returns 409 `already_running`); queues bound to the same emulator may run concurrently (operator's responsibility).
  - Execution log: a queue run appears as a single top-level entry (`executionType: "queue"`) with its sequences and their steps nested beneath it, reusing the existing hierarchy/grid; the grid shows a "Queue" row type.
  - API: `POST /api/queues/{id}/start` launches the run (200 Running, 404, or 409 `already_running`); `POST /api/queues/{id}/stop` aborts and is a no-op when not running.
  - Internal: extracted the sequence-execution wiring into a reusable `ISequenceExecutionService` shared by the standalone execute endpoint and the queue engine.

### Changed
- Execution logs now reflect what was actually executed (049-execution-logs-hierarchy)
  - The execution-logs list shows only top-level executed entities — stand-alone commands and sequences. Commands invoked as part of a sequence run are no longer separate top-level rows; they are recorded as linked children (kept, not deleted) and nested under their sequence.
  - Top-level rows are now expandable: expanding a sequence reveals its ordered sub-elements (steps, invoked commands, primitive taps, conditions, loops, wait-for-image outcomes) with the same detail available before, and command sub-elements drill into their own primitive outcomes.
  - A running sequence appears as a single in-progress entry (new `running` status) created at start and finalized in place when it completes; the page polls (~2s) while any entry is running so sub-elements update live without a manual reload.
  - API: `GET /api/execution-logs` returns roots-only and each item gains `childCount`; `finalStatus` now includes `running`. New `GET /api/execution-logs/{id}/subtree` returns the nested execution tree.
  - Performance: roots-only listing and subtree fetch are in-memory filters over the existing log store (no extra I/O on the hot path); live updates use a bounded ~2s poll gated on the presence of an in-progress entry (no polling when idle).
  - Historical logs recorded before this change remain viewable as completed leaf rows (no migration required).

### Fixed
- Sequence step command names are now preserved across save/reopen cycles (`001-fix-sequence-step-names`)
  - Reopening a saved sequence restores each step's selected command and user-visible label without reverting to "Select command".
  - Execution-log detail entries now identify both the step label and the command name that ran, making logs operator-readable.
  - When a referenced command is deleted after a sequence was saved, the affected step shows the last-saved command name as unresolved instead of appearing blank; other steps in the same sequence are unaffected.

### Added
- Wait For Image primitive action (001-wait-for-image)
  - Added `WaitForImage` as an authorable step in both command and sequence flows.
  - Added optional `detectionTarget` and `timeoutMs` payload support with default timeout normalization.
  - Added command and sequence runtime behavior that treats `image_detected`, `timeout_elapsed`, and `image_unavailable` as terminal wait outcomes.
  - Extended execution-log detail payloads and UI rendering to show wait parameters and terminal wait exit conditions.
  - Added backend unit/integration/contract coverage and web-ui authoring/service/log rendering coverage for wait-step scenarios.

- Tap Wait-and-Retry Before Execution (036-tap-wait-retry)
  - Primitive tap steps now wait for the target image to appear before tapping, retrying up to a configurable number of times.
  - New environment variables for configuration:
    - `GAMEBOT_TAP_RETRY_COUNT` — maximum retry cycles (default 3; 0 = single check, no retries).
    - `GAMEBOT_TAP_RETRY_PROGRESSION` — multiplier applied to the wait time after each retry (default 1.0 = constant; >1 = exponential backoff).
    - `GAMEBOT_CAPTURE_INTERVAL_MS` — now also used as the base wait time between retry cycles (default 500ms, min 50ms).
  - Retry metadata encoded in `PrimitiveTapStepOutcome.Reason` field (e.g., `detected_after_2_retries`, `detection_failed_after_3_retries`, `cancelled_during_retry_N`).
  - Immediate cancellation support: cancelling during any wait period stops the retry loop within 1ms.
  - Source-generated `[LoggerMessage]` log entries for retry cycle tracing (EventIds 6009–6013).

- Background Screenshot Service (034-background-screenshot-service)
  - Per-session background capture loop runs on a dedicated thread, taking ADB screenshots at a configurable interval (`GAMEBOT_CAPTURE_INTERVAL_MS`, default 500ms, min 50ms).
  - Cached frames available instantly via `BackgroundScreenCaptureService.GetCachedFrame()` — dual-format cache (PNG bytes + Bitmap) so consumers choose their preferred format.
  - All `IScreenSource` consumers now read from the background cache instead of making direct ADB calls.
  - Screenshot endpoint (`GET /api/emulator/screenshot`) serves cached frames with fallback to direct ADB capture during startup.
  - Optional `sessionId` query parameter on screenshot endpoint for explicit session targeting.
  - Capture rate metric (FPS) displayed in the Execution tab for each running session.
  - Automatic lifecycle management: capture loop starts with session, stops when session ends or is evicted.
  - Rolling FPS calculation using a circular buffer of the last 10 capture durations.

### Changed
- Image match evaluation now uses OpenCV `Cv2.MatchTemplate` (CCoeffNormed) via `ITemplateMatcher` instead of brute-force pure-C# NCC. Reduces per-evaluation time from ~5 seconds to ~50 ms for full-screen regions.
- MVC controllers now serialize enums as strings (via `JsonStringEnumConverter`) for consistency with minimal API endpoints.

### Fixed
- Execution tab session status no longer shows "Unknown" due to integer enum serialization mismatch.
- Capture rate display moved to its own labeled line; only shown when data is available.
- Web-ui test warning noise reduced by stabilizing async Configuration test flows and Jest interop settings.

### Security
- Upgraded `jest-environment-jsdom` from 29.7.0 to 30.3.0 to resolve `@tootallnate/once` vulnerability (GHSA-vpq2-c234-7xj6).
- Upgraded `System.Drawing.Common` from 9.0.0 to 10.0.3 across all projects.

- Command Loop Steps (033-command-loops)
  - Count-based loops (`count`): execute body steps exactly N times.
  - While loops (`while`): re-evaluate condition before each iteration; skip body if false on entry.
  - Repeat-until loops (`repeatUntil`): execute body, then check exit condition; always runs at least once.
  - Break step (`Break`): unconditional or conditional early exit from a loop body.
  - `{{iteration}}` placeholder substitution in `CommandId` and action parameters inside loop bodies.
  - Configurable safety limit (`maxIterations`) per loop step and global `GAMEBOT_LOOP_MAX_ITERATIONS` (default 1000).
  - Per-iteration execution log entries (`LoopIterationOutcome`) with break detection.
  - Validation rules: no nested loops, no top-level breaks, no `{{iteration}}` outside loops, commandOutcome back-ref only.
  - Extended `/api/sequences/{id}/validate` endpoint with step-level loop validation.
  - UI visualization: `LoopBlockHeader`, `BreakStepRow`, `LoopBlock` components with "Add Loop" (count/while/repeatUntil) affordance in SequencesPage.

### Tests
- 15 loop validation unit tests, 15 runner loop tests, 9 template substitutor tests, 6 contract round-trip tests, 14 UI component tests.

## [2026-03-02]

### Added
- Execution Logs top-level navigation tab between `Execution` and `Configuration`.
- Execution Logs list page with sortable columns (`timestamp`, `objectName`, `status`) and per-column text filters.
- Readable execution detail view with summary, related objects, snapshot availability, and step outcomes (no raw JSON rendering).
- Responsive behavior for desktop split-pane and phone drill-down flow with preserved list state.
- Timestamp display mode toggle (exact local default, switchable relative) and latest-request-wins coordination under rapid query changes.
- Backend performance integration test for 1,000-log datasets with strict local and CI-relaxed p95 profiles.

### Changed
- Execution log repository query path now uses an in-memory index loaded once and incrementally updated, reducing repeated disk-deserialization overhead on list requests.

### Tests
- Added/updated coverage across unit, integration, contract, and web-ui tests for execution logs query/detail/responsive behavior.

## [2025-12-17]

### Added
- Command Sequences (Phase 1–5)
  - File-backed sequences persisted under `data/commands/sequences`.
  - Minimal API endpoints:
    - `POST /api/sequences` (create)
    - `GET /api/sequences/{id}` (get)
    - `POST /api/sequences/{id}/execute` (execute)
  - Delay handling: fixed `delayMs` and ranged `delayRangeMs { min, max }` with precedence rules (range overrides fixed when present).
  - Gating: per-step `gate { targetId, condition, confidence? }` evaluated with timeout; on timeout the sequence stops and returns `status = "Failed"`.
  - Telemetry: structured per-step logging via `LoggerMessage` delegates (sequence start/end, applied delays, gate decisions, command duration).
  - Tests: unit tests for delay ranges and gating; integration tests covering fixed delays and gating present/absent scenarios.

### Changed
- README updated with a new “Command Sequences” section including endpoints, auth header usage, and PowerShell examples for create/execute.

### Notes
- Authentication is required for all non-health endpoints; set `GAMEBOT_AUTH_TOKEN` or `Service:Auth:Token`.
- Storage root can be overridden via `GAMEBOT_DATA_DIR` or `Service:Storage:Root`.

## [2025-12-02]

### Added
- Image detections: Additive endpoint `POST /images/detect` returning normalized bounding boxes and confidences in [0,1]. Includes unit, integration, and contract tests.
- Operational metrics: `/metrics/process` endpoint exposing `workingSetMB`, `managedMemoryMB`, and `budgetMB`; integration test verifies working set remains under configured budget (T039).

### Release Notes
Image Match Detections feature shipped across stacked phases:
- Phase 1–2: Introduced OpenCvSharp4 dependency, template matcher, IoU/NMS utilities, domain exceptions, timing helper, DI wiring.
- Phase 3: Exposed `POST /images/detect` endpoint with validation, structured logging, and contract + integration tests.
- Phase 4: Backward compatibility validation—existing `/images` endpoints unchanged; immutability and OpenAPI presence tests.
- Phase 5: Normalization guarantees—coordinates and confidences now resolution & scale independent with dedicated unit/integration coverage.
- Phase 6: Performance & hardening—timeouts, metrics (duration/result count + process memory), stress tests, resource safeguards.

Configuration keys (override via env): `Service__Detections__Threshold`, `Service__Detections__MaxResults`, `Service__Detections__TimeoutMs`, `Service__Detections__Overlap`.
Operational guidance: Raise `Threshold` to reduce noise; monitor `/metrics/process` for memory trends and adjust budget or template sizes accordingly.

### Notes
- Backwards compatibility: Existing endpoints and trigger evaluators remain unchanged. Detection feature is additive and does not mutate stored images.

## [2025-11-26]

### Added
- OCR: Tesseract TSV integration
  - Pass `-c tessedit_create_tsv=1` to emit `output.tsv` alongside `output.txt`.
  - Parse TSV into word-level tokens (level=5) with floating-point confidences.
  - Reconstruct text from TSV tokens when `.txt` is not produced.
  - Force `en-US` numeric parsing to avoid locale-specific failures.
- Tests and fixtures
  - TSV fixtures under `tests/TestAssets/Ocr/tsv` and unit tests for header/rows/aggregation/malformed cases.
  - Updated `TesseractProcessOcr` tests to assert TSV args and behavior.
- Persistent reference image storage:
  - Disk-backed `ReferenceImageStore` under `data/images` with atomic PNG writes.
  - Endpoints: `POST /images`, `GET /images/{id}`, `DELETE /images/{id}`.
  - Integration test ensuring persistence across restart.

### Changed
- Confidence calculation now prefers TSV aggregate (scaled 0–1) and falls back to legacy text heuristic only when TSV is missing or invalid.
- Triggers: default `CooldownSeconds` is now 0 (was 60). Added a unit test to lock the default.
- Image trigger flow now supports persisted reference images across service restarts (no re-upload needed).

### Notes
- Backwards compatibility: existing triggers remain unchanged; the cooldown behavior only differs for newly created triggers relying on the default value.
- No persistence schema changes; ENV docs updated for OCR TSV usage.

## [Unreleased] - 2025-11-25

### Added
- Actions, Commands, and Triggers as first-class resources with file-backed repositories.
- Endpoints:
  - `/actions` CRUD and `/sessions/{id}/execute-action` execution.
  - `/commands` CRUD, `/commands/{id}/evaluate-and-execute`, and `/commands/{id}/force-execute`.
  - `/triggers` CRUD, `POST /triggers/{id}/test`, and `POST /triggers/evaluate`.
- Metrics: `/metrics/domain` exposes counts for actions, commands, and triggers.
- Migration script: `scripts/migrate-profiles-to-actions.ps1` to convert legacy profiles to actions/triggers.
- Structured Tesseract invocation logging (debug-level) capturing CLI, stdout/stderr with truncation guard, exit code, elapsed time, and correlation IDs.
- OCR coverage tooling: `tools/coverage/report.ps1` now emits Cobertura-derived summaries, writes `data/coverage/latest.json`, and enforces ≥70% coverage for `GameBot.Domain.Triggers.Evaluators.Tesseract*`.
- Coverage summary API surface: `GET /api/ocr/coverage` plus contract/integration tests so stakeholders can query latest coverage without parsing XML.
- 001-image-storage: Persistent reference image storage under `data/images` with atomic writes, structured LoggerMessage logging for `/images` endpoints, standardized error responses (`invalid_request`, `invalid_image`, `not_found`), and increased test coverage (evaluator edge cases and endpoint error paths). CI stability improvements: isolated storage via `Service__Storage__Root` + `GAMEBOT_DATA_DIR`, persistence test robustness, and evaluator GDI+ OOM fix using `Graphics.DrawImage`.

### Changed
- Configuration precedence clarified and enforced: Environment > Saved file > Defaults. See `ENVIRONMENT.md`.
- OCR: Improved preprocessing and dynamic environment-driven OCR stub; Tesseract integration remains optional but supported.
- README updated with new domain model and migration guidance.
- README + specs quickstart now document OCR logging toggles, coverage script usage, and `/api/ocr/coverage` flows (stale/missing behavior, bearer auth).
- `POST /commands/{id}/evaluate-and-execute` now surfaces `triggerStatus` + `message`, always persists trigger evaluation before dispatching actions, and emits structured telemetry (`TriggerExecuted`, `TriggerSkipped`, `TriggerBypassed`). Integration tests now assert both HTTP metadata and trigger repository state for satisfied, pending, cooldown, and disabled flows; quickstart instructions updated accordingly.

### Removed (Breaking)
- All `/profiles` endpoints and nested trigger routes.
- Background trigger worker; evaluation is now explicit via endpoints or command gating.
- Legacy session execute path `/sessions/{id}/execute`.

### Migration
1. Backup the `data/` directory.
2. Run the migration script:
   - Dry run: `pwsh ./scripts/migrate-profiles-to-actions.ps1 -DryRun`
   - Convert and delete originals: `pwsh ./scripts/migrate-profiles-to-actions.ps1 -DeleteOriginal`
3. Update clients to use `/actions`, `/triggers`, and `/commands` endpoints.

### Notes
- OpenAPI spec regenerated for the new endpoints.
- Full test suite green after refactor with additional tests (cycle detection, metrics).
