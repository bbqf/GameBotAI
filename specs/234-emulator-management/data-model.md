# Data Model: Emulator management

**Feature**: 234-emulator-management | **Date**: 2026-12-15

## Contract types

`EmulatorSettings`, `EmulatorCapabilities`, `EmulatorLimits`, and `SettingDifference` are in `GameBot.Domain.Emulators`,
because `RecommendedSettings` in the domain uses them and `GameBot.Emulator` references `GameBot.Domain` (not the other
way). `EmulatorInstanceRef`, `EmulatorRunState`, `EmulatorInstanceInfo`, `IEmulatorProvider`, and the registry are in
`GameBot.Emulator.Management`.

### EmulatorInstanceRef

| Field | Type | Rule |
|---|---|---|
| `TypeId` | string | The ID of the emulator type, for example `ldplayer`. Required. |
| `Index` | int? | The index of the instance in its type. 0 to 255 for LDPlayer. |
| `Name` | string? | The name of the instance. |

At least one of `Index` and `Name` is set. When both are set, the name wins (the existing rule of feature 070). The API
key of an instance is `<typeId>:<index>`, for example `ldplayer:4` (FR-004). The stored data of queues and actions does
not change: they keep `EmulatorSerial`, `EmulatorInstanceName`, `EmulatorInstanceIndex`, and the action arguments, and
they mean the LDPlayer type.

### EmulatorRunState

`Running`, `Stopped`, `NotFound`. Replaces `LdConsoleRunState` outside the LDPlayer provider.

### EmulatorCapabilities

Flags: `Start`, `Stop`, `Reboot`, `ReadSettings`, `WriteSettings`, `Create`, `Copy`, `Delete`, `Root`, `NewIdentity`,
`FrameRate`.

`EmulatorLimits` (one for each type):

| Field | Type | LDPlayer value |
|---|---|---|
| `AllowedMemoryMb` | int[] | 256, 512, 768, 1024, 1536, 2048, 4096, 8192 |
| `CpuCoresMin`, `CpuCoresMax` | int | 1, 4 |
| `AllowedFrameRates` | int[] | 20, 30, 40, 60 |
| `DpiMin`, `DpiMax` | int | 120, 640 |
| `SizeMin`, `SizeMax` | int | 320, 4096 (width and height) |
| `NameMaxLength` | int | 40 |
| `NameForbiddenCharacters` | string | `,"\/:*?<>|` |

### EmulatorInstanceInfo (a row of a provider)

| Field | Type | Note |
|---|---|---|
| `Ref` | EmulatorInstanceRef | Index and name are both set. |
| `State` | EmulatorRunState | |
| `DeviceSerial` | string? | For LDPlayer `emulator-<5554 + 2 * index>`. |

### EmulatorSettings

All fields are nullable. Null means "not known" when read, and "no change" in a write.

| Field | Type | Validation (from `EmulatorLimits`) |
|---|---|---|
| `Width` | int? | `SizeMin` to `SizeMax` |
| `Height` | int? | `SizeMin` to `SizeMax` |
| `Dpi` | int? | `DpiMin` to `DpiMax` |
| `CpuCores` | int? | `CpuCoresMin` to `CpuCoresMax` |
| `MemoryMb` | int? | in `AllowedMemoryMb` |
| `FrameRate` | int? | in `AllowedFrameRates`; a read can give 0 = global value (research R-004) |
| `LockWindow` | bool? | |
| `AutoRotate` | bool? | |
| `Root` | bool? | |

`EffectiveFrameRate` (read only): `FrameRate`, or the global value when `FrameRate` is 0.

## Domain types (`GameBot.Domain.Emulators`)

### RecommendedSettings

One `EmulatorSettings` for each emulator type, stored in `<data>\emulators\recommended-settings.json`:

```json
{
  "types": {
    "ldplayer": {
      "width": 540, "height": 960, "dpi": 240, "cpuCores": 4, "memoryMb": 4096,
      "frameRate": 30, "lockWindow": true, "autoRotate": true, "root": false
    }
  },
  "updatedAtUtc": "2026-12-15T10:00:00Z"
}
```

- Defaults (FR-021): the values above. A missing file or a missing type gives the defaults.
- All values are required in a save, and each value must pass the limits of the type. `frameRate` 0 is not allowed here.
- `Compare(instanceSettings, recommended, capabilities)` gives a list of `SettingDifference(name, actual, expected)`.
  It uses only the settings that the type supports. A null actual value is a difference with the actual text "not known".
  The frame rate uses `EffectiveFrameRate`.

### EmulatorNameRules

`Validate(name, existingNames, limits)` gives null or a problem sentence:

- "Type a name." (empty after trim)
- "Use 40 characters or fewer."
- "Do not use these characters: , \" \\ / : * ? < > |"
- "An emulator with this name exists." (case-insensitive compare in the type)

### EmulatorJob

Stored in `<data>\emulators\jobs\<id>.json`. The store keeps the newest 100 jobs.

| Field | Type | Note |
|---|---|---|
| `Id` | string | GUID, "N" format |
| `Kind` | string | `create`, `copy`, `delete`, `apply-recommended` |
| `TypeId` | string | `ldplayer` |
| `InstanceIndex` | int? | Null for a create or copy until the instance exists. |
| `InstanceName` | string | The name of the new instance, or of the target. |
| `SourceIndex` | int? | Copy only. |
| `ApplyRecommended` | bool | Create and copy: the switch of FR-016. |
| `SkipBackup` | bool | Delete only: "Delete without backup" (research R-010). |
| `ConfirmRestart` | bool | Apply-recommended: restart of a running instance is confirmed. |
| `State` | string | `waiting`, `running`, `done`, `failed`, `skipped` |
| `Step` | string? | Current step for the UI, for example `backup`, `stop`, `remove`, `copy`, `settings`. |
| `ErrorCode` | string? | One of `EmulatorErrorCodes` |
| `ErrorText` | string? | The user sentence, with the queue or job name when the instance is busy. |
| `BackupIds` | string[] | Delete only: the account backups that the job made. |
| `BackupResult` | string? | Delete only: `made`, `no-game`, `failed`, `skipped`. |
| `BatchId` | string? | Apply-recommended: the ID of the bulk action, so the UI can show one result. |
| `RequestedAtUtc`, `StartedAtUtc`, `EndedAtUtc` | DateTimeOffset? | |
| `RequestedBy` | string? | The device name of the sign-in, the same as the account jobs. |
| `Dismissed` | bool | FR-017c: the row hides the result. |

State changes:

```text
waiting ──> running ──> done
   │           ├──────> failed ──(Try again)──> new job (waiting)
   │           └──────> skipped   (apply-recommended: instance busy)
   └── service start ──> failed (service_stopped)
running ── service start ──> failed (service_stopped)
```

A job never goes back to `waiting`. "Try again" makes a new job with the same input. "Dismiss" sets `Dismissed`.

### EmulatorErrorCodes

| Code | HTTP | User sentence |
|---|---|---|
| `emulator_type_not_found` | 404 | No emulator type with this ID exists. |
| `emulator_not_available` | 503 | GameBot cannot find the emulator software. Install it, or set GAMEBOT_LDCONSOLE_PATH. |
| `emulator_instance_not_found` | 404 | This emulator does not exist anymore. |
| `emulator_name_invalid` | 400 | The name sentence from `EmulatorNameRules`. |
| `emulator_settings_invalid` | 400 | The field sentences (one for each field). |
| `emulator_settings_unknown` | 409 | GameBot cannot read the settings of this emulator. |
| `emulator_busy` | 409 | Queue <name> uses <instance>. Pause or stop the queue first. / Account backup uses … / Game install uses … / Emulator management uses … |
| `emulator_used_by_queues` | 409 | These queues use <instance>: <names>. Change these queues to use another emulator first. |
| `emulator_restart_required` | 409 | <instance> is running. Confirm the restart to apply the changes. |
| `emulator_root_locked` | 409 | An account backup changed root of this emulator. Wait until the account backup sets it back. |
| `emulator_source_running` | 409 | Stop <instance> before you copy it. |
| `emulator_stop_failed` | 500 | GameBot cannot stop <instance>. |
| `emulator_start_failed` | 500 | GameBot cannot start <instance>. |
| `emulator_settings_not_applied` | 500 | The emulator did not take these values: <names>. |
| `emulator_command_failed` | 500 | The emulator tool gave an error. |
| `backup_failed` | 409 | GameBot cannot back up the game account. <reason of the account job> |
| `skip_backup_not_allowed` | 409 | Delete without backup is possible only after a failed backup. |
| `emulator_job_not_found` | 404 | This emulator job does not exist. |
| `service_stopped` | — | The service stopped during the work. |
| `confirmation_required` | 400 | Confirm this action. |
| `capability_not_supported` | 409 | This emulator type cannot do this. |

## Service types (`GameBot.Service.Services.Emulators`)

### EmulatorRow (API and UI)

| Field | Type | Note |
|---|---|---|
| `key` | string | `ldplayer:4` |
| `typeId`, `typeName` | string | `ldplayer`, `LDPlayer` |
| `index` | int | |
| `name` | string | |
| `state` | string | `running`, `stopped`, `waiting`, `creating`, `deleting`, `failed` (FR-005). A job state wins over the run state: a waiting job gives `waiting`, a running create or copy gives `creating`, a running delete gives `deleting`, and a failed job that is not dismissed gives `failed`. A running apply-recommended job keeps the run state and sets `busyBy` to "Emulator management". |
| `deviceSerial` | string? | |
| `settings` | EmulatorSettings | Null values show "—". |
| `effectiveFrameRate` | int? | |
| `differences` | SettingDifference[] | Empty = recommended. |
| `queues` | QueueRef[] | `{ id, name, running }` (R-009) |
| `busyBy` | string? | Name of the current user (queue, Account backup, Game install, Emulator management). |
| `rootLocked` | bool | FR-013 |
| `lastJob` | EmulatorJob? | The newest job that is not dismissed. |

A failed create or copy that made no instance gives a row with `index` null and `state` `failed` (FR-017c).

### SystemAlert (notifications)

| Field | Type | Note |
|---|---|---|
| `Source` | string | `emulator` |
| `Text` | string | `Emulator <name>: <sentence>` |

The worker records an `AlertEvent` with `Kind = emulator`, `Status = failure`, `QueueId = null`.

### Device claim

`DeviceClaim(serial, "emulator-management:<jobId or requestId>", "Emulator management", now)`. Taken for a settings
change, a stop of the old instance in a delete, a copy (on the source), and an apply-recommended. Released at the end.
