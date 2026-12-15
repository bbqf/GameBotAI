# Implementation Plan: Emulator management

**Branch**: `234-emulator-management` | **Date**: 2026-12-15 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/234-emulator-management/spec.md`

## Summary

The operator gets the new Settings page **Emulators**. The page lists the instances of all emulator types, marks the
instances whose settings are not the recommended settings, and lets the operator change the settings, apply the
recommended settings (one or many), create, copy, delete, start, and stop instances. The recommended settings are
editable. Their defaults come from LDPlayer-4, with 30 FPS.

All emulator control goes through one new contract `IEmulatorProvider` with one implementation for LDPlayer. The existing
users (ensure emulator running, reboot, device recovery, session restart, root change, game install list) keep their
narrow interfaces, but their implementations use the provider (research R-013).

The Settings area gets a grouped side navigation on the desktop ("Emulators and games", "System") and the same groups on
the phone More page (R-014).

The plan has eight parts:

1. The contract: `IEmulatorProvider`, `EmulatorInstanceRef`, `EmulatorRunState`, `EmulatorCapabilities`, the registry
   (R-001, R-002).
2. The LDPlayer provider: list, run state, start, stop, reboot, settings read and write with the frame rate, create,
   copy, new identity, delete, root (R-003 to R-007).
3. The refactor of the existing users (R-013), with no change of behavior.
4. The domain records and stores: recommended settings, emulator jobs, name rules (R-007, R-008, R-011).
5. The emulator management service and the job worker: busy checks, claims, the line, recovery at start, the account
   backup before a delete, logs, and alerts (R-008 to R-012).
6. The API (contracts/emulators-api.md).
7. The web UI: the side navigation, the More groups, the Emulators page, the forms, the dialogs, and the Game install
   link (R-014, R-015).
8. The documents: `docs/architecture.md`, `docs/ui-guidelines.md`, `docs/mobile-ui-principles.md`, `specs/STATUS.md`,
   and the CHANGELOG.

## Technical Context

**Language/Version**: C# (LangVersion preview), .NET 9 (`net9.0`); TypeScript and React for the web UI
**Primary Dependencies**: ASP.NET Core minimal APIs, `System.Text.Json`, `ldconsole.exe` of LDPlayer 9, ADB. No new
NuGet or npm package.
**Storage**: JSON files in the data folder: `emulators\recommended-settings.json`, `emulators\jobs\<id>.json`.
Read: `<LDPlayer folder>\vms\config\leidian<index>.config` and `leidians.config`. Write (stopped instance only, key
`basicSettings.fps`): `leidian<index>.config`.
**Testing**: xUnit (`tests/unit`, `tests/integration`, `tests/contract`); Jest and Playwright for the web UI. A fake
provider and a fake `ldconsole` runner for all automatic tests. One manual test on LDPlayer with test instances only
(R-016).
**Target Platform**: Windows 10/11, the service runs as a user process; LDPlayer 9 through `ldconsole` and ADB
**Project Type**: Web service with a web UI
**Performance Goals**: The list of 10 instances in less than 3 s (SC-006); the list without the ADB calls, only `list2`
and 10 file reads, approximately 300 ms. A settings change of a stopped instance in less than 5 s. A settings change of a
running instance in less than 3 minutes (stop limit 60 s and the existing boot wait). An empty create in less than 30 s.
A copy has no fixed limit; the time depends on the disk (several GB). The job state poll in less than 200 ms.
**Constraints**: Write settings only to a stopped instance. Change no instance that a queue, an account job, a game
install, or an emulator job uses. One emulator job at a time. No identity values (IMEI, MAC, Android ID) in the log or in
the API. No delete with no backup, except after a failed backup and a second confirmation. The behavior of the existing
emulator functions stays the same.
**Scale/Scope**: One emulator type; 1 to 20 instances; at most 100 stored jobs.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked
until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart,
tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature adds the Settings page "Emulators" with the phone support level
`full`. On the phone, the list shows phone rows (rule L4) with Start or Stop as the one row action and "⋮". The edit form,
the create form, and the recommended settings form are full pages with the footer bar. The page follows
docs/mobile-ui-principles.md: one column at 375 px, controls of at least 44 px, no sideways scroll. The More page gets the
same groups as the desktop side navigation.

| Principle / gate | Status | Note |
|---|---|---|
| I. Code quality | Pass | New small types in the existing projects. No new package. XML comments on all public types. Shell arguments only from validated values (name rules, numbers from allowed lists). |
| II. Testing | Pass | Unit tests: name rules, capability checks, settings comparison, config reader and fps writer, `ldconsole` argument builder, provider with a fake runner, job store, job worker (line, recovery, cancel), delete with backup (success, no game, failure, skip), busy checks, bulk apply, alerts. Regression tests for each refactored user (R-013) with the existing fakes. A reflection test: no direct use of `LdConsoleClient` in `GameBot.Service`. Contract tests: the new API. Web UI tests: side navigation, More groups, list, forms, dialogs, phone layout. Manual test: R-016. |
| III. UX consistency | Pass | The page follows docs/ui-guidelines.md (L1 to L14, F1 to F6, D1, D2). Each error has a code, a user sentence, and fix steps, in the problem details format of features 230 and 231. |
| IV. Performance | Pass | The plan declares the goals above. Not a hot path. The list reads files, not ADB. |
| V. Living documentation | Pass | `docs/architecture.md` (contract, capability, API, persistence, log kind, alert kind), `docs/ui-guidelines.md` (N4, N5, new rule ST7), `docs/mobile-ui-principles.md` (new area, More groups), `specs/STATUS.md`, and the CHANGELOG in the same PR. Spec 230 and 231 stay Implemented: their behavior does not change. |
| VI. STE | Pass | All artifacts use STE. The UI texts use simple STE words. |
| Version bump | Pass | Raise the patch number before the PR. |
| Shard balance | Check | Measure the shards with `scripts/ci/measure-shards.ps1` after the change. |

**Post-design re-check**: Pass. No new project, no new package. The design uses the existing device claim registry, the
account backup service, the boot wait of the ensure-emulator-running handler, the standard log, the notification worker,
the list component, the side panel, and the confirmation dialog.

## Project Structure

### Documentation (this feature)

```text
specs/234-emulator-management/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   └── emulators-api.md
├── checklists/
│   └── requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/GameBot.Emulator/Management/
├── IEmulatorProvider.cs               # new: the contract (R-001)
├── EmulatorInstanceRef.cs             # new
├── EmulatorRunState.cs                # new
├── EmulatorInstanceInfo.cs            # new: list row of a provider
├── IEmulatorProviderRegistry.cs       # new
└── EmulatorProviderRegistry.cs        # new

src/GameBot.Emulator/LdPlayer/
├── LdPlayerEmulatorProvider.cs        # new: the provider (R-003 to R-006)
├── ILdConsoleRunner.cs                # new: the seam over the process, tests use a fake
├── LdModifyArguments.cs               # new: builds the modify arguments from a settings change
└── LdInstanceConfigWriter.cs          # new: writes basicSettings.fps (R-004)

src/GameBot.Emulator/Adb/
├── LdConsoleClient.cs                 # changed: AddAsync, CopyAsync, RemoveAsync, ModifyAsync, NewIdentityAsync, runner seam
└── LdInstanceConfigReader.cs          # changed: ReadSettings, ReadGlobalFrameRate

src/GameBot.Domain/Emulators/
├── EmulatorSettings.cs                # new: the 9 settings, nullable values (in the domain: GameBot.Emulator references GameBot.Domain)
├── EmulatorCapabilities.cs            # new: flags, EmulatorLimits (R-002)
├── EmulatorNameRules.cs               # new (R-007)
├── RecommendedSettings.cs             # new: defaults (FR-021), comparison (FR-006)
├── IRecommendedSettingsStore.cs       # new
├── FileRecommendedSettingsStore.cs    # new: emulators\recommended-settings.json
├── EmulatorJob.cs                     # new: kinds, states
├── IEmulatorJobStore.cs               # new
├── FileEmulatorJobStore.cs            # new: emulators\jobs\, keeps 100, finds interrupted jobs
└── EmulatorErrorCodes.cs              # new: codes, user sentences, fix steps

src/GameBot.Domain/Logging/StandardLogModels.cs   # changed: StandardLogKinds.Emulator
src/GameBot.Domain/Alerts/AlertEvent.cs           # changed: AlertEventKinds.Emulator

src/GameBot.Service/Services/Emulators/
├── IEmulatorManagementService.cs      # new
├── EmulatorManagementService.cs       # new: list, settings change, start, stop, busy checks, claims
├── EmulatorUsage.cs                   # new: queues and claims that use an instance (R-009)
├── EmulatorJobWorker.cs               # new: hosted service, one job at a time, recovery at start (R-008)
├── EmulatorJobRunners.cs              # new: create, copy, delete with backup, apply recommended (R-010)
├── EmulatorChangeLog.cs               # new: LoggerMessage entries, standard log (R-012)
└── EmulatorRegistration.cs            # new: DI

src/GameBot.Service/Services/EnsureEmulatorRunning/
├── IEmulatorControl.cs                # changed: EmulatorRunState
└── ProviderEmulatorControl.cs         # new, replaces LdConsoleEmulatorControl.cs (removed)
src/GameBot.Service/Services/Monitoring/SessionRestartService.cs        # changed: registry (R-013)
src/GameBot.Service/Services/AccountBackups/IRootControl.cs             # changed: ILdRootConsole -> IRootConsole
src/GameBot.Service/Services/AccountBackups/LdPlayerRootControl.cs      # changed: provider, SerialOf; LdRootConsole -> ProviderRootConsole
src/GameBot.Service/Services/GameInstall/InstallEmulatorLocator.cs      # changed: ProviderEmulatorInventory, SerialOf
src/GameBot.Service/Services/Notifications/                              # changed: SendSystemAlert, SystemAlert
src/GameBot.Service/Endpoints/EmulatorEndpoints.cs                       # new: contracts/emulators-api.md
src/GameBot.Service/ApiRoutes.cs                                          # changed
src/GameBot.Service/GameBotServiceSetup.cs                                # changed: DI, hosted service
src/GameBot.Service/Swagger/SwaggerConfig.cs                              # changed: tag "Emulators"

src/web-ui/src/
├── components/ui/SideNav.tsx          # new: grouped vertical navigation (R-014)
├── components/ui/icons.ts             # changed: icon "emulator"
├── components/phone/MorePage.tsx      # changed: group headings
├── pages/EmulatorsPage.tsx            # new
├── pages/EmulatorsPage.css            # new
├── components/emulators/              # new: EmulatorList, EmulatorSettingsForm, CreateEmulatorForm,
│                                      #      RecommendedSettingsCard, DeleteEmulatorDialog, BulkApplyDialog
├── services/emulatorsApi.ts           # new
├── pages/GameInstallPage.tsx          # changed: ?instanceIndex= (R-015)
├── types/navigation.ts                # changed: area emulators, SETTINGS_GROUPS
├── App.tsx                            # changed: side navigation for Settings
└── styles.css                         # changed: Settings layout with the side navigation

tests/unit/Emulators/                  # name rules, recommended settings, job store, provider with fake runner,
                                       # config reader and writer, modify arguments, service, worker, runners
tests/unit/Emulators/NoDirectLdConsoleUseTests.cs
tests/unit/...                         # updated tests of the refactored users (R-013)
tests/integration/Emulators/           # create, copy, delete with backup, bulk apply with fakes; recovery at start
tests/contract/EmulatorsContractTests.cs
src/web-ui/src/pages/__tests__/EmulatorsPage.test.tsx
src/web-ui/src/components/ui/__tests__/SideNav.test.tsx
src/web-ui/tests/e2e/emulators.spec.ts
src/web-ui/tests/e2e/settings-navigation.spec.ts
```

**Structure Decision**: The feature uses the three existing projects and the web UI. The contract and the LDPlayer
provider go to `GameBot.Emulator`, because the LDPlayer code is there and the service already depends on it. The records,
the stores, and the rules go to `GameBot.Domain`. The management service, the jobs, the refactored adapters, and the API
go to `GameBot.Service`. The web UI gets one new page, one shared component, and a new Settings layout.

## Complexity Tracking

No constitution violation needs a justification.
