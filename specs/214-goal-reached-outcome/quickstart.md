# Quickstart: Run Outcome "Goal Reached" (214)

## 1. Make a sequence with a goal

1. Open **Sequences** and make a sequence with:
   - an image wait step `wait-quest` with two images (`quest-a`, `quest-b`);
   - an **Add step → Goal reached** step with the text `Found {{step.wait-quest.matchedImageId}}`;
   - one more step after it (for example a tap).
2. Save. A blank text gives a save error. A text with `{{step.unknown.matchedImageId}}` gives a save error.

## 2. Run it

1. Run the sequence while `quest-b` shows.
2. The run result is `GoalReached` with `goalMessage = "Found quest-b"`. The last step did not run.
3. Open **Execution logs**. The entry shows a blue "Goal reached" chip. The filter "Goal reached" finds it.

## 3. Run it in a queue

1. Add the sequence to a queue with the notification level **Failure**. Enable a notification target.
2. Run the queue. The target gets `<queue> : <sequence> : 🔵 goal reached : Found quest-b`.
3. `GET /api/queues/{id}` → `sequenceStats.<sequenceId>`: `lastRunStatus = goalReached`, `goalReachedCount = 1`, `lastGoalMessage = "Found quest-b"`. The success and failure counts do not change.
4. With a failure streak open (one failed run before), the goal run sends no "recovered" message. The next success sends it.
5. Set the level to **None** and run again: no message.

## 4. Test commands

```powershell
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~GoalReached"
dotnet test "C:\src\GameBot\tests\integration\GameBot.IntegrationTests.csproj" --filter "FullyQualifiedName~GoalReached"
dotnet test "C:\src\GameBot\tests\contract\GameBot.ContractTests.csproj" --filter "FullyQualifiedName~GoalReached"
npm --prefix "C:\src\GameBot\src\web-ui" test -- GoalReached
```
