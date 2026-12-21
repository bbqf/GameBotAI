# Quickstart: Make a long transparent capture a device fault

## Build and test

```powershell
dotnet build "C:\src\GameBot\GameBot.sln" -c Debug
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~DeviceLiveness|FullyQualifiedName~FrameReadScope|FullyQualifiedName~QueueLiveness|FullyQualifiedName~Transparent"
dotnet test "C:\src\GameBot\tests\contract\GameBot.ContractTests.csproj" --filter "FullyQualifiedName~Liveness"
```

(Use the paths of the worktree when you work in a worktree.)

## Check the behavior by hand

1. Start the service with a queue on an emulator. Set `Service:DeviceLiveness:TransparentClearMs` to 60000 (the default).
2. Make a step fail with `capture_transparent` (a period of fully transparent captures longer than `TransparentWaitMs`).
3. `GET /api/sessions/{id}/health` → `liveness.state` is `not_live`, `liveness.reason` is `capture_transparent`. The service log has event 1178.
4. The queue log has `device_not_live: capture_transparent` for the next due sequence, and the sequence does not run.
5. After `QueueGracePeriodMs` the queue has a failed queue entry. After `AlertAfterMs` the alert "device not live (capture_transparent)" arrives. With `deviceRecovery` `reboot-instance`, the recovery starts after `afterMs`.
6. When the device gives normal captures for longer than 60 s (or after the recovery rebind), the report is `live`, and the held firings run.
7. Set `TransparentClearMs` to 0 and repeat step 2: the report stays `live` (the behavior before this feature).
