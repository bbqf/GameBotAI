# Quickstart: check the fix of issue #457

## Automatic tests

Run the unit tests of the state map:

```powershell
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~CommandExecutorStepDepthTests"
```

Run the integration test of the `PNS.EnhanceChip` shape:

```powershell
dotnet test "C:\src\GameBot\tests\integration\GameBot.IntegrationTests.csproj" --filter "FullyQualifiedName~CommandStepOutcomeWaitForImageIntegrationTests"
```

Expected result: all tests pass. Before the fix, the new tests fail: the state is `executed`, not `image_detected`.

## Manual check (production shape)

1. Make a command with one `WaitForImage` step (order 1) for an image that is on the screen.
2. Make a sequence with step `wait-success` that runs this command, and step `fail-not-done` (`requireDispatch: true`) with the condition `commandStepOutcome(stepRef: wait-success, commandStepOrder: 1, expectedState: image_detected, negate: true)`.
3. Run the sequence.
4. Open the execution log. The `conditionTrace` operand of `fail-not-done` has `rawResult: true` and `result: false`. The step `fail-not-done` does not run, and the run does not fail.
