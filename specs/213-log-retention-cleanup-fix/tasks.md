# Tasks: Execution Log Retention Cleanup Fix

**Input**: Design documents from `specs/213-log-retention-cleanup-fix/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/cleanup-contract.md, quickstart.md

**Tests**: Required. This is a bug fix (Constitution II): write each new test first and make sure that it fails on the old behavior, then make it pass. FR-010 lists the cases.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: User story of the task (US1 to US4)

---

## Phase 1: Setup

- [ ] T001 Run `dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~ExecutionLogs"` and `dotnet test "C:\src\GameBot\tests\integration\GameBot.IntegrationTests.csproj" --filter "FullyQualifiedName~ExecutionLogs"`. Record the pass count as the baseline. Stop if a test fails before any change.

---

## Phase 2: Foundational (blocks all stories)

**Purpose**: Change the signatures with no change to the delete decision, so the code builds and the old tests pass.

- [ ] T002 Create `ExecutionLogCleanupResult` as in data-model.md (record with `DeletedEntries`, `DeletedStrayFiles`, `FailedDeletes`, `FirstError`, and static `None`) in `src/GameBot.Domain/Logging/ExecutionLogCleanupResult.cs`. Add an XML doc comment in STE.
- [ ] T003 In `src/GameBot.Domain/Logging/IExecutionLogRepository.cs`, change `DeleteExpiredAsync` to `Task<ExecutionLogCleanupResult> DeleteExpiredAsync(DateTimeOffset nowUtc, TimeSpan retention, CancellationToken ct = default)` and update its doc comment. In `src/GameBot.Domain/Logging/FileExecutionLogRepository.cs`, use the new signature: throw `ArgumentOutOfRangeException` when `retention <= TimeSpan.Zero`, keep the old decision for now, and return `new ExecutionLogCleanupResult(deleted, 0, 0, null)`. Add `internal Action<string> DeleteFileForTests { get; set; } = File.Delete;` and use it for each delete.
- [ ] T004 In `src/GameBot.Service/Services/ExecutionLog/ExecutionLogService.cs`, change `IExecutionLogService.CleanupExpiredAsync` to return `Task<ExecutionLogCleanupResult>`. When the policy is off, return `ExecutionLogCleanupResult.None`. When it is on, call `_repository.DeleteExpiredAsync(DateTimeOffset.UtcNow, TimeSpan.FromDays(Math.Max(1, policy.RetentionDays)), ct)`. In `src/GameBot.Service/Hosted/ExecutionLogRetentionCleanupService.cs`, write line 7100 from `result.DeletedEntries`.
- [ ] T005 Update the test fakes to the new `CleanupExpiredAsync` return type (`Task.FromResult(ExecutionLogCleanupResult.None)`) in `tests/unit/Commands/CommandExecutorStepLogTests.cs`, `tests/unit/Queues/QueueMonitorServiceTests.cs`, and `tests/unit/StepThrough/StepThroughServiceRig.cs`. In `tests/unit/Queues/RecordingExecutionLog.cs`, add `public ExecutionLogCleanupResult CleanupResult { get; set; } = ExecutionLogCleanupResult.None;` and `public int CleanupCalls { get; private set; }`; `CleanupExpiredAsync` adds 1 to `CleanupCalls` and returns `CleanupResult` (T016 uses it).
- [ ] T006 Update the callers in the tests: in `tests/unit/ExecutionLogs/ExecutionLogRepositoryCleanupRaceTests.cs`, pass `TimeSpan.FromDays(30)` (the expired entries there are 31 days old) and read `.DeletedEntries`; in `tests/unit/ExecutionLogs/ExecutionLogRepositoryQueryTests.cs` (line 115), pass `TimeSpan.FromDays(1)` (the expired entry there is 2 days old) and read `.DeletedEntries`; in `tests/integration/ExecutionLogs/ExecutionLogRetentionIntegrationTests.cs`, read `.DeletedEntries` (the entry is 10 days old and the period is 3 days, so it stays correct). In `tests/integration/ExecutionLogs/ExecutionLogRotationIntegrationTests.cs` (about line 54), the test ages the closed segment only through `RetentionExpiresUtc`: also set `TimestampUtc = DateTimeOffset.UtcNow.AddDays(-8)` in the upsert, so the test stays correct after T009. Build the solution and run the T001 tests. All MUST pass.

**Checkpoint**: The code builds, and the baseline tests pass.

---

## Phase 3: User Story 1 - Retention applies to all old logs (Priority: P1) MVP

**Goal**: The cleanup decides the age from `TimestampUtc` and the current period, and keeps "running" entries.

**Independent Test**: Entries with old timestamps and a stored end date of `DateTimeOffset.MaxValue` or a far date are deleted after one cycle; new entries stay.

- [ ] T007 [P] [US1] Write unit tests in `tests/unit/ExecutionLogs/ExecutionLogRetentionAgeTests.cs` (new; use a temp storage root that the test deletes in `Dispose`). Each test calls `DeleteExpiredAsync(now, TimeSpan.FromDays(7))`: (a) an entry 10 days old with `RetentionExpiresUtc = DateTimeOffset.MaxValue` is deleted (file and list); (b) an entry 10 days old with `RetentionExpiresUtc = TimestampUtc + 30 days` is deleted; (c) an entry 2 days old with `RetentionExpiresUtc` in the past stays; (d) a "running" entry 10 days old stays; (e) an entry with `TimestampUtc` 1 day in the future stays; (f) a child entry 10 days old whose root is "running" is deleted (FR-006a); (g) `TimeSpan.Zero` throws `ArgumentOutOfRangeException`. Run them and make sure that (a), (b), (c), and (d) fail on the T003 code.
- [ ] T008 [P] [US1] Write integration tests in `tests/integration/ExecutionLogs/ExecutionLogRetentionAgeIntegrationTests.cs` (new, `[Collection("ConfigIsolation")]`, same setup as `ExecutionLogRetentionIntegrationTests`): (a) set the policy off with `UpdateRetentionAsync(false, 30, 30)`, add through `IExecutionLogRepository` an entry 10 days old with `RetentionExpiresUtc = DateTimeOffset.MaxValue`, run `CleanupExpiredAsync`, and make sure that the result is `None` and the entry stays; then set the policy on with 7 days, run `CleanupExpiredAsync`, and make sure that `DeletedEntries` is 1 and `GetAsync` returns null. (b) Set the policy on with 30 days, add an entry 10 days old with `RetentionExpiresUtc = TimestampUtc + 30 days`, set 7 days, run the cleanup, and make sure that the entry is gone.
- [ ] T009 [US1] In `src/GameBot.Domain/Logging/FileExecutionLogRepository.cs`, change the delete decision in `DeleteExpiredAsync` to `!string.Equals(entry.FinalStatus, "running", StringComparison.OrdinalIgnoreCase) && entry.TimestampUtc + retention <= nowUtc`. Do not read `RetentionExpiresUtc`. Update the code comment. Run T007, T008, and T006 tests. All MUST pass.

**Checkpoint**: US1 works alone. Old logs go away after one cycle.

---

## Phase 4: User Story 2 - No stale files stay in the log folder (Priority: P2)

**Goal**: The cleanup deletes old broken `.json` files and old `.tmp` files, and counts them apart from entries.

**Independent Test**: Old broken `.json` and `.tmp` files are gone after one cycle; new ones stay.

- [ ] T010 [P] [US2] Add unit tests to `tests/unit/ExecutionLogs/ExecutionLogRetentionAgeTests.cs`: (a) a `broken.json` file with the text `{` and a last-write time 10 days ago is deleted, and `DeletedStrayFiles` is 1 and `DeletedEntries` is 0; (b) an `x.tmp` file 10 days old is deleted; (c) a broken `.json` and a `.tmp` file 1 day old stay; (d) a valid entry file 1 day old is not counted as a stray file and stays. Load the list first with `QueryAsync`. Set the time with `File.SetLastWriteTimeUtc`. Make sure that (a) and (b) fail before T011.
- [ ] T011 [US2] In `src/GameBot.Domain/Logging/FileExecutionLogRepository.cs`, add a private mutable class `CleanupCounters` (fields `DeletedEntries`, `DeletedStrayFiles`, `FailedDeletes`, `FirstError`, and a method `ToResult()`) and a private method `void DeleteStrayFiles(DateTimeOffset nowUtc, TimeSpan retention, HashSet<string> entryIds, CleanupCounters counters)` that the remove step calls under the lock (research R2, R3). It deletes `*.tmp` files and the `*.json` files whose name without extension is not in `entryIds`, when `File.GetLastWriteTimeUtc(file) + retention <= nowUtc`. Use `DeleteFileForTests`. Put the count in `DeletedStrayFiles`. Keep each method under 50 lines.
- [ ] T012 [US2] In `src/GameBot.Service/Hosted/ExecutionLogRetentionCleanupService.cs`, add log line 7104 (Information, `Execution log cleanup removed {Count} broken or temporary files.`) and write it when `DeletedStrayFiles > 0`.

**Checkpoint**: US2 works alone.

---

## Phase 5: User Story 3 - A failed delete is tried again (Priority: P2)

**Goal**: A failed delete keeps the entry, is not counted, and gives one warning for each cycle.

**Independent Test**: With a delete that throws, the entry stays and the count is 0; the next cycle deletes it.

- [ ] T013 [P] [US3] Add unit tests to `tests/unit/ExecutionLogs/ExecutionLogRetentionAgeTests.cs`. Set `DeleteFileForTests` to a delegate that throws `IOException("locked")` for one path: (a) the expired entry stays in `QueryAsync`, `DeletedEntries` is 0, `FailedDeletes` is 1, and `FirstError` contains "locked"; (b) two failed files give `FailedDeletes` 2 and one `FirstError`; (c) after the delegate goes back to `File.Delete`, the next call deletes the entry; (d) a failed stray-file delete adds to `FailedDeletes` and does not stop the cycle; (e) a delegate that throws `UnauthorizedAccessException` gives the same result as (a); (f) an expired entry whose file the test deleted before the cleanup is removed from the list and counted in `DeletedEntries` (edge case "file is already gone"); (g) performance: with 10,000 expired entries loaded, one call finishes in less than 2 s (plan goal; mark the test `[Trait("Category", "Performance")]`, as `tests/unit/Performance/ReferenceSetMatcherPerformanceTests.cs` does). Make sure that (a) fails before T014.
- [ ] T014 [US3] In `src/GameBot.Domain/Logging/FileExecutionLogRepository.cs`, remove the empty `catch { }`. Catch only `IOException` and `UnauthorizedAccessException`. On a failure, keep the entry in `remaining`, do not count it, add 1 to the failure count, and keep the first message.
- [ ] T015 [US3] In `src/GameBot.Service/Hosted/ExecutionLogRetentionCleanupService.cs`, add log line 7105 (Warning, `Execution log cleanup could not delete {Count} files. The next cycle tries again. First error: {Error}`) and write it one time when `FailedDeletes > 0`.
- [ ] T016 [US3] Write unit tests in `tests/unit/ExecutionLogs/ExecutionLogRetentionCleanupServiceLogTests.cs` (new). Build a `ServiceCollection` with `RecordingExecutionLog` (from `tests/unit/Queues/RecordingExecutionLog.cs`, `CleanupResult` set by the test) as `IExecutionLogService`, and a `FileExecutionLogRepository` on a temp folder as `IExecutionLogRepository` for the start sweep. Use the `internal` test constructor of `ExecutionLogRetentionCleanupService` and a recording `ILogger<ExecutionLogRetentionCleanupService>` (a small private class in the test file that keeps `EventId` and `LogLevel`). Run one cycle: call `StartAsync`, wait until `CleanupCalls` is 1 (poll with a 5 s limit), then call `StopAsync`. The default policy interval is 30 minutes, so no second cycle runs. Make sure that: result (3, 2, 1, "x") gives one 7100, one 7104, and one 7105 line; result `None` gives none of them.

**Checkpoint**: US3 works alone.

---

## Phase 6: User Story 4 - Integration tests do not fill the temp folder (Priority: P3)

**Goal**: `%TEMP%\GameBotTests` does not grow without limit.

**Independent Test**: An old folder is gone after the helper runs; the folders of a test process are gone after it stops.

- [ ] T017 [US4] In `tests/integration/TestEnvironment.cs`, add `internal static int RemoveOldFolders(string baseDir, DateTime nowUtc, TimeSpan maxAge, Action<string>? deleteFolder = null)` (default `d => Directory.Delete(d, recursive: true)`) that deletes each folder with `Directory.GetCreationTimeUtc(dir) + maxAge <= nowUtc` and returns the count; it ignores `IOException` and `UnauthorizedAccessException` for each folder. In `PrepareCleanDataDir`, call it one time for each process (a static `bool` under a `lock`) with `TimeSpan.FromDays(1)`. Add each new folder to a static `ConcurrentBag<string>`. Register one `AppDomain.CurrentDomain.ProcessExit` handler that deletes each folder in the bag with the same exception rule. (Changed after CI: the `ProcessExit` handler was replaced by an owner file for each folder; see research R6.) Keep the signature and return value of `PrepareCleanDataDir`.
- [ ] T018 [US4] Write tests in `tests/integration/TestEnvironmentCleanupTests.cs` (new): make a temp base folder, add one folder with `Directory.SetCreationTimeUtc` 2 days ago and one new folder, call `RemoveOldFolders(base, DateTime.UtcNow, TimeSpan.FromDays(1))`, and make sure that the old folder is gone, the new folder stays, and the count is 1. Add a second test: two old folders and a `deleteFolder` delegate that throws `IOException` for the first one; make sure that no exception goes out, the second folder is gone, and the count is 1 (edge case "locked test folder"). Delete the temp base folder at the end.

**Checkpoint**: US4 works alone.

---

## Phase 7: Polish and cross-cutting

- [ ] T019 [P] Update the Execution Log paragraph in `docs/architecture.md` (about line 695): the cleanup decides the age from `TimestampUtc` and the current period at cleanup time, keeps "running" entries, deletes old broken `.json` and `.tmp` files, and keeps an entry when its delete fails (log lines 7104, 7105). State that `RetentionExpiresUtc` stays in the JSON but the cleanup does not use it. Refresh the "Last reviewed" line with 2026-12-01 and feature 213. Write in STE.
- [ ] T020 [P] Add line `| 213 | Execution log retention cleanup applies the current period to all entries and removes stray files | Implemented |` to `specs/STATUS.md`, and set `**Status**: Implemented` in `specs/213-log-retention-cleanup-fix/spec.md`.
- [ ] T021 [P] Add a `CHANGELOG.md` entry in STE (fix: old execution logs did not go away; test data folders in Temp).
- [ ] T022 Build the solution with zero new warnings. Run all unit tests and all integration tests. All MUST pass.
- [ ] T023 Check the shard balance for the shards that hold the new test files with `scripts/ci/measure-shards.ps1` (rule in `docs/ci-time.md`, "Shard balance rule"). Split a shard if it is more than 20% above the average.
- [ ] T024 Do the "Test folders" steps of `specs/213-log-retention-cleanup-fix/quickstart.md`.

---

## Dependencies and execution order

- Phase 1 → Phase 2 → stories. Phase 2 blocks all stories.
- US1 (T007 to T009) first: the MVP.
- US2 (T010 to T012) and US3 (T013 to T016) both change `FileExecutionLogRepository.cs` and the hosted service, so do them one after the other: US2, then US3.
- US4 (T017, T018) touches only test infrastructure. It can run in parallel with US1 to US3 after Phase 2.
- Phase 7 after all stories.

## Parallel examples

- After Phase 2: T007 and T008 (different files) at the same time; T017 at the same time as US1.
- Polish: T019, T020, and T021 at the same time.

## Implementation strategy

1. MVP: Phase 1, Phase 2, US1. This removes the logs that pile up.
2. Add US2 and US3 (stray files, failed deletes).
3. Add US4 (test folders).
4. Polish, full test run, docs.
