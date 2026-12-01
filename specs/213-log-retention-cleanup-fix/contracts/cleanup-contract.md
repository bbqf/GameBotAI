# Contract: Execution Log Cleanup (internal interfaces and log lines)

No HTTP API changes. The `RetentionExpiresUtc` field stays in the entry JSON and in the API.

## IExecutionLogRepository

```csharp
// Old: Task<int> DeleteExpiredAsync(DateTimeOffset nowUtc, CancellationToken ct = default);
Task<ExecutionLogCleanupResult> DeleteExpiredAsync(DateTimeOffset nowUtc, TimeSpan retention, CancellationToken ct = default);
```

- Deletes each entry with `FinalStatus != "running"` and `TimestampUtc + retention <= nowUtc`.
- Deletes each `*.json` file that is not an entry in the list, and each `*.tmp` file, when `LastWriteTimeUtc + retention <= nowUtc`.
- On `IOException` or `UnauthorizedAccessException` from a delete: keeps the entry in the list, adds 1 to `FailedDeletes`, and keeps the first message in `FirstError`.
- Holds the write lock for the full remove step and the stray-file scan.
- `retention` that is 0 or less throws `ArgumentOutOfRangeException`.

## IExecutionLogService

```csharp
// Old: Task<int> CleanupExpiredAsync(CancellationToken ct = default);
Task<ExecutionLogCleanupResult> CleanupExpiredAsync(CancellationToken ct = default);
```

- Policy off: returns `ExecutionLogCleanupResult.None` and deletes nothing.
- Policy on: calls the repository with `TimeSpan.FromDays(Math.Max(1, policy.RetentionDays))`.

## Log lines (`ExecutionLogRetentionCleanupService`)

| EventId | Level | When | Message |
|---------|-------|------|---------|
| 7100 | Information | `DeletedEntries > 0` | `Execution log cleanup removed {Count} expired entries.` (no change) |
| 7104 | Information | `DeletedStrayFiles > 0` | `Execution log cleanup removed {Count} broken or temporary files.` |
| 7105 | Warning | `FailedDeletes > 0` | `Execution log cleanup could not delete {Count} files. The next cycle tries again. First error: {Error}` |

The service writes each line at most one time for each cycle.

## Test helper (`tests/integration/TestEnvironment.cs`)

`PrepareCleanDataDir()` keeps its signature and return value. Added behavior:
- On the first call in a process: delete folders in `%TEMP%\GameBotTests` with a creation time older than 1 day.
- For each new folder, write `<folder>.owner` with "<process id> <process start time in UTC ticks>". On the first call in a process, also delete each folder whose owner process stopped, and its owner file.
- Do no work at process exit.
- Ignore `IOException` and `UnauthorizedAccessException` on each delete.
