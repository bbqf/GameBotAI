# Quickstart: Check the idle memory of the service

**Feature**: 229-reduce-idle-memory

## 1. Automated checks

Run the unit tests of the log stores and the memory test:

```powershell
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~ExecutionLogRepository|FullyQualifiedName~StandardLogRepository|FullyQualifiedName~BackgroundScreenCapture"
```

Expected result: all tests pass. `ExecutionLogRepositoryMemoryTests` shows less than 2,048 bytes for each entry.

## 2. Manual measurement on the installed service (SC-001)

1. Install the build of this branch. Keep the data folder with approximately 100,000 execution logs.
2. Start the service. Wait 5 minutes, so that the start sweep is complete.
3. Close the web UI. Make sure that no queue runs.
4. Wait 10 minutes.
5. Read the private memory of the process:

```powershell
Get-Process GameBot.Service | Select-Object Id, @{n='Private_MB';e={[int]($_.PrivateMemorySize64/1MB)}}, @{n='WS_MB';e={[int]($_.WorkingSet64/1MB)}}
```

6. Read the same values through the API with a signed-in browser: open `/api/metrics/memory`.

Expected result: `Private_MB` is less than 500. `gcMode` is `workstation`. `pausedCaptureLoops` equals the number of open sessions, and `activeCaptureLoops` is 0.

## 3. Log page check (SC-003, SC-004)

1. Open the execution log page. The first page must show in less than 2 seconds.
2. Filter by status, by object name, and by time. Sort by name and by status.
3. Open the largest log (a sequence with many details). The detail view must show in less than 1 second.
4. Open a log that has child entries. All child entries must show.

## 4. Capture pause check (User Story 3)

1. Open a session in the web UI and keep the live view open. The capture continues.
2. Close the live view. After 60 seconds, the service log shows "Background capture loop paused for session ...".
3. Open the live view again. The first frame is new, and the service log shows "resumed".
4. Run a queue for 10 minutes, then stop it. After 10 minutes, the private memory is not more than 25% above the value from section 2, step 5.
