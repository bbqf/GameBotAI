using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using GameBot.Domain.Commands;
using GameBot.Domain.Commands.Blocks;

namespace GameBot.Domain.Services;

/// <summary>Why a condition could not be evaluated at all, as distinct from evaluating to false.</summary>
public enum ConditionEvaluationFailureKind {
  /// <summary>No image evaluator was supplied, so an <c>imageVisible</c> leaf cannot be answered.</summary>
  ImageEvaluatorUnavailable,

  /// <summary>A <c>commandOutcome</c> leaf names a step whose outcome is not available.</summary>
  CommandOutcomeUnavailable,

  /// <summary>The condition is of a kind this evaluator does not know how to answer.</summary>
  UnsupportedCondition,

  /// <summary>
  /// A placeholder in the condition has no value in scope (feature 114). <c>Detail</c> holds the
  /// parameter name.
  /// </summary>
  ParameterUnresolved,

  /// <summary>
  /// A placeholder in the condition resolved, but the result is not usable (feature 165). For example,
  /// a resolved <c>ocrText.pattern</c> is not a valid regular expression. <c>Detail</c> holds the
  /// parameter name.
  /// </summary>
  ParameterValueInvalid,

  /// <summary>
  /// The frame in memory stayed stale for the wait of an <c>imageVisible</c> or <c>ocrText</c> leaf
  /// (feature 197, FR-006). The message contains <c>stale_frame</c> and the frame age. <c>Detail</c> holds
  /// the frame id.
  /// </summary>
  StaleFrame
}

/// <summary>
/// Raised when a condition cannot be evaluated. Deliberately distinct from a condition that
/// evaluates to <c>false</c>: a guard that could not be answered must not be treated as "the screen
/// did not match", because that silently turns a broken setup into a skipped step.
/// </summary>
public sealed class ConditionEvaluationException : InvalidOperationException {
  /// <summary>What went wrong, so a caller can render its own message.</summary>
  public ConditionEvaluationFailureKind Kind { get; }

  /// <summary>The relevant identifier, such as the unresolvable step reference. May be empty.</summary>
  public string Detail { get; }

  /// <summary>Creates a failure of the given kind.</summary>
  public ConditionEvaluationException(ConditionEvaluationFailureKind kind, string detail, string message)
    : base(message) {
    Kind = kind;
    Detail = detail ?? string.Empty;
  }

  /// <summary>Creates a failure with no specific kind. Present to satisfy the standard exception shape.</summary>
  public ConditionEvaluationException() : this(ConditionEvaluationFailureKind.UnsupportedCondition, string.Empty, "Condition evaluation failed.") { }

  /// <summary>Creates a failure with a message. Present to satisfy the standard exception shape.</summary>
  public ConditionEvaluationException(string message) : this(ConditionEvaluationFailureKind.UnsupportedCondition, string.Empty, message) { }

  /// <summary>Creates a failure wrapping an inner exception.</summary>
  public ConditionEvaluationException(string message, Exception innerException) : base(message, innerException) {
    Kind = ConditionEvaluationFailureKind.UnsupportedCondition;
    Detail = string.Empty;
  }
}

/// <summary>
/// The outcome of evaluating one condition tree.
/// </summary>
/// <param name="Value">The condition's result, with any <c>negate</c> already applied.</param>
/// <param name="DecidingPath">
/// For a composite, the <c>$</c>-rooted path of the child that settled the result — the first false
/// child of an <c>all</c>, the first true child of an <c>any</c> or <c>none</c>. Null when no single
/// child settled it (every child agreed) or when the condition was a leaf.
/// </param>
/// <param name="DecidingDescription">A short rendering of that child, for the execution log.</param>
public readonly record struct ConditionEvaluation(bool Value, string? DecidingPath, string? DecidingDescription);

/// <summary>
/// Evaluates a <see cref="SequenceStepCondition"/>, including composites (feature 088, issue #191).
/// <para>
/// This lives in its own class rather than inside <c>SequenceRunner</c> for three reasons: the runner
/// evaluates conditions in two separate places and the semantics must not drift between them; the
/// runner is already very large and this repository's build-time analyzers degrade badly on large
/// methods, with <c>TreatWarningsAsErrors</c> turning that into a build failure; and a standalone
/// evaluator is unit-testable over a truth table with no sequence, session or emulator.
/// </para>
/// <para>
/// The evaluator performs no screen capture of its own — it asks the supplied image evaluator, which
/// reads through the screen source's capture cache. Children are evaluated back to back with nothing
/// in between, so a composite's children are judged against one screen observation and a two-image
/// guard costs no more capture than a one-image guard.
/// </para>
/// </summary>
public static class SequenceStepConditionEvaluator {
  /// <summary>
  /// The image threshold that an <c>imageVisible</c> leaf uses when it has no <c>minSimilarity</c>
  /// (feature 223). The image adapter of the service and the operand results use this one value.
  /// </summary>
  public const double DefaultImageThreshold = 0.85;

  /// <summary>
  /// Evaluates <paramref name="condition"/>, recursing through composites.
  /// </summary>
  /// <param name="condition">The condition to evaluate.</param>
  /// <param name="imageEvaluator">
  /// Resolves an <c>imageVisible</c> leaf against the current screen. May be null, in which case
  /// reaching such a leaf raises <see cref="ConditionEvaluationException"/> rather than answering false.
  /// </param>
  /// <param name="stepOutcomes">Outcomes recorded by earlier steps, keyed by step id.</param>
  /// <param name="ct">Cancellation token.</param>
  /// <returns>The result plus, for a composite, which child settled it.</returns>
  /// <exception cref="ConditionEvaluationException">The condition could not be evaluated.</exception>
  public static Task<ConditionEvaluation> EvaluateAsync(
      SequenceStepCondition condition,
      Func<Condition, CancellationToken, Task<bool>>? imageEvaluator,
      IReadOnlyDictionary<string, string> stepOutcomes,
      CancellationToken ct = default)
    => EvaluateAsync(condition, imageEvaluator, stepOutcomes, lastRunEvaluator: null, ct);

  /// <summary>
  /// Evaluates <paramref name="condition"/>, recursing through composites, with a delegate for the
  /// <c>lastRun</c> leaves (feature 105).
  /// </summary>
  /// <param name="condition">The condition to evaluate.</param>
  /// <param name="imageEvaluator">Resolves an <c>imageVisible</c> leaf. See the other overload.</param>
  /// <param name="stepOutcomes">Outcomes recorded by earlier steps, keyed by step id.</param>
  /// <param name="lastRunEvaluator">
  /// Resolves a <c>lastRun</c> leaf for the current queue run. When it is null (an ad-hoc run or a
  /// dry-run), a <c>lastRun</c> leaf is false and nothing throws (FR-012).
  /// </param>
  /// <param name="ct">Cancellation token.</param>
  /// <returns>The result plus, for a composite, which child settled it.</returns>
  /// <exception cref="ConditionEvaluationException">The condition could not be evaluated.</exception>
  public static Task<ConditionEvaluation> EvaluateAsync(
      SequenceStepCondition condition,
      Func<Condition, CancellationToken, Task<bool>>? imageEvaluator,
      IReadOnlyDictionary<string, string> stepOutcomes,
      Func<LastRunStepCondition, CancellationToken, Task<bool>>? lastRunEvaluator,
      CancellationToken ct = default)
    => EvaluateAsync(condition, imageEvaluator, stepOutcomes, lastRunEvaluator, null, ct);

  /// <summary>
  /// Evaluates <paramref name="condition"/> with an explicit map of command step states (feature 167).
  /// </summary>
  /// <param name="condition">The condition to evaluate.</param>
  /// <param name="imageEvaluator">Resolves an <c>imageVisible</c> leaf. See the other overload.</param>
  /// <param name="stepOutcomes">Outcomes recorded by earlier steps, keyed by step id.</param>
  /// <param name="lastRunEvaluator">Resolves a <c>lastRun</c> leaf. See the other overload.</param>
  /// <param name="commandStepStates">
  /// For each sequence step id (not case-sensitive), the state of each top-level step of its command, keyed
  /// by step order. When it is null, the ambient <see cref="CommandStepStateScope"/> answers.
  /// </param>
  /// <param name="ct">Cancellation token.</param>
  /// <returns>The result plus, for a composite, which child settled it.</returns>
  /// <exception cref="ConditionEvaluationException">The condition could not be evaluated.</exception>
  public static Task<ConditionEvaluation> EvaluateAsync(
      SequenceStepCondition condition,
      Func<Condition, CancellationToken, Task<bool>>? imageEvaluator,
      IReadOnlyDictionary<string, string> stepOutcomes,
      Func<LastRunStepCondition, CancellationToken, Task<bool>>? lastRunEvaluator,
      IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>>? commandStepStates,
      CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(condition);
    ArgumentNullException.ThrowIfNull(stepOutcomes);

    return EvaluateNodeAsync(condition, "$", new LeafEvaluators(imageEvaluator, lastRunEvaluator, commandStepStates), stepOutcomes, ct);
  }

  /// <summary>The delegates that answer the leaves which need the outside world.</summary>
  private readonly record struct LeafEvaluators(
      Func<Condition, CancellationToken, Task<bool>>? Image,
      Func<LastRunStepCondition, CancellationToken, Task<bool>>? LastRun,
      IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>>? CommandStepStates);

  /// <summary>
  /// Feature 167: evaluates a <c>commandStepOutcome</c> leaf. A missing outcome gives false and no failure.
  /// <c>negate</c> is applied by the caller. Each evaluation writes one log line to the ambient scope.
  /// The explicit map in <paramref name="evaluators"/> has priority over the ambient scope.
  /// </summary>
  private static bool EvaluateCommandStepOutcome(CommandStepOutcomeStepCondition condition, LeafEvaluators evaluators) {
    string? actual = null;
    if (evaluators.CommandStepStates is not null) {
      if (!string.IsNullOrWhiteSpace(condition.StepRef)
          && evaluators.CommandStepStates.TryGetValue(condition.StepRef, out var map)
          && map.TryGetValue(condition.CommandStepOrder, out var found)) {
        actual = found;
      }
    }
    else {
      actual = CommandStepStateScope.Current?.TryGetState(condition.StepRef, condition.CommandStepOrder);
    }

    var result = actual is not null
      && string.Equals(actual, condition.ExpectedState, StringComparison.OrdinalIgnoreCase);
    var actualText = actual ?? "none (no outcome recorded)";
    CommandStepStateScope.Current?.AddLog(string.Format(
      CultureInfo.InvariantCulture,
      "commandStepOutcome(stepRef={0}, order={1}, expected={2}) actual={3}",
      condition.StepRef, condition.CommandStepOrder, condition.ExpectedState, actualText));
    return result;
  }

  private static async Task<ConditionEvaluation> EvaluateNodeAsync(
      SequenceStepCondition condition,
      string path,
      LeafEvaluators evaluators,
      IReadOnlyDictionary<string, string> stepOutcomes,
      CancellationToken ct) {
    ct.ThrowIfCancellationRequested();

    if (condition is CompositeStepCondition composite) {
      return await EvaluateCompositeAsync(composite, path, evaluators, stepOutcomes, ct).ConfigureAwait(false);
    }

    var leafResult = await EvaluateLeafAsync(condition, evaluators, stepOutcomes, ct).ConfigureAwait(false);
    // Feature 223: the screen leaves add their own operand results. Each other leaf adds one here.
    if (condition is not (ImageVisibleStepCondition or OcrTextStepCondition)) {
      ConditionOperandEntries.AddPlainLeaf(condition, leafResult);
    }

    return new ConditionEvaluation(condition.Negate ? !leafResult : leafResult, null, null);
  }

  private static async Task<bool> EvaluateLeafAsync(
      SequenceStepCondition condition,
      LeafEvaluators evaluators,
      IReadOnlyDictionary<string, string> stepOutcomes,
      CancellationToken ct) {
    var imageEvaluator = evaluators.Image;
    switch (condition) {
      case LastRunStepCondition lastRun:
        // Feature 105 (FR-012): no queue means no statistics, so the leaf is false. It does not throw.
        return evaluators.LastRun is not null
          && await evaluators.LastRun(lastRun, ct).ConfigureAwait(false);

      case OcrTextStepCondition ocrText:
        return await EvaluateOcrTextAsync(ocrText, ct).ConfigureAwait(false);

      case ImageVisibleStepCondition image:
        if (imageEvaluator is null) {
          throw new ConditionEvaluationException(
            ConditionEvaluationFailureKind.ImageEvaluatorUnavailable,
            image.ImageId ?? string.Empty,
            "Image-visible condition evaluator is unavailable.");
        }

        if (image.ImageIds is not null) {
          // Feature 180: any-of. The first visible image ends the check. An empty list is false.
          foreach (var imageId in image.ImageIds) {
            ct.ThrowIfCancellationRequested();
            if (await CheckImageAsync(imageEvaluator, imageId, image, ct).ConfigureAwait(false)) {
              return true;
            }
          }

          return false;
        }

        return await CheckImageAsync(imageEvaluator, image.ImageId, image, ct).ConfigureAwait(false);

      case MatchedImageStepCondition matchedImage:
        return EvaluateMatchedImage(matchedImage);

      case ParameterStepCondition parameter:
        return EvaluateParameter(parameter);

      case CommandStepOutcomeStepCondition stepOutcome:
        return EvaluateCommandStepOutcome(stepOutcome, evaluators);

      case CommandOutcomeStepCondition outcome:
        if (string.IsNullOrWhiteSpace(outcome.StepRef)
            || !stepOutcomes.TryGetValue(outcome.StepRef, out var actual)) {
          throw new ConditionEvaluationException(
            ConditionEvaluationFailureKind.CommandOutcomeUnavailable,
            outcome.StepRef ?? string.Empty,
            $"commandOutcome reference '{outcome.StepRef}' is not available.");
        }

        return StepOutcomeStates.Matches(actual, outcome.ExpectedState);

      default:
        throw new ConditionEvaluationException(
          ConditionEvaluationFailureKind.UnsupportedCondition,
          condition.Type,
          $"Unsupported condition type '{condition.Type}'.");
    }
  }

  /// <summary>
  /// One image check of an <c>imageVisible</c> leaf (feature 197). Before the read, the check waits for a
  /// fresh frame. After the read, a refused stale frame fails the check. Thus a negated leaf is never true
  /// on a stale frame. Each check adds one log line with the frame data and the score.
  /// </summary>
  private static async Task<bool> CheckImageAsync(
      Func<Condition, CancellationToken, Task<bool>> imageEvaluator,
      string imageId,
      ImageVisibleStepCondition image,
      CancellationToken ct) {
    var frameScope = GameBot.Domain.Sessions.FrameReadScope.Current;
    // Feature 234: one wait budget for the check. An unusable read starts a new wait and a new read while time is left.
    frameScope?.BeginCheck();
    while (true) {
      if (frameScope is not null && !await frameScope.EnsureFreshAsync(ct).ConfigureAwait(false)) {
        ConditionOperandEntries.AddImage(imageId, image, false, null, frameScope.LastRead, frameScope.StaleMessage(), thrown: true);
        throw StaleFrameFailure(frameScope);
      }

      if (frameScope is not null) frameScope.LastRead = null;

      // The inner scope keeps the pass of this read only, for the log line and the matched image score.
      using var passScope = GameBot.Domain.Vision.ImageDetectionPassScope.Push();
      var seen = await imageEvaluator(NewImageCondition(imageId, image), ct).ConfigureAwait(false);
      var lastPass = GameBot.Domain.Vision.ImageDetectionPassScope.Current?.LastPass;
      var frame = frameScope?.LastRead ?? lastPass?.Frame;
      if (frameScope is not null && IsFrameUnusable(frameScope, frame, lastPass)) {
        if (await ShouldReadAgainAsync(frameScope, ct).ConfigureAwait(false)) continue;
        CommandStepStateScope.Current?.AddLog(ImageVisibleLogLine(imageId, frame, lastPass?.BestScore, frameScope.FrameWaitMs));
        ConditionOperandEntries.AddImage(imageId, image, false, lastPass?.BestScore, frame, frameScope.StaleMessage(), thrown: true);
        throw StaleFrameFailure(frameScope);
      }

      CommandStepStateScope.Current?.AddLog(ImageVisibleLogLine(imageId, frame, lastPass?.BestScore, frameScope?.FrameWaitMs ?? 0));
      ConditionOperandEntries.AddImage(imageId, image, seen, lastPass?.BestScore, frame, null, thrown: false);
      if (seen) NoteImageMatch(imageId);
      return seen;
    }
  }

  /// <summary>
  /// Feature 234: true when a leaf must wait and read again after an unusable read. The check must have time left,
  /// and the session must have a capture loop that takes a new capture request. A short delay stops a tight loop.
  /// </summary>
  private static async Task<bool> ShouldReadAgainAsync(GameBot.Domain.Sessions.FrameReadScope frameScope, CancellationToken ct) {
    if (!frameScope.WaitTimeLeft() || !frameScope.RequestCapture()) return false;
    await Task.Delay(TimeSpan.FromMilliseconds(ReadAgainDelayMs), frameScope.Clock, ct).ConfigureAwait(false);
    frameScope.AddFrameWait(ReadAgainDelayMs);
    return true;
  }

  private const int ReadAgainDelayMs = 50;

  /// <summary>
  /// Feature 223: true when a screen read of a run with a frame gate must not be used. The frame is stale
  /// by age, or it is from before the end of the previous step, or the pass got no frame at all (a missing
  /// frame must never read as "absent").
  /// </summary>
  private static bool IsFrameUnusable(
      GameBot.Domain.Sessions.FrameReadScope frameScope,
      GameBot.Domain.Sessions.FrameReadInfo? frame,
      GameBot.Domain.Vision.ImageDetectionPass? pass) =>
    frame is { Stale: true } || frameScope.IsBeforeNotBefore(frame) || pass is { FrameAvailable: false };

  /// <summary>
  /// The log line of one image check (feature 197, contract section 4):
  /// <c>imageVisible(&lt;id&gt;) capture=&lt;frameId&gt; ageMs=&lt;n&gt; score=&lt;s&gt;</c>, or
  /// <c>imageVisible(&lt;id&gt;) capture=none score=&lt;s&gt;</c> with no frame data.
  /// </summary>
  internal static string ImageVisibleLogLine(
      string imageId, GameBot.Domain.Sessions.FrameReadInfo? frame, double? score, long waitMs = 0) {
    var scoreText = score is { } s ? s.ToString("0.000", CultureInfo.InvariantCulture) : "none";
    // Feature 234: the wait time shows only when the check waited.
    var waitText = waitMs > 0 ? string.Format(CultureInfo.InvariantCulture, " waitMs={0}", waitMs) : string.Empty;
    return frame is null
      ? string.Format(CultureInfo.InvariantCulture, "imageVisible({0}) capture=none{1} score={2}", imageId, waitText, scoreText)
      : string.Format(CultureInfo.InvariantCulture, "imageVisible({0}) capture={1} ageMs={2}{3} score={4}",
          imageId, frame.FrameId, frame.AgeMs, waitText, scoreText);
  }

  private static ConditionEvaluationException StaleFrameFailure(GameBot.Domain.Sessions.FrameReadScope frameScope) =>
    new(ConditionEvaluationFailureKind.StaleFrame, frameScope.LastRead?.FrameId ?? string.Empty, frameScope.StaleMessage());

  /// <summary>Feature 181: tells the ambient match scope which image the last true check matched.</summary>
  private static void NoteImageMatch(string imageId) =>
    StepImageMatchScope.Current?.NoteMatch(imageId, GameBot.Domain.Vision.ImageDetectionPassScope.Current?.LastPass?.BestScore);

  /// <summary>
  /// Feature 181: evaluates a <c>matchedImage</c> leaf. A step with no matched image gives false and no
  /// failure. <c>negate</c> is applied by the caller. Each evaluation writes one log line to the ambient scope.
  /// </summary>
  private static bool EvaluateMatchedImage(MatchedImageStepCondition condition) {
    string? actual = null;
    if (StepImageMatchScope.Current is { } scope && scope.TryGet(condition.StepRef, out var match)) {
      actual = match.MatchedImageId;
    }

    var result = actual is not null && string.Equals(actual, condition.ImageId, StringComparison.Ordinal);
    var actualText = actual ?? "none (no matched image recorded)";
    CommandStepStateScope.Current?.AddLog(string.Format(
      CultureInfo.InvariantCulture,
      "matchedImage(stepRef={0}, expected={1}) actual={2}",
      condition.StepRef, condition.ImageId, actualText));
    return result;
  }

  /// <summary>
  /// Feature 193: evaluates a <c>parameter</c> leaf. The resolver must set the run value first. No run value
  /// gives a <see cref="ConditionEvaluationException"/> and not false. <c>negate</c> is applied by the caller.
  /// Each evaluation writes one log line to the ambient scope.
  /// </summary>
  private static bool EvaluateParameter(ParameterStepCondition condition) {
    if (condition.ResolvedValue is null || condition.Value is null) {
      throw new ConditionEvaluationException(
        ConditionEvaluationFailureKind.ParameterUnresolved,
        condition.Name,
        $"parameter condition on '{condition.Name}' has no run value.");
    }

    bool result;
    try {
      result = ParameterConditionRules.Compare(
        condition.ResolvedValue, condition.CompareAsNumber, condition.Value, condition.Operator);
    }
    catch (FormatException ex) {
      throw new ConditionEvaluationException(ConditionEvaluationFailureKind.ParameterValueInvalid, condition.Name, ex.Message);
    }
    catch (ArgumentException ex) {
      throw new ConditionEvaluationException(ConditionEvaluationFailureKind.UnsupportedCondition, condition.Name, ex.Message);
    }

    CommandStepStateScope.Current?.AddLog(string.Format(
      CultureInfo.InvariantCulture,
      "parameter(name={0}, operator={1}, value={2}) actual={3} compare={4}",
      condition.Name, condition.Operator, condition.Value.Text, condition.ResolvedValue,
      condition.CompareAsNumber ? "number" : "text"));
    return result;
  }

  private static Condition NewImageCondition(string imageId, ImageVisibleStepCondition image) => new() {
    Source = "image",
    TargetId = imageId,
    Mode = "Present",
    ConfidenceThreshold = image.MinSimilarity,
    PixelRegion = image.Region
  };

  /// <summary>
  /// Issue #338: reads the region through the ambient <see cref="OcrTextEvaluationScope"/> and compares
  /// the text. A failure to read is false with one reason code, never an exception. Each evaluation adds
  /// one record to the scope. <c>negate</c> is applied by the caller.
  /// </summary>
  private static async Task<bool> EvaluateOcrTextAsync(OcrTextStepCondition condition, CancellationToken ct) {
    var scope = OcrTextEvaluationScope.Current;
    OcrTextReadResult? read = null;
    if (scope?.Reader is null) {
      return Fail(null, null, OcrTextFailureReasons.NoSession);
    }

    // Feature 197 (FR-006): wait for a fresh frame before the read. A frame that stays stale fails the step.
    var frameScope = GameBot.Domain.Sessions.FrameReadScope.Current;
    // Feature 234: one wait budget for the check. An unusable read starts a new wait and a new read while time is left.
    frameScope?.BeginCheck();
    while (true) {
      if (frameScope is not null && !await frameScope.EnsureFreshAsync(ct).ConfigureAwait(false)) {
        throw StaleOcrFailure(frameScope);
      }
      if (frameScope is not null) frameScope.LastRead = null;

      read = await scope.Reader(condition, ct).ConfigureAwait(false);
      // The frame can become stale between the wait and the read. The reader then got no frame.
      // Feature 223: a frame from before the end of the previous step is also not used.
      if (frameScope is not null && (frameScope.LastRead is { Stale: true } || frameScope.IsBeforeNotBefore(frameScope.LastRead))) {
        if (await ShouldReadAgainAsync(frameScope, ct).ConfigureAwait(false)) continue;
        throw StaleOcrFailure(frameScope);
      }

      break;
    }

    if (read.FailureReason is not null) {
      return Fail(read.Text, null, read.FailureReason);
    }

    var hasParser = !string.IsNullOrWhiteSpace(condition.Parser);
    if (hasParser && read.Parsed is null) {
      return Fail(read.Text, null, OcrTextFailureReasons.ParseFailed);
    }

    var compared = hasParser ? read.Parsed : read.Text;
    var result = OcrTextConditionRules.Matches(condition, compared, out var timedOut);
    scope.Add(new OcrTextEvaluationRecord(
      read.Text, compared, condition.Expected, condition.Pattern, condition.Parser, result, null,
      timedOut ? OcrTextEvaluationRecord.PatternTimedOutNote : null, read.CaptureId, read.FrameAgeMs, read.Confidence));
    ConditionOperandEntries.AddOcr(
      condition, result, read.Text, read.CaptureId, read.FrameAgeMs, read.Confidence, null, thrown: false);
    return result;

    bool Fail(string? text, string? compared, string reason) {
      scope?.Add(new OcrTextEvaluationRecord(
        text, compared, condition.Expected, condition.Pattern, condition.Parser, false, reason, null,
        read?.CaptureId, read?.FrameAgeMs, read?.Confidence));
      ConditionOperandEntries.AddOcr(
        condition, false, text, read?.CaptureId, read?.FrameAgeMs, read?.Confidence, reason, thrown: false);
      return false;
    }

    ConditionEvaluationException StaleOcrFailure(GameBot.Domain.Sessions.FrameReadScope gate) {
      var frame = gate.LastRead;
      scope?.Add(new OcrTextEvaluationRecord(
        null, null, condition.Expected, condition.Pattern, condition.Parser, false, OcrTextFailureReasons.StaleFrame, null,
        frame?.FrameId, frame?.AgeMs));
      ConditionOperandEntries.AddOcr(
        condition, false, null, frame?.FrameId, frame?.AgeMs, null, OcrTextFailureReasons.StaleFrame, thrown: true);
      return StaleFrameFailure(gate);
    }
  }

  private static async Task<ConditionEvaluation> EvaluateCompositeAsync(
      CompositeStepCondition composite,
      string path,
      LeafEvaluators evaluators,
      IReadOnlyDictionary<string, string> stepOutcomes,
      CancellationToken ct) {
    // An empty child list is rejected at save time; reaching one here means a caller bypassed
    // validation, so fail loudly rather than inventing a truth value.
    var children = composite.Children;
    if (children is null || children.Count == 0) {
      throw new ConditionEvaluationException(
        ConditionEvaluationFailureKind.UnsupportedCondition,
        CompositeConditionValidator.RuleName(composite.Rule),
        $"Composite condition '{CompositeConditionValidator.RuleName(composite.Rule)}' has no children.");
    }

    // The value a child must take to settle the result on its own, and the result it then produces.
    // Expressed once so the three rules cannot drift apart, and so short-circuiting is the same walk
    // in every case rather than three hand-written loops.
    var (settlingChildValue, settledResult) = composite.Rule switch {
      CompositeConditionRule.All => (false, false),
      CompositeConditionRule.Any => (true, true),
      CompositeConditionRule.None => (true, false),
      _ => throw new ConditionEvaluationException(
        ConditionEvaluationFailureKind.UnsupportedCondition,
        composite.Rule.ToString(),
        $"Unsupported composite rule '{composite.Rule}'.")
    };

    for (var index = 0; index < children.Count; index++) {
      var childPath = string.Format(CultureInfo.InvariantCulture, "{0}.children[{1}]", path, index);
      var child = children[index];
      var childResult = await EvaluateNodeAsync(child, childPath, evaluators, stepOutcomes, ct).ConfigureAwait(false);

      if (childResult.Value != settlingChildValue) {
        continue;
      }

      // Short-circuit: the outcome is settled, so no later child is evaluated. That is what keeps a
      // two-signal guard as cheap as a one-signal guard, and it also means a later child that could
      // not be evaluated is never reached.
      return new ConditionEvaluation(
        composite.Negate ? !settledResult : settledResult,
        childPath,
        Describe(child));
    }

    // No child settled it, so the result is the opposite of the settled one: every child of an "all"
    // was true, or no child of an "any"/"none" was.
    var combined = !settledResult;
    return new ConditionEvaluation(composite.Negate ? !combined : combined, null, null);
  }

  /// <summary>
  /// Renders a condition compactly for an execution-log message, so a reader can see which signal
  /// settled a guard without opening the sequence.
  /// </summary>
  public static string Describe(SequenceStepCondition condition) {
    ArgumentNullException.ThrowIfNull(condition);

    var negatePrefix = condition.Negate ? "NOT " : string.Empty;

    switch (condition) {
      case ImageVisibleStepCondition image:
        var similarity = image.MinSimilarity?.ToString(CultureInfo.InvariantCulture) ?? "default";
        // Feature 130: the region shows in the text only when it is set, so old text does not change.
        var regionText = image.Region is null ? string.Empty : $", region={image.Region.Describe()}";
        // Feature 180: a list shows as imageIds=[...]. The text of a one-image condition does not change.
        var idsText = image.ImageIds is null ? $"imageId={image.ImageId}" : $"imageIds=[{string.Join(", ", image.ImageIds)}]";
        return $"{negatePrefix}imageVisible({idsText}, minSimilarity={similarity}{regionText})";

      case CommandOutcomeStepCondition outcome:
        return $"{negatePrefix}commandOutcome(stepRef={outcome.StepRef}, expected={outcome.ExpectedState})";

      case CommandStepOutcomeStepCondition stepOutcome:
        return $"{negatePrefix}commandStepOutcome(stepRef={stepOutcome.StepRef}, order={stepOutcome.CommandStepOrder}, expected={stepOutcome.ExpectedState})";

      case MatchedImageStepCondition matchedImage:
        return $"{negatePrefix}matchedImage(stepRef={matchedImage.StepRef}, imageId={matchedImage.ImageId})";

      case ParameterStepCondition parameter:
        return $"{negatePrefix}parameter(name={parameter.Name}, operator={parameter.Operator}, value={parameter.Value?.Text})";

      case LastRunStepCondition lastRun:
        var window = lastRun.Since is not null ? $"since={lastRun.Since}" : $"within={lastRun.Within}";
        return $"{negatePrefix}lastRun(sequence={lastRun.Sequence}, status={lastRun.Status}, {window})";

      case OcrTextStepCondition ocrText:
        var match = ocrText.Pattern is not null ? $"pattern={ocrText.Pattern}" : $"expected={ocrText.Expected}";
        var parserText = string.IsNullOrWhiteSpace(ocrText.Parser) ? string.Empty : $", parser={ocrText.Parser}";
        var regionDescription = ocrText.Region is null ? "none" : ocrText.Region.Describe();
        return $"{negatePrefix}ocrText(region={regionDescription}, {match}{parserText})";

      case CompositeStepCondition composite:
        var rendered = new List<string>(composite.Children?.Count ?? 0);
        foreach (var child in composite.Children ?? Array.Empty<SequenceStepCondition>()) {
          rendered.Add(Describe(child));
        }

        return $"{negatePrefix}{CompositeConditionValidator.RuleName(composite.Rule)}({string.Join(", ", rendered)})";

      default:
        return $"{negatePrefix}{condition.Type}";
    }
  }
}
