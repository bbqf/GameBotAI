using FluentAssertions;
using GameBot.Domain.Logging;
using GameBot.Service.Services.ExecutionLog;
using Xunit;

namespace GameBot.UnitTests.ExecutionLogs;

/// <summary>
/// Feature 218: the queue segment subtree of a sequence run that ended early. The command entries of the
/// steps that ended take the step-level message. The command entry of the step in progress has no step,
/// so it stays at the end with its own summary.
/// </summary>
public sealed class CancelledRunSubtreeTests {
  private const string TimeLimitSummary = "Sequence 'S' exceeded its time limit of 500 ms and was cancelled before it finished.";
  private const string AggregateSummary = "Command 'A' failure with 1 tracked step outcomes.";

  [Fact]
  public void SegmentSubtreeGivesEndedCommandNodesTheStepMessageAndKeepsTheOpenCommandLast() {
    var segment = new ExecutionLogEntry {
      Id = "segment-1",
      ExecutionType = "queue",
      FinalStatus = "running",
      ObjectRef = new ExecutionObjectReference("queue", "q-1", "Queue"),
      Navigation = new ExecutionNavigationContext("/queues/q-1", null),
      Hierarchy = new ExecutionHierarchyContext("segment-1", null, 0, null),
      Summary = "Queue running.",
      RetentionExpiresUtc = DateTimeOffset.UtcNow.AddDays(1)
    };
    var sequence = new ExecutionLogEntry {
      Id = "seq-run-1",
      ExecutionType = "sequence",
      FinalStatus = "failure",
      ObjectRef = new ExecutionObjectReference("sequence", "seq-1", "S"),
      Navigation = new ExecutionNavigationContext("/authoring/sequences/seq-1", null),
      Hierarchy = new ExecutionHierarchyContext("segment-1", "segment-1", 1, 1),
      Summary = TimeLimitSummary,
      CancellationReason = "sequence_time_limit",
      TimeLimitMs = 500,
      StepOutcomes = new[] {
        CommandStepOutcome(1, "a1", "Step 'a1' ran command 'A' with outcome 'executed'."),
        CommandStepOutcome(2, "a2", "Step 'a2' ran command 'A' with outcome 'executed'.")
      },
      RetentionExpiresUtc = DateTimeOffset.UtcNow.AddDays(1)
    };
    var commands = new[] { 1, 2, 3 }.Select(index => CommandEntry($"cmd-run-{index}", index)).ToList();

    var subtree = ExecutionLogService.BuildSubtree(segment, new[] { segment, sequence }.Concat(commands).ToList());

    var sequenceNode = subtree.Root.Children.Should().ContainSingle().Which;
    sequenceNode.Message.Should().Be(TimeLimitSummary);
    sequenceNode.Children.Should().HaveCount(3);
    sequenceNode.Children[0].Message.Should().Be("Step 'a1' ran command 'A' with outcome 'executed'.");
    sequenceNode.Children[1].Message.Should().Be("Step 'a2' ran command 'A' with outcome 'executed'.");
    sequenceNode.Children[2].Message.Should().Be(AggregateSummary);
    sequenceNode.Children.Where(n => n.Message!.Contains("tracked step outcomes", StringComparison.Ordinal))
      .Should().ContainSingle().Which.Should().BeSameAs(sequenceNode.Children[2]);
  }

  private static ExecutionStepOutcome CommandStepOutcome(int order, string stepId, string text)
    => new(order, "command", "executed", "executed", text, "seq-1", stepId, "S", stepId) {
      CommandName = "A",
      CommandId = "cmd-a"
    };

  private static ExecutionLogEntry CommandEntry(string id, int sequenceIndex)
    => new() {
      Id = id,
      ExecutionType = "command",
      FinalStatus = "failure",
      ObjectRef = new ExecutionObjectReference("command", "cmd-a", "A"),
      Navigation = new ExecutionNavigationContext("/authoring/commands/cmd-a", "/authoring/sequences/seq-1"),
      Hierarchy = new ExecutionHierarchyContext("segment-1", "seq-run-1", 2, sequenceIndex),
      Summary = AggregateSummary,
      StepOutcomes = new[] { new ExecutionStepOutcome(1, "primitiveTap", "executed", "executed", "Tap executed.") },
      RetentionExpiresUtc = DateTimeOffset.UtcNow.AddDays(1)
    };
}
