using GameBot.Domain.Commands;
using GameBot.Domain.Commands.SelfReschedule;
using GameBot.Domain.Commands.EnsureGameRunning;
using GameBot.Domain.Commands.Notify;
using GameBot.Domain.Actions;
using GameBot.Domain.Parameters;
using GameBot.Domain.Quiz;
using GameBot.Domain.Utils;
using System.Text.RegularExpressions;
using System.Text.Json;

namespace GameBot.Domain.Services;

public sealed class SequenceStepValidationService {
  private readonly StringComparer _stepIdComparer = StringComparer.Ordinal;
  // Feature 102: the one list the published OpenAPI enum also uses. reschedule-self and notify are in it too, but are
  // routed to their own payload validators before this membership check runs.
  private static readonly HashSet<string> AllowedPrimitiveActionTypes = new(SequenceActionTypes.All, StringComparer.OrdinalIgnoreCase);

  public IReadOnlyList<string> Validate(IReadOnlyList<SequenceStep> steps) {
    ArgumentNullException.ThrowIfNull(steps);

    var errors = new List<string>();
    var seenStepIds = new HashSet<string>(_stepIdComparer);

    // FR-006/FR-007 (feature 081): a commandOutcome condition's stepRef may reference any step
    // reachable from the sequence root, not only an immediate sibling — resolved against a
    // flattened, authored-order index built once up front, so "prior" means "appears earlier in
    // this document-order walk" rather than "has a lower index within the immediate list."
    var ownPosition = new Dictionary<SequenceStep, int>();
    var positionByStepId = new Dictionary<string, int>(_stepIdComparer);
    var positionCounter = 0;
    BuildStepPositionIndex(steps, ownPosition, positionByStepId, ref positionCounter);

    for (var index = 0; index < steps.Count; index++) {
      var step = steps[index];
      var stepLabel = string.IsNullOrWhiteSpace(step.StepId) ? $"index:{index}" : step.StepId;

      if (string.IsNullOrWhiteSpace(step.StepId)) {
        errors.Add($"Step at index {index} requires non-empty stepId.");
      }
      else if (!seenStepIds.Add(step.StepId)) {
        errors.Add($"Duplicate step id '{step.StepId}'.");
      }

      if (step.StepType == SequenceStepType.Break) {
        // Top-level break steps are never valid.
        errors.Add($"Step '{stepLabel}' has stepType 'Break' which is only valid inside a loop body.");
        continue;
      }

      if (step.StepType == SequenceStepType.Loop) {
        ValidateLoopStep(step, stepLabel, ownPosition, positionByStepId, errors, insideLoop: false);
        continue;
      }

      if (step.StepType == SequenceStepType.If) {
        ValidateIfStep(step, stepLabel, ownPosition, positionByStepId, errors, insideLoop: false);
        continue;
      }

      if (step.Action is null) {
        errors.Add($"Step '{stepLabel}' requires action payload.");
      }

      ValidateStepCondition(step, stepLabel, ownPosition, positionByStepId, errors, insideLoop: false);
    }

    ValidateCommandStepOutcomeTargets(steps, errors);
    return errors;
  }

  /// <summary>
  /// Feature 167: a <c>commandStepOutcome</c> condition must name a step that runs a command. The check
  /// is a separate pass over all steps, so each slot of a condition gets it, and a reference that does
  /// not resolve (reported by the slot rules) is not reported two times.
  /// </summary>
  private static void ValidateCommandStepOutcomeTargets(IReadOnlyList<SequenceStep> steps, List<string> errors) {
    var all = new List<SequenceStep>();
    CollectAllSteps(steps, all);
    var byId = new Dictionary<string, SequenceStep>(StringComparer.Ordinal);
    foreach (var step in all) {
      if (!string.IsNullOrWhiteSpace(step.StepId)) byId.TryAdd(step.StepId, step);
    }

    foreach (var step in all) {
      var label = string.IsNullOrWhiteSpace(step.StepId) ? $"order:{step.Order}" : step.StepId;
      foreach (var condition in CommandStepOutcomeRules.ConditionsOf(step)) {
        foreach (var leaf in CommandStepOutcomeRules.Collect(condition)) {
          if (!string.IsNullOrWhiteSpace(leaf.StepRef)
              && byId.TryGetValue(leaf.StepRef, out var target)
              && !CommandStepOutcomeRules.RunsCommand(target)) {
            errors.Add($"Step '{label}' commandStepOutcome stepRef '{leaf.StepRef}' must reference a step that runs a command.");
          }
        }
      }
    }
  }

  private static void CollectAllSteps(IReadOnlyList<SequenceStep> steps, List<SequenceStep> into) {
    foreach (var step in steps) {
      into.Add(step);
      CollectAllSteps(step.Body, into);
      if (step.ElseBody is not null) CollectAllSteps(step.ElseBody, into);
    }
  }

  // Preorder walk (root steps in order; each Loop's Body and each If's Body/ElseBody expanded in
  // place, recursively) recording every step's position in that document order. First occurrence
  // wins for a duplicate stepId (duplicates are already flagged as a separate error).
  private static void BuildStepPositionIndex(
      IReadOnlyList<SequenceStep> steps,
      Dictionary<SequenceStep, int> ownPosition,
      Dictionary<string, int> positionByStepId,
      ref int counter) {
    foreach (var step in steps) {
      ownPosition[step] = counter;
      if (!string.IsNullOrWhiteSpace(step.StepId)) {
        positionByStepId.TryAdd(step.StepId, counter);
      }
      counter++;

      if (step.StepType == SequenceStepType.Loop) {
        BuildStepPositionIndex(step.Body, ownPosition, positionByStepId, ref counter);
      }
      else if (step.StepType == SequenceStepType.If) {
        BuildStepPositionIndex(step.Body, ownPosition, positionByStepId, ref counter);
        if (step.ElseBody is not null) {
          BuildStepPositionIndex(step.ElseBody, ownPosition, positionByStepId, ref counter);
        }
      }
    }
  }

  private void ValidateLoopStep(
      SequenceStep step,
      string stepLabel,
      Dictionary<SequenceStep, int> ownPosition,
      Dictionary<string, int> positionByStepId,
      List<string> errors,
      bool insideLoop) {

    if (step.Loop is null) {
      errors.Add($"Loop step '{stepLabel}' requires a loop configuration.");
      return;
    }

    // FR-008: MaxIterations must be > 0 when set.
    if (step.Loop.MaxIterations.HasValue && step.Loop.MaxIterations.Value <= 0) {
      errors.Add($"Loop step '{stepLabel}' maxIterations must be greater than zero.");
    }

    // FR-004: count must be >= 0.
    if (step.Loop is CountLoopConfig countCfg && countCfg.Count < 0) {
      errors.Add($"Loop step '{stepLabel}' count must be zero or greater.");
    }

    // Feature 088 (FR-005): while / repeat-until conditions were never inspected here — only a count
    // loop's Count was. A malformed composite in one of them would have passed save and failed at run
    // time, which FR-010 forbids. Scoped to composites on purpose: adding leaf validation to these two
    // positions would reject stored sequences that validate today, which is the same reasoning that
    // keeps the dangling-image-reference walk where it is (research decision D-006).
    var loopCondition = step.Loop switch {
      WhileLoopConfig whileCfg => whileCfg.Condition,
      RepeatUntilLoopConfig repeatCfg => repeatCfg.Condition,
      _ => null
    };
    // Feature 103: a composite in this slot now has its references resolved and ordered too. The
    // asymmetry that leaves — a composite-wrapped reference here is checked while a bare leaf one is
    // not — is inherited from D-006 above, not introduced here, and is asserted by test.
    CompositeConditionValidator.Validate(loopCondition, stepLabel, errors,
        positionByStepId: positionByStepId,
        referencingStepPosition: ownPosition.TryGetValue(step, out var loopPosition) ? loopPosition : null);

    // Issue #232: the condition of the Loop step itself is a guard, evaluated one time before the
    // first iteration. It has an effect, so check it with the same rules as the guard of an Action
    // step. A reference to a body step of this loop is not a prior step, because the body comes
    // after the Loop step in document order.
    ValidateStepCondition(step, stepLabel, ownPosition, positionByStepId, errors, insideLoop);

    // Validate body steps.
    var bodyStepIds = new HashSet<string>(_stepIdComparer);
    for (var bi = 0; bi < step.Body.Count; bi++) {
      var bodyStep = step.Body[bi];
      var bodyLabel = string.IsNullOrWhiteSpace(bodyStep.StepId) ? $"{stepLabel}.body[{bi}]" : bodyStep.StepId;

      if (string.IsNullOrWhiteSpace(bodyStep.StepId)) {
        errors.Add($"Body step at index {bi} inside '{stepLabel}' requires non-empty stepId.");
      }
      else if (!bodyStepIds.Add(bodyStep.StepId)) {
        errors.Add($"Duplicate body step id '{bodyStep.StepId}' inside loop '{stepLabel}'.");
      }

      // FR-012: nested loops are forbidden.
      if (bodyStep.StepType == SequenceStepType.Loop) {
        errors.Add($"Body step '{bodyLabel}' inside loop '{stepLabel}' must not itself be a loop step.");
        continue;
      }

      // Feature 067: loop bodies may contain if steps (whose branches may then use breaks).
      if (bodyStep.StepType == SequenceStepType.If) {
        ValidateIfStep(bodyStep, bodyLabel, ownPosition, positionByStepId, errors, insideLoop: true);
        continue;
      }

      if (bodyStep.StepType == SequenceStepType.Break) {
        if (bodyStep.BreakCondition is ImageVisibleStepCondition brkImgVis
            && !ImageListRules.HasImage(brkImgVis)) {
          errors.Add($"Break step '{bodyLabel}' imageVisible breakCondition requires imageId.");
        }
        AddRegionErrors(bodyStep.BreakCondition as ImageVisibleStepCondition, bodyLabel, errors);
        // Feature 088: a break guard may be a composite; a leaf keeps the message above.
        CompositeConditionValidator.Validate(bodyStep.BreakCondition, bodyLabel, errors,
            positionByStepId: positionByStepId,
            referencingStepPosition: ownPosition.TryGetValue(bodyStep, out var breakPosition) ? breakPosition : null);
        continue;
      }

      if (bodyStep.Action is null) {
        errors.Add($"Body step '{bodyLabel}' inside loop '{stepLabel}' requires action payload.");
      }

      // FR-002a: {{iteration}} (or any template placeholder) is only valid inside a loop body —
      // validate that top-level steps do NOT contain placeholders (done in Validate()). Here
      // we just validate the body step's condition references.
      ValidateStepCondition(bodyStep, bodyLabel, ownPosition, positionByStepId, errors, insideLoop: true);
    }
  }

  // Feature 067: validates an if step and its then/else branches. Branches follow loop-body
  // rules (flat: no loops, no nested ifs); breaks are only allowed when the if step itself
  // sits inside a loop body.
  private void ValidateIfStep(
      SequenceStep step,
      string stepLabel,
      Dictionary<SequenceStep, int> ownPosition,
      Dictionary<string, int> positionByStepId,
      List<string> errors,
      bool insideLoop) {

    if (step.If is null) {
      errors.Add($"If step '{stepLabel}' requires an if configuration with a condition.");
    }
    else {
      ValidateIfCondition(
        step.If.Condition,
        stepLabel,
        errors,
        positionByStepId,
        ownPosition.TryGetValue(step, out var ifPosition) ? ifPosition : null);
    }

    ValidateIfBranch(step.Body, "then", stepLabel, ownPosition, positionByStepId, errors, insideLoop);
    if (step.ElseBody is not null) {
      ValidateIfBranch(step.ElseBody, "else", stepLabel, ownPosition, positionByStepId, errors, insideLoop);
    }
  }

  private static void ValidateIfCondition(
      SequenceStepCondition condition,
      string stepLabel,
      List<string> errors,
      Dictionary<string, int> positionByStepId,
      int? referencingStepPosition) {
    // Feature 088: composites are validated here (size, depth, and every child's shape). Leaves keep
    // being checked by the rules below, so their existing messages are unchanged.
    CompositeConditionValidator.Validate(condition, stepLabel, errors,
        positionByStepId: positionByStepId, referencingStepPosition: referencingStepPosition);

    if (condition is ImageVisibleStepCondition imageVisible && !ImageListRules.HasImage(imageVisible)) {
      errors.Add($"Step '{stepLabel}' imageVisible condition requires imageId.");
    }

    AddRegionErrors(condition as ImageVisibleStepCondition, stepLabel, errors);

    if (condition is CommandOutcomeStepCondition commandOutcome) {
      if (string.IsNullOrWhiteSpace(commandOutcome.StepRef)) {
        errors.Add($"Step '{stepLabel}' commandOutcome condition requires stepRef.");
      }
      // Feature 103 (issue #193, FR-008a): this slot validated a condition's shape and stopped — it
      // never resolved or ordered a reference. Feature 081's headline acceptance scenario was about
      // an If condition naming a nested step, and it passed because nothing here rejected anything,
      // not because the widening reached this far. A typo'd reference saved and failed the run.
      else if (!positionByStepId.TryGetValue(commandOutcome.StepRef, out var referencedPosition)) {
        errors.Add($"Step '{stepLabel}' commandOutcome references unknown prior step '{commandOutcome.StepRef}'.");
      }
      else if (referencingStepPosition is { } ownPosition && referencedPosition >= ownPosition) {
        // An If's own body is authored after the condition deciding whether to enter it, so asking
        // about a step inside that body is a forward reference.
        errors.Add($"Step '{stepLabel}' commandOutcome stepRef '{commandOutcome.StepRef}' must reference a prior step.");
      }

      if (string.IsNullOrWhiteSpace(commandOutcome.ExpectedState)
          || !StepOutcomeStates.IsExpectedStateAllowed(commandOutcome.ExpectedState)) {
        // FR-010a: this message named three of the five states it validates against, telling an
        // author that break/no_break were invalid in a slot that has accepted them since feature
        // 081 — the reported ceiling surviving as a message after the behaviour was fixed.
        errors.Add($"Step '{stepLabel}' commandOutcome expectedState must be one of {StepOutcomeStates.AllText}.");
      }
    }
  }

  private void ValidateIfBranch(
      IReadOnlyList<SequenceStep> branch,
      string branchName,
      string stepLabel,
      Dictionary<SequenceStep, int> ownPosition,
      Dictionary<string, int> positionByStepId,
      List<string> errors,
      bool insideLoop) {

    var branchStepIds = new HashSet<string>(_stepIdComparer);
    for (var bi = 0; bi < branch.Count; bi++) {
      var branchStep = branch[bi];
      var branchLabel = string.IsNullOrWhiteSpace(branchStep.StepId) ? $"{stepLabel}.{branchName}[{bi}]" : branchStep.StepId;

      if (string.IsNullOrWhiteSpace(branchStep.StepId)) {
        errors.Add($"Branch step at index {bi} inside if '{stepLabel}' ({branchName}) requires non-empty stepId.");
      }
      else if (!branchStepIds.Add(branchStep.StepId)) {
        errors.Add($"Duplicate branch step id '{branchStep.StepId}' inside if '{stepLabel}' ({branchName}).");
      }

      // Branches are flat, mirroring the loop-body rule.
      if (branchStep.StepType == SequenceStepType.Loop) {
        errors.Add($"Branch step '{branchLabel}' inside if '{stepLabel}' must not itself be a loop step.");
        continue;
      }

      if (branchStep.StepType == SequenceStepType.If) {
        errors.Add($"Branch step '{branchLabel}' inside if '{stepLabel}' must not itself be an if step.");
        continue;
      }

      if (branchStep.StepType == SequenceStepType.Break) {
        if (!insideLoop) {
          errors.Add($"Branch step '{branchLabel}' inside if '{stepLabel}' has stepType 'Break' which is only valid inside a loop body.");
        }
        else if (branchStep.BreakCondition is ImageVisibleStepCondition brkImgVis
            && !ImageListRules.HasImage(brkImgVis)) {
          errors.Add($"Break step '{branchLabel}' imageVisible breakCondition requires imageId.");
        }
        AddRegionErrors(branchStep.BreakCondition as ImageVisibleStepCondition, branchLabel, errors);
        // Feature 088: a break guard inside an if branch may be a composite too.
        CompositeConditionValidator.Validate(branchStep.BreakCondition, branchLabel, errors,
            positionByStepId: positionByStepId,
            referencingStepPosition: ownPosition.TryGetValue(branchStep, out var branchBreakPosition) ? branchBreakPosition : null);
        continue;
      }

      if (branchStep.Action is null) {
        errors.Add($"Branch step '{branchLabel}' inside if '{stepLabel}' requires action payload.");
      }

      ValidateStepCondition(branchStep, branchLabel, ownPosition, positionByStepId, errors, insideLoop: insideLoop);
    }
  }

  // Feature 130: the region rule lives in PixelRegion.Validate. This method only calls it.
  private static void AddRegionErrors(ImageVisibleStepCondition? image, string stepLabel, List<string> errors) {
    if (image?.Region is { } region) {
      errors.AddRange(region.Validate($"Step '{stepLabel}' imageVisible region"));
    }

    // Feature 180: the rules of a written image list.
    if (image is not null) ImageListRules.AddConditionErrors(image, $"Step '{stepLabel}' imageVisible", errors);
  }

  private static void ValidateStepCondition(
      SequenceStep step,
      string stepLabel,
      Dictionary<SequenceStep, int> ownPosition,
      Dictionary<string, int> positionByStepId,
      List<string> errors,
      bool insideLoop) {

    if (step.Action is not null) {
      if (string.Equals(step.Action.Type, ActionTypes.RescheduleSelf, StringComparison.OrdinalIgnoreCase)) {
        // feature 065: a self-reschedule action carries an option (+ optional Timer fields).
        ValidateRescheduleSelfPayload(step.Action, stepLabel, errors);
      }
      else if (string.Equals(step.Action.Type, ActionTypes.Notify, StringComparison.OrdinalIgnoreCase)) {
        // feature 087: a notify action carries an author-written message (+ optional destination).
        ValidateNotifyPayload(step.Action, stepLabel, errors);
      }
      else if (string.Equals(step.Action.Type, ActionTypes.EnsureGameRunning, StringComparison.OrdinalIgnoreCase)) {
        // feature 129: forceRestart must be a JSON boolean, and no parameter binding may supply it.
        ValidateEnsureGameRunningPayload(step, stepLabel, errors);
      }
      else if (string.Equals(step.Action.Type, ActionTypes.QuizLookup, StringComparison.OrdinalIgnoreCase)) {
        // feature 142: game, category, store, regions, and the similarity limit.
        foreach (var quizError in QuizLookupPayload.Validate(step.Action)) {
          errors.Add($"Step '{stepLabel}' quiz-lookup {quizError}.");
        }
      }
      else if (string.Equals(step.Action.Type, ActionTypes.QuizLearn, StringComparison.OrdinalIgnoreCase)) {
        // feature 142: the lookup step reference and the correct answer.
        ValidateQuizLearnPayload(step, stepLabel, ownPosition, errors);
      }
      else if (string.Equals(step.Action.Type, ActionTypes.WaitForStill, StringComparison.OrdinalIgnoreCase)) {
        // feature 174: region, stableMs, maxDiff, and timeoutMs.
        foreach (var waitError in GameBot.Domain.WaitForStill.WaitForStillPayload.Validate(step.Action)) {
          errors.Add($"Step '{stepLabel}' WaitForStill {waitError}.");
        }
      }
      else if (string.Equals(step.Action.Type, ActionTypes.GoalReached, StringComparison.OrdinalIgnoreCase)) {
        // feature 214: a goal-reached action carries a required text.
        foreach (var goalError in GameBot.Domain.Commands.GoalReached.GoalReachedPayload.Validate(step.Action)) {
          errors.Add($"Step '{stepLabel}' goal-reached {goalError}.");
        }
      }
      else if (string.IsNullOrWhiteSpace(step.Action.Type) || !AllowedPrimitiveActionTypes.Contains(step.Action.Type)) {
        errors.Add($"Step '{stepLabel}' action type '{step.Action.Type}' is not a supported primitive action type (expected one of {SequenceActionTypes.SupportedValuesText}).");
      }
      else if (string.Equals(step.Action.Type, PrimitiveActionTypes.WaitForImage, StringComparison.OrdinalIgnoreCase)) {
        ValidateWaitForImagePayload(step.Action.Parameters, stepLabel, errors);
      }
      else if (string.Equals(step.Action.Type, PrimitiveActionTypes.Command, StringComparison.OrdinalIgnoreCase)) {
        ValidateCommandPayload(step.Action.Parameters, stepLabel, errors);
      }
    }

    // FR-002a (feature 034): {{iteration}} is only meaningful inside a loop.
    //
    // Feature 078 narrowed this rule. It used to reject EVERY placeholder outside a loop, which would
    // have blocked parameters entirely. Now only the reserved `iteration` name is rejected here;
    // any other name is a parameter reference and is checked by ParameterValidationService, which can
    // tell a declared parameter from a typo. The narrowing is deliberate and faithful — the two tests
    // that cover this rule assert on {{iteration}} specifically and still pass unmodified.
    if (!insideLoop && step.Action is not null) {
      foreach (var paramValue in step.Action.Parameters.Values) {
        if (paramValue is not string s) continue;
        if (!TemplateSubstitutor.ExtractKeys(s).Contains(ParameterNameRules.IterationName, StringComparer.Ordinal)) continue;
        errors.Add($"Step '{stepLabel}' contains template placeholder(s) in action parameters which are only valid inside a loop body.");
        break;
      }
    }

    if (step.Condition is CommandOutcomeStepCondition commandOutcome) {
      if (string.IsNullOrWhiteSpace(commandOutcome.StepRef)) {
        errors.Add($"Step '{stepLabel}' commandOutcome condition requires stepRef.");
      }
      else if (!positionByStepId.TryGetValue(commandOutcome.StepRef, out var referencedPosition)) {
        // Feature 081 (FR-006): resolved against every step reachable from the sequence root —
        // not only this condition's immediate sibling list — so "unknown" now means genuinely
        // absent from the whole sequence, not merely outside this condition's own scope.
        errors.Add($"Step '{stepLabel}' commandOutcome references unknown prior step '{commandOutcome.StepRef}'.");
      }
      else if (!ownPosition.TryGetValue(step, out var ownPos) || referencedPosition >= ownPos) {
        // FR-007: "prior" is now authored (document) order across the whole sequence, a strict
        // generalization of the old same-list-index check.
        errors.Add($"Step '{stepLabel}' commandOutcome stepRef '{commandOutcome.StepRef}' must reference a prior step.");
      }

      if (string.IsNullOrWhiteSpace(commandOutcome.ExpectedState)
          || !StepOutcomeStates.IsExpectedStateAllowed(commandOutcome.ExpectedState)) {
        errors.Add($"Step '{stepLabel}' commandOutcome expectedState must be one of {StepOutcomeStates.AllText}.");
      }
    }

    if (step.Condition is ImageVisibleStepCondition imageVisible
        && !ImageListRules.HasImage(imageVisible)) {
      errors.Add($"Step '{stepLabel}' imageVisible condition requires imageId.");
    }

    AddRegionErrors(step.Condition as ImageVisibleStepCondition, stepLabel, errors);

    // Feature 088: composite guards on this step and on its break condition. Leaves reaching here
    // are already covered by the checks above (and, for break conditions, by the caller), so the
    // validator is asked to look at composites only and no message is duplicated.
    //
    // Feature 103 (issue #193, FR-008/FR-009): the position index and this step's own position are
    // handed over so a reference reached through a composite is resolved and ordered by the same two
    // rules as one written directly above. Before this, only the directly-written form was checked,
    // so wrapping a dangling reference in an `all` was enough to save it and fail the run later.
    var ownPositionOrNull = ownPosition.TryGetValue(step, out var position) ? position : (int?)null;
    CompositeConditionValidator.Validate(step.Condition, stepLabel, errors,
        positionByStepId: positionByStepId, referencingStepPosition: ownPositionOrNull);
    CompositeConditionValidator.Validate(step.BreakCondition, stepLabel, errors,
        positionByStepId: positionByStepId, referencingStepPosition: ownPositionOrNull);
  }

  // feature 065: validates a reschedule-self action payload, mirroring the queue-template timer rules.
  private static readonly TimeSpan MaxRescheduleOffset = TimeSpan.FromHours(24);

  /// <summary>
  /// Validates a notify action's payload at save time (feature 087, FR-023), so a malformed step is
  /// rejected while it is being authored rather than silently failing to alert during an outage —
  /// the worst possible time to discover it.
  /// </summary>
  private static void ValidateNotifyPayload(
      SequenceActionPayload action,
      string stepLabel,
      List<string> errors) {
    if (!NotifyPayload.TryRead(action, out _, out var parseError)) {
      errors.Add($"Step '{stepLabel}' notify action {parseError}");
    }
  }

  /// <summary>
  /// Validates an ensure-game-running action at save time (feature 129, FR-010). The option
  /// <c>forceRestart</c> must be true or false. A step parameter binding cannot supply it, because
  /// a placeholder is not a boolean.
  /// </summary>
  private static void ValidateEnsureGameRunningPayload(
      SequenceStep step,
      string stepLabel,
      List<string> errors) {
    if (!EnsureGameRunningPayload.TryRead(step.Action, out _, out var parseError)) {
      errors.Add($"Step '{stepLabel}' {parseError}");
    }

    if (step.ParameterBindings is { Count: > 0 } bindings
        && bindings.Any(b => string.Equals(b.Name, EnsureGameRunningPayload.ForceRestartKey, StringComparison.OrdinalIgnoreCase))) {
      errors.Add($"Step '{stepLabel}' ensure-game-running forceRestart cannot be set with a parameter binding.");
    }
  }

  /// <summary>
  /// Validates a quiz-learn action at save time (feature 142): the payload shape, and that
  /// <c>lookupStepId</c> names a <c>quiz-lookup</c> step that comes before this step.
  /// </summary>
  private static void ValidateQuizLearnPayload(
      SequenceStep step,
      string stepLabel,
      Dictionary<SequenceStep, int> ownPosition,
      List<string> errors) {
    foreach (var quizError in QuizLearnPayload.Validate(step.Action)) {
      errors.Add($"Step '{stepLabel}' quiz-learn {quizError}.");
    }

    var lookupStepId = QuizPayloadReader.ReadString(step.Action!, QuizLearnPayload.LookupStepIdKey)?.Trim();
    if (string.IsNullOrWhiteSpace(lookupStepId)) {
      return;
    }

    var lookup = ownPosition.Keys.FirstOrDefault(candidate =>
      string.Equals(candidate.StepId, lookupStepId, StringComparison.Ordinal));
    if (lookup is null
        || !string.Equals(lookup.Action?.Type, ActionTypes.QuizLookup, StringComparison.OrdinalIgnoreCase)) {
      errors.Add($"Step '{stepLabel}' quiz-learn lookupStepId '{lookupStepId}' must name a quiz-lookup step.");
      return;
    }

    if (!ownPosition.TryGetValue(step, out var ownPos) || ownPosition[lookup] >= ownPos) {
      errors.Add($"Step '{stepLabel}' quiz-learn lookupStepId '{lookupStepId}' must name a quiz-lookup step that is before this step.");
    }
  }

  private static readonly HashSet<string> RescheduleSelfKnownKeys = new(
    new[] {
      SelfReschedulePayload.OptionKey,
      SelfReschedulePayload.TimerTimeOfDayKey,
      SelfReschedulePayload.TimerRelativeOffsetKey,
      SelfReschedulePayload.OcrOffsetKey,
      SelfReschedulePayload.KeepKey
    },
    StringComparer.OrdinalIgnoreCase);

  private static void ValidateRescheduleSelfPayload(
      SequenceActionPayload action,
      string stepLabel,
      List<string> errors) {
    if (!SelfReschedulePayload.TryRead(action, out var payload, out var parseError) || payload is null) {
      errors.Add($"Step '{stepLabel}' reschedule-self action is invalid: {parseError}");
      return;
    }

    // Issue #228: the run-time reader ignores an unknown key, so a mistyped field would silently do
    // nothing. Reject it here. Only top-level keys are checked. The parse errors above come first.
    var unknownFields = action.Parameters.Keys
      .Where(key => !RescheduleSelfKnownKeys.Contains(key))
      .ToList();
    if (unknownFields.Count > 0) {
      errors.Add($"Step '{stepLabel}' reschedule-self payload has unknown field(s): {string.Join(", ", unknownFields)}. "
        + "Known fields: option, timerTimeOfDay, timerRelativeOffset, ocrOffset, keep.");
    }

    if (payload.Option == SelfRescheduleOption.Timer) {
      if (payload.HasOcrOffset) {
        // feature 068: the ocrOffset spec supplies the offset at runtime (with a required static
        // fallback), so the static timerTimeOfDay/timerRelativeOffset fields are optional here.
        ValidateOcrOffset(payload.OcrOffset!, stepLabel, errors);
      }
      else if (payload.HasTimerTimeOfDay && payload.HasTimerRelativeOffset) {
        errors.Add($"Step '{stepLabel}' reschedule-self Timer requires exactly one of timerTimeOfDay or timerRelativeOffset, not both.");
      }
      else if (!payload.HasTimerTimeOfDay && !payload.HasTimerRelativeOffset) {
        errors.Add($"Step '{stepLabel}' reschedule-self Timer requires a timerTimeOfDay or timerRelativeOffset.");
      }

      if (payload.TimerRelativeOffset is { } offset && (offset < TimeSpan.Zero || offset > MaxRescheduleOffset)) {
        errors.Add($"Step '{stepLabel}' reschedule-self timerRelativeOffset must be between 00:00:00 and 24:00:00.");
      }
    }
    else {
      // Each field gets its own error, so the author sees which field to remove (feature 123).
      if (payload.HasTimerTimeOfDay) {
        errors.Add($"Step '{stepLabel}' reschedule-self timerTimeOfDay is only valid when option is Timer.");
      }
      if (payload.HasTimerRelativeOffset) {
        errors.Add($"Step '{stepLabel}' reschedule-self timerRelativeOffset is only valid when option is Timer.");
      }
      if (payload.HasOcrOffset) {
        errors.Add($"Step '{stepLabel}' reschedule-self ocrOffset is only valid when option is Timer.");
      }
      if (payload.HasKeep) {
        errors.Add($"Step '{stepLabel}' reschedule-self keep is only valid when option is Timer.");
      }
    }
  }

  // feature 068: cross-field rules for an ocrOffset spec (region present positive; min < max). The
  // fallback presence/format is enforced at parse time in SelfReschedulePayload.TryRead.
  private static void ValidateOcrOffset(
      SelfRescheduleOcrOffset ocrOffset,
      string stepLabel,
      List<string> errors) {
    if (ocrOffset.Region.Width <= 0 || ocrOffset.Region.Height <= 0) {
      errors.Add($"Step '{stepLabel}' reschedule-self ocrOffset.region must have positive width and height.");
    }

    if (ocrOffset.Min >= ocrOffset.Max) {
      errors.Add($"Step '{stepLabel}' reschedule-self ocrOffset.min must be less than ocrOffset.max.");
    }

    if (ocrOffset.Fallback < TimeSpan.Zero || ocrOffset.Fallback > MaxRescheduleOffset) {
      errors.Add($"Step '{stepLabel}' reschedule-self ocrOffset.fallback must be between 00:00:00 and 24:00:00.");
    }
  }

  private static void ValidateWaitForImagePayload(
      Dictionary<string, object?> parameters,
      string stepLabel,
      List<string> errors) {
    if (parameters.TryGetValue("timeoutMs", out var timeoutValue)
        && TryReadInt(timeoutValue, out var timeoutMs)
        && timeoutMs < 0) {
      errors.Add($"Step '{stepLabel}' waitForImage timeoutMs must be greater than or equal to zero.");
    }

    ValidateWaitForImageUntil(parameters, stepLabel, errors);

    if (!parameters.TryGetValue("detectionTarget", out var detectionTargetValue)) {
      return;
    }

    if (TryReadJsonObject(detectionTargetValue, out var detectionTarget)
        && detectionTarget.TryGetProperty("referenceImageId", out var referenceImageId)
        && referenceImageId.ValueKind == JsonValueKind.String
        && string.IsNullOrWhiteSpace(referenceImageId.GetString())) {
      errors.Add($"Step '{stepLabel}' waitForImage detectionTarget.referenceImageId must not be empty when detectionTarget is provided.");
    }
  }

  // Feature 175: the options until and absentCaptures of a WaitForImage step. A {{name}} reference is
  // resolved at run time, so it is not checked here. absentCaptures has no effect in present mode, but it
  // must still be a valid value.
  internal static void ValidateWaitForImageUntil(
      Dictionary<string, object?> parameters,
      string stepLabel,
      List<string> errors) {
    if (parameters.TryGetValue("until", out var untilValue) && !IsJsonNull(untilValue)) {
      var text = untilValue switch {
        JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
        string plain => plain,
        _ => untilValue!.ToString()
      };
      if (!IsTemplateReference(text) && !GameBot.Domain.Commands.Execution.WaitForImageUntil.TryParse(text, out _)) {
        errors.Add($"Step '{stepLabel}' waitForImage until must be 'present' or 'absent'.");
      }
    }

    if (parameters.TryGetValue("absentCaptures", out var captureValue) && !IsJsonNull(captureValue)) {
      var captureText = captureValue is JsonElement { ValueKind: JsonValueKind.String } captureElement
        ? captureElement.GetString()
        : captureValue as string;
      if (!IsTemplateReference(captureText)
          && (!TryReadInt(captureValue, out var captures) || captures < 1)) {
        errors.Add($"Step '{stepLabel}' waitForImage absentCaptures must be an integer of 1 or more.");
      }
    }
  }

  private static bool IsJsonNull(object? value) =>
    value is null || value is JsonElement { ValueKind: JsonValueKind.Null };

  private static bool IsTemplateReference(string? text) =>
    text is not null && text.Contains("{{", StringComparison.Ordinal);

  // B-003: a "command" step must carry a resolved commandId. A bare commandName (or no
  // reference at all) used to be silently accepted and would default the dispatch target to the
  // step's own stepId, failing confusingly at run time instead of here.
  private static void ValidateCommandPayload(
      Dictionary<string, object?> parameters,
      string stepLabel,
      List<string> errors) {
    if (!parameters.TryGetValue("commandId", out var commandId)
        || commandId is null
        || string.IsNullOrWhiteSpace(commandId.ToString())) {
      errors.Add($"Step '{stepLabel}' (type command) requires a non-empty 'commandId' in its payload.");
    }
  }

  private static bool TryReadInt(object? value, out int result) {
    switch (value) {
      case int intValue:
        result = intValue;
        return true;
      case long longValue when longValue is >= int.MinValue and <= int.MaxValue:
        result = (int)longValue;
        return true;
      case JsonElement element when element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var parsedInt):
        result = parsedInt;
        return true;
      case string text when int.TryParse(text, out var parsedText):
        result = parsedText;
        return true;
      default:
        result = 0;
        return false;
    }
  }

  private static bool TryReadJsonObject(object? value, out JsonElement element) {
    if (value is JsonElement jsonElement && jsonElement.ValueKind == JsonValueKind.Object) {
      element = jsonElement;
      return true;
    }

    element = default;
    return false;
  }

  public IReadOnlyList<string> Validate(SequenceFlowGraph graph) {
    ArgumentNullException.ThrowIfNull(graph);

    var errors = new List<string>();
    var seenStepIds = new HashSet<string>(_stepIdComparer);
    foreach (var step in graph.Steps) {
      if (!string.IsNullOrWhiteSpace(step.StepId) && !seenStepIds.Add(step.StepId)) {
        errors.Add($"Duplicate step id '{step.StepId}'.");
      }

      switch (step.StepType) {
        case FlowStepType.Action:
        case FlowStepType.Command:
          if (string.IsNullOrWhiteSpace(step.PayloadRef)) {
            errors.Add($"Step '{step.StepId}' requires payloadRef for step type '{step.StepType}'.");
          }
          break;
        case FlowStepType.Condition:
          if (step.Condition is null) {
            errors.Add($"Condition step '{step.StepId}' requires a condition expression.");
          }
          break;
        case FlowStepType.Terminal:
          if (!string.IsNullOrWhiteSpace(step.PayloadRef)) {
            errors.Add($"Terminal step '{step.StepId}' must not define payloadRef.");
          }
          break;
      }
    }

    return errors;
  }
}
