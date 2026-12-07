using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Commands;
using GameBot.Domain.Services;
using GameBot.Service.Services;
using GameBot.Service.Services.SequenceExecution;
using Xunit;

#pragma warning disable CA2007, CA1861

namespace GameBot.IntegrationTests.Sequences;

/// <summary>
/// Feature 225 (issue #457): a sequence that stops its failure step when a WaitForImage step found its
/// image. The PNS.EnhanceChip shape: spend, wait, and a failure step that needs the wait to have timed out.
/// </summary>
public sealed class CommandStepOutcomeWaitForImageIntegrationTests {
  private sealed class StubRepo : ISequenceRepository {
    private readonly CommandSequence _sequence;
    public StubRepo(CommandSequence sequence) => _sequence = sequence;
    public Task<CommandSequence?> GetAsync(string id) => Task.FromResult<CommandSequence?>(_sequence);
    public Task<IReadOnlyList<CommandSequence>> ListAsync() => Task.FromResult<IReadOnlyList<CommandSequence>>(new List<CommandSequence> { _sequence });
    public Task<CommandSequence> CreateAsync(CommandSequence sequence) => Task.FromResult(sequence);
    public Task<CommandSequence> UpdateAsync(CommandSequence sequence) => Task.FromResult(sequence);
    public Task<bool> DeleteAsync(string id) => Task.FromResult(true);
  }

  private static SequenceStep CommandStep(string id, SequenceStepCondition? condition = null, bool requireDispatch = false) => new() {
    StepId = id,
    CommandId = "cmd-" + id,
    StepType = SequenceStepType.Action,
    Action = new SequenceActionPayload { Type = "command", Parameters = { ["commandId"] = "cmd-" + id } },
    Condition = condition,
    RequireDispatch = requireDispatch
  };

  private static AllStepCondition FailureGuard() => new() {
    Children = new SequenceStepCondition[] {
      new CommandOutcomeStepCondition { StepRef = "spend-enhance", ExpectedState = "success" },
      new CommandStepOutcomeStepCondition {
        StepRef = "wait-success", CommandStepOrder = 1, ExpectedState = "image_detected", Negate = true
      }
    }
  };

  /// <summary>The real classifier of the service, given the real outcome of a found wait or of a wait that timed out.</summary>
  private static CommandDispatchOutcome WaitOutcome(bool found, CancellationToken ct) {
    var outcome = found
      ? new PrimitiveTapStepOutcome(1, "executed", "image_detected", null, 0.9, StepType: "waitForImage")
      : new PrimitiveTapStepOutcome(1, "completed_timeout", "timeout_elapsed", null, null, StepType: "waitForImage");
    return SequenceExecutionService.ClassifyDispatch(
      new CommandForceExecutionResult(0, new List<PrimitiveTapStepOutcome> { outcome }), ct);
  }

  private static async Task<(SequenceExecutionResult Result, List<string> Ran)> RunAsync(bool found) {
    var sequence = new CommandSequence { Id = "enhance", Name = "Enhance" };
    var steps = new[] {
      CommandStep("spend-enhance"),
      CommandStep("wait-success"),
      CommandStep("fail-not-done", FailureGuard(), requireDispatch: true)
    };
    sequence.SetSteps(steps.Select((s, i) => { s.Order = i; return s; }).ToArray());
    sequence.InterStepDelayRangeMs = new DelayRangeMs { Min = 0, Max = 0 };
    var runner = new SequenceRunner(new StubRepo(sequence));
    var ran = new List<string>();

    var result = await runner.ExecuteAsync(
      "enhance",
      (_, _) => Task.CompletedTask,
      commandDispatcher: (commandId, _) => {
        ran.Add(commandId);
        return Task.FromResult(commandId == "cmd-wait-success" ? WaitOutcome(found, CancellationToken.None) : CommandDispatchOutcome.Executed);
      },
      ct: CancellationToken.None);
    return (result, ran);
  }

  [Fact]
  public async Task AWaitThatFoundTheImageStopsTheFailureStep() {
    var (result, ran) = await RunAsync(found: true);

    ran.Should().NotContain("cmd-fail-not-done");
    result.Status.Should().Be("Succeeded");
    var record = result.Steps.Single(s => s.StepId == "fail-not-done");
    var operand = record.ConditionTrace!.OperandResults
      .Single(o => (string?)o["operandType"] == "commandStepOutcome");
    operand["rawResult"].Should().Be(true);
    operand["result"].Should().Be(false);
  }

  [Fact]
  public async Task AWaitThatTimedOutLetsTheFailureStepRun() {
    var (_, ran) = await RunAsync(found: false);

    ran.Should().Contain("cmd-fail-not-done");
  }

  [Fact]
  public async Task TheRunLogShowsActualImageDetected() {
    var (result, _) = await RunAsync(found: true);

    result.Steps.Single(s => s.StepId == "fail-not-done").Message
      .Should().Contain("actual=image_detected");
  }
}
