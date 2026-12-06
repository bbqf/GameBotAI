# Quickstart: verify feature 223

## Unit tests (no device)

```powershell
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~StaleFrame|FullyQualifiedName~FrameReadScope|FullyQualifiedName~GuardConditionTrace|FullyQualifiedName~WaitForFreshFrameNotBefore|FullyQualifiedName~OcrTextConditionReader|FullyQualifiedName~PerStepConditionRunner"
```

Expected: all pass. The tests cover:

1. A frame that is fresh by age but captured before the end of the previous step: the guard waits; with a newer frame that shows the image, `NOT imageVisible(X)` is false and the step is skipped.
2. No newer frame within the limit: the guard fails with `stale_frame` and "captured before the end of the previous step".
3. An `imageVisible` pass with no frame in a run with a frame gate: `stale_frame`, not "absent".
4. The step record of a guarded step has a `ConditionTrace` with one operand result for each evaluated leaf and the keys of the contract.
5. The `ocrText` operand result and log line show the confidence.

## Contract and integration tests

```powershell
dotnet test "C:\src\GameBot\tests\contract\GameBot.ContractTests.csproj" --filter "FullyQualifiedName~ExecutionLog"
dotnet test "C:\src\GameBot\tests\integration\GameBot.IntegrationTests.csproj" --filter "FullyQualifiedName~StaleFrame"
```

Expected: the execution log detail and subtree return a non-empty `conditionTrace.operandResults` for a step with a guard, and a stored entry with no `conditionTrace` attribute still loads.

## Manual check on a device

1. Run a sequence: `WaitForImage X`, then a step with `requireDispatch: true` and the guard `NOT imageVisible(X)`, while the screen shows X.
2. Expected: the step is skipped, and the run does not fail.
3. Open the execution log detail of the step. `conditionTrace.operandResults` shows `imageVisible` with `score`, `threshold`, `captureId`, and `frameAgeMs`.
