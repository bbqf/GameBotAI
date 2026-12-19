# Quickstart: Keep the queue resume state on a watchdog restart and on a service stop

## Automated checks

```powershell
dotnet build "C:\src\GameBot\GameBot.sln" -c Debug
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~QueueExecutionServiceResumeTests|FullyQualifiedName~QueueExecutionServiceShutdownTests|FullyQualifiedName~QueueShutdownServiceTests|FullyQualifiedName~QueueExecutionServiceWatchdogRestartTests"
```

Use the paths of the current worktree. The test project names are in the solution.

## Manual check on the bot PC (optional)

1. Start the queues. Wait until each queue ran some once-per-run entries.
2. Watchdog restart: close one emulator window (LDPlayer). After about 3 minutes the watchdog restarts the queue.
   - Expected: the run log shows "stopped by the device watchdog". The console log shows event 7310 with `(WatchdogRestart)`. The once-per-run entries that were done do not run again.
   - The file `data/queue-resume-state/<queueId>.json` exists all the time.
3. Service stop: install an update, or stop the bot.
   - Expected: the console log shows event 7320. Each queue run writes its end entry ("stopped manually ...") before the process exits. After the start, no run log entry says "The service stopped before the run ended."
   - The queues resume and skip the done work.
