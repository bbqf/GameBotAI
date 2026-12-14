# Feature Specification: Back Up and Restore Game Accounts

**Feature Branch**: `231-game-account-backup`  
**Created**: 2026-12-14  
**Status**: Implemented  
**Input**: User description: "I want to be able to do backups and restores of the game accounts the bot automates. implement it in a possibly generic way, but for the only game that exists now - PNS. check the internet, how to do it, if you find no answer, I can help you later, I did it once manually, so I know it works, you just need to get a couple of files from the device. The backups have to be done per game and emulator, restores should work across emulators, i.e. copy of account information from one device to another."

**Frame requirements**: The user is a player with no technical knowledge (same frame as feature 230). The user must not look for files on the emulator, and must not use a command line. The game is Puzzles & Survival ("PNS", package `com.global.ztmslg`), on LDPlayer instances that GameBot already controls.

## Research Summary

This section records the web research that the user asked for.

- **The game has no documented file transfer.** The official way to move a Puzzles & Survival account is to bind it to Facebook, Twitter, Google Play, or Game Center in the in-game "User center", and to sign in with this account on the other device. No source tells which local files hold the account.
- **General Android practice**: a game keeps its local log-in data in its private app data folder on the device (usually small settings files). Only a device with root access can read and write this folder. LDPlayer instances can have root access (an instance setting). Some games also keep data in the shared storage of the device, which needs no root access.
- **Known risks** from other games: a game can bind its local log-in data to the identity of the device. Then a copy to another device does not log in, or makes a new guest account. A game of a different version can refuse old data.
- **Result of the web research**: The user confirmed that a manual copy of "a couple of files" works for PNS. No public source names the files. A search for `RIVERSDK_LOGIN_SP_STORAGE` and for the "River SDK" of 37GAMES found nothing.

### Examination of the PNS data on the LDPlayer instances (2026-12-14)

Four running LDPlayer 9 instances (Android 9) with PNS 7.0.239 and 7.0.241 were examined. The values of the files were not read or shown.

- **Private app data**: the user copied `shared_prefs/RIVERSDK_LOGIN_SP_STORAGE.xml` in the manual backup. The debug shell cannot read this folder ("Permission denied"). The instances have no root access (`su: not found`), and the game is not debuggable. The LDPlayer console commands (`ldconsole pull`, `ldconsole adb`) run as the same shell user, thus they cannot read it either.
- **Shared storage**: the folder `Android/data/com.global.ztmslg/files/river_sdk/` has one login cache file for each login type: `river_login_cache_ANYNOMOUS_TYPE` (guest; the spelling is from the game), `river_login_cache_GOOGLE_TYPE`, `river_login_cache_FACEBOOK_TYPE`. Each file is approximately 2 KB of Base64 text. (The user says that the contents are not encrypted. GameBot does not read the contents.) The debug shell can read and write this folder with no root access. One instance has two files (an old guest login and a newer Google login).
- The other folders of the shared storage are game downloads (asset bundles, logs, caches), not account data.
- LDPlayer can turn on root access for each instance (an instance setting). The change needs a restart of the instance. All four instances have root access off (`basicSettings.rootMode: false`).
- `adb root` does not work on these instances: "adbd cannot run as root in production builds". Thus the only access to the private folder is `su` (for example `adb shell su -c ...`), and LDPlayer gives `su` only when root access is on for the instance. The user's manual copy probably used this.
- **Decision**: The PNS declaration has the private file `shared_prefs/RIVERSDK_LOGIN_SP_STORAGE.xml` (required) and all files `river_sdk/river_login_cache_*` in the shared storage (optional). The design is generic: each game declares its account files, and the service copies only these files.

## Clarifications

### Session 2026-12-14

- Q: Which PNS files hold the account? → A: The user copied `shared_prefs/RIVERSDK_LOGIN_SP_STORAGE.xml` in the manual backup. The examination of the instances also found `files/river_sdk/river_login_cache_*` in the shared storage (FR-020).
- Q: After a backup or a restore, does root access stay on? → A: No. The system sets root access back to the value that it had before the operation (FR-012).
- Q: Can one backup run include more than one emulator? → A: No. One backup is for one emulator only (FR-001).
- Q: Does a downloaded backup file get protection? → A: No encryption. The file is a normal archive, and the UI warns that the file gives access to the account (FR-052).
- Q: Does GameBot ask before it changes root access and restarts the instance? → A: Yes, each time, with the number of restarts (FR-012). No setting turns the question off.
- Q: How long does GameBot keep safety backups of the target? → A: It makes none. The user makes a backup when needed (**Back up first**). A temporary copy only undoes a failed restore, and GameBot deletes it at the end (FR-040, FR-040a).
- Q: Does GameBot add the emulator, the login type, or the player name to the backup name? → A: No. The user types a name, or the default is the game and the date (FR-030). GameBot does not read the contents of the account files.
- Q: Does GameBot warn when the same account is on two emulators? → A: No. No warning; the user knows where the accounts are (FR-047).
- Q: Do the time limits include the root restarts? → A: No. SC-001, SC-005, and the 30 s limit of User Story 1 apply when root access is available. With a root change, an operation ends in less than 5 minutes (SC-007).
- Q: How does GameBot ask the confirmations for a stopped instance? → A: The UI asks all confirmations that the operation can need before the start. The job uses only the confirmations that it needs.
- Q: What happens when GameBot does not know the LDPlayer instance of a device, or cannot read its root setting? → A: GameBot offers no root change. When `su` is not found, it stops with the message "GameBot cannot read the game data on this emulator without root access." (FR-012).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Back up the game account of one emulator (Priority: P1)

The user opens "Account backups" (from the Games page, or from Settings > Account backups, or on the phone from More > Account backups). The user selects the game and the emulator (an LDPlayer instance by name). The user can type a name for the backup, for example "Main account". The user clicks **Back up**. The service stops the game for a short time, copies the account files of the game from the emulator to the service computer, and shows "Backup made". The list shows the backup with its name, the game, the emulator, the date, and the game version.

**Why this priority**: Without a backup, no restore is possible. A backup alone already protects the account against a damaged or removed emulator.

**Independent Test**: Log in to a PNS account on an emulator. Make a backup. Make sure that the backup is in the list with the correct game, emulator, date, and game version, and that its files are on the service computer.

**Acceptance Scenarios**:

1. **Given** a running emulator with the game installed and logged in, **When** the user clicks **Back up**, **Then** the service makes the backup in less than 30 seconds (when root access is available; with a root change, SC-007 applies) and shows "Backup made: Main account (PNS, LDPlayer-1)".
2. **Given** the game runs on the emulator, **When** the backup starts, **Then** the service stops the game before the copy, so that the files are complete. When the game ran before the backup, the service starts it again after the backup.
3. **Given** the selected emulator is stopped, **When** the user clicks **Back up**, **Then** the service starts it, waits until it is ready, and continues.
4. **Given** the game is not installed on the emulator, **When** the user clicks **Back up**, **Then** the service says "The game is not installed on this emulator." and makes no backup.
5. **Given** the emulator has no root access, **When** the backup starts, **Then** the service asks "GameBot must restart LDPlayer-1 two times (root access on, then off). Continue?" (FR-012). When the user continues, the service makes the backup and sets root access back to off. When the user cancels, the service makes no backup and says "GameBot cannot read the game data on this emulator without root access."
6. **Given** one or more of the declared account files are not on the emulator, **When** the backup runs, **Then** the service makes no backup and says "The game on this emulator has no account data. Log in to the game first." The details show the missing files.

---

### User Story 2 - Restore a backup to the same or to a different emulator (Priority: P1)

The user selects a backup in the list and clicks **Restore**. The user selects the target emulator: the emulator of the backup or a different LDPlayer instance with the game installed. The service shows a warning: "The account on the target emulator will be replaced. GameBot does not keep a copy of it. Make a backup first if you need it." with a **Back up first** button. The service stops the game, copies the account files to the target, and starts the game. At the end, the service shows "Restored. The game on LDPlayer-2 now uses the account Main account."

**Why this priority**: The restore across emulators is the main value that the user asked for: move or copy an account from one device to another.

**Independent Test**: Make a backup of account A on emulator 1. On emulator 2, log in to account B. Restore the backup of A to emulator 2. Start the game on emulator 2 and make sure that it shows account A. Make sure that the list has no new backup of B.

**Acceptance Scenarios**:

1. **Given** a backup of PNS from emulator 1, and emulator 2 with PNS installed, **When** the user restores the backup to emulator 2, **Then** the game on emulator 2 starts with the account of the backup.
2. **Given** the target emulator has account data of the game, **When** the user selects the target, **Then** the warning says that GameBot does not keep a copy of this account, and the **Back up first** button makes a backup of the target (User Story 1) before the restore continues.
3. **Given** the restore ends with success, **When** the user opens the list, **Then** the list has no new backup. The service kept no copy of the old account.
4. **Given** the copy to the target fails after the copy started, **When** the restore runs, **Then** the service puts the old files back on the target from its temporary copy and says "The restore failed. The emulator has its old account again."
5. **Given** the game is not installed on the target emulator, **When** the user starts the restore, **Then** the service says "Install the game on this emulator first." and offers the "Install the game" wizard (feature 230).
6. **Given** the backup came from a game version that is newer than the version on the target, **When** the user starts the restore, **Then** the service shows a warning that the game can refuse the data, and the user can continue or cancel.
7. **Given** the account of the backup is also on another emulator (the source emulator, or the target of an earlier restore), **When** the user restores it, **Then** the service shows no warning about this and does the restore.

---

### User Story 3 - Manage backups (Priority: P2)

The user sees all backups in one list, with filters for the game and the emulator. The user can rename a backup, add a note, and delete a backup. The user can download a backup as one file and import a backup file, for example to move it to another GameBot computer.

**Why this priority**: The list grows with each backup. Without management, the user cannot find the correct account.

**Independent Test**: Make three backups. Rename one, delete one, download one, import the downloaded file, and make sure that the list shows the correct backups.

**Acceptance Scenarios**:

1. **Given** backups of two emulators, **When** the user filters by emulator, **Then** the list shows only the backups of this emulator.
2. **Given** a backup, **When** the user deletes it and confirms, **Then** the service removes the backup and its files.
3. **Given** a downloaded backup file, **When** the user imports it, **Then** the backup is in the list with its original name, game, source emulator, date, and game version.
4. **Given** a file that is not a GameBot backup, or a backup for a game that GameBot does not know, **When** the user imports it, **Then** the service refuses it and shows the cause.

---

### Edge Cases

- The emulator, or the game process, is busy with a queue, a sequence run, a step-through, or a game install: the service refuses the backup or the restore, and shows the name of the active work.
- A second backup or restore comes for an emulator that has an active one: the service refuses it and shows the active one.
- The service restarts during a restore: at the start, the service finds the unfinished restore, puts the old files back on the target from its temporary copy, and deletes the temporary copy. The restore is shown as "interrupted".
- The service restarts after it turned on root access, and before it turned it off again: at the start, the service sets root access back to the value that it had before the operation (FR-012).
- The service cannot set root access back (for example, LDPlayer refuses the change): the result says that root access is still on for this instance, and tells the user how to turn it off in the LDPlayer settings.
- The game binds its account to the identity of the device, and the restored game makes a new guest account: the restore result tells the user to check the account in the game. When the user made a backup of the target first, the user can restore it. (The plan examines whether PNS needs the device identity.)
- The game of the backup has a different package name than the game on the target: the service refuses the restore. No override.
- The game definition of the game declares no account files: the **Back up** action is not available, with the reason "GameBot does not know how to back up this game."
- The service computer has not sufficient free storage: the service makes no backup and shows the cause.
- The game data on the emulator changes during the copy (the game did not stop): the service stops the game before each copy, and checks that the game is stopped.
- The user deletes the only backup of an account: the service asks for a confirmation that names the backup and says that the delete is permanent.
- The game updates itself on the target emulator after the restore: no effect on the restore.

## Requirements *(mandatory)*

### Functional Requirements

**General**

- **FR-001**: The system MUST let the user back up the account data of one game on one emulator, and restore a backup to the same emulator or to a different emulator. Only the user starts a backup or a restore, from the web UI or the API. Sequences and queues MUST NOT start them in this feature. Each backup and each restore is for one emulator only. A selection of more than one emulator in one run is not in scope.
- **FR-002**: Each backup MUST belong to one game and one source emulator. A backup MUST be restorable to each emulator that the system controls and that has the same game (same package name) installed.
- **FR-003**: The system MUST make sure that the emulator is running and connected before a backup or a restore. When the selected LDPlayer instance is stopped, the system MUST start it and wait until it is ready, the same as the game install (feature 230).
- **FR-004**: The system MUST refuse a backup or a restore on an emulator that a queue, a sequence run, a step-through, a game install, or another backup or restore uses, and MUST show the name of the active work. A backup or a restore MUST claim the emulator while it runs.
- **FR-005**: The system MUST stop the game on the emulator before it reads or writes the account files. After a backup, the system MUST start the game again when it ran before. After a restore, the system MUST start the game.
- **FR-006**: The system MUST show the state of each backup and restore (for example: starting the emulator, stopping the game, copying, restoring, done, failed, interrupted).
- **FR-007**: At the end of each backup and restore, the system MUST give a result with one simple sentence for the user, the steps to fix the problem on failure, an error code, and technical details in a closed part.
- **FR-008**: The system MUST write each backup, restore, rename, import, and delete in the standard log, with the game, the emulators, the backup name, and the result. The log MUST NOT contain the contents of the account files.

**Account file definition (generic)**

- **FR-010**: Each game MUST be able to declare its account data: a list of file or folder paths that hold the account, relative to the data locations of the game on the device (the private app data folder and the shared storage folder of the game). A path can have a file name pattern with `*` (for example `river_login_cache_*`). Only the files in this list go into a backup.
- **FR-011**: A gamepack MUST be able to give this declaration for its games, in the same way as it gives the trusted certificate fingerprints (feature 230). The declaration MUST NOT be able to name a path outside the data locations of the game.
- **FR-012**: When the account files are in the private app data folder and the emulator has no root access, the system MUST say so, and offer to turn on root access for this LDPlayer instance. Exceptions: when the system does not know the LDPlayer instance of the device (only a device serial), or cannot read the root setting of the instance, it MUST NOT offer a root change, and MUST stop with "GameBot cannot read the game data on this emulator without root access." A change of this setting needs a restart of the instance. The system MUST ask the user each time before it changes the setting or restarts the instance, with the text "GameBot must restart <instance> two times (root access on, then off). Continue?". No setting turns this question off. The API MUST need an explicit confirmation field for it. After the backup or the restore, the system MUST set root access back to the value that it had before the operation (and restart the instance again when it changed the value). It MUST do this also when the operation fails or is cancelled. When root access was on before, the system MUST NOT change it and MUST NOT restart the instance for it.
- **FR-013**: A game with no declaration MUST show the backup and restore actions as not available, with the reason.

**Puzzles & Survival**

- **FR-020**: The system MUST include the account data declaration for Puzzles & Survival (`com.global.ztmslg`) with these paths:
  - `shared_prefs/RIVERSDK_LOGIN_SP_STORAGE.xml` in the private app data folder (required).
  - `files/river_sdk/river_login_cache_*` in the shared storage folder of the game (optional; all files that agree with the pattern, one for each login type).
- **FR-021**: The plan MUST confirm the PNS declaration with a real test: back up an account on one instance, restore it on a different instance, and start the game. When the game does not start with the account of the backup, the declaration MUST get the missing files before the feature is complete.

**Backup**

- **FR-030**: A backup MUST hold the declared account files, and these data: a backup name (the user can type it; the default is the game and the date), the game and its package name, the source emulator (instance name), the game version on the source, the date, the reason (manual, import), and a content check value for each file.
- **FR-031**: When a declared file is missing on the emulator, the system MUST NOT make the backup, and MUST tell which files are missing. When a declared path is marked as optional in the declaration, a missing file of this path MUST NOT stop the backup.
- **FR-032**: The system MUST keep the backups on the service computer, in the data folder of the service. Backups MUST stay after a service update or restart.
- **FR-033**: The system MUST keep all backups until the user deletes them. It MUST NOT delete a backup automatically.

**Restore**

- **FR-040**: The system MUST NOT make or keep a backup of the target account (no safety backup). Before the files change, the system MUST make a temporary copy of the declared account files on the target, use it only to undo a failed or interrupted restore, and delete it at the end of the restore. When the temporary copy fails, the system MUST NOT change the target. The temporary copy MUST NOT be shown in the backup list.
- **FR-040a**: When the target has account data of the game, the restore warning MUST say that GameBot does not keep a copy of it, and MUST offer **Back up first**. **Back up first** makes a normal backup of the target (FR-030), and the restore continues after it.
- **FR-041**: The system MUST ask for a confirmation that names the target emulator and says that its account is replaced. The API MUST need an explicit confirmation field.
- **FR-042**: The system MUST replace only the declared account files of the game on the target. It MUST remove the declared files that are on the target but not in the backup. It MUST NOT change other game data or other apps.
- **FR-043**: After the copy, the system MUST give the restored files the correct owner and access rights of the game on the target, so that the game can read and change them.
- **FR-044**: The system MUST check the restored files against the content check values of the backup. When the check fails, or when the copy fails, the system MUST put the old files back on the target from the temporary copy and report "The restore failed. The emulator has its old account again."
- **FR-045**: The system MUST refuse a restore to a target with no installed game, or with a game of a different package name. It MUST offer the game install wizard (feature 230) when the game is not installed.
- **FR-046**: When the game version of the backup is newer than the game version on the target, the system MUST show a warning, and continue only when the user confirms.
- **FR-047**: The system MUST NOT warn when the account of the backup is also on another emulator. The user is responsible for where each account is.
- **FR-048**: When the service restarts during a restore, the system MUST put the old files back on the target from the temporary copy at the start, delete the temporary copy, and show the restore as "interrupted". When it cannot do this, it MUST keep the temporary copy and show which emulator has an incomplete account.

**Backup management**

- **FR-050**: The system MUST show a list of all backups with the name, the game, the source emulator, the date, the game version, the reason, and the note. The user MUST be able to filter by game and by emulator.
- **FR-051**: The user MUST be able to rename a backup, change its note, and delete it. A delete MUST need a confirmation.
- **FR-052**: The user MUST be able to download a backup as one file, and import such a file. The file MUST be a normal archive with no encryption. Before the download, the UI MUST show the warning "This file gives access to your game account. Keep it safe, and do not give it to other persons." The import MUST refuse a file that is not a valid backup, a file with incorrect content check values, a file with a path outside the data locations of the game, and a backup of a game that GameBot does not know.
- **FR-053**: The list MUST show, for each emulator, the backup that was restored on it last, when one exists.

**User interface**

- **FR-060**: The web UI MUST have an "Account backups" area with the list, the **Back up** action, and the **Restore** action.
- **FR-061**: Each game on the Games page (Authoring) MUST have a "Backups" action that opens the area with this game selected. A game with no declaration MUST show the action as not available, with the reason.
- **FR-062**: The "Account backups" area MUST have full phone support and MUST follow docs/mobile-ui-principles.md. The Games page stays desktop-only on a phone.
- **FR-063**: The main text MUST be simple, with no technical words. File paths, error codes, and check values MUST be only in the "Details" part.

### Key Entities

- **Account Data Declaration**: The list of account file and folder paths of one game, with the data location (private app data or shared storage) and an "optional" mark for each path. It comes from the game definition or a gamepack.
- **Account Backup**: One copy of the account files of one game from one emulator. It has a name, a note, the game, the package name, the source emulator, the game version, the date, the reason (manual, import), the list of files with their check values, and the files.
- **Backup Job**: One backup run on one emulator. It has the state, who started it, and the result.
- **Restore Job**: One restore of one backup to one target emulator. It has the backup, the target, the temporary copy of the old files (only while it runs), the confirmations of the user, the state, and the result.
- **Restore Record**: The last restore on each emulator: the emulator, the backup, and the date. The list uses it to show which backup was restored last on which emulator (FR-053).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A user with no technical knowledge can back up the account of one emulator, and restore it to a different emulator, in less than 2 minutes in total, with no command line and no file search, when root access is available on the two instances.
- **SC-002**: In 100% of the tests, a PNS account restored to a different emulator starts in the game with the same account as on the source emulator.
- **SC-003**: In 100% of the tests, a restore that fails leaves the target emulator with its old account.
- **SC-004**: No restore changes data on the target emulator other than the declared account files of the game.
- **SC-005**: A backup and a restore of PNS each take less than 60 seconds on a running emulator with root access available.
- **SC-007**: A backup or a restore with a root change (two restarts of the instance) ends in less than 5 minutes.
- **SC-006**: Support for a second game needs only a new account data declaration (for example in its gamepack), and no change to the service.

## Assumptions

- The emulators are the LDPlayer instances that the service already controls through its debug connection (feature 230). Other emulator types are not in scope, but the design must not prevent them.
- The required PNS account file is in the private app data folder of the game. Thus a backup and a restore of PNS need root access on the instance. Today the instances have no root access. GameBot turns it on as FR-012 says. (The plan also examines the LDPlayer commands `backupapp` and `restoreapp`, and whether they need root access.)
- A copy of the declared files is sufficient for PNS: the game does not bind the account to the identity of the device. The user's manual test confirms this. When the plan finds that this is not correct, the spec gets a change.
- The backups contain log-in data of the game account. They are kept on the service computer, with the same protection as the other service data. Encryption of the backups and of the downloaded files is not in scope (FR-052 gives a warning instead).
- Automatic backups (on a schedule, or as a sequence step) are not in scope. A later feature can add them.
- The binding of the account to Facebook, Google Play, or other external accounts in the game is not in scope. The user can still use it.
- The backup does not include the game files, the game downloads, or the game settings that are not in the declaration.
- This feature is different from the existing "Backup & Restore" of authoring data (commands, sequences, images; feature 057). The two areas must have different names in the UI ("Account backups" here).
- The game uses its package name to find the game data on the device. A game with no package name shows the actions as not available, with "Set the package name of the game first." (same rule as feature 230).
