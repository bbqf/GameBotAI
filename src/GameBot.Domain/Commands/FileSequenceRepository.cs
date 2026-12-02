using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using GameBot.Domain.Actions;

namespace GameBot.Domain.Commands {
  /// <summary>
  /// Minimal file-backed repository stub targeting data/commands/sequences.
  /// Actual serialization and validation to be completed in US1.
  /// </summary>
  public class FileSequenceRepository : ISequenceRepository {
    private readonly string _root;
    private readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions {
      WriteIndented = true
    };
    private static readonly Regex SafeIdPattern = new("^[A-Za-z0-9_-]+$", RegexOptions.Compiled);

    public FileSequenceRepository(string dataRoot) {
      _root = Path.Combine(dataRoot, "commands", "sequences");
      Directory.CreateDirectory(_root);
    }

    private bool TryGetSafePath(string id, [NotNullWhen(true)] out string? path) {
      path = null;
      if (string.IsNullOrWhiteSpace(id)) return false;
      if (!SafeIdPattern.IsMatch(id)) return false;

      var baseDirFull = Path.GetFullPath(_root);
      var candidate = Path.Combine(baseDirFull, id + ".json");
      var candidateFull = Path.GetFullPath(candidate);

      if (!candidateFull.StartsWith(baseDirFull + Path.DirectorySeparatorChar, StringComparison.Ordinal)
          && !string.Equals(candidateFull, baseDirFull, StringComparison.Ordinal)) {
        return false;
      }

      path = candidateFull;
      return true;
    }

    /// <inheritdoc />
    public string? GetFilePath(string id) => TryGetSafePath(id, out var path) ? path : null;

    public async Task<CommandSequence?> GetAsync(string id) {
      if (!TryGetSafePath(id, out var path)) return null;
      if (!File.Exists(path)) return null;
      using var stream = File.OpenRead(path);
      var result = await JsonSerializer.DeserializeAsync<CommandSequence>(stream, _jsonOptions).ConfigureAwait(false);
      return result;
    }

    public async Task<IReadOnlyList<CommandSequence>> ListAsync() {
      var list = new List<CommandSequence>();
      foreach (var file in Directory.EnumerateFiles(_root, "*.json")) {
        using var stream = File.OpenRead(file);
        var seq = await JsonSerializer.DeserializeAsync<CommandSequence>(stream, _jsonOptions).ConfigureAwait(false);
        if (seq != null) list.Add(seq);
      }
      return list;
    }

    public async Task<CommandSequence> CreateAsync(CommandSequence sequence) {
      ArgumentNullException.ThrowIfNull(sequence);
      ValidateActionPayloads(sequence);
      ValidateInterStepDelayRange(sequence);
      ValidateWatchdogTimeout(sequence);
      ValidateOnTimeLimit(sequence);
      Directory.CreateDirectory(_root);
      if (string.IsNullOrWhiteSpace(sequence.Id)) {
        sequence.Id = Guid.NewGuid().ToString("N");
      }
      if (!TryGetSafePath(sequence.Id, out var path)) {
        throw new InvalidOperationException("Generated or provided sequence ID is invalid for file storage.");
      }
      using var stream = File.Create(path);
      await JsonSerializer.SerializeAsync(stream, sequence, _jsonOptions).ConfigureAwait(false);
      return sequence;
    }

    public async Task<CommandSequence> UpdateAsync(CommandSequence sequence) {
      ArgumentNullException.ThrowIfNull(sequence);
      ValidateActionPayloads(sequence);
      ValidateInterStepDelayRange(sequence);
      ValidateWatchdogTimeout(sequence);
      ValidateOnTimeLimit(sequence);
      Directory.CreateDirectory(_root);
      if (string.IsNullOrWhiteSpace(sequence.Id)) {
        throw new InvalidOperationException("Sequence Id is required for update");
      }
      if (!TryGetSafePath(sequence.Id, out var path)) {
        throw new InvalidOperationException("Invalid sequence identifier");
      }
      using var stream = File.Create(path);
      await JsonSerializer.SerializeAsync(stream, sequence, _jsonOptions).ConfigureAwait(false);
      return sequence;
    }

    public Task<bool> DeleteAsync(string id) {
      if (!TryGetSafePath(id, out var path)) return Task.FromResult(false);
      if (!File.Exists(path)) return Task.FromResult(false);
      File.Delete(path);
      return Task.FromResult(true);
    }

    private static void ValidateActionPayloads(CommandSequence sequence) {
      // Feature 078: declarations are validated at the API boundary (which returns 400 with the
      // offending name). This is the last-resort guard that keeps malformed declarations out of the
      // store if a write ever reaches the repository unchecked — the same role the action-type
      // allow-list below plays. Note this method does NOT reject {{placeholders}}: parameter
      // references are legal in action payloads and are judged by ParameterValidationService, so the
      // two validators cannot disagree about what a valid parametrized sequence looks like.
      var declarationErrors = GameBot.Domain.Parameters.ParameterNameRules.ValidateDeclarations(sequence.Parameters);
      if (declarationErrors.Count > 0) {
        throw new InvalidOperationException(
            $"Sequence '{sequence.Id}' has invalid parameter declarations: {string.Join("; ", declarationErrors)}.");
      }

      var supportedActionTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
      {
                ActionTypes.Command,
                ActionTypes.Tap,
                ActionTypes.Swipe,
                ActionTypes.Key,
                ActionTypes.ConnectToGame,
                ActionTypes.EnsureGameRunning,
                ActionTypes.GoToHomeScreen,
                ActionTypes.EnsureEmulatorRunning,
                ActionTypes.WaitForImage,
                ActionTypes.RescheduleSelf,
                ActionTypes.Notify,
                ActionTypes.QuizLookup,
                ActionTypes.QuizLearn,
                ActionTypes.WaitForStill,
                ActionTypes.GoalReached
            };

      foreach (var step in sequence.Steps) {
        ValidateCommandIdPresence(step);

        if (step.Action is null) {
          continue;
        }

        if (string.IsNullOrWhiteSpace(step.Action.Type)) {
          throw new InvalidOperationException($"Step '{step.StepId}' action type is required.");
        }

        if (!supportedActionTypes.Contains(step.Action.Type)) {
          throw new InvalidOperationException($"Step '{step.StepId}' references unsupported action type '{step.Action.Type}'.");
        }

        // Feature 088: walks composites so the checks below still apply to every leaf. This stays a
        // backstop, not the gate — SequenceStepValidationService runs first and turns these same
        // problems into a 400; anything reaching here unvalidated would otherwise become a 500.
        GuardConditionLeaves(step.Condition, step.StepId);

        // Feature 123: backstop for the Cancel option. The validator gives the 400 first.
        GuardCancelPayload(step);

        // Feature 129: backstop for the forceRestart option. The validator gives the 400 first.
        GuardEnsureGamePayload(step);

        // Feature 142: backstop for the quiz steps. The validator gives the 400 first.
        GuardQuizPayload(step);

        // Feature 174: backstop for the WaitForStill step. The validator gives the 400 first.
        GuardWaitForStillPayload(step);

        // Feature 175: backstop for the until and absentCaptures options. The validator gives the 400 first.
        GuardWaitForImageUntil(step);
      }

      foreach (var step in sequence.FlowSteps) {
        if (step.StepType != FlowStepType.Action) {
          continue;
        }

        if (string.IsNullOrWhiteSpace(step.PayloadRef)) {
          throw new InvalidOperationException($"Action step '{step.StepId}' requires payloadRef.");
        }

        if (!step.PayloadRef.Contains(':', StringComparison.Ordinal)) {
          continue;
        }

        var separatorIndex = step.PayloadRef.IndexOf(':', StringComparison.Ordinal);
        if (separatorIndex <= 0) {
          throw new InvalidOperationException($"Action step '{step.StepId}' has malformed action payload reference.");
        }

        var actionType = step.PayloadRef[..separatorIndex].Trim();
        if (!supportedActionTypes.Contains(actionType)) {
          throw new InvalidOperationException($"Action step '{step.StepId}' references unsupported action type '{actionType}'.");
        }
      }
    }

    // Feature 175: a WaitForImage step must have a valid until and absentCaptures. The rule is the one of the validator.
    private static void GuardWaitForImageUntil(SequenceStep step) {
      if (step.Action is null
          || !string.Equals(step.Action.Type, ActionTypes.WaitForImage, StringComparison.OrdinalIgnoreCase)) {
        return;
      }

      var errors = new List<string>();
      GameBot.Domain.Services.SequenceStepValidationService.ValidateWaitForImageUntil(step.Action.Parameters, step.StepId, errors);
      if (errors.Count > 0) {
        throw new InvalidOperationException(errors[0]);
      }
    }

    // Feature 174: a WaitForStill step must have a valid payload.
    private static void GuardWaitForStillPayload(SequenceStep step) {
      if (step.Action is null
          || !string.Equals(step.Action.Type, ActionTypes.WaitForStill, StringComparison.OrdinalIgnoreCase)) {
        return;
      }

      var errors = GameBot.Domain.WaitForStill.WaitForStillPayload.Validate(step.Action);
      if (errors.Count > 0) {
        throw new InvalidOperationException($"Step '{step.StepId}' {step.Action.Type} {errors[0]}.");
      }
    }

    // Feature 142: a quiz step must have a valid payload shape.
    private static void GuardQuizPayload(SequenceStep step) {
      if (step.Action is null) {
        return;
      }

      IReadOnlyList<string> errors = string.Equals(step.Action.Type, ActionTypes.QuizLookup, StringComparison.OrdinalIgnoreCase)
        ? GameBot.Domain.Quiz.QuizLookupPayload.Validate(step.Action)
        : string.Equals(step.Action.Type, ActionTypes.QuizLearn, StringComparison.OrdinalIgnoreCase)
          ? GameBot.Domain.Quiz.QuizLearnPayload.Validate(step.Action)
          : Array.Empty<string>();
      if (errors.Count > 0) {
        throw new InvalidOperationException($"Step '{step.StepId}' {step.Action.Type} {errors[0]}.");
      }
    }

    // Feature 129: an ensure-game-running step must have a boolean forceRestart (or none),
    // and no parameter binding may supply it.
    private static void GuardEnsureGamePayload(SequenceStep step) {
      if (step.Action is null
          || !string.Equals(step.Action.Type, ActionTypes.EnsureGameRunning, StringComparison.OrdinalIgnoreCase)) {
        return;
      }
      if (!GameBot.Domain.Commands.EnsureGameRunning.EnsureGameRunningPayload.TryRead(step.Action, out _, out var parseError)) {
        throw new InvalidOperationException($"Step '{step.StepId}' {parseError}.");
      }
      if (step.ParameterBindings is { Count: > 0 } bindings
          && bindings.Any(b => string.Equals(
            b.Name,
            GameBot.Domain.Commands.EnsureGameRunning.EnsureGameRunningPayload.ForceRestartKey,
            StringComparison.OrdinalIgnoreCase))) {
        throw new InvalidOperationException(
          $"Step '{step.StepId}' ensure-game-running forceRestart cannot be set with a parameter binding.");
      }
    }

    // Feature 123: a reschedule-self Cancel step must not carry timer fields or an ocrOffset.
    // Feature 125: a step with a keep key must have option Timer, and the keep value must be valid.
    private static void GuardCancelPayload(SequenceStep step) {
      if (step.Action is null
          || !string.Equals(step.Action.Type, ActionTypes.RescheduleSelf, StringComparison.OrdinalIgnoreCase)) {
        return;
      }
      if (!GameBot.Domain.Commands.SelfReschedule.SelfReschedulePayload.TryRead(step.Action, out var payload, out var parseError)
          || payload is null) {
        if (parseError is not null && parseError.StartsWith("keep ", StringComparison.Ordinal)) {
          throw new InvalidOperationException($"Step '{step.StepId}' reschedule-self {parseError}.");
        }
        return;
      }
      if (payload.HasKeep && payload.Option != GameBot.Domain.Commands.SelfReschedule.SelfRescheduleOption.Timer) {
        throw new InvalidOperationException(
          $"Step '{step.StepId}' reschedule-self keep is only valid when option is Timer.");
      }
      if (payload.Option != GameBot.Domain.Commands.SelfReschedule.SelfRescheduleOption.Cancel) {
        return;
      }
      if (payload.HasTimerTimeOfDay) {
        throw new InvalidOperationException(
          $"Step '{step.StepId}' reschedule-self timerTimeOfDay is only valid when option is Timer.");
      }
      if (payload.HasTimerRelativeOffset) {
        throw new InvalidOperationException(
          $"Step '{step.StepId}' reschedule-self timerRelativeOffset is only valid when option is Timer.");
      }
      if (payload.HasOcrOffset) {
        throw new InvalidOperationException(
          $"Step '{step.StepId}' reschedule-self ocrOffset is only valid when option is Timer.");
      }
    }

    // B-003: mirrors SequenceStepValidationService's commandId-presence gate as a last-resort
    // guard for this repository, at any nesting depth (top-level, Loop body, If then/else).
    // A bare commandName (or no reference at all) used to be silently accepted and would default
    // the dispatch target to the step's own stepId, failing confusingly at run time instead of here.
    private static void ValidateCommandIdPresence(SequenceStep step) {
      if (step.Action is not null
          && string.Equals(step.Action.Type, ActionTypes.Command, StringComparison.OrdinalIgnoreCase)
          && (!step.Action.Parameters.TryGetValue("commandId", out var commandId)
              || commandId is null
              || string.IsNullOrWhiteSpace(commandId.ToString()))) {
        throw new InvalidOperationException($"Step '{step.StepId}' (type command) requires a non-empty 'commandId' in its payload.");
      }

      foreach (var bodyStep in step.Body) {
        ValidateCommandIdPresence(bodyStep);
      }

      if (step.ElseBody is not null) {
        foreach (var elseStep in step.ElseBody) {
          ValidateCommandIdPresence(elseStep);
        }
      }
    }

    private static void ValidateInterStepDelayRange(CommandSequence sequence) {
      if (sequence.InterStepDelayRangeMs is null) {
        return;
      }

      if (sequence.InterStepDelayRangeMs.Min < 0) {
        throw new InvalidOperationException("InterStepDelayRangeMs.Min must be >= 0.");
      }

      if (sequence.InterStepDelayRangeMs.Min > sequence.InterStepDelayRangeMs.Max) {
        throw new InvalidOperationException("InterStepDelayRangeMs.Min must be <= Max.");
      }
    }

    private static void ValidateOnTimeLimit(CommandSequence sequence) {
      if (!SequenceTimeLimits.IsValidOnTimeLimit(sequence.OnTimeLimit)) {
        throw new InvalidOperationException(SequenceTimeLimits.OnTimeLimitInvalidMessage);
      }
    }

    /// <summary>
    /// A per-sequence watchdog must be a positive duration, and is capped (<see cref="SequenceTimeLimits.MaxWatchdogTimeoutMs"/>)
    /// so a typo cannot hand one sequence an effectively unbounded hold on its queue's emulator.
    /// </summary>
    private static void ValidateWatchdogTimeout(CommandSequence sequence) {
      if (sequence.WatchdogTimeoutMs is not { } watchdog) {
        return;
      }

      if (watchdog <= 0) {
        throw new InvalidOperationException("WatchdogTimeoutMs must be > 0 when set.");
      }

      if (watchdog > SequenceTimeLimits.MaxWatchdogTimeoutMs) {
        throw new InvalidOperationException($"WatchdogTimeoutMs must be <= {SequenceTimeLimits.MaxWatchdogTimeoutMs} (30 minutes).");
      }
    }

    /// <summary>
    /// Applies the long-standing per-leaf condition checks, descending through composites
    /// (feature 088) so a bad leaf cannot hide inside one.
    /// </summary>
    /// <remarks>
    /// Kept as a last-resort guard rather than the primary gate: the save path validates first and
    /// returns a 400 with a path-rooted message, which is far more useful than the exception thrown
    /// here. Removing this would silently weaken a defence that already exists for leaves.
    /// </remarks>
    private static void GuardConditionLeaves(SequenceStepCondition? condition, string stepId) {
      switch (condition) {
        case null:
          return;

        case CompositeStepCondition composite:
          foreach (var child in composite.Children) {
            GuardConditionLeaves(child, stepId);
          }

          return;

        case ImageVisibleStepCondition imageCondition:
          if (!ImageListRules.HasImage(imageCondition)) {
            throw new InvalidOperationException($"Step '{stepId}' imageVisible condition requires imageId.");
          }

          // Feature 180: a stored write refuses a bad written list too.
          var listErrors = new List<string>();
          ImageListRules.AddConditionErrors(imageCondition, $"Step '{stepId}' imageVisible", listErrors);
          if (listErrors.Count > 0) {
            throw new InvalidOperationException(string.Join("; ", listErrors));
          }

          if (imageCondition.MinSimilarity is < 0 or > 1) {
            throw new InvalidOperationException($"Step '{stepId}' imageVisible minSimilarity must be within 0..1.");
          }

          // Feature 130: the region rule lives in PixelRegion.Validate. A stored write refuses a bad region too.
          var regionErrors = imageCondition.Region?.Validate($"Step '{stepId}' imageVisible region");
          if (regionErrors is { Count: > 0 }) {
            throw new InvalidOperationException(string.Join("; ", regionErrors));
          }

          return;

        case CommandOutcomeStepCondition outcomeCondition:
          if (string.IsNullOrWhiteSpace(outcomeCondition.StepRef)) {
            throw new InvalidOperationException($"Step '{stepId}' commandOutcome condition requires stepRef.");
          }

          return;

        case CommandStepOutcomeStepCondition stepOutcomeCondition:
          // Feature 167: the last guard only. The save path gives a 400 before this point.
          var stepOutcomeErrors = new List<string>();
          GameBot.Domain.Services.CommandStepOutcomeRules.ValidateFields(stepOutcomeCondition, stepId, "$", stepOutcomeErrors);
          if (string.IsNullOrWhiteSpace(stepOutcomeCondition.StepRef)) {
            stepOutcomeErrors.Insert(0, $"Step '{stepId}' commandStepOutcome condition requires stepRef.");
          }

          if (stepOutcomeErrors.Count > 0) {
            throw new InvalidOperationException(stepOutcomeErrors[0]);
          }

          return;

        case MatchedImageStepCondition matchedImageCondition:
          // Feature 181: the last guard only. The save path gives a 400 before this point.
          if (string.IsNullOrWhiteSpace(matchedImageCondition.StepRef)) {
            throw new InvalidOperationException($"Step '{stepId}' matchedImage condition requires stepRef.");
          }

          if (string.IsNullOrWhiteSpace(matchedImageCondition.ImageId)) {
            throw new InvalidOperationException($"Step '{stepId}' matchedImage condition requires imageId.");
          }

          return;

        case LastRunStepCondition lastRunCondition:
          // Feature 105: the last guard only. The save path gives a 400 before this point.
          var lastRunErrors = LastRunConditionRules.Validate(lastRunCondition);
          if (lastRunErrors.Count > 0) {
            throw new InvalidOperationException($"Step '{stepId}' {lastRunErrors[0]}");
          }

          return;

        case OcrTextStepCondition ocrTextCondition:
          // Issue #338: the last guard only. The save path gives a 400 before this point.
          var ocrTextErrors = OcrTextConditionRules.Validate(ocrTextCondition);
          if (ocrTextErrors.Count > 0) {
            throw new InvalidOperationException($"Step '{stepId}' {ocrTextErrors[0]}");
          }

          return;

        case ParameterStepCondition parameterCondition:
          // Feature 193: the last guard only. The save path gives a 400 before this point.
          var parameterErrors = ParameterConditionRules.ValidateShape(parameterCondition);
          if (parameterErrors.Count > 0) {
            throw new InvalidOperationException($"Step '{stepId}' {parameterErrors[0]}");
          }

          return;

        default:
          return;
      }
    }
  }
}
