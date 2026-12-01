# Data Model: Execution Log Retention Cleanup Fix

## ExecutionLogEntry (no change in format)

| Field | Use in this feature |
|-------|--------------------|
| `Id` | The file name is `<Id>.json`. The cleanup uses it to find broken files (R2). |
| `TimestampUtc` | Decides the age (R1). |
| `FinalStatus` | The cleanup keeps an entry with "running". |
| `RetentionExpiresUtc` | The service still writes it as now. The cleanup does not read it (FR-002, FR-007). |

## ExecutionLogCleanupResult (new, `GameBot.Domain.Logging`)

```csharp
public sealed record ExecutionLogCleanupResult(
  int DeletedEntries,      // entries removed from disk and from the list
  int DeletedStrayFiles,   // broken .json files and .tmp files removed
  int FailedDeletes,       // entry files and stray files that the cleanup could not delete
  string? FirstError) {    // message of the first failed delete, or null
  public static ExecutionLogCleanupResult None { get; } = new(0, 0, 0, null);
}
```

Rules:
- All counts are 0 or more.
- `FirstError` is null when `FailedDeletes` is 0.
- When the policy is off, the service returns `None`.

## ExecutionLogRetentionPolicy (no change)

`Enabled`, `RetentionDays` (at least 1, read with `Math.Max(1, RetentionDays)`), `CleanupIntervalMinutes`.

## Test data folder

`%TEMP%\GameBotTests\<guid>`. The helper deletes a folder when its creation time is older than 1 day, or when the process that made it stops.
