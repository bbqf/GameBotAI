# Contract: Game Install API

**Feature**: 230-emulator-game-install | **Date**: 2026-12-14 (rewritten for the frame requirements)

All endpoints need the same authentication as the other `/api` endpoints. Errors use the problem details format (`application/problem+json`) with `title` = the error code, `detail` = the user sentence, and the extensions `fixSteps` (string array) and `actions` (string array).

Route constants: `ApiRoutes.Installs = "/api/installs"`, `ApiRoutes.InstallEmulators = "/api/installs/emulators"`, `ApiRoutes.InstallSources = "/api/installs/sources"`, `ApiRoutes.PackageFiles = "/api/installs/package-files"`, `ApiRoutes.TrustedGameCertificates = "/api/installs/trusted-certificates"`. Swagger tag: `Game install`.

## POST /api/installs

Starts an install job.

**Request**

```json
{
  "gameId": "puzzles-survival",
  "instanceIndexes": [0, 1],
  "deviceSerials": null,
  "sourceType": "googlePlay",
  "fileNames": null,
  "savedSourceId": null,
  "timeoutMinutes": null
}
```

- `instanceIndexes` or `deviceSerials`: exactly one of the two is required, with 1 to 10 values and no duplicates. Use `instanceIndexes` when `GET /api/installs/emulators` gives an index. A stopped instance is started by its job (state `startingEmulator`). The service makes one job for each value and runs them one after another (research.md R-008a).
- `sourceType`: `googlePlay`, `apkPure`, `local`, or `savedSource`.
- `fileNames`: required for `local` only. Not permitted for the other types.
- `savedSourceId`: required for `savedSource` only.
- `timeoutMinutes`: permitted for `googlePlay` only. Default 30. Range 1 to 180.

**202**: the `InstallRun` with its jobs (`{ "run": InstallRun, "jobs": [InstallJob, ...] }`, see data-model.md), all jobs in the state `queued`, and the header `Location: /api/installs/runs/{runId}`.

**Errors before the job starts**

| Status | `title` | Case |
|---|---|---|
| 400 | `validation_error` | A required field is missing, a field is not permitted for the source type, or a value is out of range. |
| 400 | `file_outside_folder` | A file name has a folder part or points outside the folder. |
| 404 | `game_not_found` | The game does not exist. |
| 404 | `saved_source_missing` | The saved source does not exist. |
| 409 | `game_package_missing` | The game has no package name. |
| 404 | `emulator_instance_not_found` | No LDPlayer instance has this index. |
| 409 | `emulator_not_available` | `deviceSerial` is given and the device is not connected. |
| 409 | `install_in_progress` | An active run has a job for one of the devices. The extension `runId` has its ID. |
| 501 | `not_supported` | The host is not Windows, or `GAMEBOT_USE_ADB` is `false`. |

An emulator that a queue, a sequence run, or a step-through uses does not refuse the request (FR-004). The job of that emulator fails with `emulator_busy` when its turn comes, and the run continues.

All other errors come later, in the job.

## GET /api/installs/runs/{runId}

- **200**: `{ "run": InstallRun, "jobs": [InstallJob, ...] }`, the jobs in run order.
- **404** `install_run_not_found`.

## POST /api/installs/runs/{runId}/cancel

Cancels the job that runs and changes the jobs that did not start to `cancelled`.

- **202**: `{ "run": InstallRun, "jobs": [...] }`.
- **404** `install_run_not_found`. **409** `install_run_not_active`.

## GET /api/installs

- Query: `limit` (1 to 100, default 20), `deviceSerial` (optional), `gameId` (optional), `runId` (optional).
- **200**: `{ "items": [InstallJob, ...] }`, newest first.

## GET /api/installs/{id}

- **200**: `InstallJob`.
- **404** `install_not_found`.

## GET /api/installs/{id}/screen

The live screen of the emulator of the job (research.md R-005).

- **200**: `image/png`. The header `Cache-Control: no-store`.
- **404** `install_not_found`.
- **409** `install_not_active`: the job is in an end state.
- **503** `screen_unavailable`: ADB gave no picture.

## POST /api/installs/{id}/accept-risk

Continues a job in the state `awaitingRiskDecision` (FR-034, FR-036).

**Request**

```json
{ "acceptRisk": true }
```

- **202**: `InstallJob` with `riskAcceptance` set. The state changes to `installing`.
- **400** `risk_acceptance_required`: the body has no `acceptRisk: true`.
- **404** `install_not_found`.
- **409** `install_not_awaiting_decision`: the job is not in `awaitingRiskDecision`.

## POST /api/installs/{id}/gamepack-decision

Answers the gamepack offer of a job in the state `awaitingGamepackDecision` (FR-039).

**Request**

```json
{ "getGamepack": true }
```

- `true`: the job installs the offered gamepack from the catalog, then continues. `false`: the job continues with no gamepack.
- **202**: `InstallJob`.
- **400** `validation_error`: `getGamepack` is missing.
- **404** `install_not_found`.
- **409** `install_not_awaiting_decision`.

## POST /api/installs/{id}/cancel

Cancels a job in an active state. The service stops the ADB process or the download, and removes the temporary files. In `awaitingRiskDecision`, this is the "Cancel" of the warning.

- **202**: `InstallJob`. The state changes to `cancelled`.
- **404** `install_not_found`.
- **409** `install_not_active`.

## GET /api/installs/emulators

The emulator list of the wizard (research.md R-007a).

**200**

```json
{
  "ldPlayerFound": true,
  "items": [
    { "index": 0, "name": "LDPlayer", "state": "running", "deviceSerial": "emulator-5554", "busyBy": null },
    { "index": 1, "name": "LDPlayer-1", "state": "stopped", "deviceSerial": "emulator-5556", "busyBy": null }
  ]
}
```

- When `ldconsole` is not found, `ldPlayerFound` is `false`, and `items` has the running ADB devices with `index: null`.
- An empty `items` list is valid. The wizard then shows the message of `no_emulator_instance` or `ldplayer_not_found`.

## GET /api/installs/status?gameId=&instanceIndex= (or &deviceSerial=)

For a stopped instance, `deviceState` is `stopped`, and the fields that need the device (`installed`, `hasPlayStore`, `hasGoogleAccount`) are `null`.

The data for the first step of the wizard.

**200**

```json
{
  "gameId": "puzzles-survival",
  "instanceIndex": 0,
  "instanceName": "LDPlayer",
  "deviceSerial": "emulator-5554",
  "deviceState": "device",
  "installed": true,
  "installedVersionName": "7.0.159",
  "installedVersionCode": 70159,
  "installSource": "apkPure",
  "installedAtUtc": "2026-12-14T10:15:00Z",
  "hasPlayStore": true,
  "hasGoogleAccount": false,
  "hasTrustedCertificate": true,
  "activeJobId": null,
  "activeRunId": null
}
```

- `installSource` and `installedAtUtc`: from the `InstalledGameRecord` of this serial and package (data-model.md). `installSource` is `googlePlay`, `apkPure`, `local`, `savedSource`, or `unknown` (no record). The service does not use `installerPackageName` for this (research.md R-014). The wizard shows **Update** when `installed` is true and `installSource` is not `googlePlay` or `unknown`.
- `activeJobId` and `activeRunId`: the job and the run that are active on this device, or `null`.
- **404** `game_not_found`. **409** `game_package_missing`. **409** `emulator_not_available`.

## GET /api/installs/package-files

Lists the package files in the package folder (Advanced).

**200**

```json
{
  "folder": "C:\\GameBot\\data\\packages",
  "files": [
    {
      "fileName": "puzzles-survival-7.0.159.apkm",
      "kind": "apkm",
      "sizeBytes": 547912345,
      "modifiedAtUtc": "2026-12-14T10:00:00Z",
      "packageName": "com.global.ztmslg",
      "versionName": "7.0.159",
      "versionCode": 70159,
      "splitName": null,
      "readError": null
    }
  ]
}
```

- Sorted by `modifiedAtUtc`, newest first. An empty folder gives `files: []`.
- **409** `packages_folder_missing`.

## GET /api/installs/trusted-certificates?packageName=

- **200**: `{ "items": [TrustedGameCertificate, ...] }`. Read only. Only a gamepack apply changes the list.

## Saved sources (Advanced)

- `GET /api/installs/sources` → **200** `{ "items": [InstallSource, ...] }`, sorted by `name`.
- `POST /api/installs/sources` → **201** `InstallSource` with `Location`. **400** `validation_error`. **409** `source_name_exists`.
- `PUT /api/installs/sources/{id}` → **200**. **404** `saved_source_missing`. **409** `source_name_exists`.
- `DELETE /api/installs/sources/{id}` → **204**. **404** `saved_source_missing`. A job that runs from this source continues with the values that it read at start.

**Body of POST and PUT**

```json
{
  "name": "Puzzles & Survival (mirror)",
  "downloadUrl": "https://example.org/files/com.global.ztmslg.apk",
  "packageName": "com.global.ztmslg",
  "certificateSha256": null
}
```

## Effect on other APIs

- The catalog index can have the new optional member `gamePackages` on each gamepack (data-model.md). `GET /api/gamepacks/catalog` shows it.
- Gamepack install, update, rollback, and the catalog install (feature 143, 147, 148): a gamepack file can have the new member `games` (data-model.md). The validation refuses bad values with the existing problem format. The apply writes the trusted certificates.
- `POST /api/queues/{id}/start` and the scheduled queue start: when an install holds the device, the existing device claim refusal (feature 079) names "Game install".
- The standard log list accepts `kind=install`.
