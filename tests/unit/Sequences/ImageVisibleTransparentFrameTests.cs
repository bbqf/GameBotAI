using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Commands;
using GameBot.Domain.Commands.Blocks;
using GameBot.Domain.Services;
using GameBot.Domain.Sessions;
using GameBot.Domain.Vision;
using GameBot.Service.Services.SequenceExecution;
using GameBot.UnitTests.Queues;
using Xunit;

#pragma warning disable CA2007

namespace GameBot.UnitTests.Sequences;

/// <summary>Feature 232: an image or OCR condition in a transparent period.</summary>
[SupportedOSPlatform("windows")]
public sealed class ImageVisibleTransparentFrameTests : IDisposable {
  private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
  private readonly Bitmap _bitmap = new(1, 1);
  private readonly FakeTimeProvider _clock = new(T0);

  public void Dispose() => _bitmap.Dispose();

  private CachedFrame? Current { get; set; }

  private int EvaluatorCalls { get; set; }

  private TransparentCaptureState State { get; set; } = TransparentCaptureState.Empty;

  private CachedFrame Normal(string id) => new(new byte[] { 1 }, _bitmap, _clock.GetUtcNow().AddMilliseconds(-100), 1, 1) { FrameId = id };

  private Func<Condition, CancellationToken, Task<bool>> Evaluator(bool showsImage) => (_, _) => {
    EvaluatorCalls++;
    var frame = Current;
    var pass = ImageDetectionPassScope.Current;
    if (frame is null || !FrameReadScope.Admit(frame)) {
      if (pass is not null) pass.LastPass = new ImageDetectionPass(false, null, FrameReadScope.Current?.LastRead);
      return Task.FromResult(false);
    }

    if (pass is not null) pass.LastPass = new ImageDetectionPass(true, showsImage ? 0.97 : 0.12, FrameReadScope.Current?.LastRead);
    return Task.FromResult(showsImage);
  };

  /// <summary>A scope with the service wait. Each wait check moves the clock by <paramref name="stepMs"/> and runs <paramref name="onCheck"/>.</summary>
  private FrameReadScope Scope(int transparentWaitMs, int stepMs, Action<int>? onCheck = null, Action? onFault = null) {
    FrameReadScope? scope = null;
    var checks = 0;
    scope = new FrameReadScope(
      5000,
      _clock,
      token => SequenceExecutionService.WaitForFreshFrameAsync(
        () => {
          checks++;
          _clock.Advance(TimeSpan.FromMilliseconds(stepMs));
          onCheck?.Invoke(checks);
          return Current;
        },
        scope!,
        50,
        token),
      () => State,
      transparentWaitMs,
      onTransparentFault: onFault);
    scope.MarkStepEnded();
    return scope;
  }

  private static ImageVisibleStepCondition Visible(bool negate = false) => new() { ImageId = "boss", Negate = negate };

  private static Task<ConditionEvaluation> EvaluateAsync(SequenceStepCondition condition, Func<Condition, CancellationToken, Task<bool>> evaluator) =>
    SequenceStepConditionEvaluator.EvaluateAsync(condition, evaluator, new Dictionary<string, string>(), CancellationToken.None);

  [Fact]
  public async Task AnImageVisibleLeafAfterATransparentPeriodGivesTheRealScoreOfTheNextNormalFrame() {
    Current = null;
    State = new TransparentCaptureState(2, 2, T0, T0.AddMilliseconds(100));
    using var push = FrameReadScope.Push(Scope(10000, 300, check => {
      if (check == 3) {
        Current = Normal("normal");
        State = State.WithNormal();
      }
    }));
    using var log = CommandStepStateScope.Push(new CommandStepStateScope());

    var result = await EvaluateAsync(Visible(), Evaluator(showsImage: true));

    result.Value.Should().BeTrue();
    CommandStepStateScope.DrainLog().Should().Contain("capture=normal").And.Contain("score=0.970");
  }

  [Fact]
  public async Task AnImageVisibleLeafInATransparentPeriodLongerThanTheLimitFailsWithCaptureTransparent() {
    Current = null;
    State = new TransparentCaptureState(5, 5, T0, T0.AddMilliseconds(100));
    using var push = FrameReadScope.Push(Scope(1000, 400));

    var act = () => EvaluateAsync(Visible(), Evaluator(showsImage: true));

    var ex = (await act.Should().ThrowAsync<ConditionEvaluationException>()).Which;
    ex.Kind.Should().Be(ConditionEvaluationFailureKind.StaleFrame);
    ex.Message.Should().StartWith("capture_transparent:");
    EvaluatorCalls.Should().Be(0, "no pass runs, so no score of 0 is made from a transparent frame");
  }

  [Fact]
  public async Task ANegatedLeafIsNeverTrueInATransparentPeriod() {
    Current = null;
    State = new TransparentCaptureState(5, 5, T0, T0.AddMilliseconds(100));
    using var push = FrameReadScope.Push(Scope(1000, 400));

    var act = () => EvaluateAsync(Visible(negate: true), Evaluator(showsImage: false));

    (await act.Should().ThrowAsync<ConditionEvaluationException>()).Which.Message.Should().StartWith("capture_transparent:");
  }

  [Fact]
  public async Task AnOcrLeafInATransparentPeriodLongerThanTheLimitFailsWithCaptureTransparent() {
    Current = null;
    State = new TransparentCaptureState(5, 5, T0, T0.AddMilliseconds(100));
    using var push = FrameReadScope.Push(Scope(1000, 400));
    var readerCalls = 0;
    var ocr = new OcrTextEvaluationScope((_, _) => {
      readerCalls++;
      return Task.FromResult(new OcrTextReadResult("x", null, null, "f", 1));
    });
    using var ocrPush = OcrTextEvaluationScope.Push(ocr);
    var condition = new OcrTextStepCondition { Expected = "12:00:00", Region = new PixelRegion(0, 0, 1, 1) };

    var act = () => EvaluateAsync(condition, Evaluator(showsImage: true));

    var ex = (await act.Should().ThrowAsync<ConditionEvaluationException>()).Which;
    ex.Kind.Should().Be(ConditionEvaluationFailureKind.StaleFrame);
    ex.Message.Should().StartWith("capture_transparent:");
    readerCalls.Should().Be(0);
  }

  [Fact]
  public async Task AnImageVisibleLeafThatFailsWithCaptureTransparentCallsTheFaultCallbackOnce() {
    Current = null;
    State = new TransparentCaptureState(5, 5, T0, T0.AddMilliseconds(100));
    var faults = 0;
    using var push = FrameReadScope.Push(Scope(1000, 400, onFault: () => faults++));

    var act = () => EvaluateAsync(Visible(), Evaluator(showsImage: true));

    await act.Should().ThrowAsync<ConditionEvaluationException>();
    faults.Should().Be(1);
  }

  [Fact]
  public async Task AnOcrLeafThatFailsWithCaptureTransparentCallsTheFaultCallbackOnce() {
    Current = null;
    State = new TransparentCaptureState(5, 5, T0, T0.AddMilliseconds(100));
    var faults = 0;
    using var push = FrameReadScope.Push(Scope(1000, 400, onFault: () => faults++));
    var ocr = new OcrTextEvaluationScope((_, _) => Task.FromResult(new OcrTextReadResult("x", null, null, "f", 1)));
    using var ocrPush = OcrTextEvaluationScope.Push(ocr);
    var condition = new OcrTextStepCondition { Expected = "12:00:00", Region = new PixelRegion(0, 0, 1, 1) };

    var act = () => EvaluateAsync(condition, Evaluator(showsImage: true));

    await act.Should().ThrowAsync<ConditionEvaluationException>();
    faults.Should().Be(1);
  }

  [Fact]
  public async Task AStaleFrameFailureDoesNotCallTheFaultCallback() {
    // An old normal frame, no transparent capture: the failure is stale_frame, not capture_transparent.
    Current = new CachedFrame(new byte[] { 1 }, _bitmap, T0.AddMinutes(-5), 1, 1) { FrameId = "old" };
    State = TransparentCaptureState.Empty;
    var faults = 0;
    using var push = FrameReadScope.Push(Scope(1000, 400, onFault: () => faults++));

    var act = () => EvaluateAsync(Visible(), Evaluator(showsImage: true));

    var ex = (await act.Should().ThrowAsync<ConditionEvaluationException>()).Which;
    ex.Message.Should().StartWith("stale_frame:");
    faults.Should().Be(0);
  }
}
