using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Commands;
using GameBot.Domain.Services;
using Xunit;

namespace GameBot.UnitTests.Sequences;

/// <summary>
/// Feature 218: a run that ends early keeps the records of the steps that ended before the end. The
/// runner gives its result object to the caller at the start, and a loop that is in progress adds a
/// Failed record with the passes that started.
/// </summary>
public sealed class SequenceRunnerEarlyEndTests {
  private sealed class StubRepo : ISequenceRepository {
    private readonly CommandSequence _seq;
    public StubRepo(CommandSequence seq) { _seq = seq; }
    public Task<CommandSequence?> GetAsync(string id) => Task.FromResult<CommandSequence?>(_seq);
    public Task<IReadOnlyList<CommandSequence>> ListAsync() =>
        Task.FromResult<IReadOnlyList<CommandSequence>>(new[] { _seq }.ToList().AsReadOnly());
    public Task<CommandSequence> CreateAsync(CommandSequence s) => Task.FromResult(s);
    public Task<CommandSequence> UpdateAsync(CommandSequence s) => Task.FromResult(s);
    public Task<bool> DeleteAsync(string id) => Task.FromResult(true);
  }

  private static CommandSequence Sequence(IEnumerable<SequenceStep> steps) {
    var seq = new CommandSequence { Id = "s", Name = "s" };
    seq.SetSteps(steps.ToList());
    return seq;
  }

  private static SequenceStep ActionStep(int order, string stepId, string commandId)
      => new() {
        Order = order,
        StepId = stepId,
        CommandId = commandId,
        StepType = SequenceStepType.Action,
        Action = new SequenceActionPayload { Type = "tap" }
      };

  private static SequenceStep CountLoop(string stepId, int count, params SequenceStep[] body)
      => new() {
        Order = 0,
        StepId = stepId,
        StepType = SequenceStepType.Loop,
        Loop = new CountLoopConfig { Count = count },
        Body = body.ToList()
      };

  private static async Task<SequenceExecutionResult> RunUntilEarlyEndAsync(
      CommandSequence sequence,
      Func<int, CancellationTokenSource, Task> onCommand,
      Type expectedException) {
    var runner = new SequenceRunner(new StubRepo(sequence));
    SequenceExecutionResult? observed = null;
    using var cts = new CancellationTokenSource();
    var calls = 0;

    var act = async () => await runner.ExecuteAsync(
        "s",
        (_, _) => Task.CompletedTask,
        actionDispatcher: async (_, _) => {
          await onCommand(++calls, cts).ConfigureAwait(false);
          return new ActionDispatchResult("executed", null);
        },
        resultObserver: r => observed = r,
        ct: cts.Token).ConfigureAwait(false);

    await act.Should().ThrowAsync<Exception>().Where(e => expectedException.IsInstanceOfType(e)).ConfigureAwait(false);
    observed.Should().NotBeNull();
    return observed!;
  }

  private static async Task CancelAt(int call, int actualCall, CancellationTokenSource cts) {
    if (actualCall != call) {
      return;
    }

    await cts.CancelAsync().ConfigureAwait(false);
    throw new OperationCanceledException(cts.Token);
  }

  [Fact]
  public async Task ResultObserverGetsResultBeforeFirstStep() {
    var runner = new SequenceRunner(new StubRepo(Sequence(new[] { ActionStep(0, "a", "cmd-a") })));
    SequenceExecutionResult? atFirstStep = null;
    SequenceExecutionResult? observed = null;

    await runner.ExecuteAsync(
        "s",
        (_, _) => Task.CompletedTask,
        actionDispatcher: (_, _) => {
          atFirstStep = observed;
          return Task.FromResult(new ActionDispatchResult("executed", null));
        },
        resultObserver: r => observed = r);

    atFirstStep.Should().NotBeNull();
    atFirstStep!.SequenceId.Should().Be("s");
  }

  [Fact]
  public async Task ResultObserverResultKeepsStepsThatEndedBeforeCancel() {
    var sequence = Sequence(new[] { ActionStep(0, "a", "cmd-a"), ActionStep(1, "b", "cmd-b") });

    var observed = await RunUntilEarlyEndAsync(sequence, (call, cts) => CancelAt(2, call, cts), typeof(OperationCanceledException));

    observed.Steps.Should().ContainSingle();
    observed.Steps[0].CommandId.Should().Be("a");
  }

  [Fact]
  public async Task CancelInCountLoopAddsFailedLoopRecordWithPassesStarted() {
    var sequence = Sequence(new[] { CountLoop("loop", 10, ActionStep(0, "inner", "cmd-in")) });

    var observed = await RunUntilEarlyEndAsync(sequence, (call, cts) => CancelAt(3, call, cts), typeof(OperationCanceledException));

    observed.Steps.Where(s => s.LoopIterations is null).Should().HaveCount(2);
    var loop = observed.Steps.Single(s => s.LoopIterations is not null);
    loop.CommandId.Should().Be("loop");
    loop.Status.Should().Be("Failed");
    loop.LoopIterations!.Count.Should().Be(3);
    loop.LoopIterations.Select(i => i.IterationIndex).Should().Equal(1, 2, 3);
    loop.Message.Should().Be("Loop 'loop' stopped during pass 3 because the run ended early.");
  }

  [Fact]
  public async Task CancelInNestedLoopsClosesInnerLoopBeforeOuterLoop() {
    var inner = CountLoop("inner-loop", 3, ActionStep(0, "inner", "cmd-in"));
    var sequence = Sequence(new[] { CountLoop("outer-loop", 2, inner) });

    var observed = await RunUntilEarlyEndAsync(sequence, (call, cts) => CancelAt(2, call, cts), typeof(OperationCanceledException));

    var loopKeys = observed.Steps.Where(s => s.LoopIterations is not null).Select(s => s.CommandId).ToList();
    loopKeys.Should().Equal("inner-loop", "outer-loop");
    observed.Steps.Single(s => s.CommandId == "inner-loop").LoopIterations!.Count.Should().Be(2);
    observed.Steps.Single(s => s.CommandId == "outer-loop").LoopIterations!.Count.Should().Be(1);
  }

  [Fact]
  public async Task LoopThatEndsNormallyHasNoExtraRecord() {
    var runner = new SequenceRunner(new StubRepo(Sequence(new[] { CountLoop("loop", 3, ActionStep(0, "inner", "cmd-in")) })));

    var result = await runner.ExecuteAsync(
        "s", (_, _) => Task.CompletedTask, actionDispatcher: (_, _) => Task.FromResult(new ActionDispatchResult("executed", null)));

    result.Steps.Where(s => s.LoopIterations is not null).Should().ContainSingle();
    result.Steps.Single(s => s.LoopIterations is not null).Status.Should().Be("Succeeded");
  }

  [Fact]
  public async Task ExceptionOtherThanCancelAlsoClosesOpenLoop() {
    var sequence = Sequence(new[] { CountLoop("loop", 10, ActionStep(0, "inner", "cmd-in")) });

    var observed = await RunUntilEarlyEndAsync(
        sequence,
        (call, _) => call == 2 ? throw new InvalidOperationException("boom") : Task.CompletedTask,
        typeof(InvalidOperationException));

    var loop = observed.Steps.Single(s => s.LoopIterations is not null);
    loop.Status.Should().Be("Failed");
    loop.LoopIterations!.Count.Should().Be(2);
  }
}
