# Quickstart: check the feature

## Automatic checks

```powershell
dotnet build "C:\src\GameBot\GameBot.sln" -c Debug
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~Queue"
dotnet test "C:\src\GameBot\tests\integration\GameBot.IntegrationTests.csproj" --filter "FullyQualifiedName~QueueMonitor|FullyQualifiedName~QueueFailurePolicy"
dotnet test "C:\src\GameBot\tests\contract\GameBot.ContractTests.csproj" --filter "FullyQualifiedName~Queue|FullyQualifiedName~Session"
npm --prefix "C:\src\GameBot\src\web-ui" test
npm --prefix "C:\src\GameBot\src\web-ui" run lint
npm --prefix "C:\src\GameBot\src\web-ui" run e2e -- --trace off
```

In a worktree, use the path of the worktree in place of `C:\src\GameBot`.

## Manual checks

1. **Up next**: Start a queue with a "before each run" sequence and two bookings. When the first booking is due and the helper runs, the first item of "Up next" is this booking. When the booking runs, it is not in the list.
2. **Tabs**: Open an emulator on the Monitor tab. Select Queues, then Monitor. The list opens. Do the same check for each tab, each Authoring sub-tab, and each Settings entry.
3. **Unsaved edits**: Change a command and do not save it. Select Queues. The page asks one time. Stay: the edits are there. Leave: the Queues list opens.
4. **Idle**: Start a queue with one booking in one hour. The list shows "Idle" and "Next run at …". The filter "Idle" finds it. The filter "Running" does not.
5. **Failure policy**: Let the failure policy pause a queue. The list shows "Paused" and "Paused after failures". Select Resume. The queue continues.
6. **Device check**: Disconnect an emulator while its queue has due work. The Queues list shows "Running", "Not live", and "Waiting for the device". The Monitor page shows "Queue check failed".
7. **Device link**: Open a running queue and select its Device value. The correct emulator opens. The back arrow opens the queue again.
8. **Phone**: Do checks 2, 4, 6, and 7 in a window of 390 x 844. Use the browser back control after check 2: the emulator page opens again.
