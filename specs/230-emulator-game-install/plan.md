# Implementation Plan: Install a Game into the Android Emulator

**Branch**: `230-emulator-game-install` | **Date**: 2026-12-14 (rewritten for the frame requirements) | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/230-emulator-game-install/spec.md`

## Summary

A player with no technical knowledge can install a game on an LDPlayer emulator from a wizard. The main path uses the Play Store app on the emulator. When no Google account is signed in, the wizard shows the live emulator screen, asks the user to sign in, and continues by itself. The Play Store then updates the game. The fallback "Install without Google" downloads the newest file from APKPure and checks its certificate against trusted fingerprints from a gamepack with a valid signature or from the configured catalog. When no trusted fingerprint is available, or when the fingerprint does not agree, the wizard shows a danger warning, and the user can install anyway with an explicit risk acceptance. A closed "Advanced" part keeps the package folder and the saved sources.

The clarification of 2026-12-14 added four rules: only gamepacks with a valid signature or from the catalog give trusted fingerprints; the wizard lists all LDPlayer instances and starts a stopped one; the wizard offers the catalog gamepack before an install with no trusted fingerprint; one run can install on more than one emulator, one after another, with one shared download.

The plan has eight parts:

1. A package reader in C# reads the package name, the versions, the minimum Android version, the processor types, and the certificate fingerprints of `.apk` files, and extracts `.apkm` and `.xapk` archives. It needs no Android tools (research R-001, R-003).
2. An install run has one job for each selected LDPlayer instance, and starts them one after another. A busy emulator fails only its own job. Each successful job writes an installed game record, which the wizard uses for the source and the **Update** action. A job starts a stopped instance with the existing start function, claims the device, runs the source, checks the files, runs `adb install` or `adb install-multiple`, maps the Android errors to codes with simple user sentences, and removes the temporary files (R-002, R-007, R-008).
3. The Google Play runner checks for the Play Store and the account, waits for the sign-in, opens the page of the game, taps the install button, and monitors the screen and the package (R-004). A screen endpoint gives the live emulator picture (R-005).
4. The APKPure runner downloads the newest file by the package name (R-011).
5. Gamepacks get an optional `games` member with trusted fingerprints. A gamepack apply writes them to a trusted certificate store with the signature status and the origin. The catalog index gets an optional `gamePackages` member, thus the wizard can offer the catalog gamepack (R-012).
6. The certificate check, the danger warning, and the manual override with an explicit risk acceptance (R-013).
7. Advanced: the package folder and the saved sources (R-006).
8. The web UI area "Game install" with the wizard and full phone support, and an "Install" action on the Games page (R-009).

## Technical Context

**Language/Version**: C# (LangVersion preview), .NET 9 (`net9.0`); TypeScript and React for the web UI
**Primary Dependencies**: ASP.NET Core minimal APIs, `System.Text.Json`, `System.IO.Compression`, `System.Security.Cryptography.X509Certificates`, `System.Text.RegularExpressions`, the shared `HttpClient` factory, ADB. No new NuGet or npm package.
**Storage**: JSON files in the data folder: `installs\jobs\<jobId>.json`, `installs\runs\<runId>.json`, `installs\installed-games.json`, `config\trusted-game-certificates.json`, `config\install-sources.json`. Temporary files in `installs\tmp\<jobId>\`, and the shared download of a run in `installs\tmp\run-<runId>\`. Package files in `GAMEBOT_PACKAGES_DIR` (default `<data>\packages`). The gamepack file format gets one optional member.
**Testing**: xUnit (`tests/unit`, `tests/integration`, `tests/contract`); Vitest and Playwright for the web UI
**Target Platform**: Windows 10/11, the service runs as a user process; LDPlayer with the Play Store, through ADB
**Project Type**: Web service with a web UI
**Performance Goals**: The wizard status in less than 3 s. The sign-in request in less than 30 s, and the continuation less than 10 s after the sign-in (SC-002). The live screen at 1 frame each second. The package reader reads less than 1 MB of each file. The job state poll in less than 200 ms.
**Constraints**: No Google credential in the service. No install with a certificate warning without an explicit risk acceptance. Downloads only from APKPure hosts or from saved HTTPS sources. Files and archives up to 4 GB, with streams only. Not more than one install on each emulator at one time.
**Scale/Scope**: One to three emulators. One game package of 0.5 to 2 GB. One install for each emulator, then a few updates.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature adds the web UI area "Game install" with the phone support level `full`. The page follows docs/mobile-ui-principles.md: one column at 375 px, controls of at least 44 px, no horizontal scroll, and `usePolling` for the job state and the live screen. The "Install" action on the Games page is in Authoring, which stays `desktop-only`.

| Principle / gate | Status | Note |
|---|---|---|
| I. Code quality | Pass | New small types in the existing projects. No new package. XML comments on all public types. Path checks (zip slip, folder escape), host list for downloads, and the explicit risk acceptance. |
| II. Testing | Pass | Unit tests: manifest parser, signing block reader, archive extractor, install output map, Play Store screen parser, account parser, APKPure answer parser, certificate check, trusted certificate store, gamepack `games` validation, catalog `gamePackages` and the gamepack offer, job store, run store and runs, installed game record store, LDPlayer instance list and start, Play Store language error, job service. Integration tests: each source with fakes, and a run on two emulators. Contract tests: the new API. Web UI tests: the wizard, the warning, and the phone layout. Test packages are built in memory (R-010). |
| III. UX consistency | Pass | Each error has a code, a simple user sentence, fix steps, and buttons. Technical text is in a closed "Details" part. The API uses the existing problem details format. |
| IV. Performance | Pass | The plan declares the goals above. The install is not a hot path. |
| V. Living documentation | Pass | `docs/architecture.md` (capability, API, persistence, setting, gamepack member, device claim), `docs/mobile-ui-principles.md` (new area), the gamepack format document, `specs/STATUS.md`, and the CHANGELOG in the same PR. |
| VI. STE | Pass | All artifacts use STE. The wizard texts use simple STE words. |
| Version bump | Pass | Raise the patch number before the PR. |
| Shard balance | Check | Measure the shards with `scripts/ci/measure-shards.ps1` after the change. |

**Post-design re-check**: Pass. No new project, no new package. The design uses the existing device claim registry, the standard log, the ADB client, the gamepack signature check, and the gamepack apply.

## Project Structure

### Documentation (this feature)

```text
specs/230-emulator-game-install/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   └── game-install-api.md
├── checklists/
│   └── requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/GameBot.Domain/Installs/
├── InstallJob.cs                       # new: job, states, source types, CertificateCheck, RiskAcceptance
├── InstallRun.cs                       # new: run of one or more jobs, shared file, shared decisions, summary
├── InstalledGameRecord.cs              # new: last successful install for each serial and package
├── FileInstalledGameStore.cs           # new: installs\installed-games.json (not removed with old jobs)
├── InstallErrorCodes.cs                # new: codes, user sentences, fix steps, buttons
├── IInstallJobStore.cs                 # new
├── FileInstallJobStore.cs              # new: installs\jobs\*.json and installs\runs\*.json, keeps 100, marks interrupted
├── TrustedGameCertificate.cs           # new
├── ITrustedGameCertificateStore.cs     # new
├── FileTrustedGameCertificateStore.cs  # new: config\trusted-game-certificates.json, origin, trust rule
├── CertificateTrustEvaluator.cs        # new: file fingerprint + trusted list -> CertificateCheck
├── InstallSource.cs                    # new: saved source + validation
├── IInstallSourceRepository.cs         # new
└── FileInstallSourceRepository.cs      # new: config\install-sources.json

src/GameBot.Domain/Gamepacks/
├── GamepackFile.cs                     # changed: optional member Games (GamepackGameEntry)
├── GamepackFileSerializer.cs           # changed: read and check the member
├── GamepackApplier.cs (or GamepackService.cs)   # changed: write the trusted certificates with the origin after each apply
└── Catalog/GamepackCatalogIndexParser.cs        # changed: optional member gamePackages

src/GameBot.Domain/Logging/StandardLogModels.cs   # changed: StandardLogKinds.Install

src/GameBot.Emulator/Packages/
├── PackageInfo.cs                      # new
├── BinaryXmlManifestReader.cs          # new
├── ApkSigningBlockReader.cs            # new: v3, v2, v1, SHA-256 and SHA-1
├── ApkReader.cs                        # new
├── PackageArchiveExtractor.cs          # new: .apkm/.xapk, zip slip check, expansions
└── AdbInstallOutputParser.cs           # new

src/GameBot.Emulator/PlayStore/
├── PlayStoreScreenParser.cs            # new: uiautomator XML -> state
├── PlayStoreScreenState.cs             # new
└── AccountListParser.cs                # new: dumpsys account -> has Google account

src/GameBot.Emulator/ApkPure/
├── ApkPureApi.cs                       # new: constants (URL, headers, regex, host list)
└── ApkPureAnswerParser.cs              # new: answer -> download address, kind, version

src/GameBot.Emulator/Adb/AdbClient.cs   # changed: InstallPackagesAsync (with installer), PushFileAsync, ShellAsync
src/GameBot.Emulator/Adb/LdConsoleClient.cs   # changed: ListInstancesAsync, ParseList2
src/GameBot.Emulator/Adb/LdInstanceMapper.cs  # changed: SerialForIndex
src/GameBot.Emulator/Session/BackgroundScreenCaptureService.cs   # changed: HasActivity(sessionId)

src/GameBot.Service/Services/GameInstall/
├── IGameInstallService.cs              # new
├── GameInstallService.cs               # new: runs, start, cancel, accept risk, gamepack decision, get, list, status
├── InstallEmulatorLocator.cs           # new: LDPlayer instance list, start of a stopped instance (feature 070)
├── CatalogGamepackOffer.cs             # new: find and install the catalog gamepack of a package
├── InstallJobContext.cs                # new: state changes, result, wait for a decision
├── IInstallSourceRunner.cs             # new
├── PackageVerifyAndInstall.cs          # new: shared checks, certificate check, risk wait, adb install, expansions
├── PlayStoreInstaller.cs               # new: R-004
├── ApkPureInstaller.cs                 # new: R-011
├── LocalPackageInstaller.cs            # new: package folder
├── SavedSourceInstaller.cs             # new: R-006 saved sources
├── PackageFolderService.cs             # new
├── IDeviceInstallShell.cs              # new
└── AdbDeviceInstallShell.cs            # new

src/GameBot.Service/Endpoints/GameInstallEndpoints.cs   # new: contracts/game-install-api.md
src/GameBot.Service/ApiRoutes.cs                        # changed
src/GameBot.Service/GameBotServiceSetup.cs              # changed: DI, start clean-up, named HttpClient
src/GameBot.Service/Services/ConfigSnapshotService.cs   # changed: GAMEBOT_PACKAGES_DIR
src/GameBot.Service/Swagger/SwaggerConfig.cs            # changed

src/web-ui/src/
├── pages/GameInstallPage.tsx           # new: wizard, warning, Advanced, last installs
├── pages/GameInstallPage.css           # new
├── components/gameInstall/             # new: WizardStart, InstallResult, SignInStep, GamepackOffer, RiskWarning, AdvancedPanel, InstallHistory
├── services/gameInstallApi.ts          # new
├── pages/GamesPage.tsx                 # changed: "Install" action
├── types/navigation.ts                 # changed: area game-install (phone: full)
└── routes/index.tsx                    # changed

tests/unit/Packages/                    # readers, extractor, output parser, TestPackageBuilder
tests/unit/PlayStore/                   # screen parser, account parser
tests/unit/ApkPure/                     # answer parser
tests/unit/GameInstall/                 # job store, job service, verify and install, certificate check, runners
tests/unit/Gamepacks/                   # games member, trusted certificate write
tests/integration/GameInstall/          # each source end to end with fakes
tests/contract/GameInstallContractTests.cs
tests/contract/GameInstallSourcesContractTests.cs
tests/TestAssets/playstore/*.xml        # uiautomator dumps
tests/TestAssets/apkpure/*.bin          # saved API answers
src/web-ui/src/pages/__tests__/GameInstallPage.test.tsx
src/web-ui/tests/e2e/game-install.spec.ts
```

**Structure Decision**: The feature uses the three existing projects. File formats and text parsers go to `GameBot.Emulator`. Records, stores, and the trust rule go to `GameBot.Domain`. The jobs, the runners, and the API go to `GameBot.Service`. The web UI gets one new area and one action on the Games page.

## Complexity Tracking

No constitution violation needs a justification.
