# Data Model: Back Up and Restore Game Accounts

**Feature**: 231-game-account-backup | **Date**: 2026-12-14

All files are in the data folder of the service (`<data>`). All JSON files use camelCase names.

## AccountDataDeclaration

The account files of one game (spec FR-010, research R-004).

| Field | Type | Rules |
|---|---|---|
| `packageName` | string | Required. An Android package name. |
| `paths` | list of `AccountDataPath` | 1 to 20 items. |
| `source` | string | `builtIn` or `gamepack`. Not in the gamepack file. |
| `gamepackName` | string? | Set when `source` is `gamepack`. |
| `gamepackVersion` | string? | Set when `source` is `gamepack`. |

**AccountDataPath**

| Field | Type | Rules |
|---|---|---|
| `location` | string | `private` (`/data/data/<package>/`) or `shared` (`/sdcard/Android/data/<package>/`). |
| `path` | string | Relative. No `..`, no `\`, no empty part, no leading `/`. Characters `A-Z a-z 0-9 . _ - / *`. Not more than 200 characters. `*` only in the last part. A path that ends with `/` is a folder (all files, also in sub-folders). |
| `optional` | bool | Default `false`. A missing required path stops the backup (FR-031). |

**Built-in declaration of Puzzles & Survival** (FR-020):

```json
{
  "packageName": "com.global.ztmslg",
  "paths": [
    { "location": "private", "path": "shared_prefs/RIVERSDK_LOGIN_SP_STORAGE.xml", "optional": false },
    { "location": "shared", "path": "files/river_sdk/river_login_cache_*", "optional": true }
  ]
}
```

**Gamepack member**: a `games` entry of a gamepack (feature 230) gets the optional member `accountData` with the `paths` list. Example:

```json
"games": [
  {
    "packageName": "com.global.ztmslg",
    "trustedCertificateSha256": ["…"],
    "accountData": { "paths": [ { "location": "private", "path": "shared_prefs/RIVERSDK_LOGIN_SP_STORAGE.xml" } ] }
  }
]
```

**Store**: `<data>\config\account-data-declarations.json`. A gamepack apply replaces the entries of this gamepack, and keeps the entries of the previous version for a rollback (the same rules as `config\trusted-game-certificates.json`). The effective declaration of a package is the newest gamepack declaration, or else the built-in declaration.

## AccountBackup

One backup (FR-030). File: `<data>\account-backups\<id>\backup.json`. The files are in `<data>\account-backups\<id>\files\private\…` and `…\files\shared\…`.

| Field | Type | Rules |
|---|---|---|
| `formatVersion` | int | `1`. |
| `id` | string | 32 hex characters. A new id on import. |
| `name` | string | 1 to 100 characters. Default: `<game name> <yyyy-MM-dd HH:mm>`. |
| `note` | string? | Not more than 1000 characters. |
| `gameId` | string? | The game record of the backup, when it exists on this service. |
| `gameName` | string | The game name at the time of the backup. |
| `packageName` | string | Required. |
| `sourceInstanceName` | string | The LDPlayer instance name, for example `Farm-1`. |
| `sourceInstanceIndex` | int? | The LDPlayer index at the time of the backup. |
| `sourceDeviceSerial` | string | For example `emulator-5558`. |
| `gameVersionName` | string? | From `dumpsys package`. |
| `gameVersionCode` | long | From `dumpsys package`. |
| `createdAtUtc` | date and time | |
| `reason` | string | `manual` or `import`. |
| `importedAtUtc` | date and time? | Set for `import`. |
| `files` | list of `AccountBackupFile` | 1 to 200 items. |

**AccountBackupFile**

| Field | Type | Rules |
|---|---|---|
| `location` | string | `private` or `shared`. |
| `path` | string | The real relative path (no `*`). Path rules of `AccountDataPath`. |
| `size` | long | Bytes. |
| `sha256` | string | 64 hex characters, lowercase. |

## AccountJob

One backup or one restore on one emulator. The spec names two entities, "Backup Job" and "Restore Job". The design has one type for both: a Backup Job is an `AccountJob` with `kind` = `backup`, and a Restore Job is an `AccountJob` with `kind` = `restore`. File: `<data>\account-backups\jobs\<id>.json`. The service keeps the newest 100 jobs.

| Field | Type | Rules |
|---|---|---|
| `id` | string | 32 hex characters. |
| `kind` | string | `backup` or `restore`. |
| `state` | string | See the states below. |
| `stateText` | string? | Simple text for the UI, for example "Stopping the game…". |
| `packageName` | string | |
| `gameName` | string | |
| `instanceName` | string | The target of a restore, or the source of a backup. |
| `instanceIndex` | int? | |
| `deviceSerial` | string | |
| `backupId` | string? | The backup of a restore, or the new backup of a backup job (on success). |
| `backupName` | string? | |
| `confirmations` | list of string | The confirmations in the request: `rootRestart`, `replaceAccount`, `newerVersion`. |
| `rootChanged` | bool | True when the job turned root on. |
| `gameWasRunning` | bool | For a backup: start the game again at the end. |
| `startedBy` | string? | The user name, when authentication is on. |
| `createdAtUtc`, `endedAtUtc` | date and time | |
| `errorCode` | string? | See the contract. |
| `userMessage` | string? | One simple sentence. |
| `fixSteps` | list of string | |
| `details` | string? | Technical text, no file contents. |

**States**

```text
queued -> startingEmulator -> checking -> [enablingRoot] -> stoppingGame
  backup:  -> copying -> [disablingRoot] -> startingGame? -> done
  restore: -> savingOldFiles -> writing -> verifying -> [disablingRoot] -> startingGame -> done
failure in writing or verifying -> undoing -> [disablingRoot] -> failed   (the old files are on the target)
any state -> failed | cancelled            (cancel is possible before `writing` only)
service restart in writing, verifying, or undoing -> interrupted | interruptedNeedsAttention
```

- Active states: `queued`, `startingEmulator`, `checking`, `enablingRoot`, `stoppingGame`, `copying`, `savingOldFiles`, `writing`, `verifying`, `undoing`, `disablingRoot`, `startingGame`.
- End states: `done`, `failed`, `cancelled`, `interrupted`, `interruptedNeedsAttention`.
- A cancel during `writing`, `verifying`, or `undoing` waits until the files are complete (all new or all old). Then the job ends as `cancelled` or `failed`.
- `disablingRoot` runs also after a failure or a cancel, when `rootChanged` is true.

## RootChangeRecord

A root change that the service must set back (research R-003). File: `<data>\account-backups\root-changes.json` (a list).

| Field | Type | Rules |
|---|---|---|
| `instanceIndex` | int | |
| `instanceName` | string | |
| `previousRootMode` | bool | Always `false` in this feature (the service changes root only when it was off). |
| `jobId` | string | |
| `changedAtUtc` | date and time | |

The service writes the record before `ldconsole modify --root 1`, and removes it after the instance runs again with the old value.

## RestoreRecord

The last restore on each emulator (FR-053). File: `<data>\account-backups\restore-records.json` (a list, one item for each instance name and package).

| Field | Type |
|---|---|
| `instanceName` | string |
| `packageName` | string |
| `backupId` | string |
| `backupName` | string |
| `restoredAtUtc` | date and time |
| `jobId` | string |

A delete of a backup keeps the record, with the name of the backup.

## Temporary files

| Place | Content | Removed |
|---|---|---|
| `<data>\account-backups\tmp\<jobId>\new\` | Files of a backup job before the move to the backup folder. | At the end of the job, and at the start of the service. |
| `<data>\account-backups\tmp\<jobId>\old\` and `old.json` | The old files of the target of a restore (research R-009). | At the end of the job. At the start of the service after the undo. Kept for `interruptedNeedsAttention`. |
| `/data/local/tmp/gamebot-account/<jobId>/` on the device | Staging folder for private files (research R-001). | At the end of each job. |

## Relations

- A game record (`games\<id>.json`) has a package name. The package name selects the effective `AccountDataDeclaration`.
- An `AccountBackup` has one package name and one source instance. A restore can use each instance with the same package installed (FR-002).
- An `AccountJob` of the kind `restore` uses one `AccountBackup`. An `AccountJob` of the kind `backup` makes one `AccountBackup`.
- A `RestoreRecord` points to the last `AccountBackup` restored on an instance.
