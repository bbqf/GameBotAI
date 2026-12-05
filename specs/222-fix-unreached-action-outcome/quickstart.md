# Quickstart: verify the fix for issue #450

## 1. Run the focused unit tests

```powershell
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~SequenceRunnerUnreachedStepTests|FullyQualifiedName~SequenceRunnerUntakenBreakTests|FullyQualifiedName~BreakStepIndexTests|FullyQualifiedName~StepThrough"
```

Expected: all tests pass. The issue #450 reproduction test shows the guarded step `al-open-info` with status `Succeeded` and no message that contains "is unavailable".

## 2. Run the contract test for the OpenAPI text

```powershell
dotnet test "C:\src\GameBot\tests\contract\GameBot.ContractTests.csproj" --filter "FullyQualifiedName~SequencePerStepConditionsOpenApiTests"
```

Expected: the descriptions contain "not_executed" and "did not execute".

## 3. Manual check (optional)

1. Save a sequence with a count Loop `lvl` (2 passes). Its body has an unconditional Break `brk`, then an Action `ret-ok`.
2. Add a top-level Action `after` with the guard `{ "type": "commandOutcome", "stepRef": "ret-ok", "expectedState": "success", "negate": true }`.
3. Run the sequence with `POST /api/sequences/{id}/execute`.
4. Expected: the run succeeds. `after` runs. No step has the message "commandOutcome reference 'ret-ok' is unavailable".
5. Change `negate` to `false` and run again. Expected: `after` is `Skipped`, and the run succeeds.
