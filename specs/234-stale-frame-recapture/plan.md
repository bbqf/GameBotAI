# Implementation Plan: When the frame is stale, get a new capture. Do not fail the step at once (B-053)

**Branch**: `234-stale-frame-recapture` | **Date**: 2026-12-15 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/234-stale-frame-recapture/spec.md`

## Summary

A screen leaf of a step condition (`imageVisible`, `ocrText`) fails with `stale_frame` when the frame gate refuses the frame and no new frame comes in the effective frame age limit (5 s by default). The gate waits only passively and does not ask for a new capture, and the trace does not show the wait (issue #465, research R-001).

The fix keeps the gate rule. It changes the wait of the gate:
- At the first refused poll of a check, the gate requests a new capture from the capture loop of the session. The loop ends its interval delay and captures at once, with one capture for each device as before (R-002).
- The wait limit of a check becomes `max(effective frame age limit, StaleFrameWaitMs)`. `StaleFrameWaitMs` is a new option, default 10000 ms, range 0..60000 (R-003).
- All waits of one check share one budget. When the frame read is unusable after the read and time is left, the leaf waits and reads again (R-004). With no frame and an active capture loop, the leaf also waits (R-005).
- The operand result gets `frameWaitMs` and `frameWaitLimitMs` when the leaf waited, and the `stale_frame:` message tells the wait, the limit, and a remediation hint (R-006).
- The frame scope is ambient for the full run, so step conditions, If and Break conditions, and loop conditions all get the same wait (R-007). Wait steps and triggers do not change.
- Features 197, 223, and 232 get "iterated by 234" in their Status (Constitution Principle V).

## Technical Context

**Language/Version**: C# (LangVersion preview), .NET 9 (`net9.0`)
**Primary Dependencies**: ASP.NET Core minimal APIs, `Microsoft.Extensions.Options`. No new NuGet package.
**Storage**: None new. The operand results go into the existing execution log records as dictionary keys.
**Testing**: xUnit in `tests/unit/GameBot.UnitTests.csproj` (frame gate, evaluator, capture loop, options) and `tests/integration/GameBot.IntegrationTests.csproj` (execution log trace). A fake `TimeProvider` and the existing frame source seam of `WaitForFreshFrameAsync`. A fake `IAdbScreenCaptureProvider` for the capture loop.
**Target Platform**: Windows 10/11 (the capture loop and the frame gate are `[SupportedOSPlatform("windows")]`)
**Project Type**: Web service (no web UI change)
**Performance Goals**: In the normal case (an admissible frame at the first poll) the check does no new work except one clock read. After a capture request, the next capture starts within 100 ms when no capture is in progress (SC-005). A capture request adds no allocation (one semaphore release).
**Constraints**: The gate rule does not change (FR-001). One unfinished capture for each device (feature 121). The idle pause (feature 229), the stale repeat rule (feature 197), and the transparent rule (feature 232) do not change. Wait steps, triggers, and the screenshot endpoint do not change (FR-011).
**Scale/Scope**: One to ten sessions. Capture interval 500 ms by default.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature does not change the web UI. A phone support level does not apply.

| Principle / gate | Status | Note |
|---|---|---|
| I. Code quality | Pass | Small changes in existing types. No new package. XML comments on all new public members. Method names in CamelCase, no underscores. |
| II. Testing | Pass | A failing test that reproduces the bug comes first (a frame before the end of the previous step and a new frame after 7 s fails today). Unit tests: options, frame gate wait, capture request, evaluator (image and OCR), message, trace fields, cancel. Integration test: the operand result in the execution log. |
| III. UX consistency | Pass | The failure text keeps the `stale_frame:` prefix and adds the wait in the same form as the other limits. |
| IV. Performance | Pass | The plan declares the goals above. The capture loop is a hot path: a unit test measures the start of the capture after a request (SC-005). |
| V. Living documentation | Pass | `docs/architecture.md` (configuration list, "Frame freshness" section, condition trace fields, with a new "Last reviewed" date), the Swagger text of the device liveness options and of the operand result, `specs/STATUS.md`, and `CHANGELOG.md` in the same PR. |
| VI. STE | Pass | All artifacts, comments, and log and error texts use STE. |
| Version bump | Pass | Raise the patch number before the PR (phase 2). |
| Shard balance | Check | Measure the shards with `scripts/ci/measure-shards.ps1` after the change, and split a shard that is more than 20% above the average. |

**Post-design re-check**: Pass. The design uses the existing frame gate, the existing wait delegate, the existing `StaleFrame` failure kind, and the existing operand result dictionary. No new project, no new package, no new endpoint.

## Project Structure

### Documentation (this feature)

```text
specs/234-stale-frame-recapture/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   └── stale-frame-wait.md
├── checklists/
│   └── requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/GameBot.Domain/Sessions/
├── DeviceLivenessOptions.cs             # changed: StaleFrameWaitMs, constants, Normalized() clamp (R-003)
└── FrameReadScope.cs                    # changed: requestCapture, StaleFrameWaitMs, BeginCheck, wait sum, WaitLimitMs, message suffix (R-003, R-004, R-006)

src/GameBot.Domain/Services/
├── SequenceStepConditionEvaluator.cs    # changed: BeginCheck, wait-read loop in CheckImageAsync and EvaluateOcrTextAsync, log line waitMs (R-004, R-006)
└── ConditionOperandTraceScope.cs        # changed: frameWaitMs and frameWaitLimitMs in AddImage and AddOcr (R-006)

src/GameBot.Emulator/Session/
└── BackgroundScreenCaptureService.cs    # changed: RequestCapture on the service and on SessionCaptureLoop, interruptible interval delay (R-002)

src/GameBot.Service/Services/SequenceExecution/
└── SequenceExecutionService.cs          # changed: scope gets requestCapture and StaleFrameWaitMs; WaitForFreshFrameAsync uses the check budget, requests a capture, waits on no frame with a loop (R-002 to R-005)

src/GameBot.Service/Swagger/
├── DeviceLivenessSchemaFilter.cs        # changed: StaleFrameWaitMs text
└── SwaggerConfig.cs                     # changed: operand result keys text (if the keys are described there)

tests/unit/                              # new tests: StaleFrameWait*, CaptureRequest*, options, evaluator
tests/integration/                       # new test: operand result in the execution log

docs/architecture.md                     # changed
specs/STATUS.md                          # changed
CHANGELOG.md                             # changed
installer/versioning/version.override.json   # changed (version bump in phase 2)
```

**Structure Decision**: The change stays in the existing projects `GameBot.Domain`, `GameBot.Emulator`, and `GameBot.Service`, and in the existing test projects. No web UI change.

## Complexity Tracking

No constitution violations. This section is empty.
