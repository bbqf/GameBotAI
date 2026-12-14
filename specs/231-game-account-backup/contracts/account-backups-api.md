# Contract: Account Backups API

**Feature**: 231-game-account-backup | **Date**: 2026-12-14

All endpoints need the same authentication as the other `/api` endpoints. Errors use the problem details format (`application/problem+json`) with `title` = the error code, `detail` = the user sentence, and the extensions `fixSteps` (string array) and `actions` (string array), the same as the game install API (feature 230).

Route constants: `ApiRoutes.AccountBackups = "/api/account-backups"`, `ApiRoutes.AccountBackupJobs = "/api/account-backups/jobs"`, `ApiRoutes.AccountBackupRestores = "/api/account-backups/restores"`, `ApiRoutes.AccountDataDeclarations = "/api/account-backups/declarations"`. Swagger tag: `Account backups`.

The types `AccountBackup`, `AccountJob`, `RestoreRecord`, and `AccountDataDeclaration` are in [data-model.md](../data-model.md). An `AccountBackup` in a response has no file contents.

## GET /api/account-backups

Gives the backups, the newest first.

- Query: `gameId` (optional), `packageName` (optional), `instanceName` (optional; the source instance).
- **200**: `{ "items": [AccountBackup, ...], "lastRestores": [RestoreRecord, ...] }`.

## GET /api/account-backups/{id}

- **200**: `AccountBackup`.
- **404** `account_backup_not_found`.

## PATCH /api/account-backups/{id}

Changes the name or the note (FR-051).

```json
{ "name": "Main account", "note": "Farm account of December" }
```

- Both fields are optional. A `null` note removes the note.
- **200**: `AccountBackup`.
- **400** `validation_error`: the name is empty or longer than 100 characters, or the note is longer than 1000 characters.
- **404** `account_backup_not_found`.

## DELETE /api/account-backups/{id}

- Query: `confirm=true` is required (FR-051).
- **204**.
- **400** `confirmation_required`.
- **404** `account_backup_not_found`.
- **409** `account_backup_in_use`: an active restore job uses the backup.

## GET /api/account-backups/{id}/download

- **200**: `application/zip`, file name `<name>-<yyyyMMdd-HHmm>.gbaccount.zip` (research R-006). The UI shows the warning of FR-052 before the call.
- **404** `account_backup_not_found`.

## POST /api/account-backups/import

- Body: `multipart/form-data` with one file in the field `file`. Not more than 50 MB.
- **201**: `AccountBackup` with `reason` = `import`.
- **400** `invalid_backup_file`: not a zip, no `backup.json`, an unknown `formatVersion`, more than 200 files, or a size over the limit.
- **400** `invalid_backup_path`: a path breaks the path rules, or points outside the data folders of the game.
- **400** `backup_check_failed`: a SHA-256 value does not agree with the file.
- **409** `game_not_supported`: no declaration exists for the package name of the backup.

## GET /api/account-backups/declarations

Gives the effective declaration of each package (FR-013, FR-061).

- **200**: `{ "items": [AccountDataDeclaration, ...] }`.

## GET /api/account-backups/emulators

Gives the LDPlayer instances, the same list as `GET /api/installs/emulators` (feature 230), with one more field `rootMode` (`true`, `false`, or `null` when the configuration file is not readable).

## POST /api/account-backups/precheck

Gives the confirmations that a backup or a restore needs, and the errors that stop it before a job (research R-012). It changes nothing. A stopped instance stays stopped: then the answer has `instanceStopped: true` and the checks that need the device are not done (the job does them). For a stopped instance, `needsConfirmation` gives all confirmations that the job can need (`rootRestart` when root is not known to be available, and `replaceAccount` for a restore). The UI asks them before the start. The job uses only the confirmations that it needs after the instance started.

**Request**

```json
{ "kind": "restore", "gameId": "8ac4dc382f4c42778b33ea1270b669c4", "backupId": "…", "instanceIndex": 3 }
```

- `kind`: `backup` or `restore`.
- `gameId`: required for `backup`. For `restore`, the game comes from the backup.
- `backupId`: required for `restore`.
- `instanceIndex` or `deviceSerial`: exactly one is required. With `deviceSerial` only, GameBot does not know the LDPlayer index and cannot change root. Then `rootRestart` is never offered, and root access that is not available gives `root_not_available`.

**200**

```json
{
  "instanceName": "Farm-2",
  "instanceStopped": false,
  "gameInstalled": true,
  "targetVersionName": "7.0.241",
  "backupVersionName": "7.0.239",
  "needsConfirmation": ["rootRestart", "replaceAccount"],
  "blockingError": null
}
```

- `needsConfirmation` items: `rootRestart` (FR-012), `replaceAccount` (FR-040a, FR-041), `newerVersion` (FR-046).
- `blockingError`: `null`, or one of `game_not_installed`, `game_package_missing`, `game_not_supported`, `package_mismatch`, `emulator_busy`, `root_not_available` (root access is not available and GameBot cannot change it, FR-012 exceptions), `account_job_in_progress`, `ldplayer_not_found`.

## POST /api/account-backups

Starts a backup job (User Story 1).

```json
{ "gameId": "8ac4dc382f4c42778b33ea1270b669c4", "instanceIndex": 1, "name": "Main account", "confirmations": ["rootRestart"] }
```

- `instanceIndex` or `deviceSerial`: exactly one is required.
- `name`: optional. The default is in data-model.md.
- `confirmations`: the confirmations that the precheck gave. The job checks again and ends with `confirmation_required` when one is missing.
- **202**: `AccountJob` in the state `queued`, header `Location: /api/account-backups/jobs/{jobId}`.

## POST /api/account-backups/restores

Starts a restore job (User Story 2).

```json
{ "backupId": "…", "instanceIndex": 3, "confirmations": ["replaceAccount", "newerVersion"] }
```

- Same rules as `POST /api/account-backups`.
- **202**: `AccountJob` in the state `queued`, header `Location: /api/account-backups/jobs/{jobId}`.

## Errors before a job starts (both POST endpoints)

| Status | `title` | Case |
|---|---|---|
| 400 | `validation_error` | A required field is missing, or both `instanceIndex` and `deviceSerial` are given. |
| 404 | `game_not_found` | The game does not exist. |
| 404 | `account_backup_not_found` | The backup does not exist. |
| 404 | `emulator_instance_not_found` | No LDPlayer instance has this index. |
| 409 | `game_package_missing` | The game has no package name. |
| 409 | `game_not_supported` | No declaration exists for the package. |
| 409 | `account_job_in_progress` | An active account job uses the instance. The extension `jobId` has its ID. |
| 501 | `not_supported` | The host is not Windows, or `GAMEBOT_USE_ADB` is `false`. |

## GET /api/account-backups/jobs/{jobId}

- **200**: `AccountJob`.
- **404** `account_job_not_found`.

## GET /api/account-backups/jobs

- Query: `limit` (1 to 100, default 20).
- **200**: `{ "items": [AccountJob, ...] }`, the newest first.

## POST /api/account-backups/jobs/{jobId}/cancel

- **202**: `AccountJob`. A job before `writing` stops at once. A job in `writing`, `verifying`, or `undoing` ends after the files are complete (data-model.md).
- **404** `account_job_not_found`.
- **409** `account_job_ended`.

## Job error codes

Each code has a user sentence and fix steps. The UI shows the sentence first and the code only in "Details".

| Code | User sentence |
|---|---|
| `confirmation_required` | "Confirm the step first." |
| `emulator_busy` | "The emulator is busy with {name}. Try again when it is done." |
| `emulator_start_failed` | "GameBot cannot start the emulator." |
| `emulator_not_available` | "The emulator is not connected." |
| `game_not_installed` | "The game is not installed on this emulator." (action: `openInstallWizard`) |
| `package_mismatch` | "This backup is for a different game." |
| `root_not_available` | "GameBot cannot read the game data on this emulator without root access." |
| `root_change_failed` | "GameBot cannot change the root setting of this emulator." |
| `root_reset_failed` | "Root access is still on for this emulator. Turn it off in the LDPlayer settings." |
| `game_stop_failed` | "GameBot cannot stop the game." |
| `account_data_missing` | "The game on this emulator has no account data. Log in to the game first." |
| `storage_full` | "The computer has not sufficient free space for the backup." |
| `copy_failed` | "GameBot cannot copy the account files." |
| `restore_failed_undone` | "The restore failed. The emulator has its old account again." |
| `restore_undo_failed` | "The restore failed, and GameBot cannot put the old account back on {instance}." |
| `interrupted` | "The service stopped during the work. The emulator has its old account again." |
| `interrupted_needs_attention` | "The service stopped during the work. The account on {instance} is not complete." |
