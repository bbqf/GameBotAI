# Implementation Plan: Back Up and Restore Game Accounts

**Branch**: `231-game-account-backup` | **Date**: 2026-12-14 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/231-game-account-backup/spec.md`

## Summary

The user can back up the account files of a game on one LDPlayer instance, and restore a backup to the same instance or to a different instance. Each game declares its account files. The service has a built-in declaration for Puzzles & Survival: the private file `shared_prefs/RIVERSDK_LOGIN_SP_STORAGE.xml` and the shared files `files/river_sdk/river_login_cache_*`. A gamepack can give declarations for other games.

The private file needs `su`. LDPlayer gives `su` only when the instance setting "Root" is on, and it is off on the user's instances. Thus the service asks one time for each operation, turns root on with `ldconsole`, does the copy, and sets root back. The service keeps no safety backup. A temporary copy of the old target files undoes a failed or interrupted restore.

The plan has seven parts:

1. Account data declarations: the built-in PNS declaration, the gamepack member `accountData`, the path rules, and the declaration store (research R-004).
2. A device shell for account files: `su` copy through a staging folder, `adb pull` and `adb push`, owner and SELinux label, game stop and start, process check (R-001, R-002, R-007, R-010).
3. Root control: read the root setting, `ldconsole quit`, `modify --root`, `launch`, and the root change records for recovery (R-003).
4. The backup store and the zip format for download and import (R-006).
5. The account job service: precheck, backup job, restore job with undo, cancel, device claim, log, and the recovery at the start of the service (R-008, R-009, R-011, R-012, R-013).
6. The API (contracts/account-backups-api.md).
7. The web UI area "Account backups" with full phone support, and a "Backups" action on the Games page.

## Technical Context

**Language/Version**: C# (LangVersion preview), .NET 9 (`net9.0`); TypeScript and React for the web UI
**Primary Dependencies**: ASP.NET Core minimal APIs, `System.Text.Json`, `System.IO.Compression`, `System.Security.Cryptography` (SHA-256), ADB, `ldconsole.exe` of LDPlayer 9. No new NuGet or npm package.
**Storage**: JSON files and copied files in the data folder: `account-backups\<id>\backup.json` and `files\`, `account-backups\jobs\<id>.json`, `account-backups\restore-records.json`, `account-backups\root-changes.json`, `account-backups\tmp\<jobId>\`, `config\account-data-declarations.json`. Read only: `<LDPlayer folder>\vms\config\leidian<index>.config`.
**Testing**: xUnit (`tests/unit`, `tests/integration`, `tests/contract`); Vitest and Playwright for the web UI. A fake device shell and a fake root control for all automatic tests. One manual real test on LDPlayer (R-014).
**Target Platform**: Windows 10/11, the service runs as a user process; LDPlayer 9 (Android 9) through ADB and `ldconsole`
**Project Type**: Web service with a web UI
**Performance Goals**: A backup or a restore of PNS in less than 60 s on a running instance with root available (SC-005); the copy itself in less than 5 s (approximately 5 KB). With a root change, add two restarts of the instance (approximately 30 to 90 s each, the existing boot wait); the full operation ends in less than 5 minutes (SC-007). The precheck in less than 3 s on a running instance. The job state poll in less than 200 ms. The backup list with 500 backups in less than 500 ms.
**Constraints**: Copy only declared paths inside the data folders of the game. No file contents and no SHA-256 values in the log. No root change and no restart without an explicit confirmation. Root goes back to its old value also after a failure, a cancel, or a service restart. Not more than one account job, install job, or queue on each instance at one time. An import file of not more than 50 MB and 200 files.
**Scale/Scope**: One to ten instances. Some tens of backups. Each backup approximately 5 KB for PNS.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature adds the web UI area "Account backups" with the phone support level `full`. The page follows docs/mobile-ui-principles.md: one column at 375 px, controls of at least 44 px, no horizontal scroll, the list as cards on a phone, and `usePolling` for the job state. The "Backups" action on the Games page is in Authoring, which stays `desktop-only`.

| Principle / gate | Status | Note |
|---|---|---|
| I. Code quality | Pass | New small types in the existing projects. No new package. XML comments on all public types. Path rules against folder escape and zip slip, shell arguments only from validated paths, and explicit confirmations. |
| II. Testing | Pass | Unit tests: path rules, declaration store and gamepack member, built-in PNS declaration, pattern match, backup store, zip export and import, root setting reader, root control with records, device shell command builder, job service (backup, restore, undo, cancel, busy, confirmations, version check), recovery at start. Integration tests: backup and restore end to end with the fake shell, root change and reset, interrupted restore. Contract tests: the new API. Web UI tests: list, backup, restore with warnings, phone layout. Manual real test: R-014. |
| III. UX consistency | Pass | Each error has a code, a simple user sentence, fix steps, and actions. Technical text is in a closed "Details" part. The API uses the existing problem details format. |
| IV. Performance | Pass | The plan declares the goals above. Not a hot path. |
| V. Living documentation | Pass | `docs/architecture.md` (capability, API, persistence, gamepack member, device claim, log kind), `docs/gamepacks.md` (member `accountData`), `docs/mobile-ui-principles.md` (new area), `specs/STATUS.md`, and the CHANGELOG in the same PR. |
| VI. STE | Pass | All artifacts use STE. The UI texts use simple STE words. |
| Version bump | Pass | Raise the patch number before the PR. |
| Shard balance | Check | Measure the shards with `scripts/ci/measure-shards.ps1` after the change. |

**Post-design re-check**: Pass. No new project, no new package. The design uses the existing device claim registry, the activity check, the standard log, the ADB client, the LDPlayer console client, the instance start function, and the gamepack apply with rollback.

## Project Structure

### Documentation (this feature)

```text
specs/231-game-account-backup/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   └── account-backups-api.md
├── checklists/
│   └── requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/GameBot.Domain/AccountBackups/
├── AccountDataDeclaration.cs            # new: declaration, AccountDataPath, locations
├── AccountDataPathRules.cs              # new: path validation, pattern match (R-004)
├── BuiltInAccountDataDeclarations.cs    # new: PNS declaration (FR-020)
├── IAccountDataDeclarationStore.cs      # new
├── FileAccountDataDeclarationStore.cs   # new: config\account-data-declarations.json, replace, rollback, effective declaration
├── AccountBackup.cs                     # new: backup, AccountBackupFile
├── IAccountBackupStore.cs               # new
├── FileAccountBackupStore.cs            # new: account-backups\<id>\, list, rename, note, delete
├── AccountBackupArchive.cs              # new: zip export and import with checks (R-006)
├── AccountJob.cs                        # new: job, kinds, states, confirmations
├── IAccountJobStore.cs                  # new
├── FileAccountJobStore.cs               # new: account-backups\jobs\, keeps 100, finds interrupted jobs
├── RestoreRecord.cs                     # new
├── FileRestoreRecordStore.cs            # new: restore-records.json
├── RootChangeRecord.cs                  # new
├── FileRootChangeStore.cs               # new: root-changes.json
└── AccountErrorCodes.cs                 # new: codes, user sentences, fix steps, actions

src/GameBot.Domain/Gamepacks/
├── GamepackFile.cs                      # changed: GamepackGameEntry.AccountData
├── GamepackFileSerializer.cs            # changed: read and write the member
├── GamepackValidator.cs                 # changed: path rules for accountData
└── GamepackService.cs                   # changed: write the declarations on apply, remove, rollback

src/GameBot.Domain/Logging/StandardLogModels.cs   # changed: StandardLogKinds.AccountBackup

src/GameBot.Emulator/Adb/LdConsoleClient.cs       # changed: QuitAsync, ModifyRootAsync
src/GameBot.Emulator/Adb/LdInstanceConfigReader.cs   # new: reads basicSettings.rootMode from leidian<index>.config

src/GameBot.Service/Services/AccountBackups/
├── IAccountDeviceShell.cs               # new: list, pull, push, su copy, owner, label, pidof, force-stop, launch, package info
├── AdbAccountDeviceShell.cs             # new: R-001, R-002, R-007, R-010
├── IRootControl.cs                      # new
├── LdPlayerRootControl.cs               # new: R-003, root change records
├── AccountFileCollector.cs              # new: expands the declaration to real files on the device
├── IAccountBackupService.cs             # new
├── AccountBackupService.cs              # new: precheck, start, cancel, get, list, claim, log
├── AccountBackupJobRunner.cs            # new: backup steps
├── AccountRestoreJobRunner.cs           # new: restore steps with undo (R-009)
└── AccountRecoveryHostedService.cs      # new: undo of interrupted restores, root reset, temporary files, at start

src/GameBot.Service/Services/GameInstall/GameInstallService.cs   # changed: busy name of an account job
src/GameBot.Service/Endpoints/AccountBackupEndpoints.cs          # new: contracts/account-backups-api.md
src/GameBot.Service/ApiRoutes.cs                                  # changed
src/GameBot.Service/GameBotServiceSetup.cs                        # changed: DI, hosted service
src/GameBot.Service/Swagger/SwaggerConfig.cs                      # changed

src/web-ui/src/
├── pages/AccountBackupsPage.tsx         # new: list, backup, restore, import
├── pages/AccountBackupsPage.css         # new
├── components/accountBackups/           # new: BackupForm, RestoreDialog, ConfirmRootRestart, BackupList, JobProgress
├── services/accountBackupsApi.ts        # new
├── pages/GamesPage.tsx                  # changed: "Backups" action
├── types/navigation.ts                  # changed: area account-backups (phone: full)
└── routes/index.tsx                     # changed

tests/unit/AccountBackups/               # path rules, stores, archive, declarations, root control, shell commands, job runners
tests/unit/Gamepacks/GamepackAccountDataMemberTests.cs
tests/integration/AccountBackups/        # backup and restore end to end with fakes, recovery
tests/contract/AccountBackupsContractTests.cs
src/web-ui/src/pages/__tests__/AccountBackupsPage.test.tsx
src/web-ui/tests/e2e/account-backups.spec.ts
```

**Structure Decision**: The feature uses the three existing projects. Records, stores, path rules, and the archive go to `GameBot.Domain`. The LDPlayer configuration reader and the new console commands go to `GameBot.Emulator`. The device shell, the root control, the jobs, the recovery, and the API go to `GameBot.Service`. The web UI gets one new area and one action on the Games page.

## Complexity Tracking

No constitution violation needs a justification.
