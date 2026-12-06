# Quickstart: check the operand results of feature 224

## Automatic checks

```powershell
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~IfBreakConditionTraceTests|FullyQualifiedName~ExecutionSubtreeProjectionTests|FullyQualifiedName~SequenceRunnerNotBeforeTests"
dotnet test "C:\src\GameBot\tests\contract\GameBot.ContractTests.csproj" --filter "FullyQualifiedName~ConditionalExecutionLogsContractTests"
dotnet test "C:\src\GameBot\tests\integration\GameBot.IntegrationTests.csproj" --filter "FullyQualifiedName~IfBreakOperandResultsLogTests"
```

## Manual check on a running service

1. Run a sequence with:
   - a `requireDispatch` step whose guard is an `all` of three negated `imageVisible` leaves and whose command finds no detection target;
   - an `If` step with an `imageVisible` or `ocrText` condition;
   - a loop with a conditional `Break` step.
2. Get the execution id of the run from `GET /api/execution-logs`.
3. Read `GET /api/execution-logs/{id}/subtree`:
   - The failure node of the `requireDispatch` step has `conditionTrace.operandResults` with 3 entries (score, threshold, capture id, frame age).
   - The If node has a non-empty `operandResults`, and `selectedBranch` is `"true"` or `"false"`.
   - Each Break node (`break` or `no_break`) has a non-empty `operandResults`.
4. Read `GET /api/execution-logs/{id}`: the same steps have the same `conditionTrace`.
5. The `message` of each If and Break node is the same text as before the fix.
