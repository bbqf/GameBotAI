# Implementation Plan: Discard a fully transparent emulator capture and capture again (B-052)

**Branch**: `232-transparent-capture-retry` | **Date**: 2026-12-15 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/232-transparent-capture-retry/spec.md`

## Summary

Sometimes an emulator gives a fully transparent screenshot (each pixel has the alpha value 0). Each image check on it scores 0, so waits time out and recovery steps press BACK on a correct screen (issue #462).

The capture loop of each session decodes each capture already. After the decode, the loop checks the pixels with a new `TransparentFrameDetector`. A transparent capture does not become the current frame. The loop counts it in a `TransparentCaptureState` and writes one service log message at the start and one at the end of a period. Thus no reader of the loop (steps, triggers, detections, endpoints) gets a transparent frame (research R-001 to R-004, R-008).

The frame gate of a run (`FrameReadScope`, features 197 and 223) gets the transparent state. When no admissible normal frame exists and a transparent capture is the newest capture, the gate waits up to `TransparentWaitMs` (default 10 s). After the limit, the step fails with a message that starts with `capture_transparent:`, and it reports no score. A wait step keeps its own timeout (R-005, R-006).

Each step record gets `transparentCaptureCount`, `transparentWaitMs`, and `captureEvent = capture_transparent` when transparent captures occurred (R-007). The screenshot endpoint gets the header `X-Capture-Transparent` and a 503 `capture_transparent` answer. The direct capture paths capture again (R-009).

## Technical Context

**Language/Version**: C# (LangVersion preview), .NET 9 (`net9.0`)
**Primary Dependencies**: ASP.NET Core minimal APIs, `System.Drawing.Common` (already used by the capture loop), `Microsoft.Extensions.Logging` source generators. No new NuGet package.
**Storage**: None new. The step attributes go into the existing execution log records.
**Testing**: xUnit in `tests/unit/GameBot.UnitTests.csproj`, `tests/integration/GameBot.IntegrationTests.csproj`, and `tests/contract/GameBot.ContractTests.csproj`. Test PNGs are made in memory (540 x 960, `Format32bppArgb`). A fake `IAdbScreenCaptureProvider` and a fake `TimeProvider`.
**Target Platform**: Windows 10/11 (the service and the capture loop are `[SupportedOSPlatform("windows")]`)
**Project Type**: Web service (no web UI change)
**Performance Goals**: The transparent check adds not more than 5 ms to each capture of a 540 x 960 frame (FR-014, SC-006). A normal frame exits the check at the first opaque pixel. The scan of a transparent frame reads 518 400 alpha bytes, approximately 1 ms. No new allocation for each capture except the `TransparentCaptureState` record on a state change.
**Constraints**: No change to the scoring of frames that are not fully transparent (FR-013). No change to the timeout of a wait step. No change to the stale repeat rule (feature 197) or to the idle pause (feature 229). The transparent wait is clamped to 0..60000 ms.
**Scale/Scope**: One to ten sessions. The capture interval is 500 ms by default.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature does not change the web UI. A phone support level does not apply.

| Principle / gate | Status | Note |
|---|---|---|
| I. Code quality | Pass | Small new types in existing projects. No new package. XML comments on all new public members. Method names in CamelCase, no underscores. |
| II. Testing | Pass | A failing test that reproduces the bug comes first (a transparent capture in the loop gives a score of 0 today). Unit tests: detector, loop, state, options, frame gate, condition path, wait step. Integration tests: screenshot endpoint, session snapshot, execution log fields. Contract test: the new header and the 503 body. |
| III. UX consistency | Pass | The 503 answer has a code and a remediation hint, the same form as the existing errors. The step message has the same form as `stale_frame:`. |
| IV. Performance | Pass | The plan declares the goal above. The capture loop is a hot path: a unit test measures the check on a transparent 540 x 960 frame, and the perf note goes into the PR. |
| V. Living documentation | Pass | `docs/architecture.md` (capture loop, frame gate, screenshot headers, configuration, step log fields, with a new "Last reviewed" date), `specs/STATUS.md`, the Swagger text of the screenshot endpoint and of the step attributes, and `CHANGELOG.md` in the same PR. |
| VI. STE | Pass | All artifacts, comments, and log and error texts use STE. |
| Version bump | Pass | Raise the patch number before the PR. |
| Shard balance | Check | Measure the shards with `scripts/ci/measure-shards.ps1` after the change, and split a shard that is more than 20% above the average. |

**Post-design re-check**: Pass. The design uses the existing capture loop, the existing frame gate, the existing `StaleFrame` failure kind, and the existing step record path. No new project and no new package.

## Project Structure

### Documentation (this feature)

```text
specs/232-transparent-capture-retry/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   └── transparent-capture.md
├── checklists/
│   └── requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/GameBot.Domain/Sessions/
├── TransparentFrameDetector.cs          # new: IsFullyTransparent(Bitmap), IsFullyTransparentPng(byte[]) (R-002)
├── TransparentCaptureState.cs           # new: TotalCount, CountSinceFrame, FirstAt, LastAt (R-003)
├── DeviceLivenessOptions.cs             # changed: TransparentWaitMs, Normalized() clamp (R-010)
└── FrameReadScope.cs                    # changed: transparent state, wait sum, TakeStepTransparency, message (R-005)

src/GameBot.Domain/Services/
├── SequenceRunner.cs                    # changed: StepResult fields, Record() takes the step data, wait step staleReason (R-006, R-007)
└── SequenceStepConditionEvaluator.cs    # changed only if needed: the message comes from FrameReadScope.StaleMessage()

src/GameBot.Emulator/Session/
└── BackgroundScreenCaptureService.cs    # changed: check after decode, state, GetTransparentState, log 5009 and 5010 (R-001, R-004, R-008)

src/GameBot.Service/Services/SequenceExecution/
└── SequenceExecutionService.cs          # changed: scope with transparent state, WaitForFreshFrameAsync, step attributes (R-005, R-007)

src/GameBot.Service/Services/Liveness/
├── TransparentCaptureRetry.cs           # new: direct capture with retry (R-009)
└── CaptureHeaders.cs                    # changed: X-Capture-Transparent, ExposedHeaders

src/GameBot.Service/Endpoints/
├── EmulatorImageEndpoints.cs            # changed: header, wait for a frame, 503 capture_transparent, direct retry
├── SessionsEndpoints.cs                 # changed: snapshot retry, 503 capture_transparent
└── ExecutionLogsEndpoints.cs            # changed: map the new step attributes

src/GameBot.Service/Services/ExecutionLog/ExecutionLogService.cs   # changed: read the new attributes
src/GameBot.Service/Models/ExecutionLogs.cs                        # changed: DTO fields
src/GameBot.Service/Swagger/SwaggerConfig.cs                       # changed: header and step attribute docs

tests/unit/                              # new tests: detector, loop, state, options, frame gate, condition, wait step
tests/integration/                       # new tests: screenshot endpoint, snapshot, execution log fields
tests/contract/                          # new test: header and 503 body

docs/architecture.md                     # changed
specs/STATUS.md                          # changed
CHANGELOG.md                             # changed
installer/versioning/version.override.json   # changed (version bump in phase 2)
```

**Structure Decision**: The change stays in the existing projects `GameBot.Domain`, `GameBot.Emulator`, and `GameBot.Service`, and in the existing test projects. No web UI change.

## Complexity Tracking

No constitution violations. This section is empty.
