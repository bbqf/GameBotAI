using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Logging;
using GameBot.Service.Services.ExecutionLog;
using Xunit;

namespace GameBot.UnitTests.ExecutionLogs;

public sealed class ExecutionSubtreeProjectionTests {
  private static readonly string[] CommandLabels = { "Open Mail", "Collect" };

  [Fact]
  public void BuildSubtreeCorrelatesCommandStepsToChildEntriesByCommandId() {
    var root = SequenceEntry("root-1", "My Sequence", "success", new[] {
      CommandStep(1, "cmd-a", "Open Mail"),
      CommandStep(2, "cmd-b", "Collect")
    });
    var childA = CommandChild("child-a", "cmd-a", "Open Mail", "root-1", 1);
    var childB = CommandChild("child-b", "cmd-b", "Collect", "root-1", 2);

    var subtree = ExecutionLogService.BuildSubtree(root, new[] { root, childA, childB });

    subtree.FinalStatus.Should().Be("success");
    subtree.Root.Children.Should().HaveCount(2);
    subtree.Root.Children.Select(c => c.Label).Should().BeEquivalentTo(CommandLabels);
    subtree.Root.Children.Should().OnlyContain(c => c.ExecutionId != null);
    // Command nodes carry their child execution's own primitive outcomes as nested children.
    subtree.Root.Children[0].Children.Should().NotBeEmpty();
  }

  [Fact]
  public void BuildSubtreePreservesInlineConditionAndWaitSteps() {
    var root = SequenceEntry("root-2", "Conditional", "success", new[] {
      ConditionStep(1),
      WaitStep(2)
    });

    var subtree = ExecutionLogService.BuildSubtree(root, new[] { root });

    subtree.Root.Children.Should().HaveCount(2);
    subtree.Root.Children[0].NodeKind.Should().Be("condition");
    subtree.Root.Children[0].ConditionTrace.Should().NotBeNull();
    subtree.Root.Children[1].NodeKind.Should().Be("wait");
    subtree.Root.Children[1].DetailAttributes.Should().NotBeNull();
  }

  [Fact]
  public void BuildSubtreeRendersAGatedOutCommandAsSkippedNotFailed() {
    // A command step carries the trace explaining why its gate declined to run it. The step was
    // skipped, exactly as authored — reading the false verdict as the step's own status is what
    // painted hundreds of healthy "tap it if it is there" steps red.
    var root = SequenceEntry("root-4", "Gated", "success", new[] { GatedOutCommandStep(1) });

    var subtree = ExecutionLogService.BuildSubtree(root, new[] { root });

    var node = subtree.Root.Children[0];
    node.NodeKind.Should().Be("command");
    node.Status.Should().Be("skipped");
    node.ConditionTrace.Should().NotBeNull();
  }

  [Fact]
  public void BuildSubtreeStillRendersAFalseConditionStepAsFailure() {
    // A condition step IS its verdict, so false remains that step's failure.
    var root = SequenceEntry("root-5", "Conditional", "failure", new[] { FalseConditionStep(1) });

    var subtree = ExecutionLogService.BuildSubtree(root, new[] { root });

    subtree.Root.Children[0].NodeKind.Should().Be("condition");
    subtree.Root.Children[0].Status.Should().Be("failure");
  }

  [Fact]
  public void BuildSubtreeNestsChildSequenceWithoutExtraTopLevelNode() {
    // Sequence-invoking-sequence: a child entry that is itself a sequence with its own command child.
    var root = SequenceEntry("root-3", "Outer", "success", new[] { CommandStep(1, "seq-inner", "Inner") });
    var innerSeqLinked = LinkAsChild(SequenceEntry("child-inner", "Inner", "success", new[] { CommandStep(1, "cmd-x", "Tap") }), "seq-inner", "root-3", 1);
    var grandChildLinked = ReParent(CommandChild("gc-1", "cmd-x", "Tap", "root-3", 1), "child-inner");

    var subtree = ExecutionLogService.BuildSubtree(root, new[] { root, innerSeqLinked, grandChildLinked });

    subtree.Root.Children.Should().ContainSingle();
    var innerNode = subtree.Root.Children[0];
    innerNode.NodeKind.Should().Be("sequence");
    innerNode.ExecutionId.Should().Be("child-inner");
    innerNode.Children.Should().ContainSingle();
    innerNode.Children[0].NodeKind.Should().Be("command");
  }

  [Fact]
  public void BuildSubtreeCarriesExecutionTimestampOnNodesButNotPrimitiveSteps() {
    var seqTime = new DateTimeOffset(2026, 6, 2, 10, 0, 0, TimeSpan.Zero);
    var cmdTime = new DateTimeOffset(2026, 6, 2, 10, 0, 30, TimeSpan.Zero);
    var root = new ExecutionLogEntry {
      Id = "root-1",
      TimestampUtc = seqTime,
      ExecutionType = "sequence",
      FinalStatus = "success",
      ObjectRef = new ExecutionObjectReference("sequence", "root-1", "My Sequence"),
      Navigation = new ExecutionNavigationContext("/authoring/sequences/root-1", null),
      Hierarchy = new ExecutionHierarchyContext("root-1", null, 0, null),
      Summary = "My Sequence executed.",
      StepOutcomes = new[] { CommandStep(1, "cmd-a", "Open Mail") },
      RetentionExpiresUtc = DateTimeOffset.UtcNow.AddDays(1)
    };
    var child = new ExecutionLogEntry {
      Id = "child-a",
      TimestampUtc = cmdTime,
      ExecutionType = "command",
      FinalStatus = "success",
      ObjectRef = new ExecutionObjectReference("command", "cmd-a", "Open Mail"),
      Navigation = new ExecutionNavigationContext("/authoring/commands/cmd-a", "/authoring/sequences/root-1"),
      Hierarchy = new ExecutionHierarchyContext("root-1", "root-1", 1, 1),
      Summary = "Open Mail executed.",
      StepOutcomes = new[] { new ExecutionStepOutcome(1, "primitiveTap", "executed", "executed", "Tap executed.") },
      RetentionExpiresUtc = DateTimeOffset.UtcNow.AddDays(1)
    };

    var subtree = ExecutionLogService.BuildSubtree(root, new[] { root, child });

    // Sequence and command nodes carry the moment they ran.
    subtree.Root.TimestampUtc.Should().Be(seqTime);
    var commandNode = subtree.Root.Children[0];
    commandNode.TimestampUtc.Should().Be(cmdTime);
    // The command's primitive tap step has no independently recorded execution time.
    commandNode.Children[0].TimestampUtc.Should().BeNull();
  }

  // Feature 224 (issue #453): a command node with a linked child entry keeps the guard trace of the step.
  [Fact]
  public void BuildSubtreeKeepsTheGuardTraceOfACommandNodeWithAChildEntry() {
    var step = TracedCommandStep(1, "cmd-a", 3);
    var root = SequenceEntry("root-224a", "Guarded", "failure", new[] { step });
    var child = CommandChild("child-224a", "cmd-a", "Open Mail", "root-224a", 1);

    var subtree = ExecutionLogService.BuildSubtree(root, new[] { root, child });

    var node = subtree.Root.Children[0];
    node.ExecutionId.Should().Be("child-224a");
    node.ConditionTrace.Should().NotBeNull();
    node.ConditionTrace!.OperandResults.Should().HaveCount(3);
    node.ConditionTrace.OperandResults[0]["operandType"].Should().Be("imageVisible");
    node.ConditionTrace.OperandResults[0]["negate"].Should().Be(true);
  }

  [Fact]
  public void BuildSubtreeLeavesTheTraceEmptyWhenTheStepHasNoTrace() {
    var step = CommandStep(1, "cmd-a", "Open Mail");
    var root = SequenceEntry("root-224b", "Plain", "success", new[] { step });
    var child = CommandChild("child-224b", "cmd-a", "Open Mail", "root-224b", 1);

    var subtree = ExecutionLogService.BuildSubtree(root, new[] { root, child });

    subtree.Root.Children[0].ConditionTrace.Should().BeNull();
  }

  [Fact]
  public void BuildSubtreeKeepsTheOperandResultsOfIfAndBreakNodes() {
    var ifStep = new ExecutionStepOutcome(1, "if", "then", "then", "If 'check': x evaluated to true", "seq", "check", "Seq", "Step 1",
      new ConditionEvaluationTrace(true, "true", null, Operands(1), Array.Empty<Dictionary<string, object?>>()));
    var breakStep = new ExecutionStepOutcome(2, "command", "no_break", "no_break", "No break: x evaluated to false", "seq", "brk", "Seq", "Step 2",
      new ConditionEvaluationTrace(false, "false", null, Operands(1), Array.Empty<Dictionary<string, object?>>()));
    var root = SequenceEntry("root-224c", "IfBreak", "success", new[] { ifStep, breakStep });

    var subtree = ExecutionLogService.BuildSubtree(root, new[] { root });

    subtree.Root.Children[0].ConditionTrace!.OperandResults.Should().HaveCount(1);
    subtree.Root.Children[1].ConditionTrace!.OperandResults.Should().HaveCount(1);
  }

  private static List<Dictionary<string, object?>> Operands(int count) =>
    Enumerable.Range(0, count).Select(i => new Dictionary<string, object?> {
      ["operandType"] = "imageVisible",
      ["targetRef"] = $"img-{i}",
      ["threshold"] = 0.8,
      ["negate"] = true,
      ["rawResult"] = false,
      ["result"] = true,
      ["score"] = 0.1,
      ["captureId"] = "cap-1",
      ["frameAgeMs"] = 10
    }).ToList();

  private static ExecutionStepOutcome TracedCommandStep(int order, string commandId, int operands)
    => new(order, "command", "not_executed", "detection_failed_after_3_retries", "requires dispatch", "seq", $"step-{order}", "Seq", $"Step {order}",
      new ConditionEvaluationTrace(true, "true", null, Operands(operands), Array.Empty<Dictionary<string, object?>>())) {
      CommandName = "Open Mail",
      CommandId = commandId
    };

  // Feature 200 (issue #414): a reschedule-self Cancel that removed its bookings did its work.
  [Fact]
  public void BuildSubtreeRendersARescheduleCancelThatRemovedBookingsAsSuccess() {
    const string message = "Self-reschedule 'cancel-retry' cancelled: removed 1 pending booking(s) of this sequence; applies to the current run only";
    var root = SequenceEntry("root-200a", "Cancel", "success", new[] {
      new ExecutionStepOutcome(1, "reschedule-self", "cancelled", "cancelled", message, StepId: "cancel-retry")
    });

    var subtree = ExecutionLogService.BuildSubtree(root, new[] { root });

    var node = subtree.Root.Children[0];
    node.Status.Should().Be("success");
    node.Message.Should().Be(message);
  }

  // Feature 200: a WaitForImage step that a stop cut off keeps the status failure.
  [Fact]
  public void BuildSubtreeKeepsACancelledWaitStepAsFailure() {
    var root = SequenceEntry("root-200b", "Stopped", "failure", new[] {
      new ExecutionStepOutcome(1, "waitForImage", "cancelled", "cancelled", "cancelled")
    });

    var subtree = ExecutionLogService.BuildSubtree(root, new[] { root });

    subtree.Root.Children[0].Status.Should().Be("failure");
  }

  // Feature 200: a reschedule-self Cancel that has nothing to remove also did its work.
  [Theory]
  [InlineData("no pending booking of this sequence; nothing to cancel")]
  [InlineData("originating queue run no longer active; nothing to cancel")]
  [InlineData("no originating queue, no reschedule performed")]
  public void BuildSubtreeRendersARescheduleCancelWithNothingToRemoveAsSuccess(string caseMessage) {
    var text = $"Self-reschedule 'cancel-retry' noop: {caseMessage}";
    var root = RescheduleNoopEntry("root-200c", text, new Dictionary<string, object?> {
      ["stepOrder"] = 1,
      ["stepType"] = "reschedule-self",
      ["actionOutcome"] = "noop",
      ["option"] = "Cancel",
      ["removed"] = false
    });

    var subtree = ExecutionLogService.BuildSubtree(root, new[] { root });

    subtree.Root.Children[0].Status.Should().Be("success");
  }

  // Feature 200: after a read from disk, the attribute values are JSON elements.
  [Fact]
  public void BuildSubtreeReadsTheCancelOptionFromAStoredJsonDetail() {
    var root = RescheduleNoopEntry("root-200d", "Self-reschedule 'cancel-retry' noop: no pending booking of this sequence; nothing to cancel",
      new Dictionary<string, object?> {
        ["stepOrder"] = JsonSerializer.SerializeToElement(1),
        ["stepType"] = JsonSerializer.SerializeToElement("reschedule-self"),
        ["actionOutcome"] = JsonSerializer.SerializeToElement("noop"),
        ["option"] = JsonSerializer.SerializeToElement("Cancel"),
        ["removed"] = JsonSerializer.SerializeToElement(false)
      });

    var subtree = ExecutionLogService.BuildSubtree(root, new[] { root });

    subtree.Root.Children[0].Status.Should().Be("success");
  }

  // Feature 200: a noop reschedule-self step with another option, or with no known option, keeps the status skipped.
  [Theory]
  [InlineData("Timer")]
  [InlineData(null)]
  public void BuildSubtreeKeepsANoopRescheduleWithAnotherOptionAsSkipped(string? option) {
    var attributes = option is null
      ? null
      : new Dictionary<string, object?> {
        ["stepOrder"] = 1,
        ["stepType"] = "reschedule-self",
        ["actionOutcome"] = "noop",
        ["option"] = option
      };
    var root = RescheduleNoopEntry("root-200e", "Self-reschedule 'retry' noop: no originating queue, no reschedule performed", attributes);

    var subtree = ExecutionLogService.BuildSubtree(root, new[] { root });

    subtree.Root.Children[0].Status.Should().Be("skipped");
  }

  // Makes a sequence entry with one noop reschedule-self step. When attributes is null, the entry has no detail item for the step.
  private static ExecutionLogEntry RescheduleNoopEntry(string id, string text, Dictionary<string, object?>? attributes) {
    var entry = SequenceEntry(id, "Cancel", "success", new[] {
      new ExecutionStepOutcome(1, "reschedule-self", "noop", "noop", text, StepId: "cancel-retry")
    });
    return attributes is null
      ? entry
      : new ExecutionLogEntry {
        Id = entry.Id,
        ExecutionType = entry.ExecutionType,
        FinalStatus = entry.FinalStatus,
        ObjectRef = entry.ObjectRef,
        Navigation = entry.Navigation,
        Hierarchy = entry.Hierarchy,
        Summary = entry.Summary,
        StepOutcomes = entry.StepOutcomes,
        Details = new[] { new ExecutionDetailItem("step", text, attributes, "normal") },
        RetentionExpiresUtc = entry.RetentionExpiresUtc
      };
  }

  private static ExecutionLogEntry SequenceEntry(string id, string name, string status, ExecutionStepOutcome[] steps)
    => new() {
      Id = id,
      ExecutionType = "sequence",
      FinalStatus = status,
      ObjectRef = new ExecutionObjectReference("sequence", id, name),
      Navigation = new ExecutionNavigationContext($"/authoring/sequences/{id}", null),
      Hierarchy = new ExecutionHierarchyContext(id, null, 0, null),
      Summary = $"{name} executed.",
      StepOutcomes = steps,
      RetentionExpiresUtc = DateTimeOffset.UtcNow.AddDays(1)
    };

  private static ExecutionStepOutcome CommandStep(int order, string commandId, string commandName)
    => new(order, "command", "executed", "executed", $"Step ran command '{commandName}'.", "seq", $"step-{order}", "Seq", $"Step {order}") {
      CommandName = commandName,
      CommandId = commandId
    };

  private static ExecutionStepOutcome GatedOutCommandStep(int order)
    => new(order, "command", "skipped", "skipped", "Step ran command 'Claim' with outcome 'skipped'.", "seq", $"step-{order}", "Seq", $"Step {order}",
      new ConditionEvaluationTrace(false, "false", null, Array.Empty<Dictionary<string, object?>>(), Array.Empty<Dictionary<string, object?>>())) {
      CommandName = "Claim",
      CommandId = "cmd-claim"
    };

  private static ExecutionStepOutcome FalseConditionStep(int order)
    => new(order, "condition", "executed", "executed", "Condition evaluated to false.", "seq", $"step-{order}", "Seq", $"Step {order}",
      new ConditionEvaluationTrace(false, "false", null, Array.Empty<Dictionary<string, object?>>(), Array.Empty<Dictionary<string, object?>>()));

  private static ExecutionStepOutcome ConditionStep(int order)
    => new(order, "condition", "executed", "executed", "Condition evaluated to true.", "seq", $"step-{order}", "Seq", $"Step {order}",
      new ConditionEvaluationTrace(true, "true", null, Array.Empty<Dictionary<string, object?>>(), Array.Empty<Dictionary<string, object?>>()));

  private static ExecutionStepOutcome WaitStep(int order)
    => new(order, "waitForImage", "image_detected", "image_detected", "Wait completed.", "seq", $"step-{order}", "Seq", $"Step {order}") {
      DetailAttributes = new WaitForImageDetailAttributes(5000, 5000, "img-1", 0.8, "image_detected", "loaded")
    };

  private static ExecutionLogEntry CommandChild(string id, string commandId, string commandName, string rootId, int sequenceIndex)
    => new() {
      Id = id,
      ExecutionType = "command",
      FinalStatus = "success",
      ObjectRef = new ExecutionObjectReference("command", commandId, commandName),
      Navigation = new ExecutionNavigationContext($"/authoring/commands/{commandId}", $"/authoring/sequences/{rootId}"),
      Hierarchy = new ExecutionHierarchyContext(rootId, rootId, 1, sequenceIndex),
      Summary = $"{commandName} executed.",
      StepOutcomes = new[] {
        new ExecutionStepOutcome(1, "primitiveTap", "executed", "executed", "Tap executed.")
      },
      RetentionExpiresUtc = DateTimeOffset.UtcNow.AddDays(1)
    };

  private static ExecutionLogEntry LinkAsChild(ExecutionLogEntry entry, string commandId, string rootId, int sequenceIndex)
    => new() {
      Id = entry.Id,
      ExecutionType = entry.ExecutionType,
      FinalStatus = entry.FinalStatus,
      ObjectRef = new ExecutionObjectReference(entry.ObjectRef.ObjectType, commandId, entry.ObjectRef.DisplayNameSnapshot),
      Navigation = entry.Navigation,
      Hierarchy = new ExecutionHierarchyContext(rootId, rootId, 1, sequenceIndex),
      Summary = entry.Summary,
      StepOutcomes = entry.StepOutcomes,
      RetentionExpiresUtc = entry.RetentionExpiresUtc
    };

  private static ExecutionLogEntry ReParent(ExecutionLogEntry entry, string parentId)
    => new() {
      Id = entry.Id,
      ExecutionType = entry.ExecutionType,
      FinalStatus = entry.FinalStatus,
      ObjectRef = entry.ObjectRef,
      Navigation = entry.Navigation,
      Hierarchy = new ExecutionHierarchyContext("root-3", parentId, 2, entry.Hierarchy.SequenceIndex),
      Summary = entry.Summary,
      StepOutcomes = entry.StepOutcomes,
      RetentionExpiresUtc = entry.RetentionExpiresUtc
    };
}
