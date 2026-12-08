# Quickstart: Standard and verbose execution logs

Use these steps to check the feature by hand after the implementation.

## Prerequisites

- The service runs with an empty or test storage root.
- One queue "Farm" with two sequences: sequence A, which succeeds, and sequence B, which fails (for example, a
  WaitForImage step with an image that does not show).

## 1. Default: the standard log only

1. Open the Execution logs page in the desktop layout.
2. Make sure that the "Verbose log" checkbox is clear and the "Standard" tab is selected.
3. Start the queue "Farm" and wait until A and B ran one time.
4. Make sure that the "Farm" group shows A with "Done" and B with "Failed" and the error message of the failed step.
5. Make sure that no row has a "Details" link.
6. Select the "Verbose" tab. Make sure that it shows no new entries and the text about the checkbox.
7. In `<storageRoot>/execution-logs/`, make sure that no new file occurs.

## 2. Verbose log on

1. Set the "Verbose log" checkbox.
2. Wait for the next firing of A and B.
3. Make sure that the new standard rows have a "Details" link.
4. Select "Details" on the B row. Make sure that the "Verbose" tab opens and shows the B run expanded, with a highlight.
5. Restart the service. Make sure that the checkbox is still set.

## 3. Direct run and step-through run

1. Run sequence A from the Sequences page.
2. Make sure that the standard log shows A in the "Direct runs" group.
3. Set the origin filter to "Step-through only" and do a step-through of A. Make sure that the "Direct runs" group shows
   only the step-through run.

## 4. Phone layout

1. Open the page in a 375 px wide window (or on a phone).
2. Make sure that the page shows the checkbox and the standard log as cards, with no tabs and no horizontal scroll.
3. Clear the checkbox. Open the page in the desktop layout. Make sure that the checkbox is clear there.

## 5. Retention

1. Set `retentionDays` to 1 and `cleanupIntervalMinutes` to 1 in `config/execution-log-policy.json`.
2. Change the `startedAtUtc` of one standard entry file and the `timestampUtc` of one verbose entry file to 2 days ago.
3. Wait 1 minute. Make sure that the cleanup removed the two files.

## Automated checks

```powershell
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~ExecutionLogs"
```

```powershell
dotnet test "C:\src\GameBot\tests\integration\GameBot.IntegrationTests.csproj" --filter "FullyQualifiedName~ExecutionLogs"
```

```powershell
npm --prefix "C:\src\GameBot\src\web-ui" run test -- ExecutionLogs
```
