# Quickstart: Keep the step log of a sequence run that is cancelled at its time limit

## Build and test

```powershell
dotnet build "C:\src\GameBot\GameBot.sln" -c Debug
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~SequenceRunnerEarlyEnd"
dotnet test "C:\src\GameBot\tests\integration\GameBot.IntegrationTests.csproj" --filter "FullyQualifiedName~SequenceCancelledRunStepLog|FullyQualifiedName~SequenceTimeLimit"
```

## Manual check

1. Make a sequence with a `reschedule-self` step, a short `WaitForImage` step with no target (a delay), and a count
   `Loop` with a body of one long `WaitForImage` delay.
2. Add the sequence to a queue with a sequence time limit that is shorter than the loop.
3. Start the queue. Wait until the time limit cancels the run.
4. Read `GET /api/execution-logs/{runId}/subtree`. Make sure that:
   - The root message is "Sequence '<name>' exceeded its time limit of <N> ms and was cancelled before it finished."
   - The children have the `reschedule-self` node, the wait node, and a loop node with the message
     "Loop '<stepKey>' stopped during pass <N> because the run ended early."
5. Read `GET /api/execution-logs/{queueSegmentId}/subtree`. Make sure that the node of the run has the same children,
   and that command nodes use "Step '<step label>' ran command '<CommandName>' with outcome '...'".
6. Run the same sequence with no time limit. Make sure that its subtree is the same as before the change.
