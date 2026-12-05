using System;
using System.Collections.Generic;
using GameBot.Domain.Commands;

namespace GameBot.Domain.Services {
  /// <summary>
  /// Features 117 and 222: finds the steps of a sequence. At the start of a run, the runner gives each
  /// Break the default outcome <see cref="BreakOutcomes.NoBreak"/>, and each other step the default
  /// <see cref="StepOutcomeStates.NotExecuted"/>. Thus a <c>commandOutcome</c> condition that names a
  /// step that did not run (If branch not taken, loop body with zero iterations, or a Break ended the
  /// iteration first) reads a default and does not fail. A step that runs writes its own outcome over the default.
  /// </summary>
  public static class BreakStepIndex {
    /// <summary>
    /// Gets the step ids of all Break steps in <paramref name="steps"/>, in each loop body and in each
    /// If branch at each depth. A Break with an empty step id is not in the set. An id that also names a
    /// step of a different type is not in the set, because the default must not hide a missing outcome
    /// of that step. The set is case-insensitive.
    /// </summary>
    /// <param name="steps">The root steps of the sequence.</param>
    /// <returns>The step ids of the Break steps.</returns>
    public static IReadOnlySet<string> CollectBreakStepIds(IReadOnlyList<SequenceStep> steps) {
      ArgumentNullException.ThrowIfNull(steps);
      var breakIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      var otherIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      Collect(steps, breakIds, otherIds);
      breakIds.ExceptWith(otherIds);
      return breakIds;
    }

    /// <summary>
    /// Adds <see cref="BreakOutcomes.NoBreak"/> to <paramref name="outcomes"/> for each Break step of
    /// <paramref name="steps"/>. A value that is already in the map does not change.
    /// </summary>
    /// <param name="outcomes">The outcome map of the run.</param>
    /// <param name="steps">The root steps of the sequence.</param>
    public static void SeedNoBreakOutcomes(IDictionary<string, string> outcomes, IReadOnlyList<SequenceStep> steps) {
      ArgumentNullException.ThrowIfNull(outcomes);
      ArgumentNullException.ThrowIfNull(steps);
      foreach (var id in CollectBreakStepIds(steps)) {
        outcomes.TryAdd(id, BreakOutcomes.NoBreak);
      }
    }

    /// <summary>
    /// Feature 222 (issue #450): gives each step of <paramref name="steps"/> a default outcome. A Break gets
    /// <see cref="BreakOutcomes.NoBreak"/>. Each other step with a step id gets
    /// <see cref="StepOutcomeStates.NotExecuted"/>, which matches no expected state. A value that is already
    /// in the map does not change. A step that runs writes its own outcome over the default.
    /// </summary>
    /// <param name="outcomes">The outcome map of the run.</param>
    /// <param name="steps">The root steps of the sequence.</param>
    public static void SeedStepOutcomeDefaults(IDictionary<string, string> outcomes, IReadOnlyList<SequenceStep> steps) {
      ArgumentNullException.ThrowIfNull(outcomes);
      ArgumentNullException.ThrowIfNull(steps);
      SeedNoBreakOutcomes(outcomes, steps);
      SeedNotExecuted(outcomes, steps);
    }

    private static void SeedNotExecuted(IDictionary<string, string> outcomes, IReadOnlyList<SequenceStep>? steps) {
      if (steps is null) return;
      foreach (var step in steps) {
        if (step is null) continue;
        if (!string.IsNullOrWhiteSpace(step.StepId)) {
          outcomes.TryAdd(step.StepId, StepOutcomeStates.NotExecuted);
        }
        SeedNotExecuted(outcomes, step.Body);
        SeedNotExecuted(outcomes, step.ElseBody);
      }
    }

    private static void Collect(IReadOnlyList<SequenceStep>? steps, HashSet<string> breakIds, HashSet<string> otherIds) {
      if (steps is null) return;
      foreach (var step in steps) {
        if (step is null) continue;
        if (!string.IsNullOrWhiteSpace(step.StepId)) {
          (step.StepType == SequenceStepType.Break ? breakIds : otherIds).Add(step.StepId);
        }
        Collect(step.Body, breakIds, otherIds);
        Collect(step.ElseBody, breakIds, otherIds);
      }
    }
  }
}
