# Implementation Plan: Keep the queue resume state on a watchdog restart and on a service stop

**Branch**: `237-keep-queue-state-on-restart` | **Date**: 2026-12-19 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/237-keep-queue-state-on-restart/spec.md`

## Summary

Two defects make a queue lose its resume state (feature 226):

1. A device-watchdog restart deletes the state file two times: at the end of the old run (the service does not stop, so `FinishResumeStateAsync` deletes the file) and at the start of the new run (`WatchdogRestart` acts as `Manual`). The fix: a run that ends with `StoppedByWatchdog` saves one last time and keeps the file. A run that starts in `WatchdogRestart` mode reads the state as a `Resume` run does.
2. A service stop does not wait for the queue runs. `Program.cs` disposes the app right after `WaitForShutdownAsync`, and the runs are `Task.Run` tasks that no host waits for. The fix: a new hosted service `QueueShutdownService`. Its `StopAsync` cancels each registered run and waits for its run task, until the host shutdown token cancels (the host shutdown time limit, 30 s).

## Technical Context

**Language/Version**: C# 13 / .NET 9 (`src/GameBot.Service`)
**Primary Dependencies**: ASP.NET Core generic host (`IHostedService`, `IHostApplicationLifetime`), source-generated logs, `TimeProvider`
**Storage**: Current files `data/queue-resume-state/<queueId>.json` (feature 226) and `data/queue-run-state.json` (feature 098). No format change.
**Testing**: xUnit + FluentAssertions (`tests/unit`), `FakeTimeProvider`, the current `FakeLifetime` and the in-memory resume store of `QueueExecutionServiceResumeTests`
**Target Platform**: Windows host of the bot (LDPlayer emulators)
**Project Type**: Web service (backend only, no web UI change)
**Performance Goals**: No hot-path change. The service stop waits at most the host shutdown time limit (30 s default).
**Constraints**: No change to the watchdog probe, strikes, or cooldown. No change to the manual start (feature 226 FR-007b). The queue-execution graph must stay lazy when no queue runs (FR-009).
**Scale/Scope**: 4 to 10 queues for each host.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart, tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature does not change the web UI. No phone support level applies.

| Gate | Status | Note |
|------|--------|------|
| I. Code quality | PASS | Small changes in `QueueExecutionService`; one new small hosted service; one new registry method. New members get XML docs. No new dependencies. |
| II. Testing | PASS | Tests that fail before the fix come first: a watchdog restart keeps a done once-per-run entry done; the old watchdog run keeps the file; the shutdown service waits for the runs and keeps the state. All use fakes, no real waits. |
| III. UX consistency | PASS | The log texts keep the current style. The resume log events get the start mode. |
| IV. Performance | PASS | No hot path. The stop wait is bounded by the host time limit. |
| V. Living documentation | PASS | Update `docs/architecture.md` (resume state on a watchdog restart, service stop wait) and its "Last reviewed" date. Add the spec to `specs/STATUS.md`. Add a CHANGELOG entry. |
| VI. STE | PASS | All new text in STE. |
| Version bump | PASS | Phase 2 raises `patch` in `installer/versioning/version.override.json` before the push. |

## Project Structure

### Documentation (this feature)

```text
specs/237-keep-queue-state-on-restart/
├── plan.md              # This file
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/
│   └── resume-and-shutdown.md   # Start modes, file rules, log contract
├── checklists/
│   └── requirements.md
└── tasks.md             # Phase 2 output (/speckit-tasks)
```

### Source Code (repository root)

```text
src/GameBot.Service/
├── GameBotServiceSetup.cs                         # register QueueShutdownService as the LAST hosted service
├── Hosted/QueueShutdownService.cs                 # NEW: waits for the queue runs at service stop (logs 7320, 7321)
└── Services/QueueExecution/
    ├── QueueStartMode.cs                          # doc text of WatchdogRestart (reads the resume state)
    ├── IQueueRunRegistry.cs / QueueRunRegistry.cs # + Snapshot()
    ├── IQueueExecutionService.cs                  # + StopAllForShutdownAsync(CancellationToken)
    └── QueueExecutionService.cs                   # ReadsSavedState(mode); FinishResumeStateAsync(queueId, writer, reason); mode in resume logs

tests/unit/
├── Queues/QueueExecutionServiceResumeTests.cs     # watchdog restart keeps and reads the state; manual start unchanged
├── Queues/QueueExecutionServiceShutdownTests.cs   # NEW: StopAllForShutdownAsync
├── Hosted/QueueShutdownServiceTests.cs            # NEW (or under Queues/): lazy, waits, time limit, logs
└── fakes of IQueueExecutionService (5 files)      # + StopAllForShutdownAsync

docs/architecture.md, specs/STATUS.md, CHANGELOG.md
```

The five fakes of `IQueueExecutionService`: `tests/unit/Updates/UpdateQueueStopperTests.cs`, `tests/integration/Updates/UpdateFlowIntegrationTests.cs`, `tests/unit/Queues/QueueDeviceWatchdogServiceTests.cs`, `tests/unit/Queues/QueueResumeOnStartupServiceTests.cs`, `tests/contract/Queues/QueueRunNextApiContractTests.cs`.

**Structure Decision**: Backend only. The change stays in the queue execution service, the run registry, and one new hosted service. No API, storage format, or UI change.

## Design

### D1. Which start modes read the saved state

- Add `private static bool ReadsSavedState(QueueStartMode mode) => mode is QueueStartMode.Resume or QueueStartMode.WatchdogRestart;` in `QueueExecutionService`.
- At the start delete (now `if (mode != QueueStartMode.Resume && _resumeState is not null)`): use `!ReadsSavedState(mode)`. So only `Manual` deletes the file (FR-004).
- At the load (now `mode == QueueStartMode.Resume && _resumeState is not null`) and at the restore branch (`if (mode == QueueStartMode.Resume)`): use `ReadsSavedState(mode)`. So a watchdog restart restores the saved state, keeps the saved `RunStartedAt` as the relative-timer anchor (FR-003), uses the run-record fallback when the state is missing or not usable (FR-002), and sets `oncePerRunPassHeld` from the schedule.
- The emulator retry of feature 235 stays keyed on `WatchdogRestart` only. Nothing else changes for `Resume`.
- Update the XML doc of `QueueStartMode.WatchdogRestart`: "The run reads the saved resume state as for `Resume`."

### D2. Which run ends keep the state file

- Change `FinishResumeStateAsync(string queueId, QueueResumeStateWriter? writer)` to `FinishResumeStateAsync(string queueId, QueueResumeStateWriter? writer, QueueStopReason reason)`.
- `var keep = _appStopping.IsCancellationRequested || reason == QueueStopReason.StoppedByWatchdog;`
- `writer.FinishAsync(saveLast: keep)`; delete only when `!keep` (FR-001, FR-005).
- The call in the `finally` of `RunAsync` passes `reason`.
- A watchdog restart whose new start does not occur (`NotFound`, `DeviceInUse`) leaves the file (FR-012). This needs no code: nothing deletes it.
- A watchdog-restart run that ends with `Failure` after all emulator attempts deletes the file (edge case in the spec), because its reason is `Failure`.
- `ForgetRunningUnlessShuttingDownAsync` does not change. The watchdog stop clears the "running" record, and the new start records it again at once.

### D3. Start mode in the resume logs (FR-011)

- Add a `string Mode` parameter (the `QueueStartMode` name) to events 7310, 7311, 7312, 7313, 7314, and 7316. Message text: "Queue {QueueId} resume ({Mode}): ...". Keep the event IDs and levels.
- `RestoreFromSavedState`, `ApplyResumeFallbackAsync`, and `LogSkippedEntries` get the `mode` argument and pass `mode.ToString()`.
- Update the current tests that read these texts (search `QueueExecutionServiceResumeTests` for "resume").

### D4. Registry snapshot

- `IQueueRunRegistry.Snapshot()`: returns `IReadOnlyList<QueueRunHandle>` with the handles that are registered now (`_runs.Values.ToArray()`).

### D5. `IQueueExecutionService.StopAllForShutdownAsync`

```csharp
/// <summary>
/// Cancels each queue run that is registered now and waits until each run ended, or until <paramref name="ct"/>
/// cancels (feature 237). Returns the IDs of the queues whose run did not end. Never throws for a run fault.
/// </summary>
Task<IReadOnlyList<string>> StopAllForShutdownAsync(CancellationToken ct);
```

- Implementation: take `_registry.Snapshot()`. For each handle, `handle.Cts.CancelAsync()` (catch `ObjectDisposedException`). Then `await Task.WhenAll(tasks).WaitAsync(ct)` where each task is `handle.RunTask` with its fault swallowed. On `OperationCanceledException` from `ct`, return the IDs of the handles whose `RunTask` is not completed. Else return an empty list.
- No stop marker is set: the host stopping token is already cancelled, so the run ends with the current reason (`StoppedManually`) and FR-008 holds: `FinishResumeStateAsync` and `ForgetRunningUnlessShuttingDownAsync` see `_appStopping` cancelled, so the file and the record stay.

### D6. `QueueShutdownService`

```csharp
internal sealed partial class QueueShutdownService : IHostedService {
  // ctor(IServiceProvider serviceProvider, ILogger<QueueShutdownService> logger)
  public Task StartAsync(CancellationToken ct) => Task.CompletedTask;
  public async Task StopAsync(CancellationToken ct);
}
```

- `StopAsync`: resolve `IQueueRunRegistry` (a light singleton). If `Snapshot()` is empty, return at once and do not resolve `IQueueExecutionService` (FR-009). Else log 7320 `ShutdownWaitStarted(count)`, resolve `IQueueExecutionService`, call `StopAllForShutdownAsync(ct)`, and log 7321 `RunDidNotEnd(queueId)` (Warning) for each returned ID. Catch and log any other exception (7322, Warning) so the host stop continues.
- `ct` of `IHostedService.StopAsync` is the host shutdown token. It cancels at `HostOptions.ShutdownTimeout` (30 s default), so FR-007 needs no own timer.
- Register it with `builder.Services.AddHostedService<GameBot.Service.Hosted.QueueShutdownService>()` directly after `QueueResumeOnStartupService` in `GameBotServiceSetup`. The registration helpers (`AddUpdateServices`, `AddGameInstall`, `AddAccountBackups`, `AddEmulatorManagement`) are called earlier in the method. Only the conditional `NetworkSettingsProblemLogger` comes after it; that service stops first and does nothing that a run needs.
- The watchdog stops after this service, so it can call `RestartForWatchdogAsync` during the wait. The new run starts with a host stopping token that is already cancelled. It ends at once, and it keeps the running record and the state file (research R-008). No code change is necessary. The host stops hosted services in reverse order, so this service stops first, while the notification worker, the alert writer, and the other services still run. The run end steps (log finalize, session stop) need them.
- The update flow (`UpdateCoordinator` → `StopApplication()` → `UpdateQueueStopper.StopAllAsync`) does not change. Its stops and the shutdown wait act on the same handles; `CancelAsync` and `await RunTask` can occur two times with no harm.

### D7. Log events

| ID | Level | Text |
|----|-------|------|
| 7320 | Information | `Service stop: waiting for {Count} queue run(s) to end.` |
| 7321 | Warning | `Service stop: the run of queue {QueueId} did not end in the shutdown time limit.` |
| 7322 | Warning | `Service stop: the wait for the queue runs failed.` (with the exception) |

## Complexity Tracking

No constitution violations.
