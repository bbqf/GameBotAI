using System;
using System.Collections.Generic;
using System.Linq;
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

#pragma warning disable CA2007

namespace GameBot.UnitTests.Sequences;

/// <summary>Feature 223: the operand results that the evaluator collects for each reached leaf.</summary>
public sealed class GuardConditionTraceTests {
  private static readonly DateTimeOffset T0 = new(2026, 12, 6, 2, 16, 0, TimeSpan.Zero);

  /// <summary>An image evaluator that shows the images of <paramref name="visible"/> with a pass that has frame data.</summary>
  private static Func<Condition, CancellationToken, Task<bool>> Images(params string[] visible) => (condition, _) => {
    var seen = visible.Contains(condition.TargetId, StringComparer.Ordinal);
    var pass = ImageDetectionPassScope.Current;
    if (pass is not null) {
      pass.LastPass = new ImageDetectionPass(true, seen ? 0.97 : 0.12, new FrameReadInfo("cap1", 120, false, T0));
    }

    return Task.FromResult(seen);
  };

  private static async Task<(ConditionEvaluation Outcome, IReadOnlyList<Dictionary<string, object?>> Operands)> RunAsync(
      SequenceStepCondition condition,
      Func<Condition, CancellationToken, Task<bool>>? images = null,
      IReadOnlyDictionary<string, string>? outcomes = null) {
    using var push = ConditionOperandTraceScope.Push(out var collector);
    var outcome = await SequenceStepConditionEvaluator.EvaluateAsync(
      condition, images ?? Images(), outcomes ?? new Dictionary<string, string>(), CancellationToken.None);
    return (outcome, collector.Results);
  }

  [Fact]
  public async Task ASingleImageVisibleLeafGivesOneEntryWithTheFrameData() {
    var (outcome, operands) = await RunAsync(new ImageVisibleStepCondition { ImageId = "boss" }, Images("boss"));

    outcome.Value.Should().BeTrue();
    var entry = operands.Should().ContainSingle().Which;
    entry["operandType"].Should().Be("imageVisible");
    entry["targetRef"].Should().Be("boss");
    entry["expectedState"].Should().Be("visible");
    entry["threshold"].Should().Be(0.85);
    entry["negate"].Should().Be(false);
    entry["rawResult"].Should().Be(true);
    entry["result"].Should().Be(true);
    entry["score"].Should().Be(0.97);
    entry["captureId"].Should().Be("cap1");
    entry["frameAgeMs"].Should().Be(120L);
  }

  [Fact]
  public async Task TheSetMinSimilarityIsTheThresholdAndNegateChangesTheResult() {
    var (outcome, operands) = await RunAsync(
      new ImageVisibleStepCondition { ImageId = "boss", MinSimilarity = 0.9, Negate = true }, Images("boss"));

    outcome.Value.Should().BeFalse();
    var entry = operands.Single();
    entry["threshold"].Should().Be(0.9);
    entry["negate"].Should().Be(true);
    entry["rawResult"].Should().Be(true);
    entry["result"].Should().Be(false);
  }

  [Fact]
  public async Task ACompositeGivesOneEntryForEachReachedLeafInOrder() {
    var condition = new AllStepCondition {
      Children = new SequenceStepCondition[] {
        new CommandOutcomeStepCondition { StepRef = "p1", ExpectedState = "skipped", Negate = true },
        new ImageVisibleStepCondition { ImageId = "boss", Negate = true }
      }
    };

    var (outcome, operands) = await RunAsync(condition, Images("boss"), new Dictionary<string, string> { ["p1"] = "succeeded" });

    outcome.Value.Should().BeFalse();
    operands.Select(o => (string)o["operandType"]!).Should().Equal("commandOutcome", "imageVisible");
    operands[0]["targetRef"].Should().Be("p1");
    operands[0]["expectedState"].Should().Be("skipped");
    operands[0]["result"].Should().Be(true);
    operands[1]["result"].Should().Be(false);
  }

  [Fact]
  public async Task ALeafThatTheShortCircuitDoesNotReachHasNoEntry() {
    var condition = new AllStepCondition {
      Children = new SequenceStepCondition[] {
        new CommandOutcomeStepCondition { StepRef = "p1", ExpectedState = "skipped" },
        new ImageVisibleStepCondition { ImageId = "boss" }
      }
    };

    var (outcome, operands) = await RunAsync(condition, outcomes: new Dictionary<string, string> { ["p1"] = "succeeded" });

    outcome.Value.Should().BeFalse();
    operands.Should().ContainSingle().Which["operandType"].Should().Be("commandOutcome");
  }

  [Fact]
  public async Task AnImageListGivesOneEntryForEachCheckedImage() {
    var condition = new ImageVisibleStepCondition { ImageIds = new[] { "a", "b" } };

    var (outcome, operands) = await RunAsync(condition, Images("b"));

    outcome.Value.Should().BeTrue();
    operands.Select(o => (string)o["targetRef"]!).Should().Equal("a", "b");
    operands.Select(o => (bool)o["result"]!).Should().Equal(false, true);
  }

  [Fact]
  public async Task TheOtherLeafTypesGiveTheCommonKeys() {
    var leaves = new SequenceStepCondition[] {
      new CommandStepOutcomeStepCondition { StepRef = "s1", CommandStepOrder = 2, ExpectedState = "succeeded" },
      new MatchedImageStepCondition { StepRef = "s1", ImageId = "boss" },
      new LastRunStepCondition { Sequence = "self", Status = "success", Within = "01:00:00" }
    };

    foreach (var leaf in leaves) {
      var (_, operands) = await RunAsync(leaf);

      var entry = operands.Should().ContainSingle().Which;
      entry["operandType"].Should().Be(leaf.Type);
      entry.Keys.Should().Contain(new[] { "targetRef", "expectedState", "threshold", "negate", "rawResult", "result" });
      entry["threshold"].Should().BeNull();
    }
  }

  [Fact]
  public async Task AParameterLeafGivesTheNameAndTheExpectedValue() {
    var condition = new ParameterStepCondition {
      Name = "mode", Operator = "equals", Value = new ParameterConditionValue("fast", false), ResolvedValue = "fast"
    };

    var (outcome, operands) = await RunAsync(condition);

    outcome.Value.Should().BeTrue();
    var entry = operands.Single();
    entry["operandType"].Should().Be("parameter");
    entry["targetRef"].Should().Be("mode");
    entry["expectedState"].Should().Be("equals fast");
  }

  [Fact]
  public async Task AStaleFrameFailureAddsTheEntryWithTheFailureReasonBeforeTheThrow() {
    var gate = new FrameReadScope(5000, new FakeTimeProvider(T0));
    gate.MarkStepEnded();
    using var gatePush = FrameReadScope.Push(gate);
    Func<Condition, CancellationToken, Task<bool>> images = (_, _) => {
      var info = new FrameReadInfo("old", 300, false, T0.AddMilliseconds(-300));
      gate.LastRead = info;
      ImageDetectionPassScope.Current!.LastPass = new ImageDetectionPass(true, 0.2, info);
      return Task.FromResult(false);
    };
    using var push = ConditionOperandTraceScope.Push(out var collector);

    var act = () => SequenceStepConditionEvaluator.EvaluateAsync(
      new ImageVisibleStepCondition { ImageId = "boss", Negate = true }, images, new Dictionary<string, string>(), CancellationToken.None);

    await act.Should().ThrowAsync<ConditionEvaluationException>();
    var entry = collector.Results.Should().ContainSingle().Which;
    entry["failureReason"]!.ToString().Should().Contain("captured before the end of the previous step");
    entry["result"].Should().Be(false);
    entry["captureId"].Should().Be("old");
  }

  [Fact]
  public async Task WithNoCollectorNothingIsCollected() {
    ConditionOperandTraceScope.Current.Should().BeNull();

    var outcome = await SequenceStepConditionEvaluator.EvaluateAsync(
      new ImageVisibleStepCondition { ImageId = "boss" }, Images("boss"), new Dictionary<string, string>(), CancellationToken.None);

    outcome.Value.Should().BeTrue();
    ConditionOperandTraceScope.Current.Should().BeNull();
  }

  [Fact]
  public async Task AnOcrLeafGivesTheFrameDataTheTextAndTheConfidence() {
    var ocr = new OcrTextEvaluationScope((_, _) => Task.FromResult(new OcrTextReadResult("12:34:56", "12:34:56", null, "capA", 80, 0.42)));
    using var ocrPush = OcrTextEvaluationScope.Push(ocr);

    var (outcome, operands) = await RunAsync(new OcrTextStepCondition {
      Region = new PixelRegion(10, 20, 100, 40), Pattern = @"\d+:\d+:\d+", Parser = "hh:mm:ss"
    });

    outcome.Value.Should().BeTrue();
    var entry = operands.Single();
    entry["operandType"].Should().Be("ocrText");
    entry["region"].Should().Be("10,20,100,40");
    entry["expectedState"].Should().Be(@"\d+:\d+:\d+");
    entry["parser"].Should().Be("hh:mm:ss");
    entry["readText"].Should().Be("12:34:56");
    entry["captureId"].Should().Be("capA");
    entry["frameAgeMs"].Should().Be(80L);
    entry["ocrConfidence"].Should().Be(0.42);
    entry["failureReason"].Should().BeNull();
    entry["result"].Should().Be(true);
  }

  [Fact]
  public async Task TwoOcrReadsGiveTwoEntriesWithTheirOwnCaptureIds() {
    var reads = 0;
    var ocr = new OcrTextEvaluationScope((_, _) => {
      reads++;
      return Task.FromResult(reads == 1
        ? new OcrTextReadResult("Ready", null, null, "cap1", 10, 0.9)
        : new OcrTextReadResult(string.Empty, null, null, "cap2", 20, null));
    });
    using var ocrPush = OcrTextEvaluationScope.Push(ocr);
    var region = new PixelRegion(0, 0, 10, 10);
    var condition = new AnyStepCondition {
      Children = new SequenceStepCondition[] {
        new OcrTextStepCondition { Region = region, Expected = "x" },
        new OcrTextStepCondition { Region = region, Expected = "Ready" }
      }
    };

    var (_, operands) = await RunAsync(condition);

    operands.Select(o => (string?)o["captureId"]).Should().Equal("cap1", "cap2");
    operands[1]["ocrConfidence"].Should().BeNull();
  }
}
