using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Commands;
using GameBot.Domain.Commands.Blocks;
using GameBot.Domain.Services;
using GameBot.Domain.Sessions;
using GameBot.Domain.Vision;
using GameBot.UnitTests.Queues;
using Xunit;
using static GameBot.UnitTests.Sequences.OcrTextTestKit;

#pragma warning disable CA2007

namespace GameBot.UnitTests.Sequences;

/// <summary>
/// Feature 234 (B-053): a screen leaf waits for a usable frame, reads again after an unusable read, and shows the
/// wait in its operand result and its log line.
/// </summary>
public sealed class StaleFrameConditionEvaluatorTests {
  private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
  private const string Hint = "Check the screen capture of the device, or increase Service:DeviceLiveness:StaleFrameWaitMs.";

  /// <summary>A gate whose wait adds <paramref name="waitMs"/> to the wait sum at the first <paramref name="waitingCalls"/> waits.</summary>
  private static FrameReadScope Gate(
      FakeTimeProvider clock, int waitMs, int waitingCalls = int.MaxValue, bool result = true, bool loop = true) {
    FrameReadScope? scope = null;
    var calls = 0;
    scope = new FrameReadScope(
      5000,
      clock,
      _ => {
        if (++calls <= waitingCalls && waitMs > 0) {
          scope!.AddFrameWait(waitMs);
          clock.Advance(TimeSpan.FromMilliseconds(waitMs));
        }

        return Task.FromResult(result);
      },
      requestCapture: () => loop,
      staleFrameWaitMs: 10000);
    return scope;
  }

  private static FrameReadInfo Fresh(string id) => new(id, 90, false, T0);

  private static FrameReadInfo Stale(string id) => new(id, 9000, true, T0.AddMilliseconds(-9000));

  /// <summary>An image evaluator that gives the frames of <paramref name="reads"/> in order (the last one repeats).</summary>
  private static Func<Condition, CancellationToken, Task<bool>> Images(
      FrameReadScope gate, bool seen, params FrameReadInfo[] reads) {
    var index = 0;
    return (_, _) => {
      var info = reads[Math.Min(index++, reads.Length - 1)];
      gate.LastRead = info;
      ImageDetectionPassScope.Current!.LastPass = new ImageDetectionPass(true, seen ? 0.97 : 0.1, info);
      return Task.FromResult(seen);
    };
  }

  private static async Task<(ConditionEvaluation Outcome, IReadOnlyList<Dictionary<string, object?>> Operands)> RunAsync(
      SequenceStepCondition condition, FrameReadScope gate, Func<Condition, CancellationToken, Task<bool>>? images) {
    using var gatePush = FrameReadScope.Push(gate);
    using var push = ConditionOperandTraceScope.Push(out var collector);
    var outcome = await SequenceStepConditionEvaluator.EvaluateAsync(
      condition, images, new Dictionary<string, string>(), CancellationToken.None);
    return (outcome, collector.Results);
  }

  [Fact]
  public async Task AnImageLeafThatWaitedGivesItsNormalResultAndShowsTheWait() {
    var clock = new FakeTimeProvider(T0);
    var gate = Gate(clock, 3000);

    var (outcome, operands) = await RunAsync(
      new ImageVisibleStepCondition { ImageId = "boss" }, gate, Images(gate, true, Fresh("new")));

    outcome.Value.Should().BeTrue();
    var entry = operands.Should().ContainSingle().Which;
    entry["frameWaitMs"].Should().Be(3000L);
    entry["frameWaitLimitMs"].Should().Be(10000L);
    entry["captureId"].Should().Be("new");
  }

  [Fact]
  public async Task AnImageLeafThatDidNotWaitHasNoWaitKeys() {
    var gate = Gate(new FakeTimeProvider(T0), 0);

    var (outcome, operands) = await RunAsync(
      new ImageVisibleStepCondition { ImageId = "boss" }, gate, Images(gate, true, Fresh("new")));

    outcome.Value.Should().BeTrue();
    var entry = operands.Should().ContainSingle().Which;
    entry.Should().NotContainKey("frameWaitMs").And.NotContainKey("frameWaitLimitMs");
  }

  [Fact]
  public async Task AnUnusableFirstReadWithTimeLeftWaitsAndReadsAgain() {
    var gate = Gate(new FakeTimeProvider(T0), 0);
    var calls = 0;
    var inner = Images(gate, true, Stale("old"), Fresh("new"));
    Func<Condition, CancellationToken, Task<bool>> images = (c, t) => {
      calls++;
      return inner(c, t);
    };

    var (outcome, operands) = await RunAsync(new ImageVisibleStepCondition { ImageId = "boss" }, gate, images);

    outcome.Value.Should().BeTrue();
    calls.Should().Be(2);
    operands.Should().ContainSingle().Which["captureId"].Should().Be("new");
  }

  [Fact]
  public async Task AnUnusableReadWithNoTimeLeftFailsWithStaleFrame() {
    var clock = new FakeTimeProvider(T0);
    var gate = Gate(clock, 0);
    var inner = Images(gate, false, Stale("old"));
    Func<Condition, CancellationToken, Task<bool>> images = (c, t) => {
      clock.Advance(TimeSpan.FromMilliseconds(10000));
      return inner(c, t);
    };
    using var gatePush = FrameReadScope.Push(gate);
    using var push = ConditionOperandTraceScope.Push(out var collector);

    var act = () => SequenceStepConditionEvaluator.EvaluateAsync(
      new ImageVisibleStepCondition { ImageId = "boss", Negate = true }, images, new Dictionary<string, string>(), CancellationToken.None);

    var ex = (await act.Should().ThrowAsync<ConditionEvaluationException>()).Which;
    ex.Kind.Should().Be(ConditionEvaluationFailureKind.StaleFrame);
    collector.Results.Should().ContainSingle().Which["result"].Should().Be(false);
  }

  [Fact]
  public async Task AnUnusableReadWithNoCaptureLoopFailsAtOnce() {
    var gate = Gate(new FakeTimeProvider(T0), 0, loop: false);
    var calls = 0;
    var inner = Images(gate, false, Stale("old"));
    Func<Condition, CancellationToken, Task<bool>> images = (c, t) => {
      calls++;
      return inner(c, t);
    };
    using var gatePush = FrameReadScope.Push(gate);

    var act = () => SequenceStepConditionEvaluator.EvaluateAsync(
      new ImageVisibleStepCondition { ImageId = "boss" }, images, new Dictionary<string, string>(), CancellationToken.None);

    await act.Should().ThrowAsync<ConditionEvaluationException>();
    calls.Should().Be(1);
  }

  [Fact]
  public async Task AFailedWaitThrowsStaleFrameWithTheWaitTextAndNeverGivesTrueForANegatedLeaf() {
    var clock = new FakeTimeProvider(T0);
    // The failed wait leaves the old frame in the scope.
    FrameReadScope? scope = null;
    scope = new FrameReadScope(
      5000,
      clock,
      _ => {
        scope!.AddFrameWait(9000);
        scope.LastRead = new FrameReadInfo("old", 800, false, T0.AddMilliseconds(-800));
        return Task.FromResult(false);
      },
      requestCapture: () => true,
      staleFrameWaitMs: 10000);
    scope.MarkStepEnded();
    using var gatePush = FrameReadScope.Push(scope);
    using var push = ConditionOperandTraceScope.Push(out var collector);

    var act = () => SequenceStepConditionEvaluator.EvaluateAsync(
      new ImageVisibleStepCondition { ImageId = "boss", Negate = true },
      (_, _) => Task.FromResult(false), new Dictionary<string, string>(), CancellationToken.None);

    var ex = (await act.Should().ThrowAsync<ConditionEvaluationException>()).Which;
    ex.Kind.Should().Be(ConditionEvaluationFailureKind.StaleFrame);
    ex.Message.Should().StartWith("stale_frame:").And.EndWith(
      "; no new frame in 9000 ms (limit 10000 ms). " + Hint);
    var entry = collector.Results.Should().ContainSingle().Which;
    entry["frameWaitMs"].Should().Be(9000L);
    entry["frameWaitLimitMs"].Should().Be(10000L);
    entry["failureReason"]!.ToString().Should().Contain("no new frame in 9000 ms");
  }

  [Fact]
  public async Task AnImageIdsListWaitsOnlyForTheFirstCheck() {
    var gate = Gate(new FakeTimeProvider(T0), 3000, waitingCalls: 1);

    var (outcome, operands) = await RunAsync(
      new ImageVisibleStepCondition { ImageIds = new[] { "a", "b" } }, gate, Images(gate, false, Fresh("new")));

    outcome.Value.Should().BeFalse();
    operands.Should().HaveCount(2);
    operands[0]["frameWaitMs"].Should().Be(3000L);
    operands[1].Should().NotContainKey("frameWaitMs");
  }

  [Fact]
  public async Task AnAllCompositeWaitsOnlyForTheFirstLeaf() {
    var gate = Gate(new FakeTimeProvider(T0), 3000, waitingCalls: 1);
    var condition = new AllStepCondition {
      Children = new SequenceStepCondition[] {
        new ImageVisibleStepCondition { ImageId = "a" },
        new ImageVisibleStepCondition { ImageId = "b" }
      }
    };

    var (outcome, operands) = await RunAsync(condition, gate, Images(gate, true, Fresh("new")));

    outcome.Value.Should().BeTrue();
    operands.Should().HaveCount(2);
    operands[0]["frameWaitMs"].Should().Be(3000L);
    operands[1].Should().NotContainKey("frameWaitMs");
  }

  [Fact]
  public async Task AnOcrLeafThatWaitedShowsTheWait() {
    var gate = Gate(new FakeTimeProvider(T0), 3000);
    var ocr = new OcrTextEvaluationScope((_, _) => {
      gate.LastRead = Fresh("new");
      return Task.FromResult(new OcrTextReadResult("250", null, null, "new", 90));
    });
    using var ocrPush = OcrTextEvaluationScope.Push(ocr);

    var (outcome, operands) = await RunAsync(Expect("250"), gate, null);

    outcome.Value.Should().BeTrue();
    var entry = operands.Should().ContainSingle().Which;
    entry["frameWaitMs"].Should().Be(3000L);
    entry["frameWaitLimitMs"].Should().Be(10000L);
  }

  [Fact]
  public async Task AnOcrLeafWithAnUnusableFirstReadReadsAgain() {
    var gate = Gate(new FakeTimeProvider(T0), 0);
    var reads = 0;
    var ocr = new OcrTextEvaluationScope((_, _) => {
      gate.LastRead = ++reads == 1 ? Stale("old") : Fresh("new");
      return Task.FromResult(new OcrTextReadResult("250", null, null, "x", 90));
    });
    using var ocrPush = OcrTextEvaluationScope.Push(ocr);

    var (outcome, _) = await RunAsync(Expect("250"), gate, null);

    outcome.Value.Should().BeTrue();
    reads.Should().Be(2);
  }

  [Fact]
  public async Task AnOcrLeafThatNeverGetsAUsableFrameFailsWithStaleFrame() {
    var gate = Gate(new FakeTimeProvider(T0), 0, loop: false);
    var ocr = new OcrTextEvaluationScope((_, _) => {
      gate.LastRead = Stale("old");
      return Task.FromResult(new OcrTextReadResult("250", null, null, "x", 90));
    });
    using var ocrPush = OcrTextEvaluationScope.Push(ocr);
    using var gatePush = FrameReadScope.Push(gate);

    var act = () => SequenceStepConditionEvaluator.EvaluateAsync(
      Expect("250", negate: true), null, new Dictionary<string, string>(), CancellationToken.None);

    var ex = (await act.Should().ThrowAsync<ConditionEvaluationException>()).Which;
    ex.Kind.Should().Be(ConditionEvaluationFailureKind.StaleFrame);
    ocr.Drain().Should().ContainSingle().Which.Reason.Should().Be(OcrTextFailureReasons.StaleFrame);
  }

  [Fact]
  public void TheLogLineShowsTheWaitOnlyWhenTheCheckWaited() {
    var frame = new FrameReadInfo("c1", 120, false, T0);

    SequenceStepConditionEvaluator.ImageVisibleLogLine("boss", frame, 0.97).Should()
      .Be("imageVisible(boss) capture=c1 ageMs=120 score=0.970");
    SequenceStepConditionEvaluator.ImageVisibleLogLine("boss", frame, 0.97, 3000).Should()
      .Be("imageVisible(boss) capture=c1 ageMs=120 waitMs=3000 score=0.970");
    SequenceStepConditionEvaluator.ImageVisibleLogLine("boss", null, null, 3000).Should()
      .Be("imageVisible(boss) capture=none waitMs=3000 score=none");
  }
}
