# Research: Execution Log Retention Cleanup Fix

## R1 - Which date decides the age of an entry

- **Decision**: Use `TimestampUtc`. Delete when `TimestampUtc + RetentionDays <= now` and `FinalStatus` is not "running".
- **Rationale**: Each write of an entry (add, finalize, rotation close, start sweep) sets `TimestampUtc` or keeps the start time, as the current code does. The value is in every entry, also in entries written while retention was off. The current period applies at once to all entries.
- **Alternatives considered**: (a) Use `min(RetentionExpiresUtc, TimestampUtc + RetentionDays)`. Rejected: the spec says not to use the stored value (FR-002), and it adds no value. (b) Rewrite `RetentionExpiresUtc` in all files when the policy changes. Rejected: many writes, and entries written while retention was off still need a special case. (c) Use the file last-write time. Rejected: a restore from backup changes it.

## R2 - How the cleanup finds broken `.json` files

- **Decision**: Under the write lock, list `*.json` in the log folder. A file whose name (without `.json`) is not the `Id` of an entry in the in-memory list is a broken file. Delete it when its last-write time plus the period is not later than now.
- **Rationale**: The load step skips only files that it cannot read, so the list holds all readable files. All writes hold the same lock, so no new file can appear during the scan. No second JSON parse is necessary.
- **Alternatives considered**: Parse each file again in each cycle. Rejected: slow for 10,000 files.

## R3 - `.tmp` files

- **Decision**: Under the write lock, list `*.tmp` and delete each file whose last-write time plus the period is not later than now.
- **Rationale**: `WriteEntryFileAsync` runs under the lock, so a `.tmp` file that the cleanup sees is a leftover. The age rule is a second guard.

## R4 - How a failed delete is found and tested

- **Decision**: The repository deletes files through an internal delegate `DeleteFileForTests` (default `File.Delete`). `IOException` and `UnauthorizedAccessException` count as a failure: the entry stays in the list, and the result gets `FailedDeletes` and `FirstError`. Other exceptions go up to the hosted service as before.
- **Rationale**: A file lock works only on Windows, and CI also runs on Linux. A delegate makes the test the same on all systems. `File.Delete` does not throw when the file is already gone, so that case counts as a delete.
- **Alternatives considered**: Open the file with `FileShare.None`. Rejected: no effect on Linux.

## R5 - Where the log lines are written

- **Decision**: `DeleteExpiredAsync` returns `ExecutionLogCleanupResult`. `IExecutionLogService.CleanupExpiredAsync` returns the same record. `ExecutionLogRetentionCleanupService` writes 7100 (entries, as now), 7104 (stray files, Information), and 7105 (failed deletes, Warning, one for each cycle).
- **Rationale**: The domain project has no logger in the repository. The hosted service already owns the cleanup log lines.

## R6 - Test data folders

- **Decision**: `TestEnvironment.PrepareCleanDataDir` deletes each folder in `%TEMP%\GameBotTests` with a creation time older than 1 day, one time for each process (first call). For each new folder, it writes an owner file `<folder>.owner` next to the folder, with the process ID and the process start time. At the first call, it also deletes each folder whose owner process stopped. All deletes ignore `IOException` and `UnauthorizedAccessException`.
- **Change after CI (2026-12-01)**: the first version deleted the folders in a `ProcessExit` handler. A CI run then had 0 hit lines in the integration coverage file. Coverlet writes its hits as a fallback in `ProcessExit`, and the test host can stop before all handlers end. The same fault occurred one time on `master` before this feature. The owner file removes all work at process exit. The owner file is outside the data folder, because tests read the content of the data folder. The start time prevents a wrong match when the system gives the same process ID to a new process.
- **Rationale**: 163 test files call the helper, so a change to each test is too large. Parallel test processes use new folders, so the 1-day limit keeps them safe. The xUnit 2 host stops the process normally after a run.
- **Alternatives considered**: `IDisposable` folder object in each test. Rejected: 163 files to change. An xUnit assembly fixture. Rejected: xUnit 2.7 has no assembly fixture.
