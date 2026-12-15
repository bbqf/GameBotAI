# Contract: Emulators API

**Feature**: 234-emulator-management | **Date**: 2026-12-15

All endpoints need the same authentication as the other `/api` endpoints. Errors use the problem details format
(`application/problem+json`) with `title` = the error code, `detail` = the user sentence, and the extensions `fixSteps`
(string array) and `fields` (object: field name to sentence, only for `emulator_settings_invalid` and
`emulator_name_invalid`). This is the format of features 230 and 231.

Route constants: `ApiRoutes.Emulators = "/api/emulators"`, `ApiRoutes.EmulatorJobs = "/api/emulators/jobs"`,
`ApiRoutes.EmulatorTypes = "/api/emulators/types"`, `ApiRoutes.EmulatorRecommended = "/api/emulators/recommended"`.
Swagger tag: `Emulators`.

`{key}` is the instance key `<typeId>:<index>`, for example `ldplayer:4`. The types `EmulatorRow`, `EmulatorSettings`,
`EmulatorJob`, and `SettingDifference` are in [data-model.md](../data-model.md). No response has identity values (IMEI,
IMSI, SIM serial, Android ID, MAC).

## GET /api/emulators/types

Gives the emulator types that GameBot knows.

- **200**: `{ "items": [ { "typeId": "ldplayer", "name": "LDPlayer", "available": true, "version": "9.2.6.1",
  "capabilities": ["start", "stop", ...], "limits": { ... } } ], "hostCpuCores": 16, "hostMemoryMb": 32768 }`.
- The form shows a warning when the CPU cores or the memory of an instance are more than the host values (spec, Edge
  Cases). The save is still possible.

## GET /api/emulators

Gives all instances of all available types, ordered by type and index (FR-005). Also gives the failed create and copy
jobs that made no instance (FR-017c).

- **200**: `{ "anyTypeAvailable": true, "items": [EmulatorRow, ...], "recommendedCount": 3, "notRecommendedCount": 2 }`.
- When no type is available: **200** with `anyTypeAvailable: false` and an empty list (User Story 1, scenario 3).

## GET /api/emulators/{key}

- **200**: `EmulatorRow`.
- **404** `emulator_instance_not_found`, `emulator_type_not_found`.

## PUT /api/emulators/{key}/settings

Changes the settings of one instance (FR-008 to FR-011). The call waits for the end (research R-008).

```json
{ "settings": { "memoryMb": 4096, "frameRate": 30 }, "confirmRestart": false }
```

- `settings`: only the changed fields. A missing or null field does not change.
- `confirmRestart`: required as `true` when the instance runs.
- **200**: `EmulatorRow` with the new values.
- **400** `emulator_settings_invalid` (with `fields`).
- **404** `emulator_instance_not_found`.
- **409** `emulator_restart_required`, `emulator_busy`, `emulator_root_locked` (the request changes `root`),
  `emulator_settings_unknown`, `capability_not_supported`.
- **500** `emulator_stop_failed`, `emulator_start_failed`, `emulator_settings_not_applied`, `emulator_command_failed`.
  A 500 also makes an alert (FR-022c).

## POST /api/emulators/{key}/start

- **202**: `EmulatorRow`. The call starts the instance and does not wait for the boot.
- **404** `emulator_instance_not_found`. **409** `emulator_busy` (an account job, a game install, or an emulator job uses
  it; spec, Edge Cases).

## POST /api/emulators/{key}/stop

- Query: `confirm=true` is required when a running queue holds the instance (FR-020).
- **200**: `EmulatorRow`.
- **400** `confirmation_required` (the detail names the queue).
- **404** `emulator_instance_not_found`. **409** `emulator_busy` (an account job, a game install, or an emulator job).

## POST /api/emulators

Starts a create or copy job (FR-014 to FR-017a).

```json
{ "typeId": "ldplayer", "name": "Farm-3", "copyFromKey": null, "applyRecommended": true }
```

- `copyFromKey`: null for an empty instance, or the key of a stopped instance.
- **202**: `EmulatorJob` in the state `waiting`.
- **400** `emulator_name_invalid` (with `fields.name`).
- **404** `emulator_type_not_found`, `emulator_instance_not_found` (source).
- **409** `emulator_source_running`, `emulator_busy` (source), `capability_not_supported`.

## DELETE /api/emulators/{key}

Starts a delete job (FR-018 to FR-019).

- Query: `confirm=true` is required. `skipBackup=true` is optional (research R-010).
- **202**: `EmulatorJob` in the state `waiting`.
- **400** `confirmation_required`.
- **404** `emulator_instance_not_found`.
- **409** `emulator_used_by_queues` (the detail and the extension `queues` name the queues), `emulator_busy`,
  `skip_backup_not_allowed`.

## POST /api/emulators/apply-recommended

Applies the recommended settings to one or more instances (FR-012, FR-012a). One job for each instance, with one batch ID.

```json
{ "keys": ["ldplayer:2", "ldplayer:3"], "confirmRestart": true }
```

- `keys`: one or more keys. The row action sends one key. The header action sends all keys that are "Not recommended".
- `confirmRestart`: required as `true` when one of the instances runs.
- **202**: `{ "batchId": "...", "jobs": [EmulatorJob, ...] }`. A busy instance gives a job in the state `skipped` with
  the reason in `errorText`, at once.
- **400** `confirmation_required`, `validation_error` (empty list).
- **404** `emulator_instance_not_found` (the detail names the key).

## GET /api/emulators/jobs

- Query: `batchId` (optional), `limit` (optional, default 20, max 100).
- **200**: `{ "items": [EmulatorJob, ...] }`, the newest first.

## GET /api/emulators/jobs/{id}

- **200**: `EmulatorJob`. **404** `emulator_job_not_found`.

## POST /api/emulators/jobs/{id}/retry

"Try again" (FR-017c). Makes a new job with the same input.

- **202**: the new `EmulatorJob`. **404** `emulator_job_not_found`. **409** `validation_error` (the job is not failed).

## POST /api/emulators/jobs/{id}/dismiss

"Dismiss" (FR-017c).

- **204**. **404** `emulator_job_not_found`.

## GET /api/emulators/recommended

- Query: `typeId` (optional, default `ldplayer`).
- **200**: `{ "typeId": "ldplayer", "settings": EmulatorSettings, "defaults": EmulatorSettings, "isDefault": true }`.

## PUT /api/emulators/recommended

Saves the recommended settings of one type (FR-022). Does not change any instance (FR-022a).

```json
{ "typeId": "ldplayer", "settings": { "width": 540, "height": 960, "dpi": 240, "cpuCores": 4, "memoryMb": 4096,
  "frameRate": 30, "lockWindow": true, "autoRotate": true, "root": false } }
```

- All supported fields are required.
- **200**: the same body as the GET.
- **400** `emulator_settings_invalid` (with `fields`).

"Reset to defaults" (FR-022) needs no route. The form fills the fields with `defaults` from the GET, and the operator
saves with the PUT.

## Changed: GET /api/game-install/... (feature 230)

No change of the response. The web UI page reads the new address parameter `instanceIndex` (research R-015).

## Changed: alert events (feature 215)

`GET /api/alerts/events` can give events with `kind` = `emulator` and `status` = `failure`. The status text is
"Failure". The queue and sequence columns show "—".
