# Quickstart: Make sure that a stale frame gets a new capture (B-053)

## Unit tests

```powershell
dotnet test "<repository root>\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~StaleFrameWait|FullyQualifiedName~WaitForFreshFrame|FullyQualifiedName~CaptureRequest|FullyQualifiedName~DeviceLivenessOptions"
```

Expected:
- A frame from before the end of the previous step and a new frame after 7 s: the leaf evaluates the new frame. The operand result has `frameWaitMs` approximately 7000 and `frameWaitLimitMs` 10000.
- No new frame: the leaf fails with `stale_frame: ... no new frame in <w> ms (limit 10000 ms). Check the screen capture of the device, or increase Service:DeviceLiveness:StaleFrameWaitMs.`
- `StaleFrameWaitMs = 0`: the leaf fails after the effective frame age limit, as before.
- After `RequestCapture`, the next capture starts within 100 ms.

## Manual check on a real emulator

1. Set `Service:DeviceLiveness:StaleFrameWaitMs` to 10000 (the default).
2. Run a sequence whose step N ends and whose step N+1 has an `imageVisible` step condition.
3. In the execution log, open the condition trace of step N+1. When the leaf waited, the operand result shows `frameWaitMs` and `frameWaitLimitMs`. When it did not wait, both keys are absent.
4. To see a failure, stop the capture of the device (for example, disconnect adb) during the run. The leaf fails after approximately 10 s with `stale_frame: ... no new frame in <w> ms (limit 10000 ms).`
