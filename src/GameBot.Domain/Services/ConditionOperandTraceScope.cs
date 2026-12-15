using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using GameBot.Domain.Commands;

namespace GameBot.Domain.Services;

/// <summary>
/// Collects one operand result for each condition leaf that one guard evaluation reaches (feature 223).
/// It is ambient for the time of the evaluation, the same pattern as <c>ImageDetectionPassScope</c>.
/// <para>
/// With no scope, the evaluator adds nothing. Thus triggers and the conditions of while-Loop and
/// repeatUntil do not change. If and Break conditions push their own scope (feature 224).
/// </para>
/// </summary>
public sealed class ConditionOperandTraceScope {
  private static readonly AsyncLocal<ConditionOperandTraceScope?> Ambient = new();
  private readonly List<Dictionary<string, object?>> _results = new();
  private readonly object _gate = new();

  private ConditionOperandTraceScope() { }

  /// <summary>The collector of the current async flow, or null.</summary>
  public static ConditionOperandTraceScope? Current => Ambient.Value;

  /// <summary>The operand results in the order of the evaluation. This is a copy.</summary>
  public IReadOnlyList<Dictionary<string, object?>> Results {
    get {
      lock (_gate) return _results.ToArray();
    }
  }

  /// <summary>
  /// Makes a new empty collector current until the returned handle is disposed. The dispose makes the
  /// earlier collector current again.
  /// </summary>
  public static IDisposable Push() {
    var previous = Ambient.Value;
    Ambient.Value = new ConditionOperandTraceScope();
    return new Restore(previous);
  }

  /// <summary>
  /// Makes a new empty collector current and returns it with the handle that restores the earlier one.
  /// </summary>
  public static IDisposable Push(out ConditionOperandTraceScope scope) {
    var previous = Ambient.Value;
    scope = new ConditionOperandTraceScope();
    Ambient.Value = scope;
    return new Restore(previous);
  }

  /// <summary>Adds one operand result. This method is safe for use from many threads.</summary>
  public void Add(Dictionary<string, object?> entry) {
    ArgumentNullException.ThrowIfNull(entry);
    lock (_gate) _results.Add(entry);
  }

  private sealed class Restore : IDisposable {
    private readonly ConditionOperandTraceScope? _previous;
    private bool _disposed;

    public Restore(ConditionOperandTraceScope? previous) => _previous = previous;

    public void Dispose() {
      if (_disposed) return;
      _disposed = true;
      Ambient.Value = _previous;
    }
  }
}

/// <summary>
/// Builds the operand result entries of feature 223. The keys are in the contract
/// <c>condition-trace-operand-results.md</c>.
/// </summary>
internal static class ConditionOperandEntries {
  /// <summary>Adds the entry of a leaf that does not read the screen. No collector: nothing happens.</summary>
  internal static void AddPlainLeaf(SequenceStepCondition condition, bool rawResult) {
    var scope = ConditionOperandTraceScope.Current;
    if (scope is null) return;
    var (target, expected) = Describe(condition);
    scope.Add(Common(condition.Type, target, expected, null, condition.Negate, rawResult));
  }

  /// <summary>Adds the entry of one image check.</summary>
  internal static void AddImage(
      string imageId,
      ImageVisibleStepCondition image,
      bool rawResult,
      double? score,
      GameBot.Domain.Sessions.FrameReadInfo? frame,
      string? failureReason,
      bool thrown) {
    var scope = ConditionOperandTraceScope.Current;
    if (scope is null) return;
    var entry = Common(
      image.Type, imageId, "visible", image.MinSimilarity ?? SequenceStepConditionEvaluator.DefaultImageThreshold,
      image.Negate, rawResult);
    entry["score"] = score;
    entry["captureId"] = frame?.FrameId;
    entry["frameAgeMs"] = frame?.AgeMs;
    if (failureReason is not null) entry["failureReason"] = failureReason;
    AddFrameWait(entry);
    // A check that throws gives no leaf result, so the result stays false.
    if (thrown) entry["result"] = false;
    scope.Add(entry);
  }

  /// <summary>Adds the entry of one <c>ocrText</c> read.</summary>
  internal static void AddOcr(
      OcrTextStepCondition condition,
      bool rawResult,
      string? readText,
      string? captureId,
      long? frameAgeMs,
      double? confidence,
      string? failureReason,
      bool thrown) {
    var scope = ConditionOperandTraceScope.Current;
    if (scope is null) return;
    var expected = condition.Pattern is not null ? condition.Pattern : condition.Expected;
    var entry = Common(condition.Type, null, expected, null, condition.Negate, rawResult);
    entry["region"] = condition.Region?.Describe();
    entry["parser"] = string.IsNullOrWhiteSpace(condition.Parser) ? null : condition.Parser;
    entry["readText"] = readText;
    entry["captureId"] = captureId;
    entry["frameAgeMs"] = frameAgeMs;
    entry["ocrConfidence"] = confidence;
    entry["failureReason"] = failureReason;
    AddFrameWait(entry);
    if (thrown) entry["result"] = false;
    scope.Add(entry);
  }

  // Feature 234: a check that waited for a frame shows the wait and its limit. A check with no wait has no such keys.
  private static void AddFrameWait(Dictionary<string, object?> entry) {
    var frameScope = GameBot.Domain.Sessions.FrameReadScope.Current;
    if (frameScope is null || frameScope.FrameWaitMs <= 0) return;
    entry["frameWaitMs"] = frameScope.FrameWaitMs;
    entry["frameWaitLimitMs"] = frameScope.FrameWaitLimitMs;
  }

  private static Dictionary<string, object?> Common(
      string type, string? target, string? expected, double? threshold, bool negate, bool rawResult) => new() {
        ["operandType"] = type,
        ["targetRef"] = target,
        ["expectedState"] = expected,
        ["threshold"] = threshold,
        ["negate"] = negate,
        ["rawResult"] = rawResult,
        ["result"] = negate ? !rawResult : rawResult
      };

  private static (string? Target, string? Expected) Describe(SequenceStepCondition condition) => condition switch {
    CommandOutcomeStepCondition outcome => (outcome.StepRef, outcome.ExpectedState),
    CommandStepOutcomeStepCondition stepOutcome => (
      stepOutcome.StepRef,
      string.Format(CultureInfo.InvariantCulture, "order {0}: {1}", stepOutcome.CommandStepOrder, stepOutcome.ExpectedState)),
    MatchedImageStepCondition matched => (matched.StepRef, matched.ImageId),
    ParameterStepCondition parameter => (
      parameter.Name, string.Format(CultureInfo.InvariantCulture, "{0} {1}", parameter.Operator, parameter.Value?.Text)),
    LastRunStepCondition lastRun => (lastRun.Sequence, lastRun.Status),
    _ => (null, null)
  };
}
