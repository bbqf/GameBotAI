# Quickstart: Discard a fully transparent emulator capture and capture again (B-052)

**Feature**: `specs/232-transparent-capture-retry/spec.md`

## 1. Automatic tests

Run the unit tests of the new and changed parts:

```powershell
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~Transparent|FullyQualifiedName~FrameReadScope|FullyQualifiedName~DeviceLivenessOptions"
```

Run the integration tests of the endpoints and the execution log:

```powershell
dotnet test "C:\src\GameBot\tests\integration\GameBot.IntegrationTests.csproj" --filter "FullyQualifiedName~Transparent"
```

Expected result: all tests pass. The tests make transparent PNGs of 540 x 960 in memory, so they need no emulator.

## 2. Manual check with an emulator (optional)

1. Start the service and a session on an emulator.
2. Call `GET /api/emulator/screenshot?serial=<serial>`. Make sure that the response has the header `X-Capture-Transparent: false`.
3. To make a transparent period, use a test build with a fake capture provider, or wait for a real period (the evidence shows periods between 02:10 and 02:50 UTC).
4. During a period, call the endpoint again. Make sure that the body is a normal frame and that `X-Capture-Transparent` is `true`.
5. Run a sequence with an `imageVisible` condition during a period. Open the execution log. Make sure that the step record has `captureEvent = capture_transparent`, `transparentCaptureCount`, and `transparentWaitMs`, and that no leaf has the score 0 from a transparent frame.
6. In the service log, find the events 5009 and 5010 for the period.

## 3. Configuration

To change the transparent wait limit, set `Service:DeviceLiveness:TransparentWaitMs` in the service configuration (0..60000, default 10000). Restart the service.
