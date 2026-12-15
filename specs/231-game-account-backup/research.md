# Research: Back Up and Restore Game Accounts

**Feature**: 231-game-account-backup | **Date**: 2026-12-14 | **Spec**: [spec.md](spec.md)

This file records the decisions of the plan. The examination of the LDPlayer instances and the web research are in the spec (Research Summary).

## R-001: Access to the private app data folder

**Decision**: Use `su` of LDPlayer through the debug shell: `adb -s <serial> shell su -c '<command>'`. The service copies a private file to a staging folder (`/data/local/tmp/gamebot-account/<jobId>/`) with `su`, makes it readable, and gets it with `adb pull`. For a restore, the service puts the file in the staging folder with `adb push`, and copies it to its place with `su`. The service removes the staging folder at the end of each job.

**Rationale**:
- `adb root` does not work on LDPlayer 9: "adbd cannot run as root in production builds" (examined on Farm-2).
- `ldconsole pull` and `ldconsole adb` run as the shell user (uid 2000). They cannot read `/data/data/<package>`.
- The game is not debuggable (`ro.debuggable=0`), thus `run-as` does not work.
- LDPlayer gives `su` only when the instance setting "Root" is on (`basicSettings.rootMode`).
- A copy through a staging folder keeps the bytes exact. A `cat` through the shell can change line ends.

**Alternatives considered**:
- `ldconsole backupapp` and `ldconsole restoreapp`: they back up the full app data (also the game downloads of 1 GB and more), in a format that is not documented. The spec needs only the declared files (FR-042, SC-004). Rejected.
- `adb backup`: Android 9 ignores apps that do not allow a backup, and the command needs a tap on the device. Rejected.
- `adb exec-out su -c cat`: it works for a read, but not for a write. One method for the two directions is simpler. Rejected.

**Status**: Confirmed by the real test (T073, see R-014).

**Check in the implementation**: The exact `su` form (`su -c '<command>'` or `su 0 <command>`) MUST be confirmed on a real LDPlayer 9 instance with root on (task of the real test, FR-021). The shell class has one method that builds the `su` command, thus a change has one place.

## R-002: Access to the shared storage

**Decision**: Use `adb pull` and `adb push` with the path `/sdcard/Android/data/<package>/<path>`. No `su` is necessary.

**Rationale**: The examination found that the shell user can read and write `Android/data/com.global.ztmslg/files/river_sdk/`. The storage layer of Android 9 sets the owner of the files.

**Alternatives considered**: Use `su` for all files. Rejected: a game with only shared files then needs root for no reason.

## R-003: Root access on and off

**Decision**:
1. The service reads the root setting from the instance configuration file `<LDPlayer folder>\vms\config\leidian<index>.config` (`"basicSettings.rootMode": true|false`). The LDPlayer folder is the folder of `ldconsole.exe` (existing `LdConsoleResolver`).
2. The service also checks `su` on the device (`adb shell which su`). Root access is "available" when `su` is found.
   - When the configuration file is not readable, the service uses the `su` check only. When `su` is not found, the service gives `root_not_available` and offers no root change, because it does not know the old value.
   - When the request has only a device serial and no LDPlayer index, the service cannot change root. It offers no root change and gives `root_not_available` when `su` is not found.
3. To turn root on: `ldconsole quit --index N`, wait until the instance is stopped, `ldconsole modify --index N --root 1`, `ldconsole launch --index N`, and wait until the device is ready (the boot wait of the existing start function).
4. To set root back: the same steps with `--root 0`.
5. Before step 3, the service writes a root change record (`account-backups\root-changes.json`) with the index, the old value, and the job. The service removes the record only after step 4 is done. At the start of the service, each record that stays gives a recovery: the service sets the old value back (R-009).

**Rationale**: `ldconsole modify` is the documented way to change an instance setting. LDPlayer reads the setting when the instance starts, thus the instance must stop first. The record makes sure that root does not stay on after a crash (spec, Edge Cases).

**Alternatives considered**:
- Change the configuration file directly. Rejected: LDPlayer writes the file when an instance stops, and a direct change can get lost.
- Keep root on. Rejected by the user (Clarifications).

## R-004: Account data declaration

**Decision**:
- A declaration has: the package name, and a list of paths. Each path has a location (`private` or `shared`), a relative path, and an `optional` flag. The last part of a path can have `*` (for example `files/river_sdk/river_login_cache_*`). A path that ends with `/` is a folder: the service copies all files in it, also in its sub-folders.
- **Built-in declarations**: the service has a built-in list with the declaration of Puzzles & Survival (FR-020).
- **Gamepack declarations**: a gamepack `games` entry (feature 230) gets an optional member `accountData`. A gamepack apply writes the declarations to `config\account-data-declarations.json`, with the same replace and rollback rules as the trusted certificates (existing `ITrustedGameCertificateStore` pattern).
- A gamepack declaration replaces the built-in declaration of the same package.
- Path rules: no absolute path, no `..`, no `\`, no empty part, `*` only in the last part, the characters `A-Z a-z 0-9 . _ - / *` only, and not more than 200 characters. A declaration has 1 to 20 paths. A path with a rule error makes the gamepack invalid (existing gamepack validator).

**Rationale**: The built-in list gives PNS support with no gamepack. The gamepack member gives support for a second game with no service change (SC-006). The path rules keep each copy inside the data folders of the game (FR-011).

**Alternatives considered**: A field in the game record (`games\<id>.json`). Rejected: the game record is local, and a declaration must come with the game content. A trust rule like the fingerprints (only signed or catalog gamepacks). Rejected: the paths can point only inside the data folders of the same game, thus the risk is low.

## R-005: Game identity and package name

**Decision**: The service finds the declaration through the package name of the game record (`GameArtifact.PackageName`). A game with no package name shows the actions as not available, with "Set the package name of the game first." The PNS record in the user data has no package name now. The quickstart tells the user to set `com.global.ztmslg` on the Games page. The service does not change the user data by itself.

**Rationale**: Same rule as feature 230 (FR-002 of that spec).

## R-006: Backup storage and archive format

**Decision**:
- Folder: `<data>\account-backups\<backupId>\` with `backup.json` (the metadata) and `files\private\<path>` and `files\shared\<path>`.
- Check value: SHA-256 of each file, in hex.
- Download format: one zip file `<name>-<date>.gbaccount.zip` with `backup.json` at the root and the `files\` folder. No encryption (Clarifications).
- Import: the service reads the zip with streams, checks the format version, the package name (it must have a declaration), each path (the rules of R-004, also against zip slip), each SHA-256 value, the file count (not more than 200), and the size (not more than 50 MB in total). Then it gives the backup a new id and the reason `import`.

**Rationale**: One folder for each backup makes a delete simple. The zip format is the format of the existing authoring backup (feature 057). The size limit is large: the PNS account files are approximately 5 KB.

## R-007: Stop and start of the game

**Decision**:
- Before a copy, the service checks the game process (`pidof <package>`). It stops the game with `am force-stop <package>`, and checks again that no process stays (3 tries, 1 s apart).
- After a backup, the service starts the game again only when it ran before (existing `LaunchAppAsync`).
- After a restore, the service always starts the game.

**Rationale**: A running game can write its settings files at any time. `force-stop` ends all processes of the package.

## R-008: Busy check and device claim

**Decision**: Use the existing `IDeviceClaimRegistry` with the claim prefix `account-backup:` and the name "Account backup", and the existing activity check for sequence runs and step-throughs. The checks are the same as in the game install job (`GameInstallService.ExecuteJobAsync`). The install service and the backup service show the name of each other in the busy message.

**Rationale**: FR-004. The registry already stops queues on a claimed device.

## R-009: Undo of a failed or interrupted restore

**Decision**:
- Before the first write on the target, the service pulls the declared files of the target to `<data>\account-backups\tmp\<jobId>\old\`, with a list of the files that exist (`old.json`).
- The restore job state is saved before each step (`checking`, `stopping game`, `copying old files`, `writing`, `checking files`, `starting game`).
- When a write or the SHA-256 check fails, the service removes the declared files on the target, puts back the files of `old.json`, and checks them.
- At the start of the service, a recovery task looks for restore jobs in the state `writing` or `checking files`. For each job, it puts the old files back (when the device is online and `su` is available), deletes the temporary folder, and marks the job `interrupted`. Then it sets root back from the root change records (R-003). When it cannot put the old files back, it keeps the temporary folder and marks the job `interruptedNeedsAttention` with the instance name (FR-048).

**Rationale**: FR-040, FR-044, FR-048, SC-003. The temporary copy is not a backup and is not in the list (Clarifications).

## R-010: Owner, access rights, and SELinux label of the restored private files

**Decision**: After the copy of a private file, the service runs with `su`:
- `chown <uid>:<uid> <file>` (the uid of the package on the target, from `stat -c %u /data/data/<package>`; the uid can be different on each instance),
- `chmod 660 <file>` (the rights of a `shared_prefs` file),
- `restorecon <file>` (the SELinux label of the app data).

The service makes the missing parent folders with the same owner, `chmod 771`, and `restorecon`.

**Rationale**: FR-043. A file with the owner `root` or a wrong label is not readable for the game, and the game then logs out. The uid was the same (10060) on the four examined instances, but this is not sure for all instances.

## R-011: Version check

**Decision**: The backup records the version name and the version code of the game on the source (`dumpsys package`, existing `GetInstalledPackageAsync`). A restore compares the version codes. When the code of the backup is higher than the code on the target, the precheck gives `newerVersion` (FR-046).

## R-012: Confirmations through the API

**Decision**: A precheck endpoint gives the confirmations that a backup or a restore needs: `rootRestart` (root is not available, R-003), `replaceAccount` (the target has account files), and `newerVersion` (R-011). The start request MUST give `true` for each confirmation that the precheck gave. The service checks again when the job starts. When a confirmation is missing, the job ends with the code `confirmation_required` and makes no change.

For a stopped instance, the precheck cannot read the device. It gives all confirmations that the job can need, and the UI asks them before the start. The job uses only the confirmations that it needs after the instance started.

**Rationale**: FR-012, FR-041, FR-046 need an explicit confirmation field. A stateless check is simpler than a job that waits for a decision (feature 230). The job checks again because the device can change after the precheck.

## R-013: Log

**Decision**: A new standard log kind `account-backup` (existing `StandardLogKinds`). Each backup, restore, rename, note change, import, and delete writes one entry with the game, the instances, the backup name, the result, and the error code. The entry has no file contents and no SHA-256 values.

## R-014: Real test of the PNS declaration (FR-021)

**Decision**: The implementation has a manual test task on the user's LDPlayer instances:
1. Make a backup of the account on one instance (root on for the operation, then off).
2. Restore it to a different instance.
3. Start the game and check the account.

When the game does not start with the account, the declaration gets the missing files (candidates: other files of `shared_prefs`, and the device identity settings). The feature is not complete before this test passes. The task also confirms the `su` form (R-001) and the `ldconsole modify --root` steps (R-003).

**Rationale**: The user's manual copy worked, but the exact steps of that copy are not known. Automatic tests use a fake device shell, thus only a real test can prove SC-002.

**Result (2026-12-15, version 1.13.5)**: Passed. The user made a backup of the PNS account on Farm-2 with the installed service, restored it, and reports that the restore works. Thus the built-in PNS declaration needs no more files. The `su` form (R-001) and the root steps (R-003) work.
- Backup on Farm-2: 27 s, from the start to the end of the job (job record).
- The restore time was not recorded.
- Version 1.13.4 had a UI problem: the restore dialog opened out of view. PR #468 (version 1.13.5) fixed it.
