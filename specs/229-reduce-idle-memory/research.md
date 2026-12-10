# Research: Reduce the idle memory of the service

**Feature**: 229-reduce-idle-memory
**Date**: 2026-12-10

## R-001: What holds the memory now

**Decision**: The work changes three items, in this order of effect: the execution log store, the garbage collector mode, and the background screen capture.

**Rationale**: Measurement and code reading on 2026-12-10 gave these facts:

- The installed service used 4,473 MB private memory after 2 days with no activity.
- `FileExecutionLogRepository` (`src/GameBot.Domain/Logging/FileExecutionLogRepository.cs`) keeps an `ImmutableArray<ExecutionLogEntry>` with all entries. Each entry has its full `Details`, `StepOutcomes`, loop iterations, condition traces, and attribute dictionaries. The data folder had 100,168 files (1,277 MB). The largest file is 1.6 MB.
- `ExecutionLogRetentionCleanupService` calls `CloseAbandonedRunningAsync` at start. This call loads all entries, also when nobody opens the log page.
- `AddAsync` copies the full array (100,000 references, approximately 800 KB on the large object heap) for each new log. `UpsertAsync` builds a new array for each update.
- The runtime configuration has `"System.GC.Server": true`. This is the default of `Microsoft.NET.Sdk.Web`. No project file sets a value.
- `SessionCaptureLoop` captures each 500 ms while a session exists. Each capture makes new PNG buffers and two bitmaps. A session stays for 30 minutes after the last activity.

**Alternatives considered**: A memory dump with `dotnet-gcdump` gives exact numbers for each type. The tool is not installed on the host. The code reading and the file sizes are sufficient to rank the causes. The manual measurement in `quickstart.md` confirms the result after the change.

## R-002: Execution log store in memory

**Decision**: Keep one `ExecutionLogSummary` for each log in a `Dictionary<string, ExecutionLogSummary>` (key comparer `OrdinalIgnoreCase`). Read the full entry from its file when a caller needs it.

- The summary has only the fields that the filters, the sort, the subtree search, the start sweep, and the retention cleanup use: `Id`, `TimestampUtc`, `FinalStatus`, `ObjectType`, `ObjectId`, `DisplayNameSnapshot`, `RootExecutionId`, `ParentExecutionId`, `Origin`.
- At start, deserialize each file into a small summary file type (`ExecutionLogSummaryFile`) that has only these properties. `System.Text.Json` skips the other properties and makes no objects for them.
- Use a string pool in the repository for the values that repeat: `FinalStatus`, `ObjectType`, `ObjectId`, `DisplayNameSnapshot`, `Origin`, and `RootExecutionId`.
- `AddAsync` and `UpsertAsync` write the file, then set the dictionary item. They do not copy the dictionary.
- `QueryAsync` filters and sorts the summaries while it holds the mutex. Then it reads the files of the page items only (200 at most). A file that is missing or damaged removes its summary and does not go into the page.
- `GetSubtreeAsync` finds the ids with the summaries. Then it reads the files. It reads at most 8 files at the same time.
- `CloseAbandonedRunningAsync` finds "running" summaries that are older than the process start. It reads, closes, and writes only those files.
- `DeleteExpiredAsync` uses the summaries for the age and the dictionary keys for the stray file check. It does not make a new `HashSet`.

**Rationale**:

- A summary is approximately 300 to 400 bytes. 100,000 summaries use approximately 30 to 40 MB, not more than 1 GB.
- The filter and sort code stays the same, so FR-004 is easy to prove with the existing tests.
- The public interface `IExecutionLogRepository` does not change. `QueryAsync` and `GetSubtreeAsync` continue to return full `ExecutionLogEntry` objects. The callers, the API, and the web UI do not change.
- One file read for each item in a page of 50 is fast on a local SSD. SC-003 (2 seconds) and SC-004 (1 second) are possible.

**Alternatives considered**:

- Keep recent full entries in memory (option B in the spec). Rejected by the user. It is also more complex.
- Read the disk for each list request (option C). Rejected: 100,000 file reads for each request are too slow.
- A database such as SQLite. Rejected: it changes the persistence layout and needs a migration. FR-009 does not permit a change of the file format.
- `ImmutableArray` of summaries. Rejected: each write still copies the full array.

## R-003: Standard log store

**Decision**: Keep the full `StandardLogEntry` objects in memory, but replace the `ImmutableArray` with a `Dictionary<string, StandardLogEntry>`. `UpsertAsync` sets one dictionary item and does not copy the list. `GetAsync` does a dictionary look-up.

**Rationale**: A `StandardLogEntry` is a flat record with no details list. Its size is the same as an execution log summary. The real cost in this store is the copy of the full array on each upsert. A separate summary type gives no saving. The spec text of FR-006 changes to say this.

**Alternatives considered**: A summary type and a file read on request, the same as R-002. Rejected: more code and more disk reads, with no memory saving.

## R-004: Garbage collector mode

**Decision**: Set `<ServerGarbageCollection>false</ServerGarbageCollection>` and `<ConcurrentGarbageCollection>true</ConcurrentGarbageCollection>` in `src/GameBot.Service/GameBot.Service.csproj`.

**Rationale**:

- The workstation collector uses one heap. It starts a collection earlier and gives memory back to the operating system faster.
- The service has one user and a small number of requests. The higher throughput of the server collector is not necessary.
- Concurrent collection keeps the pauses short, so request latency does not get worse.
- The installer gets `GameBot.Service.runtimeconfig.json` from `dotnet publish`. The file is not in git. The project file setting goes into the published file automatically.

**Alternatives considered**:

- Server collector with `GCConserveMemory` (option B). Rejected by the user. The saving is smaller.
- `GCHeapHardLimit`. Rejected: a hard limit can stop the service with an out-of-memory error when a large log subtree loads.

## R-005: Background screen capture when idle

**Decision**: The capture loop of a session pauses itself when two conditions are true for 60 seconds: no request asked for a frame, and no activity lease is open.

- `SessionCaptureLoop` records the time of the last frame request. `BackgroundScreenCaptureService.GetCachedFrame` calls `Touch()` on the loop. This covers the web UI screenshot endpoint, `SessionScopedScreenSource` (triggers and image steps), `BackgroundCaptureSessionFrameSource`, and `SequenceExecutionService.WaitForFreshFrameAsync`.
- A new method `BackgroundScreenCaptureService.AcquireActivity(sessionId)` returns an `IDisposable` lease. While one or more leases are open, the loop does not pause. `SequenceExecutionService` opens a lease for the full time of a sequence run. This covers queue firings and manual runs. The step-through does not use `SequenceExecutionService`, so `StepThroughService` opens its own lease from `StartAsync` to `EndAsync` or to the sweep of an expired session. Thus FR-008 ("no sequence executes on it") is true also for steps that do not read frames, such as a long delay. The wait between two firings of a queue has no lease, so the capture can pause there.
- When the loop pauses, it releases the current frame and disposes its bitmap. It calls `IDeviceLivenessTracker.LoopStopped(sessionId)`. It writes an Information log message. Then it waits on a signal.
- A frame request or a new lease sends the signal. The loop calls `LoopStarted(sessionId)`, writes a log message, and captures at once.
- `GetCachedFrame` returns `null` while the loop is paused. All callers already accept `null`:
  - The screenshot endpoint does a direct ADB capture.
  - `SessionScopedScreenSource` returns no screenshot.
  - `WaitForFreshFrameAsync` waits until a fresh frame comes.
- The loop object stays in the dictionary. `StopCapture`, `StartCapture`, metrics, and the session id to serial map do not change.
- A new setting `AppConfig.CaptureIdleStopSeconds` (environment variable `GAMEBOT_CAPTURE_IDLE_STOP_SECONDS`) has the default 60. The value 0 turns off the pause.

**Rationale**:

- While the loop is paused, the liveness tracker sees `CaptureLoopRunning = false`. The "capture stalled" rule and the "stale" flag do not apply. The state is `unknown`, and callers do a probe. This is the same behavior as for a session with no loop.
- The queue device watchdog uses an ADB probe, not the capture loop, so it does not change.
- No old frame can show after a pause, because the pause releases the frame. The first frame after the pause is always new (spec edge case).

**Alternatives considered**:

- Stop the loop with `StopCapture` and start a new loop later. Rejected: the caller must then know the device serial, and the restart clears the Suspect state of the device gate (feature 121).
- A slower capture rate when idle (option B). Rejected by the user.

## R-006: Memory report through the API

**Decision**: Add `GET /api/metrics/memory` in `MetricsEndpoints`. The response has `privateMemoryBytes`, `workingSetBytes`, `managedHeapBytes`, `gcMode`, `executionLogSummaryCount`, `standardLogEntryCount`, `activeCaptureLoops`, and `pausedCaptureLoops`.

**Rationale**:

- The `/api/metrics` group is behind `AccessGateMiddleware`. Only `/health` and the sign-in paths are anonymous, so only an authenticated client can read the values (FR-011).
- `Process.GetCurrentProcess()` gives the private memory and the working set. `GC.GetGCMemoryInfo().HeapSizeBytes` gives the managed heap. `GCSettings.IsServerGC` gives the mode.
- The repositories get a `Count` property on new small interfaces (`IExecutionLogStoreStats`, `IStandardLogStoreStats`), so the endpoint does not need the concrete types.

**Alternatives considered**: Add the values to `/health`. Rejected: `/health` is anonymous, and the service is on the internet.

## R-007: Automated memory test

**Decision**: Add a unit test class `ExecutionLogRepositoryMemoryTests` in `tests/unit`. It is in an xUnit collection with `DisableParallelization = true`.

- The test writes 2,000 generated execution log files. Each file has a details list of approximately 50 KB.
- It measures `GC.GetTotalMemory(forceFullCollection: true)` before and after the repository loads all summaries. It keeps a reference to the repository until the second measurement.
- It asserts that the increase for each entry is less than 2,048 bytes.
- Before the change, the increase is more than 50 KB for each entry, so the test fails. After the change, it passes.

**Rationale**: The test does not start the full service, so it is stable in CI. The collection without parallel runs prevents noise from other tests in the same process. The limit of 2 KB is approximately 5 times the expected size, so the test is not fragile.

**Alternatives considered**: A test of the private memory of the full process (option C in the clarify session). Rejected: other tests and the test host change the value.

## R-008: Documentation and version

**Decision**:

- Update `docs/architecture.md`: the log persistence section (summary in memory, file read on request), the capture pause, the new endpoint, the new setting, and the GC mode. Refresh the "Last reviewed" date.
- Add a line to `specs/STATUS.md` for feature 229.
- Add a CHANGELOG entry.
- Raise the version patch number before the PR, as the constitution says.

**Rationale**: Constitution Principle V and the Definition of Done.
