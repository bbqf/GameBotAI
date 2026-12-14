---

description: "Task list for feature 230: install a game into the Android emulator"
---

# Tasks: Install a Game into the Android Emulator

**Input**: Design documents from `specs/230-emulator-game-install/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/game-install-api.md, quickstart.md

**Tests**: The constitution (Principle II) needs tests for all executable logic. Each phase has test tasks. Write the tests first, and make sure that they fail before the implementation.

**Organization**: The tasks are in groups for each user story. Each story is an increment that you can test alone.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: The task can run in parallel (different files, no dependency on an open task).
- **[Story]**: The user story of the task (US1, US2, US3).
- All paths are from the repository root.

## Rules for all tasks

- Write all comments, log messages, error messages, and UI texts in STE (Constitution Principle VI). The main text of the wizard uses no technical words (FR-063). Technical words go only to "Details" and to Advanced.
- Use CamelCase method names. Do not use underscores in method names.
- Each public type and method has XML comments with the inputs, the outputs, and the errors.
- Use `ProcessStartInfo.ArgumentList` for each ADB call that has a file path or a package name.
- Use streams for package files and downloads. Never read a full package file into memory.
- Never install a file with the check result `noTrustedFingerprint` or `differentFingerprint` without a risk acceptance (FR-033, FR-034).
- Use absolute paths in PowerShell commands (see `CLAUDE.md`).

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Constants, configuration, folders, and two checks on a real emulator.

- [ ] T001 Add the route constants `Installs`, `InstallEmulators`, `InstallSources`, `PackageFiles`, and `TrustedGameCertificates` of contracts/game-install-api.md in src/GameBot.Service/ApiRoutes.cs
- [ ] T002 [P] Add `StandardLogKinds.Install = "install"` with an XML comment (feature 230) in src/GameBot.Domain/Logging/StandardLogModels.cs
- [ ] T003 [P] Add the key `GAMEBOT_PACKAGES_DIR` with the default `Path.Combine(_storageRoot, "packages")` to `BuildDefaultRelevantKeys` in src/GameBot.Service/Services/ConfigSnapshotService.cs, and to the parameter list of the test mock in src/web-ui/tests/e2e/helpers/settingsMock.ts
- [ ] T004 [P] Create the folders with a `.gitkeep` file (remove it when the folder gets its first file): src/GameBot.Domain/Installs/, src/GameBot.Emulator/Packages/, src/GameBot.Emulator/PlayStore/, src/GameBot.Emulator/ApkPure/, src/GameBot.Service/Services/GameInstall/, src/web-ui/src/components/gameInstall/, tests/unit/Packages/, tests/unit/PlayStore/, tests/unit/ApkPure/, tests/unit/GameInstall/, tests/integration/GameInstall/, tests/TestAssets/playstore/, tests/TestAssets/apkpure/
- [ ] T005 Check the APKPure API of research.md R-011 on the live service with `Invoke-WebRequest` (URL, the four headers, package `com.global.ztmslg`): save the answer as tests/TestAssets/apkpure/ztmslg-answer.bin, write down the download host, and update the constants and the host list in specs/230-emulator-game-install/research.md R-011 when they changed. When the API does not answer, write this in research.md R-011 and continue: the fallback then gives `download_service_unavailable`
- [ ] T006 When an LDPlayer emulator is available: check whether `adb install -i com.android.vending` works on it, and whether `dumpsys package <pkg>` then shows `installerPackageName=com.android.vending`; also save one real `dumpsys account` output with and one with no Google account (remove the account name and the e-mail) to tests/TestAssets/playstore/; write the result in specs/230-emulator-game-install/research.md R-014. When no emulator is available, write "not checked" in R-014 and keep the fallback with no `-i`

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: The job model, the store, the error codes, the ADB calls, the busy check, the job service, the base API, and the shell of the wizard page. All stories use them.

**⚠️ CRITICAL**: No user story can start before this phase is complete.

### Tests for Phase 2

- [ ] T007 [P] Write unit tests for `FileInstallJobStore` in tests/unit/GameInstall/FileInstallJobStoreTests.cs: save and read, save at each state change, keep the 100 newest jobs, change active jobs (also `waitingForSignIn` and `awaitingRiskDecision`) to `interrupted` with the user message "GameBot stopped during the install. Start the install again.", ignore a damaged JSON file
- [ ] T008 [P] Write unit tests for `InstallErrorCodes` in tests/unit/GameInstall/InstallErrorCodesTests.cs: each code of data-model.md exists, each code has a user sentence with no technical word from a forbidden list (`adb`, `package`, `fingerprint`, `certificate`, `INSTALL_`), each code has its buttons of data-model.md
- [ ] T009 [P] Write unit tests for `AdbInstallOutputParser` in tests/unit/Packages/AdbInstallOutputParserTests.cs: one test for each row of the error map in research.md R-002, `Success`, an unknown `Failure [...]` text gives `install_failed` with the Android text, an empty output, and the "unknown option -i" text that asks for a second try with no installer
- [ ] T010 [P] Write unit tests for `GameInstallService` in tests/unit/GameInstall/GameInstallServiceTests.cs with a fake `IDeviceInstallShell` and a fake runner: start gives a run with `queued` jobs; a second run on a serial with an active run gives `install_in_progress` with the `runId`; a device that a queue holds in `IDeviceClaimRegistry` when its job starts fails only that job with `emulator_busy` and the queue name, and the next job starts (FR-004); a session with an activity lease gives the same; a successful job writes the `InstalledGameRecord`, and a failed job does not; a device not in the state `device` gives `emulator_not_available`; a game with no package name gives `game_package_missing`; cancel gives `cancelled` and calls the clean-up; the claim is released at each end state; one standard log entry of the kind `install` at each end state; `GetStatus` gives the fields of `GET /api/installs/status`

### Implementation for Phase 2

- [ ] T011 [P] Create `InstallJob`, `InstallState`, `InstallSourceType` (googlePlay, apkPure, local, savedSource), `CertificateCheck`, `CertificateCheckResult`, `RiskAcceptance`, and the helpers `IsActive` and `IsEnd`, with the fields of data-model.md, in src/GameBot.Domain/Installs/InstallJob.cs
- [ ] T012 [P] Create `InstallErrorCodes` with one constant for each code in data-model.md and a method `Describe(code, params string[] values)` that gives the user sentence, the fix steps, and the buttons, in src/GameBot.Domain/Installs/InstallErrorCodes.cs
- [ ] T013 Create `IInstallJobStore` and `FileInstallJobStore` (`<data>\installs\jobs\`, `AtomicFileWriter`, keep 100, `MarkInterruptedAtStartup()`) in src/GameBot.Domain/Installs/IInstallJobStore.cs and src/GameBot.Domain/Installs/FileInstallJobStore.cs (depends on T011)
- [ ] T014 [P] Create `AdbInstallOutputParser.Parse(exitCode, stdout, stderr)` with the map of research.md R-002 in src/GameBot.Emulator/Packages/AdbInstallOutputParser.cs
- [ ] T015 Add these methods to `AdbClient`, each with `ArgumentList` and with a cancellation that kills the process: `InstallPackagesAsync(IReadOnlyList<string> files, string? installerPackage, ct)` (`install -r` or `install-multiple -r`, `-i` when the installer is set, no `-d`), `PushFileAsync(localPath, devicePath, ct)`, and `ShellAsync(IReadOnlyList<string> arguments, ct)`, in src/GameBot.Emulator/Adb/AdbClient.cs
- [ ] T016 [P] Add `HasActivity(string sessionId)` with an XML comment in src/GameBot.Emulator/Session/BackgroundScreenCaptureService.cs, and a unit test in tests/unit/Emulator/BackgroundScreenCaptureActivityTests.cs
- [ ] T017 Create `IDeviceInstallShell` (`GetDeviceStateAsync`, `GetInstalledPackageAsync(pkg)` with the version and the installer from `dumpsys package`, `GetSdkLevelAsync`, `GetAbiListAsync`, `GetFreeDataBytesAsync`, `InstallAsync(files, installer)` with the second try with no installer of research.md R-014, `PushAsync`, `ShellAsync`, `TapAsync`, `GetScreenshotPngAsync`) in src/GameBot.Service/Services/GameInstall/IDeviceInstallShell.cs, and its ADB version in src/GameBot.Service/Services/GameInstall/AdbDeviceInstallShell.cs (depends on T014, T015)
- [ ] T018 Create `IInstallSourceRunner` and `InstallJobContext` (change the state and the state text, set the result, set an error with `InstallErrorCodes.Describe`, save through the store, and `WaitForDecisionAsync(deadline, ct)` that a later accept, gamepack answer, or cancel completes, and that sets `decisionDeadlineUtc`) in src/GameBot.Service/Services/GameInstall/IInstallSourceRunner.cs and src/GameBot.Service/Services/GameInstall/InstallJobContext.cs (depends on T011, T013)
- [ ] T019 [P] Write unit tests in tests/unit/Emulator/LdConsoleInstanceListTests.cs: the `ldconsole list2` parser (running, stopped, empty output, a damaged line is skipped, a name with spaces) and `LdInstanceMapper.SerialForIndex` (0 gives `emulator-5554`, 2 gives `emulator-5558`, a negative index is refused)
- [ ] T020 Add `LdConsoleClient.ListInstancesAsync(ct)` with a static parser `ParseList2(string stdout)` in src/GameBot.Emulator/Adb/LdConsoleClient.cs, and `LdInstanceMapper.SerialForIndex(int index)` in src/GameBot.Emulator/Adb/LdInstanceMapper.cs (research.md R-007a)
- [ ] T021 Create `IInstallEmulatorLocator` and `InstallEmulatorLocator` (the list of `EmulatorInstance` from `ldconsole list2`, or from `adb devices` when `ldconsole` is not found; `busyBy` from `IDeviceClaimRegistry`; `EnsureStartedAsync(index, serial, ct)` with the existing `IEnsureEmulatorRunningActionHandler` and the boot wait limit) in src/GameBot.Service/Services/GameInstall/IInstallEmulatorLocator.cs and src/GameBot.Service/Services/GameInstall/InstallEmulatorLocator.cs, with unit tests for the start path, the timeout (`emulator_start_failed`), no instance (`no_emulator_instance`), and no LDPlayer (`ldplayer_not_found`) in tests/unit/GameInstall/InstallEmulatorLocatorTests.cs (depends on T020)
- [ ] T022 [P] Write unit tests for runs in tests/unit/GameInstall/InstallRunTests.cs: a request with three indexes gives one run and three `queued` jobs in order; the jobs start one after another; each job claims its device only when it starts; a busy emulator fails its job with `emulator_busy` and the next job starts; the summary counts; run cancel stops the job that runs and cancels the jobs that did not start; at service start the active and `queued` jobs of a run become `interrupted`; duplicates and more than 10 values give `validation_error`
- [ ] T023 Create `InstallRun` (fields of data-model.md) and the run part of the store (`<data>\installs\runs\<id>.json`, the run of each kept job, `interrupted` at start) in src/GameBot.Domain/Installs/InstallRun.cs and src/GameBot.Domain/Installs/FileInstallJobStore.cs (depends on T013)
- [ ] T024 [P] Write unit tests for `FileInstalledGameStore` in tests/unit/GameInstall/FileInstalledGameStoreTests.cs: `installed` replaces the record of the same serial and package; `alreadyCurrent` for `googlePlay` writes a record only when none exists; records of other serials stay; the job store clean-up of 100 jobs does not remove records; a damaged file gives an empty list and a log warning
- [ ] T025 Create `InstalledGameRecord` and `IInstalledGameStore` / `FileInstalledGameStore` (`<data>\installs\installed-games.json`, `AtomicFileWriter`, a lock, `Get(serial, pkg)`, `RecordSuccess(job)`) in src/GameBot.Domain/Installs/InstalledGameRecord.cs and src/GameBot.Domain/Installs/FileInstalledGameStore.cs (research.md R-014, data-model.md) (depends on T011)
- [ ] T026 Create `IGameInstallService` and `GameInstallService` (`StartAsync` makes one run with one job for each instance and one background task for the run that starts the jobs one after another (research.md R-008a); `CancelRunAsync`, `GetRun`, `CancelAsync`, `AcceptRiskAsync` (only the method body that completes the wait; US2 adds the endpoint), `Get`, `List`, `GetStatusAsync`; the request with `instanceIndexes` or `deviceSerials`; the claim before the emulator start; the state `startingEmulator` and `IInstallEmulatorLocator.EnsureStartedAsync` for a stopped instance; the start checks of research.md R-007 with `IDeviceClaimRegistry.TryClaim(serial, "install:<id>", "Game install")`; a busy device fails only its job (FR-004); `GetStatusAsync` gives `installSource` and `installedAtUtc` from `IInstalledGameStore` and never from `installerPackageName`; for each job: a success calls `IInstalledGameStore.RecordSuccess`, `finally` releases the claim, deletes `<data>\installs\tmp\<id>\`, saves the end state, and writes the standard log entry; a runner for each `InstallSourceType`, and `not_supported` for a type with no runner) in src/GameBot.Service/Services/GameInstall/IGameInstallService.cs and src/GameBot.Service/Services/GameInstall/GameInstallService.cs (depends on T016–T018, T021, T023, T025)
- [ ] T027 Register the store, the installed game store, the shell, and the service as singletons, call `MarkInterruptedAtStartup()`, and delete all folders in `<data>\installs\tmp\` at start, in src/GameBot.Service/GameBotServiceSetup.cs (depends on T026)
- [ ] T028 Create `GameInstallEndpoints` with `POST /api/installs`, `GET /api/installs`, `GET /api/installs/{id}`, `POST /api/installs/{id}/cancel`, `GET /api/installs/runs/{runId}`, `POST /api/installs/runs/{runId}/cancel`, `GET /api/installs/emulators`, and `GET /api/installs/status` as in contracts/game-install-api.md (problem details with `title`, `detail`, `fixSteps`, `actions`; `501 not_supported` when the host is not Windows or `GAMEBOT_USE_ADB` is `false`; tag "Game install"), and map them, in src/GameBot.Service/Endpoints/GameInstallEndpoints.cs (depends on T026)
- [ ] T029 [P] Write the contract tests for the eight endpoints of T028 (also the run body of the 202 answer, 404 `emulator_instance_not_found`, 404 `install_run_not_found`, and 400 when both or none of `instanceIndexes` and `deviceSerials` are given) in tests/contract/GameInstallContractTests.cs (depends on T028)
- [ ] T030 [P] Create the web UI API client (types of data-model.md; `listInstallEmulators`, `getInstallRun`, `cancelInstallRun`, `getInstallStatus`, `startInstall`, `getInstall`, `listInstalls`, `cancelInstall`) in src/web-ui/src/services/gameInstallApi.ts
- [ ] T031 Add the area `game-install` (label "Game install", path `/game-install`, phone `full`, group `settings`) to `navigationAreas`, `SETTINGS_SUB_TABS`, `MORE_ROWS`, and `hasMoreBack` in src/web-ui/src/types/navigation.ts, add the route in src/web-ui/src/routes/index.tsx, and update the navigation tests that count the areas or the More rows
- [ ] T032 Create the page shell in src/web-ui/src/pages/GameInstallPage.tsx and src/web-ui/src/pages/GameInstallPage.css, with src/web-ui/src/components/gameInstall/WizardStart.tsx (game select and emulator check boxes from `GET /api/installs/emulators` with the names and "running" or "stopped", more than one can be selected, preselected when there is only one; one row for each selected instance with its state during the run; the summary "Installed on 2 of 3 emulators" with **Try again** for the failed instances only; **Cancel** for the run; the text "Starting the emulator…" in the state `startingEmulator`; the messages for no instance and no LDPlayer; the `gameId` address parameter selects the game; the status of `GET /api/installs/status` in simple words) and src/web-ui/src/components/gameInstall/InstallResult.tsx (the progress, the user sentence, the buttons, the closed "Details" part) and src/web-ui/src/components/gameInstall/InstallHistory.tsx (the last 20 installs); poll the job every 2 s with `usePolling`; one column at 375 px, controls of at least 44 px (depends on T030, T031)

**Checkpoint**: The job service, the store, the base API, and the page shell work with a fake runner.

---

## Phase 3: User Story 1 - Get the game from Google Play with a wizard (Priority: P1) 🎯 MVP

**Goal**: One click installs the game from the Play Store. When no Google account is signed in, the wizard shows the live emulator screen, waits for the sign-in, and continues by itself.

**Independent Test**: On an emulator with no Google account and no game, start the wizard, sign in on the emulator when the wizard asks, and make sure that the install ends with "installed" with no other action.

### Tests for User Story 1

- [ ] T033 [P] [US1] Save hand-made `uiautomator` dumps (English, with `text`, `content-desc`, `resource-id`, `class`, `bounds`) in tests/TestAssets/playstore/: `install-page.xml`, `update-page.xml`, `downloading.xml`, `open-page.xml`, `sign-in.xml`, `not-compatible.xml`, `not-available-region.xml`, `no-network.xml`, `not-enough-storage.xml`, `unknown.xml`
- [ ] T034 [P] [US1] Write unit tests for `PlayStoreScreenParser` in tests/unit/PlayStore/PlayStoreScreenParserTests.cs: one test for each dump of T033, the tap point is the center of the `bounds` of the install button, a resource ID match wins over a text match, a German dump with the resource IDs gives `install_button`, a German dump with no resource IDs gives `unknown`, a damaged XML gives `unknown`
- [ ] T035 [P] [US1] Write unit tests for `AccountListParser` in tests/unit/PlayStore/AccountListParserTests.cs with the outputs of T006 (or hand-made outputs): a `type=com.google` account gives true, other account types give false, an empty output gives false
- [ ] T036 [P] [US1] Write unit tests for `PlayStoreInstaller` in tests/unit/GameInstall/PlayStoreInstallerTests.cs with a fake shell and a fake `TimeProvider`: no `com.android.vending` gives `play_store_missing` with the button "Install without Google"; no account gives `waitingForSignIn` with `signInDeadlineUtc` and no tap; an account that appears continues to the Play Store page in less than 5 s of fake time; 15 minutes with no account give `sign_in_timed_out`; "unable to resolve Intent" gives `play_store_missing`; the install button is tapped one time; a new `versionCode` gives `installed`; "Open" with no "Update" gives `alreadyCurrent`; each error screen gives its code; `unknown` for 60 s gives `play_screen_unknown` with the dump in `details` when `getprop persist.sys.locale` is `en-US`, and `play_store_language_not_supported` when it is `de-DE`; the service never sets the locale; the time limit gives `timedOut`; cancel stops the loop
- [ ] T037 [P] [US1] Write integration tests in tests/integration/GameInstall/PlayStoreInstallIntegrationTests.cs with a fake shell: the full flow with a sign-in during the wait, `installed`, `alreadyCurrent`, a run on two instances with two sign-in steps in turn, and `GET /api/installs/{id}/screen` gives a PNG while the job is active and `409 install_not_active` after the end

### Implementation for User Story 1

- [ ] T038 [P] [US1] Create `PlayStoreScreenState` and `PlayStoreScreenParser.Parse(string xml)` (state, tap point, progress text) with the rules of research.md R-004 in src/GameBot.Emulator/PlayStore/PlayStoreScreenState.cs and src/GameBot.Emulator/PlayStore/PlayStoreScreenParser.cs
- [ ] T039 [P] [US1] Create `AccountListParser.HasGoogleAccount(string dumpsysAccountOutput)` in src/GameBot.Emulator/PlayStore/AccountListParser.cs
- [ ] T040 [US1] Implement `PlayStoreInstaller : IInstallSourceRunner` with the six steps of research.md R-004 (account check every 3 s in `waitingForSignIn`, 15 minutes limit, screen poll every 2 s, one tap, state text "Downloading 45%", time limit from `timeoutMinutes`, no sign-in attempt, user sentence "<game> <version> is installed. It updates itself from Google Play.") in src/GameBot.Service/Services/GameInstall/PlayStoreInstaller.cs (depends on T038, T039)
- [ ] T041 [US1] Register `PlayStoreInstaller` for `googlePlay`, accept `timeoutMinutes` (1 to 180), and add `GET /api/installs/{id}/screen` (PNG, `Cache-Control: no-store`, 409 for an ended job, 503 when ADB gives no picture) in src/GameBot.Service/Endpoints/GameInstallEndpoints.cs and src/GameBot.Service/GameBotServiceSetup.cs (depends on T040)
- [ ] T042 [P] [US1] Add the contract tests for `sourceType: googlePlay` with `timeoutMinutes`, and for `GET /api/installs/{id}/screen`, in tests/contract/GameInstallContractTests.cs (depends on T041)
- [ ] T043 [US1] Create src/web-ui/src/components/gameInstall/SignInStep.tsx (the live screen from `GET /api/installs/{id}/screen` every 1 s, the text "Sign in with your Google account in the emulator window.", the remaining time) and connect the main button **Install the game** (`sourceType: googlePlay`), the check marks, the progress, and the error buttons **Try again** and **Install without Google** (the last one only shows a disabled state until US2 adds it), and a number field "Time limit (minutes)" (1 to 180, default 30) in the closed Details part that sends `timeoutMinutes` (FR-014), in src/web-ui/src/pages/GameInstallPage.tsx; add the API call `getInstallScreenUrl` in src/web-ui/src/services/gameInstallApi.ts (depends on T032, T041)
- [ ] T044 [US1] Add an "Install" action to each game row of src/web-ui/src/pages/GamesPage.tsx that opens `/game-install?gameId=<id>`; the action is not available, with the tooltip "Set the package name of the game first.", when the game has no package name (depends on T032)
- [ ] T045 [P] [US1] Write Vitest tests in src/web-ui/src/pages/__tests__/GameInstallPage.test.tsx and src/web-ui/src/pages/__tests__/GamesPage.test.tsx: preselection, the `gameId` parameter, the sign-in step with the live screen, the progress, the result "installed", the error with buttons and closed Details, the time limit field (out of range is refused, the value goes to `timeoutMinutes`), the Games page action and its disabled state (depends on T043, T044)

**Checkpoint**: User Story 1 is complete. A player can install the game from Google Play with one click and the one-time sign-in.

---

## Phase 4: User Story 2 - Install without Google, with a check of the original certificate (Priority: P2)

**Goal**: One click downloads the newest file from APKPure, checks its certificate against the trusted fingerprints from the gamepacks, and installs it. A missing or different fingerprint gives a danger warning with a manual override.

**Independent Test**: With a gamepack that has the correct fingerprint, the install ends in "installed" with no warning. With a changed fingerprint, the wizard shows the warning; **Cancel** deletes the file; **Install anyway** (after "I understand the risk") installs it, and the log shows the override.

### Tests for User Story 2

- [ ] T046 [P] [US2] Create the test helper `TestPackageBuilder` in tests/unit/Packages/TestPackageBuilder.cs: a binary `AndroidManifest.xml` (string pool UTF-8 or UTF-16, resource map, `manifest` and `uses-sdk` with `package`, `versionCode`, `versionCodeMajor`, `versionName`, `split`, `minSdkVersion`), optional `lib/<abi>/` entries, an APK Signing Block v2 or v3 with a self-signed certificate from `CertificateRequest`, an optional v1 `META-INF/CERT.RSA`, and `.apkm` and `.xapk` archives with `manifest.json` and expansion files
- [ ] T047 [P] [US2] Write unit tests for `BinaryXmlManifestReader` in tests/unit/Packages/BinaryXmlManifestReaderTests.cs: base file, split file, `versionCodeMajor`, no `uses-sdk`, UTF-8 and UTF-16 pools, a damaged chunk gives `invalid_package`
- [ ] T048 [P] [US2] Write unit tests for `ApkSigningBlockReader` in tests/unit/Packages/ApkSigningBlockReaderTests.cs: v3, v2, v1 fallback, no signature gives null, the SHA-256 format (32 uppercase pairs with `:`) and the SHA-1 format (20 pairs), a sparse file of 600 MB read in less than 1 s with less than 1 MB of reads
- [ ] T049 [P] [US2] Write unit tests for `ApkReader` in tests/unit/Packages/ApkReaderTests.cs: all fields of `PackageInfo`, `nativeAbis`, a file that is not a ZIP gives `invalid_package`
- [ ] T050 [P] [US2] Write unit tests for `PackageArchiveExtractor` in tests/unit/Packages/PackageArchiveExtractorTests.cs: `.apkm`, `.xapk` with expansions, an expansion path outside `Android/obb/<pkg>/`, zip slip entries (`..`, rooted path, drive letter), an encrypted `.apkm` (not a ZIP), no base file, more than 4 GB extracted: each refused case gives `archive_unreadable`
- [ ] T051 [P] [US2] Write unit tests for the gamepack member `games` in tests/unit/Gamepacks/GamepackGamesMemberTests.cs: a file with no member stays valid; a bad package name and a bad fingerprint give a validation problem; lowercase and no separators give the normal form; more than 10 fingerprints give a problem; the signed hash list covers the member
- [ ] T052 [P] [US2] Write unit tests for `FileTrustedGameCertificateStore` and the apply hook in tests/unit/Gamepacks/TrustedGameCertificateApplyTests.cs: an install writes the entries with the signature status and the origin (`catalog` for the catalog install and update, `file` for the others); a rollback keeps the origin of the restored version; an update replaces the entries of the same gamepack only; a rollback writes the entries of the restored version; a gamepack with no member removes its old entries; a damaged store file gives an empty list and a log warning
- [ ] T053 [P] [US2] Write unit tests for `CertificateTrustEvaluator` in tests/unit/GameInstall/CertificateTrustEvaluatorTests.cs: `agrees` with a `valid` gamepack, `agrees` with a `catalog` gamepack that is `not_checked`, `noTrustedFingerprint` with only a `file` gamepack that is `not_checked` (the entry goes to `ignored`), `differentFingerprint`, entries of other packages are ignored, the fingerprint of a saved source is trusted only for that source
- [ ] T054 [P] [US2] Write unit tests for `PackageVerifyAndInstall` in tests/unit/GameInstall/PackageVerifyAndInstallTests.cs with a fake shell: `package_mismatch`, `split_set_invalid`, `version_downgrade`, `android_too_old`, `cpu_not_supported`, `insufficient_storage` end the job with no override; `agrees` installs with no wait; `noTrustedFingerprint` and `differentFingerprint` wait in `awaitingRiskDecision`; accept continues and sets `riskAcceptance`; cancel deletes the files; 30 minutes give `cancelled` with `risk_decision_timed_out`; `installed_certificate_conflict` from Android ends the job; the installer `com.android.vending` is used when the Play Store exists; expansion files are pushed in `copyingExpansions`
- [ ] T055 [P] [US2] Write unit tests for `ApkPureAnswerParser` in tests/unit/ApkPure/ApkPureAnswerParserTests.cs with tests/TestAssets/apkpure/ztmslg-answer.bin (T005) and hand-made answers: the first `XAPKJ` or `APKJ` address, the kind, the version name, a host that is not in the list is refused, `http` is refused, no match gives null
- [ ] T056 [P] [US2] Write unit tests for `ApkPureInstaller` in tests/unit/GameInstall/ApkPureInstallerTests.cs with a fake `HttpMessageHandler`: the request URL and the four headers with the ABI list of the emulator; the download to `<data>\installs\tmp\<jobId>\` with the percent state text; an HTTP error, no match, or `text/html` give `download_service_unavailable` with the buttons **Try again** and **Install from Google Play**; a connection error during the download gives `download_failed`; more than 4 GB gives `download_too_large`; an `.xapk` goes through the extractor; then `PackageVerifyAndInstall` runs
- [ ] T057 [P] [US2] Write integration tests in tests/integration/GameInstall/ApkPureInstallIntegrationTests.cs with a fake shell and a fake handler: a gamepack with the correct fingerprint gives `installed` with no warning; a different fingerprint gives `awaitingRiskDecision`, then `POST /api/installs/{id}/accept-risk` gives `installed` with `riskAcceptance` and a log entry with the two fingerprints; `POST /api/installs/{id}/cancel` in the warning gives `cancelled` and no temporary files

### Implementation for User Story 2

- [ ] T058 [P] [US2] Create `PackageInfo` and `PackageFileSet` as in data-model.md in src/GameBot.Emulator/Packages/PackageInfo.cs
- [ ] T059 [US2] Implement `BinaryXmlManifestReader.Read(Stream)` (string pool, resource map, start elements; resource IDs `0x0101021b` versionCode, `0x0101021c` versionName, `0x0101020c` minSdkVersion, `0x01010572` versionCodeMajor) in src/GameBot.Emulator/Packages/BinaryXmlManifestReader.cs (depends on T058)
- [ ] T060 [US2] Implement `ApkSigningBlockReader` (end of central directory, `APK Sig Block 42`, v3 then v2, first certificate of the first signer, v1 fallback with `X509Certificate2Collection.Import`, SHA-256 and SHA-1 of the DER bytes) in src/GameBot.Emulator/Packages/ApkSigningBlockReader.cs (depends on T058)
- [ ] T061 [US2] Implement `ApkReader.Read(string path)` with `ZipArchive` in read mode in src/GameBot.Emulator/Packages/ApkReader.cs (depends on T059, T060)
- [ ] T062 [US2] Implement `PackageArchiveExtractor.ExtractAsync(archivePath, targetFolder, ct)` with the rules of research.md R-003 in src/GameBot.Emulator/Packages/PackageArchiveExtractor.cs (depends on T061)
- [ ] T063 [US2] Add `GamepackGameEntry` and the optional member `Games` to `GamepackFile`, and read and check it in src/GameBot.Domain/Gamepacks/GamepackFile.cs and src/GameBot.Domain/Gamepacks/GamepackFileSerializer.cs (and in the validation that gives `GamepackValidationResult`)
- [ ] T064 [US2] Create `TrustedGameCertificate`, `ITrustedGameCertificateStore`, and `FileTrustedGameCertificateStore` (`<data>\config\trusted-game-certificates.json`, `AtomicFileWriter`, `ReplaceForGamepack(name, version, status, origin, entries)`, `GetForPackage(pkg)`, and `IsTrusted(entry)` with the trust rule of data-model.md) in src/GameBot.Domain/Installs/TrustedGameCertificate.cs, src/GameBot.Domain/Installs/ITrustedGameCertificateStore.cs, and src/GameBot.Domain/Installs/FileTrustedGameCertificateStore.cs
- [ ] T065 [US2] Call `ReplaceForGamepack` after each successful gamepack apply (install, update, rollback, take-over, force, catalog install, catalog update), with the signature status of feature 146 and the origin (`catalog` from the catalog install and update paths of src/GameBot.Service/Endpoints/GamepackCatalogEndpoints.cs, `file` from the others, the restored origin for a rollback), in the class that finishes the apply (src/GameBot.Domain/Gamepacks/GamepackService.cs or src/GameBot.Domain/Gamepacks/GamepackApplier.cs), and register the store in src/GameBot.Service/GameBotServiceSetup.cs (depends on T063, T064)
- [ ] T066 [US2] Create `CertificateTrustEvaluator.Evaluate(packageName, fileSha256, fileSha1, sourceLabel, extraTrustedSha256)` with the results of research.md R-012 in src/GameBot.Domain/Installs/CertificateTrustEvaluator.cs (depends on T064)
- [ ] T067 [US2] Implement `PackageVerifyAndInstall` (read the file set, the checks of FR-042 to FR-044 and research.md R-002, the certificate check, the wait in `awaitingRiskDecision` with a 30-minute deadline, `InstallAsync` with the installer of research.md R-014, the output map, the expansion push, the installed version, and the user sentences "The file is the original game." and "Installed with your risk acceptance") in src/GameBot.Service/Services/GameInstall/PackageVerifyAndInstall.cs (depends on T017, T018, T062, T066)
- [ ] T068 [P] [US2] Create `ApkPureApi` (the constants of research.md R-011, after T005) and `ApkPureAnswerParser` in src/GameBot.Emulator/ApkPure/ApkPureApi.cs and src/GameBot.Emulator/ApkPure/ApkPureAnswerParser.cs
- [ ] T069 [P] [US2] Write unit tests in tests/unit/Gamepacks/GamepackCatalogGamePackagesTests.cs for the index member `gamePackages` (absent, valid, bad value ignored, more than 20 values), and in tests/unit/GameInstall/CatalogGamepackOfferTests.cs for the offer (no trusted entry and a catalog gamepack gives `awaitingGamepackDecision` with `offeredGamepack`; a trusted entry, no catalog, a catalog error, or no match give no offer; `getGamepack: true` installs with origin `catalog` and continues; `false` continues; a failed gamepack install gives `gamepack_install_failed`; 30 minutes give `cancelled` with `gamepack_decision_timed_out`)
- [ ] T070 [US2] Read the optional member `gamePackages` in src/GameBot.Domain/Gamepacks/Catalog/GamepackCatalogIndexParser.cs and show it in the catalog list model; implement `CatalogGamepackOffer.FindAsync(packageName, ct)` and `InstallAsync(name, ct)` with the existing `GamepackCatalogService` in src/GameBot.Service/Services/GameInstall/CatalogGamepackOffer.cs (depends on T065)
- [ ] T071 [P] [US2] Write unit tests for the shared file of a run in tests/unit/GameInstall/ApkPureRunSharingTests.cs: three jobs make one download; the gamepack offer and the risk warning show one time; a later job uses the recorded answer for the same `fileSha256` and gets its own `riskAcceptance` copy; the run deletes `<data>\installs\tmp\run-<runId>\` at its end, also after a cancel
- [ ] T072 [US2] Implement `ApkPureInstaller : IInstallSourceRunner` (the shared file and the shared decisions of the run, research.md R-008a; the catalog offer of T070 before the download, with the state `awaitingGamepackDecision` and the wait of `InstallJobContext`; ABI list from the shell, the request, the host check, the streamed download with the percent text, the extractor for `.xapk`, then `PackageVerifyAndInstall`) with a named `HttpClient` "apkpure" (no redirect to `http`) in src/GameBot.Service/Services/GameInstall/ApkPureInstaller.cs (depends on T067, T068, T070)
- [ ] T073 [US2] Register `ApkPureInstaller` for `apkPure` and the `HttpClient`; add `POST /api/installs/{id}/accept-risk` (400 `risk_acceptance_required`, 409 `install_not_awaiting_decision`), `POST /api/installs/{id}/gamepack-decision`, and `GET /api/installs/trusted-certificates` in src/GameBot.Service/Endpoints/GameInstallEndpoints.cs and src/GameBot.Service/GameBotServiceSetup.cs (depends on T072)
- [ ] T074 [P] [US2] Add the contract tests for `sourceType: apkPure`, `accept-risk`, and `trusted-certificates` in tests/contract/GameInstallContractTests.cs (depends on T073)
- [ ] T075 [US2] Create src/web-ui/src/components/gameInstall/RiskWarning.tsx (red block; the danger text of FR-033 for each cause; the fingerprint of the file and the trusted fingerprints in Details; the check box "I understand the risk"; **Install anyway** only after the check; **Cancel**; the remaining time) and src/web-ui/src/components/gameInstall/GamepackOffer.tsx (the text "GameBot can check the game file with the game data from the catalog.", **Get the gamepack first** as the main button, **Continue without it**), and connect them, the button **Install without Google** (with the text "The game then does not update itself from Google Play."), the gamepack name in the result "The file is the original game.", the warning text for ignored gamepacks (not from the catalog and no valid signature), the result "Installed with your risk acceptance", and the **Update** action when `GET /api/installs/status` gives `installed: true` and an `installSource` that is not `googlePlay` or `unknown`, with the text "This game does not update itself. Click Update when the game asks for a new version." (no background version check, FR-023), in src/web-ui/src/pages/GameInstallPage.tsx; add `acceptInstallRisk`, `answerGamepackOffer`, and `listTrustedCertificates` to src/web-ui/src/services/gameInstallApi.ts (depends on T043, T073)
- [ ] T076 [P] [US2] Write Vitest tests in src/web-ui/src/pages/__tests__/GameInstallPage.test.tsx: the update warning, the gamepack offer with its two buttons, the risk warning for both causes, **Install anyway** disabled before the check box, accept, cancel, the override result, the **Update** action with its text (depends on T075)

**Checkpoint**: User Stories 1 and 2 work alone.

---

## Phase 5: User Story 3 - Advanced: package folder and saved sources (Priority: P3)

**Goal**: A closed "Advanced" part installs from the package folder (`.apk`, split set, `.apkm`, `.xapk`) or from a saved source, with the same checks and the same warning.

**Independent Test**: Put a valid `.apkm` file in the package folder and install it from Advanced. A package of a different app gives a clear error with no override. A file with an unknown certificate gives the danger warning.

### Tests for User Story 3

- [ ] T077 [P] [US3] Write unit tests for `PackageFolderService` in tests/unit/GameInstall/PackageFolderServiceTests.cs: only `.apk`, `.apkm`, `.xapk` in the top level, newest first, `readError` for a damaged file, the cache, a name with a folder part or `..` gives `file_outside_folder`, a missing file gives `file_not_found`, a folder that is missing and cannot be created gives `packages_folder_missing`
- [ ] T078 [P] [US3] Write unit tests for `LocalPackageInstaller` in tests/unit/GameInstall/LocalPackageInstallerTests.cs: one file, a split set, an `.apkm`, and an `.xapk` reach `PackageVerifyAndInstall` with the correct file set and the source label "Package folder: <name>"
- [ ] T079 [P] [US3] Write unit tests for `InstallSource` and `FileInstallSourceRepository` in tests/unit/GameInstall/InstallSourceRepositoryTests.cs: `https` only, max 2,048 characters, unique name (case is ignored), safe package name, optional fingerprint in the normal form, add, change, delete, a damaged file gives an empty list and a log warning
- [ ] T080 [P] [US3] Write unit tests for `SavedSourceInstaller` in tests/unit/GameInstall/SavedSourceInstallerTests.cs with a fake handler: only the saved address; 403 and 503 give `download_refused` with the HTTP code in Details; `text/html` gives `download_refused`; a redirect to `http` is refused; the fingerprint of the source is passed as extra trusted value
- [ ] T081 [P] [US3] Write integration tests in tests/integration/GameInstall/AdvancedInstallIntegrationTests.cs: `GET /api/installs/package-files`, then `POST /api/installs` with `sourceType: local` until `installed`; `file_outside_folder` (400); a saved source from creation to `installed`
- [ ] T082 [P] [US3] Write contract tests for `GET /api/installs/package-files` and for `GET`, `POST`, `PUT`, `DELETE /api/installs/sources`, and for `POST /api/installs` with `sourceType: savedSource` (404 `saved_source_missing`), in tests/contract/GameInstallSourcesContractTests.cs

### Implementation for User Story 3

- [ ] T083 [US3] Implement `PackageFolderService` (folder from `GAMEBOT_PACKAGES_DIR` or `<data>\packages`, create the default folder, list with cache, `ResolveFile(name)` with the path check of research.md R-006) in src/GameBot.Service/Services/GameInstall/PackageFolderService.cs (depends on T061)
- [ ] T084 [US3] Implement `LocalPackageInstaller : IInstallSourceRunner` (resolve the files, extract archives, then `PackageVerifyAndInstall`) in src/GameBot.Service/Services/GameInstall/LocalPackageInstaller.cs (depends on T067, T083)
- [ ] T085 [P] [US3] Create `InstallSource` with the validation of data-model.md, and `IInstallSourceRepository` and `FileInstallSourceRepository` (`<data>\config\install-sources.json`, `AtomicFileWriter`, a lock for writes) in src/GameBot.Domain/Installs/InstallSource.cs, src/GameBot.Domain/Installs/IInstallSourceRepository.cs, and src/GameBot.Domain/Installs/FileInstallSourceRepository.cs
- [ ] T086 [US3] Implement `SavedSourceInstaller : IInstallSourceRunner` (read the source at start, the streamed download with the download rules of research.md R-011 (max 4 GB, no `text/html`, no redirect to `http`) but with the saved address in place of the host list, then `PackageVerifyAndInstall` with the fingerprint of the source as extra trusted value) with a named `HttpClient` "saved-source" in src/GameBot.Service/Services/GameInstall/SavedSourceInstaller.cs (depends on T067, T085)
- [ ] T087 [US3] Register the folder service, the two runners for `local` and `savedSource`, and the repository; add `GET /api/installs/package-files` and the source endpoints in src/GameBot.Service/Endpoints/GameInstallEndpoints.cs and src/GameBot.Service/GameBotServiceSetup.cs (depends on T084, T086)
- [ ] T088 [US3] Create src/web-ui/src/components/gameInstall/AdvancedPanel.tsx (closed by default; the package folder list with check boxes and **Start install**; the folder message of FR-046; the saved source select; the saved source list with add, change, and delete with a confirm dialog) and connect it in src/web-ui/src/pages/GameInstallPage.tsx; add `listPackageFiles`, `listInstallSources`, `createInstallSource`, `updateInstallSource`, `deleteInstallSource` to src/web-ui/src/services/gameInstallApi.ts (depends on T075, T087)
- [ ] T089 [P] [US3] Write Vitest tests for Advanced (closed by default, file list, start, folder message, source form and delete confirm) in src/web-ui/src/pages/__tests__/GameInstallPage.test.tsx (depends on T088)

**Checkpoint**: All three user stories work alone.

---

## Phase 6: Polish & Cross-Cutting Concerns

**Purpose**: The log view, the phone checks, the documents, the shards, and the release steps.

- [ ] T090 [P] Make sure that the execution log page shows the kind `install` in the standard log (filter and label "Install"), with the risk acceptance text, in src/web-ui/src/pages/StandardLogView.tsx and src/web-ui/src/pages/standardLogGroups.ts, and that `GET /api/execution-logs` accepts `kind=install`; add a test for each change
- [ ] T091 [P] Write the Playwright test for the wizard on the desktop and at 375 px (no horizontal scroll, controls of at least 44 px, the sign-in step, the risk warning, Advanced, the More row with a back arrow) with mocked API answers in src/web-ui/tests/e2e/game-install.spec.ts
- [ ] T092 [P] Add the Swagger examples for the new endpoints and the gamepack member `games` in src/GameBot.Service/Swagger/SwaggerConfig.cs
- [ ] T093 [P] Update docs/architecture.md (capability "Game install", the API, the persistence `installs\jobs`, `installs\runs`, `installs\installed-games.json`, `installs\tmp`, `config\trusted-game-certificates.json`, `config\install-sources.json`, the setting `GAMEBOT_PACKAGES_DIR`, the device claim by an install, the APKPure fallback) and refresh its "Last reviewed" date
- [ ] T094 [P] Add the gamepack member `games`, the catalog index member `gamePackages`, the trust rule (valid signature or catalog origin), and the steps of quickstart.md section 0 (how the maintainer gets and checks the fingerprint) to docs/gamepacks.md
- [ ] T095 [P] Add the area "Game install" with the level `full` to docs/mobile-ui-principles.md and refresh its "Last reviewed" date
- [ ] T096 [P] Set the `**Status**:` line of specs/143-gamepack-install/spec.md (new gamepack member `games`) and specs/147-gamepack-remote-catalog/spec.md (new index member `gamePackages`) to `Implemented (iterated by 230)`, and make the lines of features 143 and 147 in specs/STATUS.md agree (Constitution Principle V)
- [ ] T097 [P] Add the feature 230 line to specs/STATUS.md, and set the `**Status**:` line of specs/230-emulator-game-install/spec.md to `Implemented` when the feature is complete
- [ ] T098 Add a CHANGELOG entry in STE (the wizard, Google Play with the sign-in wait, Install without Google with the certificate check and the override, Advanced, the gamepack member, the new setting, the version bump) in CHANGELOG.md
- [ ] T099 Measure the shards: run `& "C:\src\GameBot\scripts\ci\measure-shards.ps1" -Project unit`, then `-Project integration`, then `-Project contract`; change scripts/ci/test-shards.json when a shard is more than 20% above the average; make sure that tests/unit/Ci/TestShardTests.cs passes
- [ ] T100 Run the full build and all tests (`dotnet build`, `dotnet test` for unit, integration, and contract; `npm run lint`, `npm test`, and the Playwright tests in src/web-ui); fix each failure, also in old code
- [ ] T101 Do the manual checks of specs/230-emulator-game-install/quickstart.md on a real emulator when one is available, and write the result in the PR description
- [ ] T102 Before the push for the PR, raise the version in installer/versioning/version.override.json: run `git fetch origin master`, compare with `origin/master`, set `patch` to the `patch` on `origin/master` plus 1 (or 0 when `minor` or `major` changed), and set `updatedBy` and `updatedAtUtc`

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: no dependencies. T005 must be complete before T068. T006 can stay "not checked".
- **Foundational (Phase 2)**: depends on Phase 1. It blocks all user stories.
- **US1 (Phase 3)**: depends on Phase 2.
- **US2 (Phase 4)**: depends on Phase 2. The UI task T075 extends the page of US1 (T043).
- **US3 (Phase 5)**: depends on Phase 2 and on the package readers and `PackageVerifyAndInstall` of US2 (T061, T067). The UI task T088 extends the page of US2 (T075).
- **Polish (Phase 6)**: depends on all stories.

### User Story Dependencies

- **US1 (P1)**: no dependency on other stories.
- **US2 (P2)**: the back end does not depend on US1. Only the UI task T075 needs the page of US1.
- **US3 (P3)**: uses the readers and the shared install of US2.

### Within Each User Story

- Write the tests first, and make sure that they fail.
- Models and parsers before runners, runners before endpoints, endpoints before the UI.

### Parallel Opportunities

- Phase 1: T002, T003, T004.
- Phase 2: T007–T010 (tests), T019, T022, T024 (tests), T011, T012, T014, T016, T030.
- US1: T033–T037 (tests), T038, T039.
- US2: T046–T057 (tests), T058, T068. The US2 back end (T058–T074) can run in parallel with the US1 UI (T043–T045).
- US3: T077–T082 (tests), T085.
- Phase 6: T090–T097.

---

## Parallel Example: User Story 1

```text
Task: "Play Store dumps in tests/TestAssets/playstore/"
Task: "PlayStoreScreenParser tests in tests/unit/PlayStore/PlayStoreScreenParserTests.cs"
Task: "AccountListParser in src/GameBot.Emulator/PlayStore/AccountListParser.cs"
```

## Parallel Example: User Story 2

```text
Task: "TestPackageBuilder in tests/unit/Packages/TestPackageBuilder.cs"
Task: "CertificateTrustEvaluator tests in tests/unit/GameInstall/CertificateTrustEvaluatorTests.cs"
Task: "ApkPureApi and ApkPureAnswerParser in src/GameBot.Emulator/ApkPure/"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Complete Phase 1 and Phase 2.
2. Complete Phase 3 (US1): the Google Play wizard with the sign-in wait.
3. Stop and check: quickstart section 1 on an emulator with no Google account.

### Incremental Delivery

1. Setup + Foundational: the job API and the page shell work with a fake runner.
2. US1: Google Play wizard (MVP).
3. US2: Install without Google, with the certificate check and the override.
4. US3: Advanced.
5. Polish: documents, phone checks, shards, version.

---

## Notes

- [P] tasks change different files and have no dependency on an open task.
- The feature has no function that removes a game (FR-007).
- Do not use unofficial Play clients, token dispensers, or Google credentials (FR-010).
- Do not get past bot protection of any site. APKMirror is only for a manual download in Advanced.
- A red build or a red test stops the work until it is fixed (constitution, "Release blocker").
