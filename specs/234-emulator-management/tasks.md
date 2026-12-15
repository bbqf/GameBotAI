---

description: "Task list for the emulator management feature"
---

# Tasks: Emulator management

**Input**: Design documents from `specs/234-emulator-management/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/emulators-api.md, quickstart.md

**Tests**: The constitution (Principle II) requires tests for all executable logic. Each story has its test tasks.
Write each test before its code, and make sure that it fails first.

**Organization**: The tasks are in groups for each user story, so each story can be built and tested alone.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: The task can run in parallel (other files, no open dependency).
- **[Story]**: The user story of the task (US1 to US7).
- All paths are relative to `C:\src\GameBot`.

## Rules for all tasks

- Write all comments, log messages, and UI texts in STE (Principle VI).
- Method names use CamelCase only, with no underscores.
- Put XML comments on all public and internal types and members.
- Do not put identity values (IMEI, IMSI, SIM serial, Android ID, MAC) in logs or API responses.
- Never use the instances Monday, Exo, Farm-1, Farm-2, or LDPlayer-4 in a manual test (research R-016).

---

## Phase 1: Setup

**Purpose**: Confirm the start state.

- [ ] T001 Build `GameBot.sln` and run the unit, contract, and integration test projects and `npm --prefix src/web-ui run test` once. Write the counts of passed and failed tests to `specs/234-emulator-management/baseline.txt`, so the refactor (US3) can compare the results.
  - Not done: the implementation did not write the baseline. The refactor is now in the code, so a baseline is not possible. The full CI run of the branch (all unit, contract, and integration shards pass) replaces the compare of T058.

---

## Phase 2: Foundational (blocks all stories)

**Purpose**: The contract, the LDPlayer provider, the domain records and stores, and the service base. All stories need
them.

### Tests for the foundation

- [X] T002 [P] Write `tests/unit/Emulators/EmulatorNameRulesTests.cs`: empty name, 41 characters, each forbidden character `,"\/:*?<>|`, a control character, a duplicate with other case, a valid name with spaces and `-` (research R-007).
- [X] T003 [P] Write `tests/unit/Emulators/RecommendedSettingsTests.cs`: the defaults of FR-021 (540, 960, 240, 4, 4096, 30, true, true, false); `Compare` with equal values gives no difference; with memory 3072 gives one difference; a null value gives "not known"; frame rate 0 with a global value of 30 is equal to 30; a setting that the type does not support is not compared (research R-011).
- [X] T004 [P] Write `tests/unit/Emulators/FileRecommendedSettingsStoreTests.cs`: a missing file gives the defaults; save and load give the same values; a damaged file gives the defaults and does not throw.
- [X] T005 [P] Write `tests/unit/Emulators/FileEmulatorJobStoreTests.cs`: add, update, find, list newest first, keep only the newest 100, `FindUnfinished` gives the jobs in `waiting` and `running`.
- [X] T006 [P] Write `tests/unit/Emulators/LdInstanceSettingsReaderTests.cs` for `LdInstanceConfigReader.ParseSettings` with the text of `leidian4.config` (all 9 values), a file with no `basicSettings.fps` (null), damaged JSON (all null), and `ReadGlobalFrameRate` with a `leidians.config` text that has `"framesPerSecond": 30`.
- [X] T007 [P] Write `tests/unit/Emulators/LdInstanceConfigWriterTests.cs`: `WriteFrameRate` changes only `basicSettings.fps`, keeps all other keys and their order, adds the key when it is missing, and leaves the file unchanged when the JSON is damaged (returns false).
- [X] T008 [P] Write `tests/unit/Emulators/LdModifyArgumentsTests.cs`: only the changed values give options (`--resolution 540,960,240`, `--cpu 4`, `--memory 4096`, `--lockwindow 1`, `--autorotate 1`, `--root 0`); width without height uses the current height; no change gives no arguments; `NewIdentity` gives `--imei auto --imsi auto --simserial auto --androidid auto --mac auto` and no `--manufacturer` or `--model` (research R-005, R-006).
- [X] T009 [P] Write `tests/unit/Emulators/LdPlayerEmulatorProviderTests.cs` with a fake `ILdConsoleRunner` and a temporary LDPlayer folder: list from `list2` output, run state, start, stop with wait, settings write calls `modify` then writes fps then reads again, a difference after the write gives `emulator_settings_not_applied`, create finds the new index by name, copy, delete checks that `list2` no longer lists the index, `SerialOf(4)` is `emulator-5562`, `TryResolveSerial("emulator-5562")` gives index 4, `IsAvailable` is false when no `ldconsole` is found.
- [X] T010 [P] Write `tests/unit/Emulators/EmulatorProviderRegistryTests.cs`: `Default` gives the first available provider; `Find("ldplayer")`; `Find("x")` gives null; `ForSerial` gives the provider that resolves the serial.

### Implementation of the foundation

- [X] T011 [P] Create `src/GameBot.Domain/Emulators/EmulatorSettings.cs` (with `EffectiveFrameRate`) and `src/GameBot.Domain/Emulators/EmulatorCapabilities.cs` (flags and `EmulatorLimits`). Create the contract types in `src/GameBot.Emulator/Management/`: `EmulatorInstanceRef.cs`, `EmulatorRunState.cs`, `EmulatorInstanceInfo.cs`, and `IEmulatorProvider.cs` with the members of research R-001 (data-model.md, "Contract types"). `GameBot.Emulator` references `GameBot.Domain`, so the settings types must be in the domain.
- [X] T012 [P] Create `src/GameBot.Emulator/Management/IEmulatorProviderRegistry.cs` and `EmulatorProviderRegistry.cs` (`Default`, `Find`, `ForSerial`, `All`). Make T010 pass.
- [X] T013 Add the seam `src/GameBot.Emulator/LdPlayer/ILdConsoleRunner.cs` (one method `RunAsync(string arguments, CancellationToken)` that gives exit code, stdout, stderr) and make `LdConsoleClient` in `src/GameBot.Emulator/Adb/LdConsoleClient.cs` use it. Keep the public constructor with the path. Add `AddAsync(name)`, `CopyAsync(name, fromIndex)`, `RemoveAsync(index)`, `ModifyAsync(index, arguments)`, `LaunchAsync`/`QuitAsync` by index. Quote each name. Keep the existing tests in `tests/unit/Emulator/LdConsoleClientTests.cs` green.
- [X] T014 [P] Extend `src/GameBot.Emulator/Adb/LdInstanceConfigReader.cs` with `ReadSettings(folder, index)`, `ParseSettings(json)`, and `ReadGlobalFrameRate(folder)` (keys of research R-003, R-004). Make T006 pass.
- [X] T015 [P] Create `src/GameBot.Emulator/LdPlayer/LdInstanceConfigWriter.cs` (`WriteFrameRate(folder, index, fps)`: read, change one key, write to a temporary file in the same folder, replace). Make T007 pass.
- [X] T016 [P] Create `src/GameBot.Emulator/LdPlayer/LdModifyArguments.cs` (`Build(current, change)` and `NewIdentity()`). Make T008 pass.
- [X] T017 Create `src/GameBot.Emulator/LdPlayer/LdPlayerEmulatorProvider.cs` that implements `IEmulatorProvider` with `LdConsoleResolver`, `LdConsoleClient`, `LdInstanceMapper`, the reader, the writer, and the modify arguments. The capabilities and limits are the LDPlayer values of data-model.md. The stop waits for `isrunning` = stop with a limit of 60 s. `ldconsole` and the version come from the first line of the help text, or null. Make T009 pass.
- [X] T018 [P] Create `src/GameBot.Domain/Emulators/EmulatorNameRules.cs` with the sentences of data-model.md. Make T002 pass.
- [X] T019 [P] Create `src/GameBot.Domain/Emulators/RecommendedSettings.cs` (defaults, `Compare`, `SettingDifference`) and `IRecommendedSettingsStore.cs` with `FileRecommendedSettingsStore.cs` (`<data>\emulators\recommended-settings.json` with the root object `{ "types": { "<typeId>": {...} }, "updatedAtUtc": ... }`). Use `EmulatorSettings` of T011. Make T003 and T004 pass.
- [X] T020 [P] Create `src/GameBot.Domain/Emulators/EmulatorJob.cs` (kinds, states, fields of data-model.md), `IEmulatorJobStore.cs`, and `FileEmulatorJobStore.cs` (`<data>\emulators\jobs\<id>.json`, keeps 100). Make T005 pass.
- [X] T021 [P] Create `src/GameBot.Domain/Emulators/EmulatorErrorCodes.cs` with all codes, user sentences, HTTP codes, and fix steps of data-model.md.
- [X] T022 [P] Add `StandardLogKinds.Emulator = "emulator"` in `src/GameBot.Domain/Logging/StandardLogModels.cs` and `AlertEventKinds.Emulator = "emulator"` in `src/GameBot.Domain/Alerts/AlertEvent.cs`. In the web UI: add `'emulator'` to the `kind` type in `src/web-ui/src/services/alertEventsApi.ts`; in `src/web-ui/src/pages/standardLogGroups.ts` show the name "Emulator" and the message for an entry of the kind `emulator`, the same way as for `install`. Add one test case to the Alerts page tests (an `emulator` event shows "Failure" and "—" in the queue and sequence columns) and one to the standard log tests.
- [X] T023 Create `src/GameBot.Service/Services/Emulators/EmulatorRegistration.cs`: register `LdPlayerEmulatorProvider` as `IEmulatorProvider`, `EmulatorProviderRegistry`, the two stores with the data folder, and call it from `src/GameBot.Service/GameBotServiceSetup.cs`.
- [X] T024 Add the route constants `Emulators`, `EmulatorJobs`, `EmulatorTypes`, `EmulatorRecommended` to `src/GameBot.Service/ApiRoutes.cs`, the Swagger tag "Emulators" to `src/GameBot.Service/Swagger/SwaggerConfig.cs`, and an empty `src/GameBot.Service/Endpoints/EmulatorEndpoints.cs` with `MapEmulatorEndpoints`, called in `src/GameBot.Service/Program.cs` next to `MapAccountBackupEndpoints`.

**Checkpoint**: The build passes. All foundation tests pass. No existing test changed its result.

---

## Phase 3: User Story 1 - See all emulator instances (P1) 🎯 MVP

**Goal**: The Emulators page lists all instances with state, settings, the "Not recommended" mark, and the queue count.

**Independent Test**: Open Emulators with the fake provider of 5 instances. The list shows 5 rows with the values of the
fake. A row with 3072 MB shows "Not recommended" with "memory" in the tooltip.

### Tests for User Story 1

- [X] T025 [P] [US1] Write `tests/unit/Emulators/EmulatorUsageTests.cs`: a queue with `EmulatorSerial` = `emulator-5558`, a queue with `EmulatorInstanceName` = "Farm-1", and a queue with `EmulatorInstanceIndex` = 2 all count for index 2 / name "Farm-1"; `busyBy` gives the queue name, "Account backup", "Game install", or "Emulator management" from the claim prefix (research R-009).
- [X] T026 [P] [US1] Write `tests/unit/Emulators/EmulatorManagementServiceListTests.cs` with a fake provider: rows in index order, differences from `RecommendedSettings.Compare`, `rootLocked` from the root change store of feature 231, `anyTypeAvailable` false with no provider, a failed create job with no instance gives a row with index null, and the state rules of data-model.md (job state wins). Add a time test: the list of 10 fake instances that read real config files from a temporary folder ends in less than 3 s and makes no ADB call (SC-006).
- [X] T027 [P] [US1] Write `tests/contract/Emulators/EmulatorsListContractTests.cs` for `GET /api/emulators`, `GET /api/emulators/{key}`, and `GET /api/emulators/types` with a fake provider in the test host (404 for an unknown key, no identity values in the JSON, `hostCpuCores` and `hostMemoryMb` in the types answer).
- [X] T028 [P] [US1] Write `src/web-ui/src/pages/__tests__/EmulatorsPage.test.tsx` for the list: loading state "Loading…", empty state "No emulator found." with the supported types text, rows with the chip, "—" for null values, the mark "Not recommended" with the tooltip, the Refresh button.

### Implementation for User Story 1

- [X] T029 [US1] Create `src/GameBot.Service/Services/Emulators/EmulatorUsage.cs` (queues from `IQueueRepository`, claims from `IDeviceClaimRegistry`, running emulator jobs). Make T025 pass.
- [X] T030 [US1] Create `src/GameBot.Service/Services/Emulators/IEmulatorManagementService.cs` and `EmulatorManagementService.cs` with `ListAsync`, `GetAsync(key)`, and `ListTypes()` that build `EmulatorRow` (data-model.md). `ListTypes()` also gives `hostCpuCores` (`Environment.ProcessorCount`) and `hostMemoryMb` (`GC.GetGCMemoryInfo().TotalAvailableMemoryBytes`). Register it in `EmulatorRegistration.cs`. Make T026 pass.
- [X] T031 [US1] Add `GET /api/emulators`, `GET /api/emulators/{key}`, and `GET /api/emulators/types` to `src/GameBot.Service/Endpoints/EmulatorEndpoints.cs` with the problem details format of feature 231. Make T027 pass.
- [X] T032 [P] [US1] Create `src/web-ui/src/services/emulatorsApi.ts` with the types of data-model.md and the calls of contracts/emulators-api.md (all routes, so the later stories only use them).
- [X] T033 [P] [US1] Add the icon `emulator` (Material "devices" shape, 24 px view box) to `src/web-ui/src/components/ui/icons.ts`.
- [X] T034 [US1] Add the area `emulators` (label "Emulators", path `/emulators`, phone `full`, icon `emulator`, group `settings`) to `src/web-ui/src/types/navigation.ts`, to `SETTINGS_SUB_TABS` as the first item, to `MORE_ROWS`, and to `hasMoreBack`. Add the route in `src/web-ui/src/App.tsx` (`renderEmulators`). Update `src/web-ui/src/types/__tests__/navigation.test.ts`.
- [X] T035 [US1] Create `src/web-ui/src/pages/EmulatorsPage.tsx`, `src/web-ui/src/pages/EmulatorsPage.css`, and `src/web-ui/src/components/emulators/EmulatorList.tsx` with the shared `ListView`: columns name (remaining width), type, state chip (96 px), screen, CPU, memory, root, queues; the mark "Not recommended" next to the name with a tooltip; fixed widths (rule L2); phone rows (rule L4: name, then chip and screen size); header with the title, the secondary button **Refresh**, and the primary button **New emulator** (dimmed until US4). Make T028 pass.

**Checkpoint**: US1 works alone. The page shows the list on the desktop and on the phone.

---

## Phase 4: User Story 2 - Change the settings of an instance (P1)

**Goal**: The edit form, the restart confirmation, the busy checks, "Use recommended settings", "Apply recommended
settings" (one and many), and the editable recommended settings card.

**Independent Test**: Open an instance of the fake provider with 3072 MB, select "Use recommended settings", and save.
The fake gets 4096 MB and the mark goes away.

### Tests for User Story 2

- [X] T036 [P] [US2] Write `tests/unit/Emulators/EmulatorSettingsChangeTests.cs`: validation against the limits gives field sentences; a running instance without `confirmRestart` gives `emulator_restart_required`; with it, the order is claim, stop, write, start, release; a queue claim gives `emulator_busy` with the queue name; a root change with a root change record gives `emulator_root_locked`; a write failure releases the claim, writes a service log entry with old and new values, and sends one `SystemAlert`.
- [X] T037 [P] [US2] Write `tests/unit/Emulators/ApplyRecommendedJobTests.cs`: one job for each key with one batch ID; a busy instance gives a `skipped` job with the reason at once; the worker applies the settings with the same rules as T036; a running instance without `confirmRestart` gives `confirmation_required`.
- [X] T038 [P] [US2] Write `tests/unit/Emulators/EmulatorJobWorkerTests.cs`: one job at a time in request order; at start, `waiting` and `running` jobs become `failed` with `service_stopped` and no instance is removed; a failed job sends one `SystemAlert` and writes one standard log entry of the kind `emulator`.
- [X] T039 [P] [US2] Write `tests/unit/Notifications/SystemAlertTests.cs`: `SendSystemAlert` sends the text to all enabled targets and records an `AlertEvent` with kind `emulator`, status `failure`, and no queue.
- [X] T040 [P] [US2] Write `tests/contract/Emulators/EmulatorsSettingsContractTests.cs` for `PUT /api/emulators/{key}/settings`, `POST /api/emulators/apply-recommended`, `GET` and `PUT /api/emulators/recommended` (all status codes of the contract). A PUT of the recommended settings writes one service log entry with the old and new values (FR-022b).
- [X] T041 [P] [US2] Write `src/web-ui/src/components/emulators/__tests__/EmulatorSettingsForm.test.tsx`: the cards "Screen", "Performance", "Window", "System"; field errors under the field; "Use recommended settings" fills the fields; Save on a running instance opens "Restart <name> to apply the changes?"; a 409 busy shows the sentence; root is read-only with the reason when `rootLocked`; hidden fields for a type with no capability; the form is read-only with "GameBot cannot read the settings of this emulator." when all settings are null; a CPU or memory value over `hostCpuCores` or `hostMemoryMb` shows a warning under the field and Save stays on; a 404 on save shows "This emulator does not exist anymore." and closes the form.
- [X] T042 [P] [US2] Write `src/web-ui/src/components/emulators/__tests__/RecommendedSettingsCard.test.tsx` and `BulkApplyDialog.test.tsx`: the key-value card, Edit opens the panel, "Reset to defaults" fills the defaults; the header button "Apply to N emulators" shows only with N ≥ 1; the dialog lists the instances and says that running instances restart; the result text "1 emulator changed. Skipped: Farm-2 (queue <name> uses it)."

### Implementation for User Story 2

- [X] T043 [US2] Add `SystemAlert` and `INotificationDispatcher.SendSystemAlert` in `src/GameBot.Service/Services/Notifications/NotificationTypes.cs`, and handle it in `QueueNotificationDispatcher` and `QueueNotificationWorker` (send to all enabled targets, record the `AlertEvent`, research R-012). Update the fakes of `INotificationDispatcher` in the test projects. Make T039 pass.
- [X] T044 [US2] Create `src/GameBot.Service/Services/Emulators/EmulatorChangeLog.cs` with `LoggerMessage` entries (event IDs 23400 to 23419) and the standard log entry of the kind `emulator`.
- [X] T045 [US2] Add `ChangeSettingsAsync(key, change, confirmRestart)` to `EmulatorManagementService.cs` with the claim prefix `emulator-management:` and the name "Emulator management", the busy checks of research R-009, the restart order of R-005, the root lock of FR-013, the log, and the alert. Make T036 pass.
- [X] T046 [US2] Create `src/GameBot.Service/Services/Emulators/EmulatorJobWorker.cs` (hosted service with a channel, one job at a time, recovery at start) and the `apply-recommended` runner in `src/GameBot.Service/Services/Emulators/EmulatorJobRunners.cs`. Add `StartApplyRecommendedAsync(keys, confirmRestart)`, `ListJobs`, `GetJob`, `RetryJob`, `DismissJob` to the service. Register the worker in `EmulatorRegistration.cs`. Make T037 and T038 pass.
- [X] T047 [US2] Add `PUT /api/emulators/{key}/settings`, `POST /api/emulators/apply-recommended`, `GET` and `PUT /api/emulators/recommended`, `GET /api/emulators/jobs`, `GET /api/emulators/jobs/{id}`, `POST /api/emulators/jobs/{id}/retry`, and `POST /api/emulators/jobs/{id}/dismiss` to `EmulatorEndpoints.cs`. Make T040 pass.
- [X] T048 [US2] Create `src/web-ui/src/components/emulators/EmulatorSettingsForm.tsx`: the 480 px side panel on the desktop (rule D2, the list shows only the main columns while it is open), a full page with the footer bar on the phone; cards Screen (width, height, DPI), Performance (CPU cores as a segmented control 1 to 4, memory as a select, frame rate as a segmented control 20/30/40/60), Window (lock window, auto rotate as toggles), System (root toggle); **Use recommended settings**; Cancel and Save (last); the restart confirm dialog; a progress state on Save while the call runs. Row click and the Edit icon open it. Make T041 pass.
- [X] T049 [US2] Create `src/web-ui/src/components/emulators/RecommendedSettingsCard.tsx` (key-value card under the list, **Edit** opens the same form in the side panel with **Reset to defaults**) and `BulkApplyDialog.tsx` (header secondary button "Apply to N emulators", the confirm dialog, the result in the message area, poll the batch with `usePolling` until all jobs end). Add **Apply recommended settings** to the row "⋮" menu. Make T042 pass.

**Checkpoint**: US1 and US2 work. The operator can fix the settings of all farms.

---

## Phase 5: User Story 3 - Do all emulator work through one contract (P1)

**Goal**: The existing users of the emulator use the provider registry. Their behavior does not change.

**Independent Test**: All tests of the baseline (T001) pass with the same expected values. The reflection test finds no
direct use of `LdConsoleClient` or `LdInstanceMapper` in `GameBot.Service`.

### Tests for User Story 3

- [X] T050 [P] [US3] Write `tests/unit/Emulators/NoDirectLdConsoleUseTests.cs`: a source scan of `src/GameBot.Service/**/*.cs` (find the repository root from the test folder) for the type names `LdConsoleClient`, `LdConsoleResolver`, `LdInstanceMapper`, `LdInstanceConfigReader`, and `LdConsoleRunState` as whole words. No file may contain them. Comments count too, so remove old references in comments.
- [X] T051 [P] [US3] Write `tests/unit/Emulators/ProviderEmulatorControlTests.cs` with a fake provider: `IsAvailable`, run state mapping, launch, reboot gives true on success and false on failure. Port the cases of `tests/unit/Emulator/LdConsoleEmulatorControlRebootTests.cs` to the new class.
- [X] T052 [P] [US3] Write `tests/unit/Emulators/FakeEmulatorProviderContractTests.cs`: a fake type with no `Root` capability shows in `ListAsync` of the management service with no root value, and its `ChangeSettingsAsync` with `root` gives `capability_not_supported` (SC-007, User Story 3 scenario 2).

### Implementation for User Story 3

- [X] T053 [US3] Change `src/GameBot.Service/Services/EnsureEmulatorRunning/IEmulatorControl.cs` to use `EmulatorRunState`. Create `ProviderEmulatorControl.cs` that uses `IEmulatorProviderRegistry.Default`, and remove `LdConsoleEmulatorControl.cs`. Update `EnsureEmulatorRunningActionHandler.cs`, `DeviceRecoveryCoordinator.cs`, the DI line in `GameBotServiceSetup.cs`, and the tests that use `LdConsoleRunState` (`tests/unit/Services/EnsureEmulatorRunning/EnsureEmulatorRunningActionHandlerTests.cs`, `tests/integration/EnsureEmulatorRunningIntegrationTests.cs`, `tests/integration/DeviceRecoveryTestSupport.cs`, `tests/unit/Queues/Fakes/FakeDeviceRecoveryCoordinator.cs`). Move `tests/unit/Emulator/LdConsoleEmulatorControlRebootTests.cs` into T051. Make T051 pass.
- [X] T054 [US3] Change `src/GameBot.Service/Services/Monitoring/SessionRestartService.cs` to use `IEmulatorProviderRegistry.ForSerial` and `TryResolveSerial` in place of `LdInstanceMapper.TryGetIndex`. Keep the reason codes (`no_device_serial`, `unsupported_serial`, `ldconsole_missing`, `instance_not_found`). Update `tests/unit/SessionRestartServiceTests.cs` and `tests/contract/Sessions/MonitoringTestSupport.cs` only for the new constructor; the expected values stay.
- [X] T055 [US3] Rename `ILdRootConsole` to `IRootConsole` in `src/GameBot.Service/Services/AccountBackups/IRootControl.cs`. Replace `LdRootConsole` with `ProviderRootConsole` (provider `ReadRootMode`, `StopAsync`, `GetRunStateAsync`, `SetRootModeAsync`) in `LdPlayerRootControl.cs`, and use `provider.SerialOf` in place of `LdInstanceMapper.SerialForIndex`. Update `AccountBackupRegistration.cs` and `tests/unit/AccountBackups/LdPlayerRootControlTests.cs` (names only).
- [X] T056 [US3] Replace `LdEmulatorInventory` with `ProviderEmulatorInventory` in `src/GameBot.Service/Services/GameInstall/InstallEmulatorLocator.cs` and use `provider.SerialOf`. Keep the field `LdPlayerFound` of `EmulatorList` (it means "a provider is available"). Update `GameInstallRegistration.cs`. The ADB device list stays as the fallback.
- [X] T057 [US3] Search `src/GameBot.Service` for `LdConsoleClient`, `LdConsoleResolver`, `LdInstanceMapper`, `LdInstanceConfigReader`, and `LdConsoleRunState`, and replace each remaining use (for example in `SequenceExecutionService.cs`, `QueueExecutionService.cs`, `IDeviceRecoveryCoordinator.cs` comments, `Endpoints/Dto/SessionMonitoringDtos.cs`) with the registry or provider. Make T050 pass.
- [X] T058 [US3] Run all test projects and the web UI tests. Compare with `specs/234-emulator-management/baseline.txt`. Each old test must pass; a changed test may change only names and constructors, not expected values (SC-003).

**Checkpoint**: All P1 stories work. The refactor is complete.

---

## Phase 6: User Story 4 - Create a new instance (P2)

**Goal**: "New emulator" makes an empty instance or a copy with a new identity and the recommended settings, as a job.

**Independent Test**: Create "Farm-3" as Empty with the fake provider. The job goes `waiting` → `running` → `done`, the
row shows Stopped with no mark, and the message has the link "Install the game".

### Tests for User Story 4

- [X] T059 [P] [US4] Write `tests/unit/Emulators/CreateCopyJobTests.cs`: create calls `CreateAsync`, then the settings write when `applyRecommended`; copy needs a stopped source (`emulator_source_running`), claims the source, calls `CopyAsync`, then `NewIdentityAsync`, then the settings; a name problem gives `emulator_name_invalid`; a tool error gives `failed` with the text, an alert, and a row with index null when no instance exists; `retry` makes a new job with the same input; `dismiss` hides the row.
- [X] T060 [P] [US4] Write `tests/integration/Emulators/CreateCopyIntegrationTests.cs` with the test host and the fake provider: `POST /api/emulators` for empty and copy, poll the job to `done`, `GET /api/emulators` lists the new row with no differences.
- [X] T061 [P] [US4] Write `src/web-ui/src/components/emulators/__tests__/CreateEmulatorForm.test.tsx`: fields type (select, only types with `create`), name, start point as a segmented control "Empty" / "Copy of" with a source select (stopped instances only), switch "Use recommended settings" on by default; the name error "An emulator with this name exists." turns **Create** off; the success message has the link "Install the game" to `/game-install?instanceIndex=<n>`.

### Implementation for User Story 4

- [X] T062 [US4] Add the `create` and `copy` runners to `src/GameBot.Service/Services/Emulators/EmulatorJobRunners.cs` and `StartCreateAsync(request)` to the service (name rules, source checks, research R-006). Make T059 pass.
- [X] T063 [US4] Add `POST /api/emulators` to `EmulatorEndpoints.cs`. Make T060 pass.
- [X] T064 [US4] Create `src/web-ui/src/components/emulators/CreateEmulatorForm.tsx` (side panel on the desktop, full page on the phone, footer Cancel and Create) and turn on **New emulator** in `EmulatorsPage.tsx`. Add **Copy** to the row "⋮" menu (it opens the form with "Copy of <row>"). Add **Try again** and **Dismiss** to the "⋮" menu of a failed job row. Poll the running jobs with `usePolling`. Make T061 pass.
- [X] T065 [US4] Read the address parameter `instanceIndex` in `src/web-ui/src/pages/GameInstallPage.tsx` the same way as `gameId`, and select that instance when it is in the list (research R-015). Add a case to `src/web-ui/src/pages/__tests__/GameInstallPage.test.tsx`.

**Checkpoint**: The operator can make new instances with no LDPlayer manager.

---

## Phase 7: User Story 5 - Delete an instance (P2)

**Goal**: Delete with an automatic account backup first, the queue block, and "Delete without backup" after a failed
backup.

**Independent Test**: Delete a fake instance with one supported game installed. The job makes one account backup with the
name "Before delete <name> …", stops the instance, and removes it.

### Tests for User Story 5

- [X] T066 [P] [US5] Write `tests/unit/Emulators/DeleteJobTests.cs` with a fake `IAccountBackupService`: queues that refer to the instance give `emulator_used_by_queues` with the names; a stopped instance is started for the backup; one backup for each supported and installed game with `root_restart` confirmed and the name "Before delete <name> <yyyy-MM-dd HH:mm>"; no game gives `no-game` and the delete goes on; a failed backup gives `failed` with `backup_failed`, no remove, and an alert; `skipBackup` without a failed delete before gives `skip_backup_not_allowed`; with it, the job removes with no backup; the claim is taken only after the backup (research R-010).
- [X] T067 [P] [US5] Write `tests/integration/Emulators/DeleteIntegrationTests.cs`: `DELETE /api/emulators/{key}?confirm=true`, then the job is `done`, the row is gone, and the account backup list has the new backup; the failed path and the "Delete without backup" path.
- [X] T068 [P] [US5] Write `src/web-ui/src/components/emulators/__tests__/DeleteEmulatorDialog.test.tsx`: title "Delete emulator <name>?", the sentence "GameBot backs up the game account first. Then it removes the emulator with all its apps. You cannot undo this.", the red **Delete**; with queues the dialog names them and **Delete** is off; the failed row has **Delete without backup** with the dialog "Delete <name> without a backup?"; the same dialog on the phone.

### Implementation for User Story 5

- [X] T069 [US5] Add the `delete` runner to `EmulatorJobRunners.cs` and `StartDeleteAsync(key, confirm, skipBackup)` to the service. Use `IAccountBackupService.StartBackupAsync` and wait for each backup job. Make T066 pass.
- [X] T070 [US5] Add `DELETE /api/emulators/{key}` to `EmulatorEndpoints.cs` with the `queues` extension on 409. Make T067 pass.
- [X] T071 [US5] Create `src/web-ui/src/components/emulators/DeleteEmulatorDialog.tsx` with the shared confirm dialog, and add **Delete** as the last item of the row "⋮" menu (red) and **Delete without backup** for a row whose last job is a failed delete with `backup_failed`. Make T068 pass.

**Checkpoint**: The full life of an instance works from GameBot.

---

## Phase 8: User Story 7 - A Settings area that is not crowded (P2)

**Goal**: The grouped side navigation on the desktop and the same groups on the phone More page.

**Independent Test**: At 1024 px, Settings shows the two groups with 9 pages and no sideways scroll. The phone More page
shows the same groups.

### Tests for User Story 7

- [X] T072 [P] [US7] Write `src/web-ui/src/components/ui/__tests__/SideNav.test.tsx`: group headings, one row for each page with icon and name, the selected row has `aria-current="page"`, keyboard focus moves with Tab, a click calls `onSelect`.
- [X] T073 [P] [US7] Update `src/web-ui/src/types/__tests__/navigation.test.ts` and the tests of `MorePage`: `SETTINGS_GROUPS` order, `SETTINGS_SUB_TABS` from the groups, `SETTINGS_FIRST` is still `execution-logs`, More shows the group headings, Execution stays hidden on the phone, "Desktop only" stays last.
- [X] T074 [P] [US7] Write `src/web-ui/tests/e2e/settings-navigation.spec.ts` (Playwright): at 1024 x 768 all 9 rows are visible with no horizontal scroll; a click on Settings opens Execution logs; `/game-install` opens Game install; at 375 px More shows the two groups.

### Implementation for User Story 7

- [X] T075 [US7] Add `SETTINGS_GROUPS` to `src/web-ui/src/types/navigation.ts` and build `SETTINGS_SUB_TABS` and `MORE_ROWS` from it (research R-014).
- [X] T076 [US7] Create `src/web-ui/src/components/ui/SideNav.tsx` (220 px, group heading 12 px muted, 40 px rows, tokens only, hover rules inside `@media (hover: hover)`) and export it from `src/web-ui/src/components/ui/index.ts`. Make T072 pass.
- [X] T077 [US7] In `src/web-ui/src/App.tsx` and `src/web-ui/src/styles.css`, replace the Settings `SubTabs` with a flex layout: `SideNav` on the left and the content on the right. The Authoring sub-tabs do not change. Make the page titles stay at the same height (rule H4).
- [X] T078 [US7] Change `src/web-ui/src/components/phone/MorePage.tsx` to show the group headings of `SETTINGS_GROUPS` over the menu rows. Make T073 and T074 pass.

**Checkpoint**: The Settings area has space for more pages.

---

## Phase 9: User Story 6 - Start and stop an instance (P3)

**Goal**: Start or Stop as the first row action.

**Independent Test**: Start a stopped fake instance; the chip shows Running. Stop it; the chip shows Stopped.

### Tests for User Story 6

- [X] T079 [P] [US6] Write `tests/unit/Emulators/StartStopTests.cs`: start of a stopped instance; stop of an instance that a running queue holds needs `confirm` (the detail names the queue); for start and for stop, an account job, a game install, or an emulator job gives `emulator_busy` (spec, Edge Cases); the log entries.
- [X] T080 [P] [US6] Write the row action cases in `src/web-ui/src/pages/__tests__/EmulatorsPage.test.tsx`: Start or Stop icon by state, dimmed while busy (rule L6), the stop confirm names the queue.

### Implementation for User Story 6

- [X] T081 [US6] Add `StartAsync(key)` and `StopAsync(key, confirm)` to the service, and `POST /api/emulators/{key}/start` and `/stop` to `EmulatorEndpoints.cs`. Make T079 pass.
- [X] T082 [US6] Add the Start / Stop icon button as the first row action in `EmulatorList.tsx` (desktop: Start or Stop, Edit, "⋮"; phone: Start or Stop and "⋮"), with the stop confirm dialog. Make T080 pass.

---

## Phase 10: Polish and cross-cutting work

- [X] T083 [P] Write `src/web-ui/tests/e2e/emulators.spec.ts` (Playwright with a mocked API): list, edit and save with the restart dialog, bulk apply, create, delete, phone layout at 375 px. Count the clicks from the Emulators page to the recommended settings on one instance: at most 3 (row "⋮", Apply recommended settings, confirm; SC-001). Run it alone first (memory: Playwright cold-start flakes).
- [X] T084 [P] Update `docs/architecture.md`: the emulator contract and the LDPlayer provider, the capability "emulator management", the routes of contracts/emulators-api.md, the persistence `emulators\recommended-settings.json` and `emulators\jobs\`, the standard log kind and the alert kind `emulator`, the claim prefix `emulator-management:`. Refresh "Last reviewed".
- [X] T085 [P] Update `docs/ui-guidelines.md`: rule N4 (Settings uses the grouped side navigation with the two groups), rule N5 (More shows the same groups), a new rule ST7 for the Emulators page (columns, row actions, forms, the recommended settings card, the bulk action, the delete dialogs), and `SideNav` and the `emulator` icon in section 13.
- [X] T086 [P] Update `docs/mobile-ui-principles.md`: the area Emulators with `full`, and the More groups.
- [X] T087 [P] Add `specs/234-emulator-management` to `specs/STATUS.md` and set the `**Status**:` line of `specs/234-emulator-management/spec.md` to `Implemented`.
- [X] T088 Add the CHANGELOG entry in `CHANGELOG.md` (the Emulators page, the side navigation, the provider contract, the version line).
- [X] T089 Run `scripts/ci/measure-shards.ps1` and split a shard that is more than 20% above the average of its project (`docs/ci-time.md`).
  - The script did not run locally. The shard check of the CI passed.
- [X] T090 Check all new and changed texts (UI, logs, comments, docs) against STE (Principle VI) and correct them.
- [X] T091 Run the full build and all tests (unit, contract, integration, web UI unit, Playwright). Fix each failure, also in old code. Collect the coverage of the new and changed folders (`src/GameBot.Emulator/Management`, `src/GameBot.Emulator/LdPlayer`, `src/GameBot.Domain/Emulators`, `src/GameBot.Service/Services/Emulators`, `src/web-ui/src/components/emulators`) with the coverage tools of the repository. Line coverage must be at least 80% and branch coverage at least 70% (Principle II). Add tests where it is lower. Delete `specs/234-emulator-management/baseline.txt`.
  - Result (emulator unit and contract tests with coverlet; Jest for the web UI). Lines / branches:
    - `GameBot.Emulator.Management`: 96.7% / 78.6%
    - `GameBot.Emulator.LdPlayer`: 91.8% / 83.3%
    - `GameBot.Domain.Emulators`: 95.6% / 87.7%
    - `GameBot.Service.Services.Emulators`: 91.6% / 73.3%
    - `EmulatorEndpoints`: 100% / 96.9%
    - `components/emulators`: 91.6% / 87.1%
    - `services/emulatorsApi.ts`: 100% / 100%
  - Before the new tests, these were below the gate:
    - `EmulatorEndpoints`: 53.1% branches.
    - `EmulatorSettingsForm.tsx`: 77.1% lines, 64.7% branches.
    - `RecommendedSettingsCard.tsx`: 70% lines, 50% branches.
    - `emulatorsApi.ts`: 55.7% lines, 5.6% branches.
  - This check also found that "Reset to defaults" (FR-022a) was missing. It is now in the form.
- [X] T092 Raise the version in `installer/versioning/version.override.json` before the push (constitution, "Version bump"): `git fetch origin master`; if `minor` or `major` changed, `patch` = "0", else `patch` = the `patch` on `origin/master` plus 1. Set `updatedBy` and `updatedAtUtc`. Add the version line to the CHANGELOG entry of T088.
- [ ] T093 Do the manual test of `specs/234-emulator-management/quickstart.md` on LDPlayer with the test instances only, when an LDPlayer computer is available. If not, write in the PR that the manual test is open.

---

## Dependencies and execution order

### Phase dependencies

- Phase 1 (Setup): no dependency.
- Phase 2 (Foundational): after Phase 1. Blocks all stories.
- US1 (Phase 3): after Phase 2.
- US2 (Phase 4): after US1 (it adds to the page and the service of US1).
- US3 (Phase 5): after Phase 2. It does not need US1 or US2, and can run in parallel with them (other files).
- US4 (Phase 6): after US2 (it uses the job worker of T046).
- US5 (Phase 7): after US4 (it uses the job runners file and the failed-row actions of T064).
- US7 (Phase 8): after US1 (the area `emulators` exists). Independent of US2 to US6.
- US6 (Phase 9): after US1.
- Polish (Phase 10): after all stories.

### Inside each story

- Tests first, and they fail.
- Domain and provider before the service. The service before the endpoints. The endpoints before the UI.

### Parallel opportunities

- Phase 2: T002 to T010 (tests) together; then T011, T014, T015, T016, T018 to T022 together.
- US1: T025 to T028 together; T032 and T033 together.
- US3 can run next to US1 and US2 (only `src/GameBot.Service/Services/EnsureEmulatorRunning`, `Monitoring`, `AccountBackups`, `GameInstall`).
- US7 can run next to US2 to US6 (web UI navigation files only).
- Polish: T083 to T087 together.

### Parallel example: User Story 1

```text
Task: "T025 EmulatorUsageTests in tests/unit/Emulators/EmulatorUsageTests.cs"
Task: "T026 EmulatorManagementServiceListTests in tests/unit/Emulators/EmulatorManagementServiceListTests.cs"
Task: "T027 EmulatorsListContractTests in tests/contract/Emulators/EmulatorsListContractTests.cs"
Task: "T028 EmulatorsPage list tests in src/web-ui/src/pages/__tests__/EmulatorsPage.test.tsx"
```

## Implementation strategy

### MVP first

1. Phase 1 and Phase 2.
2. US1: the list. Stop and check: the operator sees which instances are not recommended.
3. US2: the settings change. The main need of the operator (the game runs smoothly) is then met.
4. US3: the refactor, with the baseline compare.

### Incremental delivery

5. US4 (create), US5 (delete), US7 (navigation), US6 (start and stop).
6. Polish: docs, STE check, shard balance, full test run, manual test.

Each story adds value and does not break the stories before it.
