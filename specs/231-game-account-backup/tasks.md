---

description: "Task list for feature 231: back up and restore game accounts"
---

# Tasks: Back Up and Restore Game Accounts

**Input**: Design documents from `specs/231-game-account-backup/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/account-backups-api.md, quickstart.md

**Tests**: The constitution (Principle II) needs tests for all executable logic. Each phase has test tasks. Write the tests first, and make sure that they fail before the implementation.

**Organization**: The tasks are in groups for each user story. Each story is an increment that you can test alone.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: The task can run in parallel (different files, no dependency on an open task).
- **[Story]**: The user story of the task (US1, US2, US3).
- All paths are from the repository root.

## Rules for all tasks

- Write all comments, log messages, error messages, and UI texts in STE (Constitution Principle VI). The main UI text uses no technical words (FR-063). Technical words go only to "Details".
- Use CamelCase method names. Do not use underscores in method names.
- Each public type and method has XML comments with the inputs, the outputs, and the errors.
- Use `ProcessStartInfo.ArgumentList` for each ADB and `ldconsole` call. Put a device path into a `su -c` command only after `AccountDataPathRules` accepted it, and quote it with single quotes.
- Never write the contents of an account file or a SHA-256 value to a log (FR-008).
- Never change root access or restart an instance without the confirmation `rootRestart` (FR-012).
- Use absolute paths in PowerShell commands (see `CLAUDE.md`).

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Constants, folders, and the log kind.

- [ ] T001 Add the route constants `AccountBackups`, `AccountBackupJobs`, `AccountBackupRestores`, and `AccountDataDeclarations` of contracts/account-backups-api.md in src/GameBot.Service/ApiRoutes.cs
- [ ] T002 [P] Add `StandardLogKinds.AccountBackup = "account-backup"` with an XML comment (feature 231) in src/GameBot.Domain/Logging/StandardLogModels.cs
- [ ] T003 [P] Create the folders with a `.gitkeep` file (remove it when the folder gets its first file): src/GameBot.Domain/AccountBackups/, src/GameBot.Service/Services/AccountBackups/, src/web-ui/src/components/accountBackups/, tests/unit/AccountBackups/, tests/integration/AccountBackups/

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Declarations and path rules, the job model and store, the error codes, the device shell, the root control, the job service frame, the root recovery, the base API, and the shell of the page. All stories use them.

**⚠️ CRITICAL**: No user story can start before this phase is complete.

### Tests for Phase 2

- [ ] T004 [P] Write unit tests for `AccountDataPathRules` in tests/unit/AccountBackups/AccountDataPathRulesTests.cs: accept `shared_prefs/RIVERSDK_LOGIN_SP_STORAGE.xml`, `files/river_sdk/river_login_cache_*`, and a folder path that ends with `/`; refuse an absolute path, `..`, `\`, an empty part, `*` in a folder part, a character outside `A-Z a-z 0-9 . _ - / *`, a path over 200 characters, and an empty text; pattern match of `river_login_cache_*` against `river_login_cache_GOOGLE_TYPE` (match) and `river_logs` (no match)
- [ ] T005 [P] Write unit tests for `FileAccountDataDeclarationStore` and `BuiltInAccountDataDeclarations` in tests/unit/AccountBackups/AccountDataDeclarationStoreTests.cs: the built-in PNS declaration has the two paths of FR-020 with the correct `location` and `optional` values; `GetEffective("com.global.ztmslg")` gives the built-in declaration when no gamepack gives one; a gamepack declaration replaces the built-in one; `ReplaceForGamepack` with an empty list removes the entries; `RestoreVersion` gives back the entries of the previous version; an unknown package gives null; a damaged JSON file gives an empty store and no exception
- [ ] T006 [P] Write unit tests for the gamepack member `accountData` in tests/unit/Gamepacks/GamepackAccountDataMemberTests.cs: the serializer reads and writes the member; a gamepack with no member stays valid; the validator refuses a path that breaks the path rules, more than 20 paths, and an unknown `location`; an apply writes the declarations, a remove deletes them, and a rollback restores the declarations of the old version (pattern of tests/unit/Gamepacks/TrustedGameCertificateApplyTests.cs)
- [ ] T007 [P] Write unit tests for `FileAccountJobStore` in tests/unit/AccountBackups/FileAccountJobStoreTests.cs: save and read, keep the 100 newest jobs, `ListActive`, find the jobs in the states `writing`, `verifying`, and `undoing` for the recovery, change other active jobs to `interrupted` at the start, ignore a damaged JSON file
- [ ] T008 [P] Write unit tests for `AccountErrorCodes` in tests/unit/AccountBackups/AccountErrorCodesTests.cs: each code of contracts/account-backups-api.md exists, each code has a user sentence with no technical word from a forbidden list (`adb`, `su -c`, `sha256`, `package`, `shared_prefs`), each code has its fix steps and actions (`game_not_installed` has `openInstallWizard`)
- [ ] T009 [P] Write unit tests for `LdInstanceConfigReader` in tests/unit/AccountBackups/LdInstanceConfigReaderTests.cs: read `"basicSettings.rootMode": false` and `true` from a sample `leidian3.config`; a missing file, a missing key, and damaged JSON give null
- [ ] T010 [P] Write unit tests for `LdPlayerRootControl` in tests/unit/AccountBackups/LdPlayerRootControlTests.cs with a fake console and a fake shell: `GetStateAsync` gives "available" when `which su` finds `su`; when the configuration file is not readable and `su` is not found, it gives "not available, no change possible" (research R-003); `EnableAsync` writes the `RootChangeRecord` before the `modify --root 1` call, then calls `quit`, waits for the stopped state, calls `modify`, `launch`, and waits for the device; `RestoreAsync` calls `quit`, `modify --root 0`, `launch`, and removes the record only after the device is ready; a failed `modify` gives `root_change_failed`; a failed reset keeps the record and gives `root_reset_failed`; `RecoverAsync` sets back each record that stays
- [ ] T011 [P] Write unit tests for the command builder of `AdbAccountDeviceShell` in tests/unit/AccountBackups/AdbAccountDeviceShellCommandTests.cs: the `su -c` text of a staging copy, of `chown <uid>:<uid>`, `chmod 660`, `restorecon`, and of `mkdir -p` with `chmod 771`; the private base path `/data/data/<package>/` and the shared base path `/sdcard/Android/data/<package>/`; the staging folder `/data/local/tmp/gamebot-account/<jobId>/`; a path with a single quote is refused before a command is built; the parser of `stat -c %u`, of `pidof`, and of a `find -type f` list
- [ ] T012 [P] Write unit tests for `AccountFileCollector` in tests/unit/AccountBackups/AccountFileCollectorTests.cs with a fake shell: expand a fixed path, a `*` pattern, and a folder path to real files; a missing required path gives `account_data_missing` with the missing paths in the details; a missing optional path gives no error; the result has not more than 200 files
- [ ] T013 [P] Write unit tests for the frame of `AccountBackupService` in tests/unit/AccountBackups/AccountBackupServiceFrameTests.cs with fakes: a second job on an instance with an active account job gives `account_job_in_progress` with the `jobId`; a device that a queue holds gives `emulator_busy` with the queue name (FR-004); a device with an activity lease gives `emulator_busy` with "A sequence run or a step-through"; a game with no package name gives `game_package_missing`; a package with no declaration gives `game_not_supported`; a stopped instance is started (state `startingEmulator`); a missing confirmation that the job needs gives `confirmation_required` with no change on the device; a request with only `deviceSerial` and no `su` gives `root_not_available` and no root change (U2); the precheck of a stopped instance gives all possible confirmations, and the job uses only the confirmations that it needs (U1); the claim is released and one standard log entry of the kind `account-backup` is written at each end state; when `rootChanged` is true, the root reset runs also after a failure and a cancel

### Implementation for Phase 2

- [ ] T014 [P] Create `AccountDataDeclaration`, `AccountDataPath`, and `AccountDataLocations` of data-model.md in src/GameBot.Domain/AccountBackups/AccountDataDeclaration.cs
- [ ] T015 [P] Create `AccountDataPathRules` (validation and pattern match of research R-004) in src/GameBot.Domain/AccountBackups/AccountDataPathRules.cs
- [ ] T016 Create `BuiltInAccountDataDeclarations` with the PNS declaration of FR-020 in src/GameBot.Domain/AccountBackups/BuiltInAccountDataDeclarations.cs
- [ ] T017 Create `IAccountDataDeclarationStore` and `FileAccountDataDeclarationStore` (`config\account-data-declarations.json`, `ReplaceForGamepack`, `RestoreVersion`, `GetEffective`, `ListEffective`; same pattern as src/GameBot.Domain/Installs/FileTrustedGameCertificateStore.cs) in src/GameBot.Domain/AccountBackups/IAccountDataDeclarationStore.cs and src/GameBot.Domain/AccountBackups/FileAccountDataDeclarationStore.cs
- [ ] T018 Add the optional member `AccountData` to `GamepackGameEntry` in src/GameBot.Domain/Gamepacks/GamepackFile.cs, read and write it in src/GameBot.Domain/Gamepacks/GamepackFileSerializer.cs, and check it with `AccountDataPathRules` in src/GameBot.Domain/Gamepacks/GamepackValidator.cs
- [ ] T019 Write the declarations on apply, remove, and rollback in src/GameBot.Domain/Gamepacks/GamepackService.cs (next to the trusted certificate calls), with an optional `IAccountDataDeclarationStore` parameter
- [ ] T020 [P] Create `AccountJob`, `AccountJobKinds`, `AccountJobStates` (active and end states of data-model.md), and `AccountConfirmations` in src/GameBot.Domain/AccountBackups/AccountJob.cs
- [ ] T021 Create `IAccountJobStore` and `FileAccountJobStore` (`account-backups\jobs\<id>.json`, keep 100) in src/GameBot.Domain/AccountBackups/IAccountJobStore.cs and src/GameBot.Domain/AccountBackups/FileAccountJobStore.cs
- [ ] T022 [P] Create `AccountErrorCodes` with the codes, user sentences, fix steps, and actions of contracts/account-backups-api.md in src/GameBot.Domain/AccountBackups/AccountErrorCodes.cs
- [ ] T023 [P] Create `RootChangeRecord` and `FileRootChangeStore` (`account-backups\root-changes.json`) in src/GameBot.Domain/AccountBackups/RootChangeRecord.cs and src/GameBot.Domain/AccountBackups/FileRootChangeStore.cs
- [ ] T024 [P] Create `LdInstanceConfigReader` (reads `<LDPlayer folder>\vms\config\leidian<index>.config`, the folder from `LdConsoleResolver`) in src/GameBot.Emulator/Adb/LdInstanceConfigReader.cs
- [ ] T025 Add `QuitAsync(int index)` (`quit --index N`) and `ModifyRootAsync(int index, bool on)` (`modify --index N --root 1|0`) in src/GameBot.Emulator/Adb/LdConsoleClient.cs
- [ ] T026 Create `IAccountDeviceShell` and `AdbAccountDeviceShell` (research R-001, R-002, R-007, R-010: device state, package info, uid, `which su`, `pidof`, `am force-stop`, launch, list files, staging copy with `su`, `adb pull`, `adb push`, write with owner, rights and label, delete, clean the staging folder) and `IAccountDeviceShellFactory` in src/GameBot.Service/Services/AccountBackups/IAccountDeviceShell.cs and src/GameBot.Service/Services/AccountBackups/AdbAccountDeviceShell.cs
- [ ] T027 Create `AccountFileCollector` in src/GameBot.Service/Services/AccountBackups/AccountFileCollector.cs
- [ ] T028 Create `IRootControl` and `LdPlayerRootControl` (research R-003, with `FileRootChangeStore` and the existing boot wait of `IInstallEmulatorLocator.EnsureStartedAsync`) in src/GameBot.Service/Services/AccountBackups/IRootControl.cs and src/GameBot.Service/Services/AccountBackups/LdPlayerRootControl.cs
- [ ] T029 Create `IAccountBackupService` and the frame of `AccountBackupService` (precheck of research R-012, start, the busy checks and the claim with the prefix `account-backup:` and the name "Account backup" of research R-008, instance start, root enable and reset around the runner, cancel, get, list, log entry of research R-013) in src/GameBot.Service/Services/AccountBackups/IAccountBackupService.cs and src/GameBot.Service/Services/AccountBackups/AccountBackupService.cs
- [ ] T030 Show the name "Account backup" for a claim with the prefix `account-backup:` in `BusyName` of src/GameBot.Service/Services/GameInstall/GameInstallService.cs
- [ ] T031 Create `AccountRecoveryHostedService` with the root reset from the root change records and the removal of `account-backups\tmp\` folders of ended jobs (the restore undo comes in T055) in src/GameBot.Service/Services/AccountBackups/AccountRecoveryHostedService.cs
- [ ] T032 Create the endpoints `GET /api/account-backups/declarations`, `GET /api/account-backups/emulators` (with `rootMode`), `POST /api/account-backups/precheck`, `GET /api/account-backups/jobs`, `GET /api/account-backups/jobs/{jobId}`, and `POST /api/account-backups/jobs/{jobId}/cancel` in src/GameBot.Service/Endpoints/AccountBackupEndpoints.cs
- [ ] T033 Register the stores, the shell factory, the root control, the service, the hosted service, and the endpoints in src/GameBot.Service/GameBotServiceSetup.cs, pass `IAccountDataDeclarationStore` to `GamepackService`, and add the Swagger tag `Account backups` in src/GameBot.Service/Swagger/SwaggerConfig.cs
- [ ] T034 [P] Create the API client `accountBackupsApi.ts` (types of data-model.md, all endpoints of the contract) in src/web-ui/src/services/accountBackupsApi.ts
- [ ] T035 Create the page shell `AccountBackupsPage.tsx` and `AccountBackupsPage.css` (game and instance selection, job progress with `usePolling`, result with a closed "Details" part), add the area `account-backups` with the phone level `full` in src/web-ui/src/types/navigation.ts, add the route in src/web-ui/src/routes/index.tsx, and add the entry "Account backups" in Settings and in the More menu on a phone (spec User Story 1)
- [ ] T036 Run `dotnet build` and the tests of T004 to T013; fix all failures before Phase 3

**Checkpoint**: The declarations, the root control, the device shell, and the job frame work with fakes. The user stories can start.

---

## Phase 3: User Story 1 - Back up the game account of one emulator (Priority: P1) 🎯 MVP

**Goal**: The user makes a backup of the account files of one game on one instance.

**Independent Test**: Log in to PNS on an instance. Make a backup. The list shows the backup with the correct game, instance, date, and version, and the files are in `<data>\account-backups\<id>\files\`.

### Tests for User Story 1

- [ ] T037 [P] [US1] Write unit tests for `FileAccountBackupStore` (create from a folder, read, list newest first, filter by game, package, and instance; a new store instance reads the backups of an earlier instance, and no call deletes a backup automatically, FR-032 and FR-033) in tests/unit/AccountBackups/FileAccountBackupStoreTests.cs
- [ ] T038 [P] [US1] Write unit tests for `AccountBackupJobRunner` in tests/unit/AccountBackups/AccountBackupJobRunnerTests.cs with a fake shell: the states in order of data-model.md; the game stops before the copy and starts again only when it ran before (FR-005); private files go through the staging folder, and shared files use `adb pull`; the staging folder is removed at the end, also after a failure; each file gets its SHA-256 and size; the backup records the version name and code, the instance name, the index, and the serial; the default name is `<game name> <yyyy-MM-dd HH:mm>`; `game_not_installed`, `account_data_missing` (no backup is made), `storage_full`, `game_stop_failed`, and `copy_failed`
- [ ] T039 [P] [US1] Write integration tests in tests/integration/AccountBackups/BackupIntegrationTests.cs with the fake shell and the fake root control: a backup on an instance with root available needs no confirmation; a backup on an instance with root off and with `rootRestart` turns root on and sets it back to off; a backup with root off and no confirmation gives `confirmation_required` and no restart; a service restart after `EnableAsync` sets root back at the next start (FR-012, Edge Cases)
- [ ] T040 [P] [US1] Write contract tests for `POST /api/account-backups`, `GET /api/account-backups`, `GET /api/account-backups/{id}`, and the precheck of a backup in tests/contract/AccountBackupsContractTests.cs

### Implementation for User Story 1

- [ ] T041 [P] [US1] Create `AccountBackup` and `AccountBackupFile` of data-model.md in src/GameBot.Domain/AccountBackups/AccountBackup.cs
- [ ] T042 [US1] Create `IAccountBackupStore` and `FileAccountBackupStore` (create, get, list with filters; rename, note, and delete come in US3) in src/GameBot.Domain/AccountBackups/IAccountBackupStore.cs and src/GameBot.Domain/AccountBackups/FileAccountBackupStore.cs
- [ ] T043 [US1] Create `AccountBackupJobRunner` (research R-001, R-002, R-007) in src/GameBot.Service/Services/AccountBackups/AccountBackupJobRunner.cs, and connect it to `AccountBackupService` for the kind `backup`
- [ ] T044 [US1] Add the endpoints `POST /api/account-backups`, `GET /api/account-backups`, and `GET /api/account-backups/{id}` in src/GameBot.Service/Endpoints/AccountBackupEndpoints.cs
- [ ] T045 [P] [US1] Create `BackupForm.tsx` (game, instance, optional name, **Back up**) and `ConfirmRootRestart.tsx` (the text of FR-012 with the instance name, **Continue** and **Cancel**) in src/web-ui/src/components/accountBackups/
- [ ] T046 [P] [US1] Create `BackupList.tsx` (name, game, source instance, date, version, reason, note; cards on a phone) in src/web-ui/src/components/accountBackups/BackupList.tsx
- [ ] T047 [US1] Connect the backup flow in src/web-ui/src/pages/AccountBackupsPage.tsx: precheck, the root confirmation when the precheck gives `rootRestart` (for a stopped instance, ask all confirmations of the precheck before the start), start, progress, and the result "Backup made: <name> (<game>, <instance>)"
- [ ] T048 [US1] Add the "Backups" action to each game in src/web-ui/src/pages/GamesPage.tsx: it opens the area with the game selected; it is not available with the reason "Set the package name of the game first." or "GameBot does not know how to back up this game." (FR-013, FR-061)
- [ ] T049 [P] [US1] Write web UI tests for the backup flow, the root confirmation, and the Games page action in src/web-ui/src/pages/__tests__/AccountBackupsPage.test.tsx and src/web-ui/src/pages/__tests__/GamesPageBackupsAction.test.tsx (new file)

**Checkpoint**: User Story 1 works alone: a backup with and without a root change.

---

## Phase 4: User Story 2 - Restore a backup to the same or to a different emulator (Priority: P1)

**Goal**: The user restores a backup to an instance with the same game. A failed or interrupted restore puts the old account back.

**Independent Test**: Make a backup of account A on instance 1. On instance 2, log in to account B. Restore the backup of A to instance 2. The game on instance 2 shows account A. The list has no new backup of B.

### Tests for User Story 2

- [ ] T050 [P] [US2] Write unit tests for `AccountRestoreJobRunner` in tests/unit/AccountBackups/AccountRestoreJobRunnerTests.cs with a fake shell: the states in order of data-model.md; the old files go to `tmp\<jobId>\old\` with `old.json` before the first write (FR-040); the declared files on the target that are not in the backup are removed (FR-042); private files get the uid of the package on the target, `chmod 660`, and `restorecon` (FR-043); a SHA-256 check failure and a write failure give `restore_failed_undone` and the old files on the target (FR-044); a failed undo gives `restore_undo_failed` and keeps the temporary folder; the temporary folder is removed after success; the game starts at the end (FR-005); `package_mismatch`; `game_not_installed` with the action `openInstallWizard` (FR-045); `replaceAccount` is necessary only when the target has account files; `newerVersion` is necessary only when the version code of the backup is higher (FR-046); no warning for the same account on two instances (FR-047); a successful restore writes a `RestoreRecord`; no new backup is made
- [ ] T051 [P] [US2] Write integration tests in tests/integration/AccountBackups/RestoreIntegrationTests.cs: a restore from instance 1 to instance 2 with the fake shell gives the backup files on instance 2; a service restart in the state `writing` gives the old files on the target, the state `interrupted`, and no temporary folder at the next start; a restart when the device is offline gives `interruptedNeedsAttention` and keeps the temporary folder (FR-048); a restore with a root change sets root back after a failure
- [ ] T052 [P] [US2] Write contract tests for `POST /api/account-backups/restores` and the precheck of a restore in tests/contract/AccountBackupsRestoreContractTests.cs

### Implementation for User Story 2

- [ ] T053 [P] [US2] Create `RestoreRecord` and `FileRestoreRecordStore` (`account-backups\restore-records.json`, one item for each instance and package) in src/GameBot.Domain/AccountBackups/RestoreRecord.cs and src/GameBot.Domain/AccountBackups/FileRestoreRecordStore.cs
- [ ] T054 [US2] Create `AccountRestoreJobRunner` (research R-009, R-010, R-011) in src/GameBot.Service/Services/AccountBackups/AccountRestoreJobRunner.cs, connect it to `AccountBackupService` for the kind `restore`, and let the cancel wait until the files are complete in `writing`, `verifying`, and `undoing`
- [ ] T055 [US2] Add the undo of interrupted restores (before the root reset) to src/GameBot.Service/Services/AccountBackups/AccountRecoveryHostedService.cs
- [ ] T056 [US2] Add the endpoint `POST /api/account-backups/restores` and the `lastRestores` member of `GET /api/account-backups` in src/GameBot.Service/Endpoints/AccountBackupEndpoints.cs
- [ ] T057 [US2] Create `RestoreDialog.tsx` in src/web-ui/src/components/accountBackups/RestoreDialog.tsx: target selection; the warning "The account on the target emulator will be replaced. GameBot does not keep a copy of it. Make a backup first if you need it." with **Back up first** and **Restore** (FR-040a); the version warning (FR-046); the root confirmation; for a stopped target, all confirmations of the precheck before the start (U1); the link to the game install wizard on `game_not_installed`
- [ ] T058 [US2] Connect the restore flow in src/web-ui/src/pages/AccountBackupsPage.tsx: **Back up first** makes a backup of the target and then continues the restore; the result "Restored. The game on <instance> now uses the account <name>."; the last restored backup for each instance (FR-053)
- [ ] T059 [P] [US2] Write web UI tests for the restore dialog, **Back up first**, and the warnings in src/web-ui/src/pages/__tests__/AccountBackupsRestore.test.tsx

**Checkpoint**: User Stories 1 and 2 work: backup and restore across instances, with undo.

---

## Phase 5: User Story 3 - Manage backups (Priority: P2)

**Goal**: The user filters, renames, adds notes, deletes, downloads, and imports backups.

**Independent Test**: Make three backups. Rename one, delete one, download one, import the downloaded file. The list shows the correct backups.

### Tests for User Story 3

- [ ] T060 [P] [US3] Write unit tests for `AccountBackupArchive` in tests/unit/AccountBackups/AccountBackupArchiveTests.cs: export and import give the same metadata and files; the import gives a new id and the reason `import`; refuse a file that is not a zip, a zip with no `backup.json`, an unknown `formatVersion`, more than 200 files, more than 50 MB, a path that breaks the path rules, a zip slip entry, a wrong SHA-256 value, and a package with no declaration; a successful import and a refused import each write one standard log entry of the kind `account-backup` (FR-008)
- [ ] T061 [P] [US3] Write unit tests for rename, note change, and delete of `FileAccountBackupStore` in tests/unit/AccountBackups/FileAccountBackupStoreEditTests.cs: name rules of data-model.md, a `null` note removes the note, delete removes the folder, delete of a backup that an active restore uses gives `account_backup_in_use`, the `RestoreRecord` stays after a delete, each change writes one log entry
- [ ] T062 [P] [US3] Write contract tests for `PATCH`, `DELETE` (with and with no `confirm=true`), `GET …/download`, and `POST /api/account-backups/import` in tests/contract/AccountBackupsManageContractTests.cs

### Implementation for User Story 3

- [ ] T063 [US3] Add rename, note change, and delete to src/GameBot.Domain/AccountBackups/FileAccountBackupStore.cs
- [ ] T064 [US3] Create `AccountBackupArchive` (research R-006) in src/GameBot.Domain/AccountBackups/AccountBackupArchive.cs
- [ ] T065 [US3] Add the endpoints `PATCH /api/account-backups/{id}`, `DELETE /api/account-backups/{id}`, `GET /api/account-backups/{id}/download`, and `POST /api/account-backups/import` (request size limit 50 MB; one log entry for each import, FR-008) in src/GameBot.Service/Endpoints/AccountBackupEndpoints.cs
- [ ] T066 [US3] Add the filters (game, instance), the edit action (name and note), the delete confirmation that names the backup and says that the delete is permanent, the download with the warning of FR-052, and the import in src/web-ui/src/components/accountBackups/BackupList.tsx and src/web-ui/src/pages/AccountBackupsPage.tsx
- [ ] T067 [P] [US3] Write web UI tests for the filters, the edit, the delete confirmation, the download warning, and the import errors in src/web-ui/src/pages/__tests__/AccountBackupsManage.test.tsx

**Checkpoint**: All user stories work alone and together.

---

## Phase 6: Polish & Cross-Cutting Concerns

- [ ] T068 [P] Write the Playwright test of the phone layout (375 px: one column, no horizontal scroll, controls of 44 px, the list as cards, the dialogs, the entry in the More menu) and the desktop flow with the entry in Settings in src/web-ui/tests/e2e/account-backups.spec.ts
- [ ] T069 [P] Update docs/architecture.md (capability "Account backups", API, persistence of `account-backups\` and `config\account-data-declarations.json`, gamepack member, device claim prefix, log kind, recovery at the start) and refresh its "Last reviewed" date
- [ ] T070 [P] Document the gamepack member `accountData` with the path rules and an example in docs/gamepacks.md
- [ ] T071 [P] Add the area "Account backups" with the level `full` to docs/mobile-ui-principles.md
- [ ] T072 [P] Add the CHANGELOG entry (feature 231, the version bump) in CHANGELOG.md, and add feature 231 to specs/STATUS.md
- [ ] T073 Do the real test of research R-014 and quickstart.md ("Real test of the PNS declaration") on the user's LDPlayer instances: confirm the `su` form (R-001) and the `ldconsole modify --root` steps (R-003), fix the shell and the root control when they differ, add missing files to the built-in PNS declaration when the game does not show the account, record the times of a backup and a restore with and without a root change (SC-001, SC-005, SC-007), and write the results in specs/231-game-account-backup/research.md R-014. Ask the user before each restart of an instance
- [ ] T074 Measure `GET /api/account-backups` with 500 backups in the store (less than 500 ms) and write the result as the performance note in the PR description; run the full build, `dotnet test`, the web UI unit tests, and the Playwright tests; measure the shards with scripts/ci/measure-shards.ps1 and split a shard that is more than 20% above the average (docs/ci-time.md)
- [ ] T075 Bump the patch version in installer/versioning/version.override.json (compare with `origin/master`, see CLAUDE.md), and set `updatedBy` and `updatedAtUtc`
- [ ] T076 Set the `**Status**:` line of specs/231-game-account-backup/spec.md to `Implemented`

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: no dependency.
- **Foundational (Phase 2)**: needs Phase 1. Blocks all user stories.
- **User Story 1 (Phase 3)**: needs Phase 2.
- **User Story 2 (Phase 4)**: needs Phase 2 and the `AccountBackup` type and store of US1 (T041, T042). A test can make a backup in the store directly, thus US2 does not need the backup runner of US1.
- **User Story 3 (Phase 5)**: needs T041 and T042 of US1. The **Back up first** button of US2 uses the backup flow of US1.
- **Polish (Phase 6)**: needs all stories. T073 needs a real LDPlayer and the user.

### Within Each User Story

- Write the tests first, and make sure that they fail.
- Models before stores, stores before runners, runners before endpoints, endpoints before UI.

### Parallel Opportunities

- Phase 1: T002 and T003.
- Phase 2 tests: T004 to T013 (all different files).
- Phase 2 implementation: T014, T015, T020, T022, T023, T024, and T034 together; then T016 to T019, T021, T025 to T033 in order.
- US1: T037 to T040 together; T041, T045, and T046 together.
- US2: T050 to T052 together; T053 parallel to T054.
- US3: T060 to T062 together.
- Polish: T068 to T072 together.

## Parallel Example: User Story 1

```text
Task: "T037 [US1] unit tests for FileAccountBackupStore in tests/unit/AccountBackups/FileAccountBackupStoreTests.cs"
Task: "T038 [US1] unit tests for AccountBackupJobRunner in tests/unit/AccountBackups/AccountBackupJobRunnerTests.cs"
Task: "T039 [US1] integration tests in tests/integration/AccountBackups/BackupIntegrationTests.cs"
Task: "T040 [US1] contract tests in tests/contract/AccountBackupsContractTests.cs"
```

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Do Phase 1 and Phase 2.
2. Do Phase 3 (US1).
3. Stop and test: make a backup with the fake shell and, when possible, on a real instance.

### Incremental Delivery

1. Setup and Foundational: the frame is ready.
2. US1: backup (MVP).
3. US2: restore across instances with undo. This is the main value of the feature.
4. US3: management, download, and import.
5. Polish: documents, the real test (T073), the full test run, and the version bump.
