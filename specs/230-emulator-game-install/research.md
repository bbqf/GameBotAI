# Research: Install a Game into the Android Emulator

**Feature**: 230-emulator-game-install | **Date**: 2026-12-14 (rewritten for the frame requirements)

The web research for the install sources is in the "Research Summary" section of [spec.md](spec.md). This file records the technical decisions of the plan.

## R-001: Read the package name, the version, and the certificate on the service computer

- **Decision**: Add a small reader in C# with no new package. It has three parts:
  1. A parser for the binary `AndroidManifest.xml` (Android binary XML, "AXML"). It reads only the `manifest` element and the `uses-sdk` element: `package`, `versionCode`, `versionCodeMajor`, `versionName`, `split`, and `minSdkVersion`.
  2. A reader for the APK Signing Block (scheme v3, ID `0xf05368c0`, then scheme v2, ID `0x7109871a`). It finds the block before the ZIP central directory and reads the first X.509 certificate of the first signer.
  3. A fallback for scheme v1: it reads `META-INF/*.RSA`, `*.DSA`, or `*.EC` with `X509Certificate2Collection.Import` (PKCS#7).
  The fingerprint is the SHA-256 of the DER bytes of the certificate, as uppercase hex pairs with `:` (the format of `apksigner` and APKMirror). The reader also gives the SHA-1 value, because Exodus Privacy shows a 40-character value. The maintainer uses the SHA-1 value only to compare with Exodus. The service trusts only SHA-256 values.
- **Rationale**: The service computer has no Android build tools. The formats are stable and public. The reader reads only some KB of each file, thus it is fast also for files of 500 MB or more.
- **Not a signature check**: The reader does not do a cryptographic check of the signature. Android does this check at install time, with the same certificate. A file whose signature does not agree with its certificate does not install. Thus the fingerprint check of the service plus the check of Android is sufficient.
- **Key rotation**: A v3 block can have a rotation lineage. The reader uses the certificate of the current signer. The gamepack keeps a list of fingerprints, thus the maintainer can add the new key.
- **Alternatives considered**: `aapt2` and `apksigner` (need the Android SDK and Java): rejected. Copy the file to the emulator and read it with `pm` (slow, no fingerprint): rejected. A NuGet package: rejected, none is maintained.

## R-002: Install the files

- **Decision**: Add `AdbClient.InstallPackagesAsync(IReadOnlyList<string> files, string? installerPackage, ct)`. It runs `adb -s <serial> install -r [-i <installer>] <file>` for one file, and `adb -s <serial> install-multiple -r [-i <installer>] <files>` for a split set. It uses `ProcessStartInfo.ArgumentList`. It does not use `-d` (allow a downgrade).
- **Error map**: A parser maps the `Failure [INSTALL_...]` text to an error code:

  | Android text | Error code |
  |---|---|
  | `INSTALL_FAILED_UPDATE_INCOMPATIBLE`, `INSTALL_FAILED_SHARED_USER_INCOMPATIBLE` | `installed_certificate_conflict` |
  | `INSTALL_FAILED_VERSION_DOWNGRADE` | `version_downgrade` |
  | `INSTALL_FAILED_INSUFFICIENT_STORAGE` | `insufficient_storage` |
  | `INSTALL_FAILED_OLDER_SDK` | `android_too_old` |
  | `INSTALL_FAILED_NO_MATCHING_ABIS` | `cpu_not_supported` |
  | `INSTALL_FAILED_MISSING_SPLIT` | `split_missing` |
  | `INSTALL_PARSE_FAILED_*`, `INSTALL_FAILED_INVALID_APK` | `invalid_package` |
  | other `Failure [...]` | `install_failed` (the details show the Android text) |

- **Checks before the install**: version (`dumpsys package <pkg>`, `versionCode`), minimum Android version (`getprop ro.build.version.sdk`), processor type (`getprop ro.product.cpu.abilist` against the `lib/` folders), and free space (`df /data`). These checks give a clear message before a long copy. The Android errors stay as a second safety.
- **No removal**: The feature has no function that removes a game (FR-007). For `installed_certificate_conflict`, the message tells the user to remove the game by hand, and that this deletes the game data.

## R-003: Bundle archives (`.apkm` and `.xapk`)

- **Decision**: Open the archive as a ZIP with `System.IO.Compression.ZipArchive`. Extract all `*.apk` entries to `<data>\installs\tmp\<jobId>\`. The base file is the entry with no `split` attribute in its manifest.
  - `.xapk`: read `manifest.json`. Each item of `expansions` has `file` and `install_path`. The service pushes each expansion file to `/sdcard/<install_path>` after the install. The path MUST start with `Android/obb/<packageName>/`.
  - `.apkm`: `base.apk`, `split_*.apk`, and `info.json`. Old `.apkm` files are encrypted. They do not open as a ZIP, and the service gives `archive_unreadable`.
- **Safety**: The service refuses an entry name with `..`, a rooted path, or a drive letter (zip slip), and an archive whose extracted size is larger than 4 GB.
- **Clean-up**: The service deletes the temporary folder at the end of each job, and all folders in `<data>\installs\tmp\` at start.
- **APKPure**: the download from R-011 can be an `.xapk`. It uses the same extractor.

## R-004: Google Play install with the Play Store app, and the wait for the sign-in

- **Decision**: The service drives the Play Store app with ADB:
  1. `pm path com.android.vending`. No result gives `play_store_missing`.
  2. `dumpsys account`. No line with `type=com.google` changes the state to `waitingForSignIn`. The service does not try to sign in.
  3. In `waitingForSignIn`, the service runs `dumpsys account` every 3 s. When the account is present, it continues. After 15 minutes it ends with `sign_in_timed_out` (FR-012).
  4. `am start -a android.intent.action.VIEW -d "market://details?id=<pkg>" -p com.android.vending`. "unable to resolve Intent" gives `play_store_missing`.
  5. A loop reads the screen every 2 s with `uiautomator dump /sdcard/gamebot-ui.xml` and `cat`. A parser finds the state of the page (table below). When the page shows the install button, the service taps the center of its bounds one time.
  6. The loop ends when `dumpsys package <pkg>` gives a new `versionCode`, when the parser finds an error state, or at the time limit.
- **Screen states**:

  | State | How the parser finds it |
  |---|---|
  | `install_button` | A button with the text "Install" or "Update", or the content description "Install" |
  | `already_current` | The button "Open" or "Play", and no "Update" button |
  | `downloading` | A progress bar, or the texts "Pending", "Downloading", "Installing", or a percent value |
  | `sign_in_required` | The text "Sign in" with no package page (the account was removed during the install) |
  | `not_compatible` | The text "Your device isn't compatible" |
  | `not_available_region` | The text "isn't available in your country" |
  | `no_network` | The text "No connection" or "You're offline" |
  | `insufficient_storage` | The text "Not enough storage" or "Not enough space" |
  | `unknown` | No rule matches |

- **Language (FR-017)**: The parser looks at the resource IDs first, and at the English texts and content descriptions second. The service reads the emulator language one time at the start with `getprop persist.sys.locale` (or `ro.product.locale` when it is empty). When the state stays `unknown` for 60 s, or the install button is not found, the service stops with:
  - `play_store_language_not_supported` when the language does not start with `en`;
  - `play_screen_unknown` or `play_install_button_missing` when the language is English.
  The service saves the last dump and the language in the details. It never changes the emulator language.
- **Updates**: The Play Store updates a game that it installed, with its default settings. The service does not change the Play Store settings. A game installed without Google gets updates only from the **Update** action of the wizard. The service has no background version check (clarification 2026-12-14).

## R-005: Live emulator screen during the sign-in

- **Decision**: A new endpoint `GET /api/installs/{id}/screen` gives a PNG of the emulator of the job with `AdbClient.GetScreenshotPngAsync`. It works only while the job is active. The wizard reads it every 1 s in the state `waitingForSignIn`, and shows it with the text "Sign in with your Google account in the emulator window."
- **Rationale**: The existing screenshot endpoint (`/api/emulator/screenshot`) needs a running session. The install has no session. The user signs in on the LDPlayer window, not in the web UI. The picture only helps the user to find the right window and to see the progress, also on a phone.
- **Alternatives considered**: Taps from the web UI to the emulator: rejected. The user types a password, and the service must not handle the password.

## R-006: Package folder (Advanced)

- **Decision**: A new setting `GAMEBOT_PACKAGES_DIR`. The default is `<data>\packages`. The service creates the default folder. The list shows `.apk`, `.apkm`, and `.xapk` files in the top level of the folder.
- **Path check**: A request gives file names, not paths. The service joins each name with the folder, gets the full path, and refuses a path that is not in the folder.
- **Cache**: The service keeps the package details of each file in memory, with the key path + size + change time.

## R-007: Busy emulator and one install for each emulator

- **Decision**:
  - The install job claims the device in the existing `IDeviceClaimRegistry` (feature 079), with the queue ID `install:<jobId>` and the name "Game install". The claim stays during the wait for the sign-in and during the certificate warning.
  - The check runs when the job starts, not when the run starts (FR-004). When a queue holds the device, or a session on the same serial has an activity lease (a sequence run or a step-through, feature 229), only this job fails with `emulator_busy` and the name of the user of the device. The run continues with the next job. A new method `BackgroundScreenCaptureService.HasActivity(sessionId)` gives the lease value.
  - A new run that names a serial with an active run gets `install_in_progress` with the `runId` of the active run.

## R-007a: LDPlayer instances and the start of a stopped instance

- **Decision**:
  - A new method `LdConsoleClient.ListInstancesAsync()` runs `ldconsole list2`. Each line is `index,name,topWindow,bindWindow,androidStarted,pid,vboxPid`. A parser gives the index, the name, and the state (`running` when `androidStarted` is `1`).
  - The ADB serial of an instance is `emulator-<5554 + 2 * index>`. The existing `LdInstanceMapper` does the reverse map, and a new method `LdInstanceMapper.SerialForIndex(index)` does this map.
  - The install request names the instance by `instanceIndex`. The service gets the serial from the index.
  - When the instance is stopped, the job changes to the state `startingEmulator` and uses the existing emulator start function (`EnsureEmulatorRunningActionHandler`, feature 070) with the index and the serial. It uses the existing boot wait limit (`GAMEBOT_EMULATOR_BOOT_WAIT_MS`, default 300 s). The device claim (R-007) is taken before the start.
  - When `ldconsole` is not found (`GAMEBOT_LDCONSOLE_PATH` and the resolver give nothing), the wizard lists the running ADB devices only, as names "Emulator 1", "Emulator 2", and so on, from the serial.
- **Errors**: `ldplayer_not_found` (no `ldconsole`, and no ADB device), `no_emulator_instance` (`list2` gives no line), `emulator_start_failed` (the start function fails or times out).
- **Rationale**: The queues already start instances with this function, thus the behavior and the limits are the same.

## R-008: Job state, restart, and log

- **Decision**:
  - An install job runs in the background. The start request returns `202 Accepted`. The UI reads the job every 2 s (every 1 s for the screen in `waitingForSignIn`).
  - The service saves each job as one JSON file in `<data>\installs\jobs\`, at each state change. It keeps the last 100 jobs.
  - At start, the service changes each job with an active state to `interrupted`. A file that waits for a decision is deleted with the temporary folder.
  - At the end of each job, the service writes one standard log entry of the new kind `install`. An override adds "risk accepted by <user>" and the two fingerprints to the message (FR-008).

## R-008a: Install runs on more than one emulator

- **Decision**:
  - A new record `InstallRun` groups the jobs of one wizard run. File: `<data>\installs\runs\<runId>.json`. Each job has `runId`.
  - `POST /api/installs` accepts `instanceIndexes` (1 to 10 values) or `deviceSerials`. It makes one job for each value in the state `queued`, and returns the run with the jobs.
  - One background task for each run starts the jobs one after another. A job claims its device only when it starts (R-007). Thus a queue can use the other emulators during the run.
  - The start checks of each job run when the job starts, not when the run starts. A busy or failed emulator fails its job only.
  - **Shared file** (`apkPure`): the first job downloads the file to `<data>\installs\tmp\run-<runId>\`, reads it, and does the certificate check. The next jobs use the same file and the same check. The run deletes the folder at its end.
  - **Shared decisions**: the gamepack offer and the risk warning go to the run (`awaitingGamepackDecision` and `awaitingRiskDecision` on the job that runs; the run records the answer). A later job of the same run uses the recorded answer for the same `fileSha256`, and gets its own `riskAcceptance` copy for the log.
  - `POST /api/installs/runs/{runId}/cancel` cancels the job that runs and changes the jobs that did not start to `cancelled`.
  - At service start, the store changes the active jobs of a run to `interrupted`, and also the jobs in `queued`.
- **Rationale**: A sequential run keeps one large download and one Play Store screen loop at a time. The sign-in steps come in a clear order.

## R-009: Web UI place and wizard

- **Decision**: A new settings area "Game install" (`game-install`, path `/game-install`, phone level `full`). On the desktop it is a sub-tab of Settings. On the phone it is a row of the More page with a back arrow. Each row of the Games page gets an "Install" action that opens `/game-install?gameId=<id>`. When the game has no package name, the action is not available, with the tooltip "Set the package name of the game first."
- **Wizard steps**: (1) game and emulator, preselected when there is only one; (2) the checks with check marks; (3) the sign-in step with the live screen, only when necessary; (4) the progress; (5) the result. Error steps show one sentence and the buttons of the spec. A closed "Details" part shows the error code, the fingerprints, and the Android text.
- **Other parts of the page**: the button **Install without Google** (with the update warning), the certificate warning (red, with the check box "I understand the risk", **Install anyway**, and **Cancel**), the closed "Advanced" part (package folder, saved sources), and the list of the last 20 installs.
- **Rationale**: The Games page is in Authoring, which is desktop-only on the phone. The spec asks for full phone support.

## R-010: Tests with no Android tools

- **Decision**: A test helper builds small test packages in memory: a ZIP with a binary `AndroidManifest.xml` that the helper writes, and an APK Signing Block v2 or v3 with a self-signed certificate from `CertificateRequest`.
- The Play Store tests use a fake ADB shell with saved `uiautomator` dumps in `tests/TestAssets/playstore/`, and fake `dumpsys account` outputs.
- The APKPure tests use a fake `HttpMessageHandler` with saved answers in `tests/TestAssets/apkpure/`.

## R-011: Download from APKPure ("Install without Google")

- **Decision**: Use the API that `apkeep` uses (apkeep 1.0.0):
  - Request: `GET https://api.pureapk.com/m/v3/cms/app_version?hl=en-US&package_name=<pkg>` with the headers `x-cv: 3172501`, `x-sv: 29`, `x-abis: <abi list of the emulator>`, and `x-gp: 1`. No login, no token.
  - The answer is binary. The service finds the first download address with the regular expression of apkeep: `(X?APKJ)..(https?://...)`. `XAPKJ` means an `.xapk` file. Other values mean an `.apk` file. The service also reads the version name of the same item when it can.
  - The service accepts only an `https` download address on a host that ends with `apkpure.com`, `pureapk.com`, `apkpure.net`, or `winudf.com`. The host list is a constant in the code.
  - Then the same steps as R-003 (for `.xapk`), R-012 (certificate check), and R-002 (install).
- **Errors**: no match, an HTTP error, a host that is not in the list, or `text/html` content give `download_service_unavailable` (FR-022). The headers and the regular expression are constants in one class, thus a GameBot update can change them.
- **Risk**: The API is not documented. The values come from apkeep 1.0.0 and can be old. A task checks the live API before the implementation. When it does not work, the fallback gives `download_service_unavailable`, and the rest of the feature still works.
- **Live check (T005, 2026-12-16)**: The request with the values above gives `200`, `application/octet-stream`, about 100 KB, with 38 matches. The first match is `XAPKJ` on the host `download.pureapk.com` (version 7.0.315, about 575 MB). The version is in the query parameter `c` of the address: its third part (split at `|`) is Base64 of `dev=37GAMES&t=xapk&s=<size>&vn=<versionName>&vc=<versionCode>`. The parameter `_fn` is Base64 of the file name. The parser reads `vn`, `vc`, and `s` from `c` when it can. The tests use a small hand-made answer, not the saved live answer, because the live answer has the store text of the game.
- **Size**: max 4 GB. The download goes to `<data>\installs\tmp\<jobId>\` with a stream. The state text shows the percent value when the answer has a length.

## R-012: Trusted fingerprints from gamepacks

- **Decision**:
  - The gamepack file gets a new optional member `games`: a list of `{ "packageName": "...", "trustedCertificateSha256": ["AA:BB:..."] }`. A file with no `games` member stays valid.
  - The gamepack validation refuses a bad package name or a fingerprint that is not 32 hex pairs.
  - When the service applies a gamepack (install, update, rollback, take-over, force), it replaces all entries of this gamepack in a new store `<data>\config\trusted-game-certificates.json`. Each entry has `packageName`, `sha256`, `gamepackName`, `gamepackVersion`, `signatureStatus` (from feature 146), and `origin`.
  - `origin` is `catalog` when the apply comes from `POST /api/gamepacks/catalog/install` or `POST /api/gamepacks/catalog/update`, and `file` for all other applies. A rollback keeps the origin that the restored version had. The gamepack registry does not record the origin at this time, thus the store records it.
  - An entry is trusted when `signatureStatus` is `valid` or `origin` is `catalog`. The certificate check (FR-031) uses only trusted entries for the package name. For a saved source, it also uses the fingerprint of the source (FR-051).
- **Check result**: `agrees` (install with no warning; the result names the gamepack), `noTrustedFingerprint` (warning; when untrusted entries exist, the warning says that their gamepack is not from the catalog and has no valid signature), `differentFingerprint` (warning).
- **Catalog offer (FR-039)**: The catalog index (`GamepackCatalogIndexParser`) gets an optional member `gamePackages` (string array) on each gamepack. Before an "Install without Google" download, when no trusted entry exists for the package, the job reads the catalog index with the existing catalog service and looks for a gamepack whose `gamePackages` has the package. When it finds one that is not installed (or installed at an older version), the job changes to the state `awaitingGamepackDecision`. **Get the gamepack first** calls the existing catalog install (`POST /api/gamepacks/catalog/install` logic, origin `catalog`), then the job continues. **Continue without it** continues at once. An old index with no `gamePackages`, a catalog that is not configured, or a catalog error gives no question. The wait has a 30-minute limit. At the limit, the job ends as `cancelled` with `gamepack_decision_timed_out`.
- **Rationale**: The gamepack signature check and the remote catalog exist already. The user installs the gamepack anyway to get the sequences of the game.
- **Alternatives considered**: A live lookup at Exodus or APKMirror during the install: rejected. It adds a site that can be offline or blocked, and it is not more trusted than the signed gamepack. A fingerprint list in the GameBot code: rejected. A new game needs a GameBot release.

## R-013: Certificate warning and manual override

- **Decision**:
  - For `noTrustedFingerprint` or `differentFingerprint`, the job keeps the file and changes to the state `awaitingRiskDecision`, with a `certificateCheck` object.
  - `POST /api/installs/{id}/accept-risk` with the body `{ "acceptRisk": true }` continues the install. A body with no `acceptRisk: true` gives `400 risk_acceptance_required`. The job records `riskAcceptance` (user, time, two fingerprints).
  - `POST /api/installs/{id}/cancel` deletes the file.
  - After 30 minutes in `awaitingRiskDecision`, the job ends as `cancelled` with the message "No decision in 30 minutes. GameBot deleted the file."
  - The override does not change the trusted list.
- **No override**: `package_mismatch`, `version_downgrade`, and `installed_certificate_conflict` end the job at once (FR-038). For the last one, Android refuses the file anyway.

## R-014: Updates of a game that was installed without Google

- **Decision**: The service installs with `-i com.android.vending` (the Play Store as the installer) when the emulator has the Play Store. When `adb install` refuses this option, the service installs again with no `-i`.
- **Rationale**: The Play Store updates an app only when it is the installer. With the same certificate as the Play version, a later Google sign-in can then give automatic updates. This is not sure: a task checks it on LDPlayer. The wizard text does not promise it. It says that the game does not update itself, and offers the **Update** action (FR-023).
- **Live check (T006, 2026-12-16)**: On LDPlayer 9 (Android 9, SDK 28, ABIs `x86_64,x86,arm64-v8a,armeabi-v7a,armeabi`, locale `en-US`), `pm path com.android.vending` gives the Play Store, and `dumpsys account` has lines in the form `Account {name=..., type=com.google}`. The game that is installed there has `installerPackageName=com.android.coreservice` (the LDPlayer store), not the Play Store. `adb install -i com.android.vending` is **not checked**: the emulators are in use, and the check needs a test install. The service keeps the second try with no `-i`.
- **Update action**: the same install with the newest APKPure file. The version check (R-002) refuses an older file.
- **Source of the install (FR-023)**: because of `-i com.android.vending`, `installerPackageName` cannot tell a Play install from a file install. A new store `<data>\installs\installed-games.json` keeps one `InstalledGameRecord` for each emulator serial and package name. Each successful job (`installed`, also `alreadyCurrent` for `googlePlay`) replaces the record. The job store clean-up (100 newest jobs) does not touch it. `GET /api/installs/status` gives the source from this record. When no record exists, the source is `unknown`: the wizard shows the version and no **Update** action.
