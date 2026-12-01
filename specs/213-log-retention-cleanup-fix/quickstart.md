# Quickstart: Execution Log Retention Cleanup Fix

## Run the tests

```powershell
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~ExecutionLogs"
```

```powershell
dotnet test "C:\src\GameBot\tests\integration\GameBot.IntegrationTests.csproj" --filter "FullyQualifiedName~ExecutionLogRetention"
```

## Check by hand

1. Stop the service. In `<data>\execution-logs`, copy an entry file and set its `timestampUtc` to 10 days ago and `retentionExpiresUtc` to `9999-12-31T23:59:59.9999999+00:00`.
2. Add a file `broken.json` with the text `{` and a file `x.tmp`. Set the last-write time of both to 10 days ago:
   ```powershell
   (Get-Item "<data>\execution-logs\broken.json").LastWriteTime = (Get-Date).AddDays(-10)
   ```
3. Make sure that retention is on with 7 days. Start the service.
4. The service log shows line 7100 with 1 or more entries and line 7104 with 2 files. The three files are gone.

## Test folders

1. Run the integration tests.
2. Make sure that `%TEMP%\GameBotTests` has no folder older than 1 day and no folder from the run.
