# Research: Emulator management

**Feature**: 234-emulator-management | **Date**: 2026-12-15

All decisions below come from the code on `master` (commit `4e8372c2`), the help text of `ldconsole.exe` (LDPlayer
9.2.6.1), and the files of the LDPlayer installation on the development computer. No item stays open.

## R-001: The common contract for emulator types

**Decision**: Add the interface `IEmulatorProvider` to the project `GameBot.Emulator` (folder `Management/`). The
"emulator type contract" of the spec is this interface. A "provider" is one implementation of the contract, for one
emulator type. The provider has:

- `TypeId` (`"ldplayer"`), `DisplayName` (`"LDPlayer"`), and `Capabilities` (a set of flags, see R-002).
- `IsAvailable` and `Version` (null when the type is not installed).
- `ListInstancesAsync`: index, name, run state, and the ADB serial of each instance.
- `GetRunStateAsync`, `StartAsync`, `StopAsync`, `RebootAsync` for one `EmulatorInstanceRef`.
- `ReadSettings` and `WriteSettingsAsync` (stopped instance only).
- `CreateAsync`, `CopyAsync`, `DeleteAsync`, `NewIdentityAsync`.
- `ReadRootMode` and `SetRootModeAsync` (stopped instance only).
- `TryResolveSerial` (serial to instance) and `SerialOf` (instance to serial).

`EmulatorInstanceRef` is a record of the type ID, the index (or null), and the name (or null). The existing rule stays:
the name wins when both are given.

The registry `IEmulatorProviderRegistry` holds all providers. `Default` gives the first available provider (LDPlayer
now). `Find(typeId)` gives one provider. `ForSerial(serial)` gives the provider that knows the serial.

The run state enum `EmulatorRunState` (Running, Stopped, NotFound) replaces `LdConsoleRunState` in the callers.
`LdConsoleClient` keeps `LdConsoleRunState` inside the LDPlayer provider only.

The settings records (`EmulatorSettings`, `EmulatorCapabilities`, `EmulatorLimits`, `SettingDifference`) are in
`GameBot.Domain.Emulators`, because `GameBot.Emulator` references `GameBot.Domain` and the domain compares the settings
(R-011).

**Rationale**: `GameBot.Emulator` already holds the LDPlayer code (`LdConsoleClient`, `LdConsoleResolver`,
`LdInstanceMapper`, `LdInstanceConfigReader`), and `GameBot.Service` already depends on it. The contract has no
dependency on the service. A test fake can implement the interface (SC-007).

**Alternatives considered**:

- Put the interface in `GameBot.Domain`. Rejected: the domain project does not know about processes and ADB, and the
  provider needs both.
- One interface for each function (control, settings, lifecycle). Rejected: the spec asks for one contract (FR-001), and
  the capability flags (R-002) already cover partial support.

## R-002: Capabilities of an emulator type

**Decision**: `EmulatorCapabilities` is a `[Flags]` enum: `Start`, `Stop`, `Reboot`, `ReadSettings`, `WriteSettings`,
`Create`, `Copy`, `Delete`, `Root`, `NewIdentity`, `FrameRate`. A second part of the capability data is the allowed
values: `AllowedMemoryMb` (list), `CpuCores` (min, max), `AllowedFrameRates` (list), `Dpi` (min, max), `Width` and
`Height` (min, max), and `NameRules` (max length, forbidden characters). The API gives the capabilities to the UI
(contracts/emulators-api.md), so the UI hides a field or turns off an action (FR-002).

LDPlayer values: memory 256, 512, 768, 1024, 1536, 2048, 4096, 8192 MB (the `modify --memory` list); CPU 1 to 4 (the
`modify --cpu` list); frame rate 20, 30, 40, 60 (R-004); DPI 120 to 640; width and height 320 to 4096; name 1 to 40
characters with no `,` `"` `\` `/` `:` `*` `?` `<` `>` `|` and no control characters (R-007).

**Rationale**: The flags are cheap to test and simple to send as JSON. The value lists come from the tool help text.

**Alternatives considered**: A free schema of settings for each type. Rejected: too much for one type, and the spec fixes
the list of settings (FR-008).

## R-003: Read the settings of an instance

**Decision**: Read `<LDPlayer folder>\vms\config\leidian<index>.config` (JSON). Extend `LdInstanceConfigReader` to read
one `LdInstanceSettings` record with these keys:

| Setting | Key | Note |
|---|---|---|
| Width, height | `advancedSettings.resolution.width` / `.height` | |
| DPI | `advancedSettings.resolutionDpi` | |
| CPU cores | `advancedSettings.cpuCount` | |
| Memory | `advancedSettings.memorySize` | MB |
| Frame rate | `basicSettings.fps` | 0 = the global value (R-004) |
| Lock window | `basicSettings.lockWindow` | |
| Auto rotate | `basicSettings.autoRotate` | |
| Root | `basicSettings.rootMode` | the existing reader |

A missing file, damaged JSON, or a missing key gives null for that value. A row with null values shows "—", and the edit
form is read-only (spec, Edge Cases).

The list of instances uses `ldconsole list2` (the existing `ListInstancesAsync`). The list reads each configuration file
once. For 10 instances this is 10 small file reads (approximately 5 KB each), much less than the goal of 3 s (SC-006).

**Rationale**: `ldconsole list3` gives only the screen size. The configuration file has all values. Feature 231 already
reads the root value from the same file.

**Alternatives considered**: `ldconsole getprop`. Rejected: it reads Android properties of a running instance, not the
instance settings.

## R-004: The frame rate

**Facts**: `ldconsole modify` has no frame rate option. `ldconsole globalsetting --fps <0~60>` changes the value for all
instances. The global file `vms\config\leidians.config` has `"framesPerSecond": 30`. LDPlayer-4 has
`"basicSettings.fps": 0`, and the other instances have `60`. Thus 0 means "use the global value", and LDPlayer-4 runs at
30 FPS now. The answer of the operator (30 FPS) is the value that LDPlayer-4 has in effect.

**Decision**: Write `basicSettings.fps` in the configuration file of a stopped instance. The writer changes only that key
and keeps all other keys and their order. It writes to a temporary file in the same folder and then replaces the file.
After the write, the provider reads the file again and compares the value. The allowed values are 20, 30, 40, and 60.
The provider does not change `basicSettings.heightFrameRate` (the flag for more than 60 FPS). The provider shows the
value 0 as "Global (30 FPS)" with the global value from `leidians.config`, and compares it with the recommended value
as the global value.

**Rationale**: It is the only way to set the value for one instance. The instance reads the file at its next start. The
service already writes only to stopped instances (FR-010).

**Alternatives considered**:

- `globalsetting --fps`. Rejected: it changes all instances, also the instances that the operator did not select.
- Values over 60. Rejected: they need the high frame rate flag and more CPU, against the goal of the operator (Q3).

## R-005: Write the other settings

**Decision**: Use one `ldconsole modify --index N` call with only the changed options:
`--resolution w,h,dpi`, `--cpu n`, `--memory n`, `--lockwindow 1|0`, `--autorotate 1|0`, `--root 1|0`. Then write the
frame rate (R-004). Then read the file again and compare each value. A difference gives the error
`emulator_settings_not_applied` with the names of the values. The existing check of `ModifyRootAsync` (feature 231)
does the same for root.

The order for a running instance (FR-010): stop (`quit`, wait until `isrunning` gives `stop`, limit 60 s), write, start
with the existing boot wait (`IEnsureEmulatorRunningActionHandler`). The settings change claims the device for its time
(R-009).

**Rationale**: `modify` is the supported way. The exit code of `ldconsole` is not always reliable (feature 231 found
this), so the file check is necessary.

**Alternatives considered**: Write all values to the file. Rejected: `modify` also updates other internal values (for
example `basicSettings.width`, `realWidth`) that LDPlayer keeps in step.

## R-006: Create, copy, delete, and the new identity

**Decision**:

- Empty instance: `ldconsole add --name "<name>"`. Then `list2` finds the new index by the name.
- Copy: `ldconsole copy --name "<name>" --from <index>`. The source must be stopped (spec, User Story 4). A copy writes
  the full virtual disk, so the job has no fixed time limit. It ends when the tool ends. Then `list2` finds the index.
- New identity (FR-014a): `ldconsole modify --index N --imei auto --imsi auto --simserial auto --androidid auto --mac auto`.
  `--manufacturer` and `--model` are not given, so they stay. The provider reads the file again and checks that
  `propertySettings.phoneIMEI` and `propertySettings.phoneAndroidId` changed.
- Recommended settings after create or copy (FR-016): the same write as R-005.
- Delete: `ldconsole remove --index N` on a stopped instance. Then `list2` must not list the index.

LDPlayer gives a new instance the lowest free index and keeps the index of the other instances after a remove. Queues
that use an index stay correct (spec, Edge Cases).

**Rationale**: These are the documented commands of the tool. The check after each command catches a silent failure.

**Alternatives considered**: Copy the files of the virtual disk directly. Rejected: LDPlayer keeps more state than the
files, and the tool does it safely.

## R-007: Name rules

**Decision**: A name is 1 to 40 characters after trim. It must not contain `,` (it breaks the `list2` lines), `"` (it
breaks the command line), `\ / : * ? < > |` (LDPlayer uses the name in file names), or control characters. The name is
unique in its type, with no difference between upper case and lower case. The rules are in `EmulatorNameRules` in the
domain, so the API and the tests use one rule. The UI repeats the rule as the first check and shows the text of the API.

**Rationale**: The parser of `list2` already has a special case for a comma in a name. The forbidden characters are the
Windows file name characters.

## R-008: The emulator jobs and the line

**Decision**: An `EmulatorJob` is stored as `<data>\emulators\jobs\<id>.json`. The store keeps the last 100 jobs, the
same as the account job store. One `EmulatorJobWorker` (a hosted service) runs one job at a time from a channel, in the
order of the requests (FR-017). At the start of the service, the worker sets each job in the state `waiting` or
`running` to `failed` with the code `service_stopped` (FR-017b). It does not delete instances.

The kinds are `create`, `copy`, `delete`, and `apply-recommended` (one job for each instance of the bulk action,
FR-012a). A settings change of one instance from the edit form is not a job: the API call waits for the result, because
the operator waits for the form. Its time is at most one restart (approximately 30 to 90 s). The UI shows a progress
state on the Save button for this time.

**Rationale**: The line protects the disk and the tool (Q3 of session 2). The account job store gives a tested pattern.

**Alternatives considered**: Run the settings change as a job too. Rejected: the form needs the result to show field
errors; a job adds a poll for no gain.

## R-009: Busy checks and device claims

**Decision**: An instance is busy when one of these is true:

- A running queue holds the device claim of its serial (`IDeviceClaimRegistry.TryGetHolder`).
- An account job or a game install holds the claim (they use the same registry with the prefixes `account-backup:` and
  `install:`).
- An emulator job runs on it.

A settings change, a delete, a copy (of the source), and an apply of the recommended settings first take a claim with
the prefix `emulator-management:` and the name "Emulator management". They release it at the end. Thus a queue cannot
start on the instance in this time, and the busy messages of the other features show "Emulator management".

"Queues that use the instance" (FR-005, FR-019) are the queues in the queue repository with
`EmulatorSerial` equal to the serial of the instance, or `EmulatorInstanceName` equal to the name, or
`EmulatorInstanceIndex` equal to the index. A queue does not need to run for this count.

Stop (FR-020) of an instance that a running queue holds needs `confirm=true` in the API call. Then the queue sees a
device that is not live and uses its own recovery rules, the same as for a stop outside GameBot.

**Rationale**: The claim registry already prevents two users of one device. A claim for the management work protects
against a queue start in the middle of a restart.

## R-010: The account backup before a delete

**Decision**: The delete job (FR-018a) does these steps:

1. Read the games of GameBot that have an effective account data declaration (`IAccountDataDeclarationStore`).
2. Start the instance when it is stopped (the existing boot wait).
3. For each such game whose package is installed on the instance, start a backup through `IAccountBackupService` with the
   confirmation `root_restart` set by the job. The delete confirmation of the operator covers the restart (the dialog
   text says that GameBot backs up the game account first). The job waits for the end of each backup job. The backup
   name is `Before delete <instance name> <yyyy-MM-dd HH:mm>`.
4. When no game is installed, the job writes "no game" and goes on.
5. When a backup fails, the job stops with the state `failed`, the code `backup_failed`, and the error text of the
   backup job. The instance is not deleted (FR-018b).
6. Stop the instance and run `remove`.

"Delete without backup" starts a delete job with `skipBackup = true`. The API accepts `skipBackup` only when the last
job of the instance is a failed delete with `backup_failed`, so a normal delete never skips the backup by mistake.

The delete job and the backup job must not block each other (FR-011). The delete job takes no device claim while the
backup runs. It takes the claim after the backup ends, before the stop.

**Rationale**: The account backup service has all checks and the root handling. A second copy of that logic is a risk.

**Alternatives considered**: `ldconsole backup --file` (a full image of the instance). Rejected: the operator asked for a
backup of the game account, and a full image is several GB.

## R-011: The recommended settings

**Decision**: Store the recommended settings as `<data>\emulators\recommended-settings.json`, one set for each emulator
type (`{ "ldplayer": { ... } }`). When the file or the type is missing, the defaults of the type apply (FR-021): 540 x
960, 240 DPI, 4 CPU cores, 4096 MB, 30 FPS, lock window on, auto rotate on, root off. The comparison (FR-006) uses only
the settings that the type supports. A null value of an instance (not known) is a difference with the text "not known".

**Rationale**: One small file, the same pattern as the other configuration files in the data folder. A type key keeps
the file ready for a second type.

## R-012: Logs and alerts

**Decision**:

- Service log (FR-022b): one `LoggerMessage` for each action, with event IDs 23400 to 23419, the type, the name, the
  index, the action, and the old and new values as one short text (`memory 3072 -> 4096; fps 60 -> 30`). No identity
  values (IMEI, MAC) go to the log.
- Standard log: one entry of the new kind `StandardLogKinds.Emulator` (`"emulator"`) for each job end, so that the
  Execution logs page shows the jobs with their result.
- Alert (FR-022c): a new dispatcher method `INotificationDispatcher.SendSystemAlert(SystemAlert alert)`. The worker sends
  the text to all enabled targets and records an `AlertEvent` with the new kind `AlertEventKinds.Emulator` (`"emulator"`)
  and the status `failure`, with no queue. The text is `Emulator <name>: <error sentence>`.

**Rationale**: The worker already owns the send and the record of alert events. A new method keeps the queue logic
unchanged.

**Alternatives considered**: `SendText` with the scope `adhoc`. Rejected: it needs a sequence ID and records the event as
a notify text.

## R-013: Refactor the existing users of the emulator

**Decision**: Change these parts to use the provider registry. Their public behavior stays the same (FR-003, SC-003):

| Part | Now | After |
|---|---|---|
| `IEmulatorControl` (ensure running, reboot) | `LdConsoleEmulatorControl` | `ProviderEmulatorControl`: `Default` provider. The interface uses `EmulatorRunState`. |
| `DeviceRecoveryCoordinator` | `IEmulatorControl.RebootAsync` | no change (it uses the new implementation) |
| `SessionRestartService` | `LdInstanceMapper.TryGetIndex`, `IEmulatorControl` | `IEmulatorProviderRegistry.ForSerial` and `TryResolveSerial`. The reason codes stay the same. |
| `ILdRootConsole` (account backups) | `LdRootConsole` | `ProviderRootConsole`: the provider root functions. The name of the interface becomes `IRootConsole`. |
| `IEmulatorInventory` (game install) | `LdEmulatorInventory` | `ProviderEmulatorInventory`. The field `LdPlayerFound` of the API stays, so the UI does not change. |
| `LdPlayerRootControl`, `InstallEmulatorLocator` | `LdInstanceMapper.SerialForIndex` | `provider.SerialOf`. |

`LdInstanceMapper`, `LdConsoleClient`, `LdConsoleResolver`, and `LdInstanceConfigReader` stay in `GameBot.Emulator` and
only the LDPlayer provider uses them. A build check (a unit test with reflection over the service assembly) makes sure
that no type in `GameBot.Service` uses `LdConsoleClient` or `LdInstanceMapper` directly.

**Rationale**: The narrow interfaces of the callers have many tests with fakes. To keep them and change only their
implementation is the smallest safe change.

## R-014: The Settings side navigation and the phone

**Decision**:

- `navigation.ts` gets `SETTINGS_GROUPS`: `[{ id: 'emulators-and-games', label: 'Emulators and games', areas: ['emulators',
  'game-install', 'account-backups', 'gamepacks'] }, { id: 'system', label: 'System', areas: ['execution-logs',
  'notifications', 'execution', 'configuration', 'update'] }]`. `SETTINGS_SUB_TABS` comes from the groups.
  `SETTINGS_FIRST` stays `execution-logs`.
- A new shared component `SideNav` (in `components/ui`) shows the group headings (12 px, muted, upper case by CSS) and
  one 40 px row for each page with its icon and name. The selected row has the selected style of the sub-tabs. Width
  220 px. The Settings content is on the right in a flex layout. At 1024 px the content has 804 px, more than the form
  width of 720 px (rule F3).
- `MorePage` shows the same two groups as section headings. The rows keep the rule N5. The Execution page stays hidden on
  the phone. The group "Desktop only" stays last.
- The new area `emulators` gets the path `/emulators`, the icon `emulator` (new, Material "devices" shape), and the
  phone level `full`.

**Rationale**: A vertical list fits 9 or more pages at 1024 px. The groups are the answer of the operator (Q1 of session
1).

## R-015: Game install with a selected instance

**Decision**: The link "Install the game" (FR-017a) opens `/game-install?instanceIndex=<n>`. `GameInstallPage` reads
`instanceIndex` the same way as it reads `gameId` now, and selects that instance in the emulator list when it exists.

## R-016: Tests on a real emulator

**Decision**: All automatic tests use a fake provider and a fake `ldconsole` runner. A manual test on the development
computer covers: list of the 5 instances, settings change of a stopped and of a running instance, create of an empty
instance, copy with a new identity, the bulk apply, and the delete with the account backup. The test uses only new test
instances (for example `Test-1`, `Test-2`), and never the instances Monday, Exo, Farm-1, Farm-2, and LDPlayer-4. The
quickstart has the steps.

**Rationale**: The real tool is not in CI. The farm instances have game accounts that must not change.
