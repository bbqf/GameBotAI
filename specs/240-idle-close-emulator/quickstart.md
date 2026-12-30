# Quickstart: Close the emulator during a long idle time

## Automatic tests

Run the tests of the touched areas:

```powershell
dotnet test "C:\src\GameBot\.claude\worktrees\xenodochial-elion-443b65\tests\unit" --filter "FullyQualifiedName~Queues|FullyQualifiedName~Emulators"
```

```powershell
dotnet test "C:\src\GameBot\.claude\worktrees\xenodochial-elion-443b65\tests\contract" --filter "FullyQualifiedName~Emulators|FullyQualifiedName~Queues"
```

Run all test projects before each commit.

## Manual check with LDPlayer

Use a test emulator and a test queue. Do not use a production queue.

**Prepare**

1. Make a queue with an emulator instance name. Set "pause when idle" to on and the idle threshold to 30 seconds.
2. Link a template with one relative timer of 5 minutes.
3. Set the close limit to 2 minutes:

   ```powershell
   Invoke-RestMethod -Method Put -Uri "http://localhost:5081/api/emulators/idle-close" -ContentType "application/json" -Body '{"idleCloseMinutes":2}'
   ```

   Use the address of your service and add the authentication header if your service needs it.

**Check 1: close and start (User Story 1)**

1. Start the queue. The emulator closes in less than 1 minute after the queue goes idle.
2. Wait for the due time. The emulator starts, the game comes to the front, and the task runs.
3. Read the service log. It has the events 1180 and 1182.

**Check 2: no fault (User Story 2)**

1. Set the timer to 15 minutes, and start the queue again.
2. Wait 10 minutes after the close. The emulator stays closed. The run does not restart, and no alert goes out.
3. Open the Monitor page. It shows the idle pause with the resume time, and no device fault.
4. Read the queue detail. `health.emulatorClosed` is true.

**Check 3: failed start (FR-012)**

1. During an idle close, rename the instance in the LDPlayer manager.
2. Wait for the due time. The queue continues to run. One "recovery failed" alert goes out. The Queues page shows that
   the device is not live. The answer of `GET /api/queues/{id}/monitor` has `deviceLiveness` with the value `not_live`.
3. Set the old name again. The task runs less than 15 minutes later.

**Check 4: pause and stop**

1. Pause the queue during an idle close, and resume it. The emulator stays closed.
2. Stop the queue during an idle close. The queue stops immediately, and the emulator stays closed.

**Check 5: setting (User Story 3)**

1. Set the close limit to 0. The emulator stays open during the gap.
2. Send the value 1441. The answer is 400 and tells the range.
3. Open the Configuration page. It does not show the close limit.

**Clean up**: set the close limit back to 20.
