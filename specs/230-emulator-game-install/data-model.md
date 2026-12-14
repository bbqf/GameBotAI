# Data Model: Install a Game into the Android Emulator

**Feature**: 230-emulator-game-install | **Date**: 2026-12-14 (rewritten for the frame requirements)

## InstallJob

One install on one emulator. File: `<data>\installs\jobs\<id>.json`.

| Field | Type | Rules |
|---|---|---|
| `id` | string | A new GUID ("N" format). |
| `runId` | string | The `InstallRun` of the job. |
| `order` | int | The place of the job in its run, from 1. |
| `gameId` | string | MUST be an existing game. |
| `gameName` | string | Copied from the game at start, for the UI and the log. |
| `packageName` | string | Copied from the game at start. MUST pass `IsSafePackageName`. |
| `instanceIndex` | int? | The LDPlayer instance (research.md R-007a). Null only when `ldconsole` is not found. |
| `instanceName` | string? | The name of the instance, for the UI and the log. |
| `deviceSerial` | string | From `instanceIndex` (`emulator-<5554 + 2 * index>`), or given in the request when `ldconsole` is not found. MUST be in the state `device` before the install starts. |
| `sourceType` | enum `googlePlay` \| `apkPure` \| `local` \| `savedSource` | Required. |
| `fileNames` | string[] | `local` only. 1 to 50 names. Each name is a file name only. |
| `savedSourceId` | string? | `savedSource` only. MUST be an existing saved source. |
| `timeoutMinutes` | int | `googlePlay` only. Default 30. Range 1 to 180. |
| `state` | enum, see below | |
| `stateText` | string? | A short text for the UI, for example "Downloading 45%". |
| `downloadedVersionName` | string? | `apkPure` and `savedSource`, when known. |
| `installedVersionName` | string? | Set on success. |
| `installedVersionCode` | long? | Set on success. |
| `certificateCheck` | CertificateCheck? | Set for each source except `googlePlay`. |
| `riskAcceptance` | RiskAcceptance? | Set when the user accepted a certificate risk. |
| `decisionDeadlineUtc` | DateTimeOffset? | Set in `awaitingRiskDecision` and `awaitingGamepackDecision`: the time + 30 minutes. |
| `offeredGamepack` | object? | `{ "name": "...", "version": "..." }`. Set in `awaitingGamepackDecision`. |
| `signInDeadlineUtc` | DateTimeOffset? | Set in `waitingForSignIn`: the time + 15 minutes. |
| `errorCode` | string? | Set on failure. One value of `InstallErrorCodes`. |
| `userMessage` | string? | One simple sentence for the user, with no technical words. |
| `fixSteps` | string[] | The steps that fix the problem. |
| `actions` | string[] | The buttons that the wizard shows: `tryAgain`, `installWithoutGoogle`, `installFromGooglePlay`, `openAdvanced`. |
| `details` | string? | Technical text: the error code, the Android output, or the last Play Store dump (max 64 KB). |
| `startedBy` | string? | The signed-in user name, when the authentication is on. |
| `createdAtUtc` | DateTimeOffset | |
| `endedAtUtc` | DateTimeOffset? | Set at an end state. |

### States

```text
all sources:  queued -> [startingEmulator] -> checking -> ...  (startingEmulator only for a stopped instance)
googlePlay:   queued -> checking -> [waitingForSignIn] -> waitingForPlayStore -> installed | alreadyCurrent
apkPure:      queued -> checking -> [awaitingGamepackDecision] -> downloading -> verifying -> [awaitingRiskDecision] -> installing -> [copyingExpansions] -> installed
savedSource:  queued -> checking -> downloading -> verifying -> [awaitingRiskDecision] -> installing -> [copyingExpansions] -> installed
local:        queued -> checking -> verifying -> [awaitingRiskDecision] -> installing -> [copyingExpansions] -> installed
any active state -> failed | cancelled | timedOut
any active state at service start -> interrupted
```

- Active states: `queued`, `startingEmulator`, `checking`, `waitingForSignIn`, `waitingForPlayStore`, `awaitingGamepackDecision`, `downloading`, `verifying`, `awaitingRiskDecision`, `installing`, `copyingExpansions`.
- `awaitingGamepackDecision` happens only for `apkPure`, when no trusted entry exists and the catalog has a gamepack for the package (FR-039). The field `offeredGamepack` names it.
- End states: `installed`, `alreadyCurrent`, `failed`, `cancelled`, `timedOut`, `interrupted`.
- `verifying` reads the files and does the certificate check.
- `awaitingRiskDecision` happens only for the check results `noTrustedFingerprint` and `differentFingerprint`.

### Store rules

- The store saves the file at each state change with `AtomicFileWriter`.
- The store keeps the 100 newest jobs.
- At start, the store changes each active job to `interrupted`, with the user message "GameBot stopped during the install. Start the install again."

## InstallRun

One wizard run for one game on one or more emulators (research.md R-008a). File: `<data>\installs\runs\<id>.json`.

| Field | Type | Rules |
|---|---|---|
| `id` | string | A new GUID. |
| `gameId` | string | |
| `sourceType` | enum | The same for all jobs of the run. |
| `jobIds` | string[] | 1 to 10, in the order of the request. |
| `state` | enum `running` \| `completed` \| `cancelled` \| `interrupted` | `completed` when all jobs are in an end state. |
| `sharedFileFolder` | string? | `<data>\installs\tmp\run-<id>\` for `apkPure`. Deleted at the run end. |
| `sharedCertificateCheck` | CertificateCheck? | The check of the shared file. |
| `gamepackDecision` | bool? | The answer to the gamepack offer, for all jobs. |
| `riskAcceptance` | RiskAcceptance? | The answer to the warning, for all jobs with the same `fileSha256`. |
| `summary` | object | `{ "installed": 2, "upToDate": 0, "failed": 1, "cancelled": 0, "total": 3 }` |
| `createdAtUtc` | DateTimeOffset | |
| `endedAtUtc` | DateTimeOffset? | |

The store keeps the runs of the 100 newest jobs.

## CertificateCheck

| Field | Type | Note |
|---|---|---|
| `result` | enum `agrees` \| `noTrustedFingerprint` \| `differentFingerprint` | See research.md R-012. |
| `fileSha256` | string | The fingerprint of the file (base file). |
| `fileSha1` | string | For a comparison with Exodus Privacy only. |
| `trusted` | TrustedGameCertificate[] | The trusted fingerprints that the check used. Empty for `noTrustedFingerprint`. |
| `ignored` | TrustedGameCertificate[] | Entries for the package that are not trusted (origin `file` and no valid signature). The warning names their gamepacks. |
| `sourceLabel` | string | For example "APKPure", "Package folder: game.apkm", "Saved source: Mirror". |

## RiskAcceptance

| Field | Type | Note |
|---|---|---|
| `acceptedBy` | string? | The user name, or null when the authentication is off. |
| `acceptedAtUtc` | DateTimeOffset | |
| `checkResult` | string | `noTrustedFingerprint` or `differentFingerprint`. |
| `fileSha256` | string | |
| `trustedSha256` | string[] | |

## TrustedGameCertificate

One fingerprint of one game from one gamepack. File: `<data>\config\trusted-game-certificates.json`, one JSON array. The service writes it only when it applies a gamepack.

| Field | Type | Rules |
|---|---|---|
| `packageName` | string | MUST pass `IsSafePackageName`. |
| `sha256` | string | 32 uppercase hex pairs with `:`. |
| `gamepackName` | string | The gamepack that gave the fingerprint. |
| `gamepackVersion` | string | |
| `signatureStatus` | string | The status of feature 146: `valid`, `missing`, `invalid`, `content_mismatch`, `untrusted`, or `not_checked`. |
| `origin` | enum `catalog` \| `file` | `catalog` for a catalog install or update. A rollback keeps the origin of the restored version. |
| `updatedAtUtc` | DateTimeOffset | |

**Trust rule**: an entry is trusted when `signatureStatus` is `valid` or `origin` is `catalog`.

## Gamepack file (changed)

New optional member of `GamepackFile`:

```json
"games": [
  {
    "packageName": "com.global.ztmslg",
    "trustedCertificateSha256": ["AA:BB:...:FF"]
  }
]
```

- `packageName`: required, `IsSafePackageName`.
- `trustedCertificateSha256`: 1 to 10 values. Each value is 32 hex pairs. The service accepts lowercase and no separators, and saves the normal form.
- The signed hash list of feature 146 covers the new member, because it covers the full file content.

## Gamepack catalog index (changed)

New optional member on each gamepack of the index:

```json
{ "name": "puzzles-survival", "gamePackages": ["com.global.ztmslg"], "versions": [ ... ] }
```

- `gamePackages`: 0 to 20 values. Each value passes `IsSafePackageName`. A bad value is ignored with a log warning. An index with no member stays valid.

## InstallErrorCodes

Each code has a simple user sentence, the fix steps, and the buttons of the wizard.

| Code | When | Buttons |
|---|---|---|
| `game_package_missing` | The game has no package name. | — |
| `emulator_not_available` | The serial is not in the state `device` after the start. | Try again |
| `ldplayer_not_found` | GameBot finds no LDPlayer and no running emulator. | Try again |
| `no_emulator_instance` | LDPlayer has no instance. | Try again |
| `emulator_start_failed` | The start of the instance fails or is not ready in the boot wait limit. | Try again |
| `emulator_busy` | A queue, a sequence run, or a step-through uses the device. | Try again |
| `install_in_progress` | Another install runs on the same emulator. | — |
| `play_store_missing` | The emulator has no Play Store. | Install without Google |
| `sign_in_timed_out` | No Google sign-in in 15 minutes. | Try again, Install without Google |
| `play_not_compatible` | The Play Store says that the device is not compatible. | Install without Google |
| `play_not_available_region` | The game is not available in the region. | Install without Google |
| `play_no_network` | The Play Store has no network. | Try again |
| `play_install_button_missing` | The page shows no install button. | Try again, Install without Google |
| `play_screen_unknown` | The Play Store screen stays unknown for 60 s, and the emulator language is English. | Try again, Install without Google |
| `play_store_language_not_supported` | The service cannot find a Play Store control, and the emulator language is not English. Fix: "Set the emulator language to English, or use Install without Google." | Install without Google, Try again |
| `timed_out` | The time limit is reached. | Try again |
| `download_service_unavailable` | APKPure gives no file or an answer that the service cannot read. | Try again, Install from Google Play |
| `download_failed` | The connection fails during a download. | Try again |
| `download_refused` | A saved source refuses the download, or gives an HTML page. | Open Advanced |
| `download_too_large` | The download is larger than 4 GB. | — |
| `packages_folder_missing` | The package folder is not set, is missing, or is empty. | — |
| `file_outside_folder` | A file name points outside the package folder. | — |
| `file_not_found` | A selected file is not in the folder. | — |
| `saved_source_missing` | The saved source does not exist. | — |
| `invalid_package` | A file is not a valid package. | — |
| `archive_unreadable` | The archive is damaged, encrypted, or has no base file. | — |
| `package_mismatch` | The package name is not the package name of the game. No override. | — |
| `split_set_invalid` | Different names, versions, or certificates in one set, or no base file. | — |
| `split_missing` | Android needs a split that is not in the set. | — |
| `version_downgrade` | The installed version is newer. No override. | — |
| `installed_certificate_conflict` | Android refuses the certificate of the file, because it is not the certificate of the installed game. No override. | — |
| `insufficient_storage` | Not sufficient storage on the emulator. | Try again |
| `android_too_old` | The package needs a newer Android version. | — |
| `cpu_not_supported` | The package does not support the processor type of the emulator. | — |
| `risk_decision_timed_out` | No decision on the certificate warning in 30 minutes. The state is `cancelled`. | Try again |
| `gamepack_decision_timed_out` | No answer to the gamepack offer in 30 minutes. User sentence: "You did not answer about the game data in 30 minutes." The state is `cancelled`. | Try again |
| `gamepack_install_failed` | **Get the gamepack first** fails. The details show the gamepack error. | Try again |
| `install_failed` | Another Android install error. The details show the Android text. | Try again |
| `interrupted` | The service stopped during the install. | Try again |

## InstalledGameRecord

The last successful install of one game on one emulator (research.md R-014). File: `<data>\installs\installed-games.json`, one JSON array. The job store clean-up does not change it.

| Field | Type | Rules |
|---|---|---|
| `deviceSerial` | string | Key, with `packageName`. |
| `packageName` | string | |
| `sourceType` | enum `googlePlay` \| `apkPure` \| `local` \| `savedSource` | |
| `versionName` | string? | |
| `versionCode` | long | |
| `installedAtUtc` | DateTimeOffset | |
| `jobId` | string | The job that wrote the record. It can be gone from the job store. |

- A job that ends `installed` replaces the record. A `googlePlay` job that ends `alreadyCurrent` writes a record only when none exists.
- Writes use `AtomicFileWriter` and a lock. A damaged file gives an empty list and a log warning.

## EmulatorInstance

One row of the emulator list of the wizard. Not saved.

| Field | Type | Note |
|---|---|---|
| `index` | int? | Null when `ldconsole` is not found. |
| `name` | string | The LDPlayer name, or "Emulator <n>" from the serial. |
| `state` | enum `running` \| `stopped` | |
| `deviceSerial` | string | `emulator-<5554 + 2 * index>`. |
| `busyBy` | string? | The queue name or "Game install" when the device is claimed. |

## PackageInfo

The details that the package reader gets from one `.apk` file. Not saved.

| Field | Type | Source |
|---|---|---|
| `packageName` | string | `manifest@package` |
| `versionCode` | long | `manifest@versionCode` (plus `versionCodeMajor` << 32) |
| `versionName` | string? | `manifest@versionName` |
| `splitName` | string? | `manifest@split`. Null for the base file. |
| `minSdk` | int? | `uses-sdk@minSdkVersion` |
| `nativeAbis` | string[] | The folder names under `lib/` |
| `certificateSha256` | string? | R-001. Null when the file has no signature. |
| `certificateSha1` | string? | R-001. |
| `sizeBytes` | long | |

## PackageFileSet

| Field | Type | Rules |
|---|---|---|
| `files` | list of `PackageInfo` + path | Exactly one base file. |
| `expansions` | list of (local path, device path) | From `.xapk` only. The device path MUST start with `Android/obb/<packageName>/`. |
| `temporaryFolder` | string? | Set for an archive or a download. Deleted at the job end. |

Validation: all files have the same `packageName`, the same `versionCode`, and the same `certificateSha256`. The `packageName` is the package name of the game.

## PackageFolderEntry

One row of the package folder list (Advanced). Not saved. Cached with the key path + size + change time.

| Field | Type |
|---|---|
| `fileName` | string |
| `kind` | enum `apk` \| `apkm` \| `xapk` |
| `sizeBytes` | long |
| `modifiedAtUtc` | DateTimeOffset |
| `packageName` | string? |
| `versionName` | string? |
| `versionCode` | long? |
| `splitName` | string? |
| `readError` | string? |

## InstallSource (saved source, Advanced)

File: `<data>\config\install-sources.json`, one JSON array.

| Field | Type | Rules |
|---|---|---|
| `id` | string | A new GUID. |
| `name` | string | Required. 1 to 80 characters. Unique, case is ignored. |
| `downloadUrl` | string | Required. An absolute `https` address. Max 2,048 characters. |
| `packageName` | string | Required. `IsSafePackageName`. |
| `certificateSha256` | string? | Optional. 32 hex pairs. Trusted for this source only (FR-051). |
| `createdAtUtc` | DateTimeOffset | |
| `updatedAtUtc` | DateTimeOffset | |

## Configuration

| Key | Default | Note |
|---|---|---|
| `GAMEBOT_PACKAGES_DIR` | `<data>\packages` | The package folder (R-006). |

## Standard log entry (changed)

`StandardLogKinds.Install = "install"`. One entry for each job end. `Message` has the game name, the serial, the source type, and the version or the error code. With an override, it also has "risk accepted by <user>", the check result, and the two fingerprints. `Result` is `success` (`installed`, `alreadyCurrent`), `cancelled`, or `failure` (all other end states).
