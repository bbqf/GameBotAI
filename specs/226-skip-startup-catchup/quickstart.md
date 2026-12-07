# Quickstart: Check the Restart Skip

## Automated checks

```powershell
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~QueueResume|FullyQualifiedName~ResumeFallback|FullyQualifiedName~QueueExecutionServiceTests.Resume|FullyQualifiedName~QueueExecutionServiceTests.ManualStart"
```

```powershell
dotnet test "C:\src\GameBot\tests\integration\GameBot.IntegrationTests.csproj" --filter "FullyQualifiedName~QueueDeleteResumeState"
```

## Manual check with a real service

1. Make a queue with "resume on service start" set. Give it a time-of-day entry at a time some minutes from now, and a sequence that books its next run with `reschedule-self` (for example in 2 hours).
2. Start the queue. Wait until the time-of-day entry fires and the booking is made.
3. Open `<data>/queue-resume-state/<queueId>.json`. Make sure that the entry has `timeOfDayFiredOn` for today and that `timerFirings` has the booking.
4. Restart the service.
5. In the log, find event 7310 and one event 7311 for the time-of-day entry. Make sure that the time-of-day sequence does not run again.
6. Open the queue monitor. Make sure that the time-of-day entry shows tomorrow as its next due time, and that the booking shows its booked time.
7. Stop the service. Delete the resume state file. Start the service.
8. In the log, find event 7312 and event 7313. Make sure that the time-of-day entry does not run again (the run records show the run of today).

## Check that a manual start does not change

1. Stop the queue by hand. Make sure that the resume state file is deleted.
2. Start the queue by hand. Make sure that the time-of-day entry fires again (the current catch-up).
