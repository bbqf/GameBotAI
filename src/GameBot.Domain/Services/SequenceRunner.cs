using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GameBot.Domain.Commands;
using Microsoft.Extensions.Logging;
using System.Collections.Generic;
using System.Text.Json;
using GameBot.Domain.Commands.Blocks;
using GameBot.Domain.Commands.EnsureGameRunning;
using GameBot.Domain.Commands.Execution;
using GameBot.Domain.Vision;
using System.Globalization;
using GameBot.Domain.Config;
using GameBot.Domain.Logging;
using GameBot.Domain.Actions;
using GameBot.Domain.Parameters;
using GameBot.Domain.Utils;

namespace GameBot.Domain.Services {
  /// <summary>
  /// Canonical break-outcome vocabulary (feature 066) shared by both break mechanisms —
  /// the loop-body break step (<see cref="SequenceStepType.Break"/>) and the loop-level
  /// <c>breakOn</c> end-state — and by the <c>GameBot.Service</c> execution-log mapping,
  /// so no layer relies on magic strings.
  /// </summary>
  public static class BreakOutcomes {
    /// <summary>The break fired (loop ended). Rendered as a success.</summary>
    public const string Break = "break";

    /// <summary>
    /// The break did not fire (condition false, or condition/breakOn could not be evaluated).
    /// A distinct, neutral "No break" — never a failure, never <c>Skipped</c>.
    /// </summary>
    public const string NoBreak = "no_break";
  }

  /// <summary>
  /// Canonical dry-run outcome vocabulary (feature 082, FR-002/FR-006). Reported for any step a
  /// <c>dryRun</c> execution intentionally did not dispatch — never equal to any of
  /// <see cref="BreakOutcomes"/>'s values or the ordinary success/failed/skipped tokens, so a
  /// <c>commandOutcome</c> reference to a dry-run-skipped step's outcome never matches.
  /// </summary>
  public static class DryRunOutcomes {
    /// <summary>
    /// The step would have dispatched input to the emulator, started/used a session, or read live
    /// capture state, but did not because the run is a dry run.
    /// </summary>
    public const string SkippedDryRun = "skipped_dry_run";
  }

  /// <summary>
  /// Minimal runner that executes a sequence by iterating steps and applying delays.
  /// Detection gating and retries will be added in later phases.
  /// </summary>
  public class SequenceRunner {
    // Default inter-step delay range (milliseconds) when no custom range is configured
    private const int DefaultInterStepDelayMinMs = 100;
    private const int DefaultInterStepDelayMaxMs = 300;

    private readonly ISequenceRepository _repository;
    private readonly ILogger<SequenceRunner>? _logger;
    private readonly AppConfig _config;

    public SequenceRunner(ISequenceRepository repository) {
      _repository = repository;
      _config = new AppConfig();
    }

    // Optional logger-friendly constructor when DI provides ILogger
    public SequenceRunner(ISequenceRepository repository, ILogger<SequenceRunner> logger) {
      _repository = repository;
      _logger = logger;
      _config = new AppConfig();
    }

    public SequenceRunner(ISequenceRepository repository, ILogger<SequenceRunner> logger, AppConfig config) {
      _repository = repository;
      _logger = logger;
      _config = config;
    }

    // Feature 168: with a command repository, a step binding that equals an option value of the called
    // command stays plain text. DI uses this constructor, because it has the most parameters.
    public SequenceRunner(ISequenceRepository repository, ILogger<SequenceRunner> logger, AppConfig config, ICommandRepository? commands)
      : this(repository, logger, config) {
      _commands = commands;
    }

    private readonly ICommandRepository? _commands;

    /// <summary>
    /// Executes a sequence.
    /// </summary>
    /// <param name="sequenceId">Id of the sequence to run.</param>
    /// <param name="executeCommandAsync">
    /// Invoked for each command step with the command id and the scope in effect at that point, so the
    /// command executor can resolve the command's own parameters (feature 078).
    /// </param>
    /// <param name="gateEvaluator">Optional per-step gate evaluator.</param>
    /// <param name="conditionEvaluator">Optional condition evaluator.</param>
    /// <param name="actionDispatcher">Optional primitive-action dispatcher.</param>
    /// <param name="scope">
    /// Parameter scope supplied by the caller — for a queue run, the queue built-ins layered with the
    /// firing entry's values. Defaults to <see cref="ParameterScope.Empty"/>, which reproduces the
    /// pre-feature behaviour exactly for every existing call site.
    /// </param>
    /// <param name="resultObserver">
    /// Optional. The runner calls it once, at the start of the run, with the result object. The caller
    /// keeps the object, so it has the records of the steps that ended before an exception ends the run.
    /// The runner does not call it when the sequence does not exist.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    public async Task<SequenceExecutionResult> ExecuteAsync(
        string sequenceId,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<string, ParameterScope, Task<CommandDispatchOutcome>>? commandDispatcher = null,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator = null,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator = null,
        Func<SequenceActionPayload, CancellationToken, Task<ActionDispatchResult>>? actionDispatcher = null,
        ParameterScope? scope = null,
        bool dryRun = false,
        Action<SequenceExecutionResult>? resultObserver = null,
        CancellationToken ct = default) {
      ArgumentNullException.ThrowIfNull(executeCommandAsync);
      var sequence = await _repository.GetAsync(sequenceId).ConfigureAwait(false);
      if (sequence == null) {
        return SequenceExecutionResult.NotFound(sequenceId);
      }

      // Issue #338: a run with no screen reader still keeps the records of its ocrText conditions, so
      // the run log shows the reason no-session.
      using var ocrScope = OcrTextEvaluationScope.EnsureScope();

      // Feature 167: each run has its own step states. A nested run (a sequence that calls another one)
      // gets a new scope, and the scope of the caller comes back at the end.
      using var stepStateScope = CommandStepStateScope.Push(new CommandStepStateScope());

      // Feature 181: each run has its own matched images, with the same lifetime as the step states.
      using var imageMatchScope = StepImageMatchScope.Push(new StepImageMatchScope());

      // The sequence's own declarations join the scope so their defaults apply to any name no caller
      // supplied. Bindings still outrank defaults regardless of layer depth (see ParameterScope).
      var runScope = (scope ?? ParameterScope.Empty)
          .Child(ParameterScopeLayers.Sequence, null, sequence.Parameters);

      var result = SequenceExecutionResult.Start(sequenceId);
      resultObserver?.Invoke(result);
      if (_logger != null) LogSequenceStart(_logger, sequenceId, null);

      if (!string.IsNullOrWhiteSpace(sequence.EntryStepId) && sequence.FlowSteps.Count > 0) {
        await ExecuteFlowGraphAsync(sequence, executeCommandAsync, commandDispatcher, conditionEvaluator, result, ct).ConfigureAwait(false);
        if (_logger != null) LogSequenceEnd(_logger, sequenceId, result.Status, null);
        return result;
      }

      // Feature 167: a bad commandStepOutcome reference fails the run (and the dry run) before any step runs.
      var stepRefErrors = CommandStepOutcomeRules.ValidateReferences(sequence.Steps);
      if (stepRefErrors.Count > 0) {
        result.Fail(string.Join("; ", stepRefErrors));
        if (_logger != null) LogSequenceEnd(_logger, sequenceId, result.Status, null);
        return result;
      }

      var linearStepOutcomes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
      // Features 117 and 222: a step that does not run reads as no_break (a Break) or not_executed (each other step). A step that runs writes its own outcome over this default.
      BreakStepIndex.SeedStepOutcomeDefaults(linearStepOutcomes, sequence.Steps);
      var delayRange = ResolveInterStepDelayRange(sequence);
      var orderedSteps = sequence.Steps.OrderBy(s => s.Order).ToList();

      for (var stepIndex = 0; stepIndex < orderedSteps.Count; stepIndex++) {
        var step = orderedSteps[stepIndex];
        ct.ThrowIfCancellationRequested();
        var earlyStop = await ExecuteSingleStepAsync(
            step,
            executeCommandAsync,
            commandDispatcher,
            gateEvaluator,
            conditionEvaluator,
            delayRange,
            linearStepOutcomes,
            result,
            sequenceId,
            actionDispatcher,
            runScope,
            dryRun,
            ct).ConfigureAwait(false);
        if (earlyStop) {
          if (_logger != null) LogSequenceEnd(_logger, sequenceId, result.Status, null);
          return result;
        }

        // Apply inter-step delay between consecutive steps (not after the final step)
        if (stepIndex < orderedSteps.Count - 1) {
          var delayMs = SampleInterStepDelay(delayRange);
          await Task.Delay(delayMs, ct).ConfigureAwait(false);
          result.SetInterStepDelayForLatestStep(delayMs);
        }
      }

      // Execute blocks if any (US1: repeatCount)
      if (sequence is { Blocks: { Count: > 0 } }) {
        await ExecuteBlocksAsync(sequence.Blocks, executeCommandAsync, gateEvaluator, conditionEvaluator, result, sequenceId, ct).ConfigureAwait(false);
      }
      result.Complete();
      if (_logger != null) LogSequenceEnd(_logger, sequenceId, result.Status, null);
      return result;
    }

    private async Task ExecuteFlowGraphAsync(
        CommandSequence sequence,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<string, ParameterScope, Task<CommandDispatchOutcome>>? commandDispatcher,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        SequenceExecutionResult result,
        CancellationToken ct) {
      var stepsById = sequence.FlowSteps
          .Where(step => !string.IsNullOrWhiteSpace(step.StepId))
          .ToDictionary(step => step.StepId, StringComparer.Ordinal);

      if (!stepsById.TryGetValue(sequence.EntryStepId, out var entryStep)) {
        result.Fail("sequence flow entry step not found");
        return;
      }

      var currentStep = entryStep;

      var linksBySource = sequence.FlowLinks
          .GroupBy(link => link.SourceStepId, StringComparer.Ordinal)
          .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);

      var limiter = new CycleIterationLimiter();
      limiter.Reset();
      var commandOutcomes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
      var delayRange = ResolveInterStepDelayRange(sequence);
      bool firstCommandExecuted = false;

      while (true) {
        ct.ThrowIfCancellationRequested();

        if (!limiter.TryIncrement(currentStep.StepId, currentStep.IterationLimit, out _, out var failureReason)) {
          result.Fail(failureReason);
          return;
        }

        if (currentStep.StepType == FlowStepType.Terminal) {
          result.Complete();
          return;
        }

        if (currentStep.StepType == FlowStepType.Condition) {
          if (currentStep.Condition is null) {
            result.Fail($"condition step '{currentStep.StepId}' has no condition expression");
            return;
          }

          bool conditionResult;
          ConditionEvaluationTrace conditionTrace;
          try {
            var evaluation = await EvaluateConditionWithTraceAsync(
                currentStep.Condition,
                (operand, token) => EvaluateFlowOperandAsync(operand, conditionEvaluator, commandOutcomes, token),
                ct).ConfigureAwait(false);
            conditionResult = evaluation.Result;
            conditionTrace = evaluation.Trace;
            result.AddConditionTrace(currentStep.StepId, currentStep.Label, conditionTrace);
          }
          catch {
            result.Fail($"condition step '{currentStep.StepId}' could not be evaluated");
            return;
          }

          if (_logger != null) {
            LogConditionTrace(
                _logger,
                currentStep.StepId,
                conditionTrace.SelectedBranch,
                JsonSerializer.Serialize(conditionTrace),
                null);
          }

          if (!linksBySource.TryGetValue(currentStep.StepId, out var branchLinks)) {
            result.Fail($"condition step '{currentStep.StepId}' has no branch links");
            return;
          }

          var requiredBranch = conditionResult ? BranchType.True : BranchType.False;
          var nextLink = branchLinks.FirstOrDefault(link => link.BranchType == requiredBranch);
          if (nextLink is null) {
            result.Fail($"condition step '{currentStep.StepId}' target branch is unresolved");
            return;
          }

          if (!stepsById.TryGetValue(nextLink.TargetStepId, out var nextConditionStep)) {
            result.Fail($"condition step '{currentStep.StepId}' target branch is unresolved");
            return;
          }

          currentStep = nextConditionStep;

          continue;
        }

        var commandId = string.IsNullOrWhiteSpace(currentStep.PayloadRef)
            ? currentStep.StepId
            : currentStep.PayloadRef!;

        try {
          // Legacy flow-graph path: no parameter scope is threaded here, matching pre-feature behaviour.
      await executeCommandAsync(commandId, ParameterScope.Empty).ConfigureAwait(false);
        }
        catch {
          result.Fail($"step '{currentStep.StepId}' command execution failed");
          return;
        }

        result.AddStep(commandId, 0, actionOutcome: "executed");
        commandOutcomes[currentStep.StepId] = "success";
        if (!string.IsNullOrWhiteSpace(currentStep.PayloadRef)) {
          commandOutcomes[currentStep.PayloadRef] = "success";
        }

        // Apply inter-step delay after command execution (between consecutive executed steps)
        if (firstCommandExecuted) {
          var delayMs = SampleInterStepDelay(delayRange);
          await Task.Delay(delayMs, ct).ConfigureAwait(false);
          result.SetInterStepDelayForLatestStep(delayMs);
        }
        firstCommandExecuted = true;

        if (!linksBySource.TryGetValue(currentStep.StepId, out var outgoing)) {
          result.Complete();
          return;
        }

        var next = outgoing.FirstOrDefault(link => link.BranchType == BranchType.Next);
        if (next is null) {
          result.Complete();
          return;
        }

        if (!stepsById.TryGetValue(next.TargetStepId, out var nextStep)) {
          result.Fail($"step '{currentStep.StepId}' next target is unresolved");
          return;
        }

        currentStep = nextStep;
      }
    }

    private static async ValueTask<bool> EvaluateFlowOperandAsync(
        ConditionOperand operand,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        Dictionary<string, string> commandOutcomes,
        CancellationToken ct) {
      ct.ThrowIfCancellationRequested();

      if (operand.OperandType == ConditionOperandType.CommandOutcome) {
        if (!commandOutcomes.TryGetValue(operand.TargetRef, out var actualState)) {
          throw new InvalidOperationException($"Command outcome '{operand.TargetRef}' is unavailable.");
        }

        return string.Equals(actualState, operand.ExpectedState, StringComparison.OrdinalIgnoreCase);
      }

      if (operand.OperandType == ConditionOperandType.ImageDetection) {
        if (conditionEvaluator is null) {
          throw new InvalidOperationException("Image detection evaluator is unavailable.");
        }

        var mode = string.Equals(operand.ExpectedState, "absent", StringComparison.OrdinalIgnoreCase)
            ? "Absent"
            : "Present";

        var condition = new Condition {
          Source = "image",
          TargetId = operand.TargetRef,
          Mode = mode,
          ConfidenceThreshold = operand.Threshold
        };

        return await conditionEvaluator(condition, ct).ConfigureAwait(false);
      }

      throw new InvalidOperationException($"Unsupported operand type '{operand.OperandType}'.");
    }

    private static async ValueTask<(bool Result, ConditionEvaluationTrace Trace)> EvaluateConditionWithTraceAsync(
        ConditionExpression expression,
        Func<ConditionOperand, CancellationToken, ValueTask<bool>> operandEvaluator,
        CancellationToken ct) {
      var operandResults = new List<Dictionary<string, object?>>();
      var operatorSteps = new List<Dictionary<string, object?>>();
      var result = await EvaluateConditionNodeWithTraceAsync(expression, operandEvaluator, operandResults, operatorSteps, ct).ConfigureAwait(false);
      var trace = new ConditionEvaluationTrace(
          result,
          result ? "true" : "false",
          null,
          operandResults,
          operatorSteps);
      return (result, trace);
    }

    private static async ValueTask<bool> EvaluateConditionNodeWithTraceAsync(
        ConditionExpression expression,
        Func<ConditionOperand, CancellationToken, ValueTask<bool>> operandEvaluator,
        List<Dictionary<string, object?>> operandResults,
        List<Dictionary<string, object?>> operatorSteps,
        CancellationToken ct) {
      ct.ThrowIfCancellationRequested();

      switch (expression.NodeType) {
        case ConditionNodeType.Operand:
          if (expression.Operand is null) {
            throw new InvalidOperationException("Operand node requires operand metadata.");
          }

          var operandResult = await operandEvaluator(expression.Operand, ct).ConfigureAwait(false);
          operandResults.Add(new Dictionary<string, object?> {
            ["operandType"] = expression.Operand.OperandType.ToString(),
            ["targetRef"] = expression.Operand.TargetRef,
            ["expectedState"] = expression.Operand.ExpectedState,
            ["threshold"] = expression.Operand.Threshold,
            ["result"] = operandResult
          });
          return operandResult;

        case ConditionNodeType.And:
          if (expression.Children.Count < 2) {
            throw new InvalidOperationException("AND node requires at least two children.");
          }

          var andResult = true;
          for (var index = 0; index < expression.Children.Count; index++) {
            var childResult = await EvaluateConditionNodeWithTraceAsync(expression.Children[index], operandEvaluator, operandResults, operatorSteps, ct).ConfigureAwait(false);
            andResult = andResult && childResult;
            operatorSteps.Add(new Dictionary<string, object?> {
              ["operator"] = "and",
              ["childIndex"] = index,
              ["childResult"] = childResult,
              ["aggregateResult"] = andResult
            });
            if (!andResult) {
              break;
            }
          }

          return andResult;

        case ConditionNodeType.Or:
          if (expression.Children.Count < 2) {
            throw new InvalidOperationException("OR node requires at least two children.");
          }

          var orResult = false;
          for (var index = 0; index < expression.Children.Count; index++) {
            var childResult = await EvaluateConditionNodeWithTraceAsync(expression.Children[index], operandEvaluator, operandResults, operatorSteps, ct).ConfigureAwait(false);
            orResult = orResult || childResult;
            operatorSteps.Add(new Dictionary<string, object?> {
              ["operator"] = "or",
              ["childIndex"] = index,
              ["childResult"] = childResult,
              ["aggregateResult"] = orResult
            });
            if (orResult) {
              break;
            }
          }

          return orResult;

        case ConditionNodeType.Not:
          if (expression.Children.Count != 1) {
            throw new InvalidOperationException("NOT node requires exactly one child.");
          }

          var notChildResult = await EvaluateConditionNodeWithTraceAsync(expression.Children[0], operandEvaluator, operandResults, operatorSteps, ct).ConfigureAwait(false);
          var notResult = !notChildResult;
          operatorSteps.Add(new Dictionary<string, object?> {
            ["operator"] = "not",
            ["childResult"] = notChildResult,
            ["aggregateResult"] = notResult
          });
          return notResult;

        default:
          throw new InvalidOperationException($"Unsupported condition node type '{expression.NodeType}'.");
      }
    }

    /// <summary>
    /// The loop ceiling that a loop step without its own <c>maxIterations</c> uses (feature 127). The
    /// step-through stepper reads it so a stepped loop stops at the same count as a real loop.
    /// </summary>
    internal int LoopMaxIterations => _config.LoopMaxIterations;

    /// <summary>
    /// Runs one step that is not a container (feature 127). It does the guard, the delay, the gate, the
    /// wait-for-image, the action dispatch, and the command dispatch, and it records one entry in
    /// <paramref name="result"/>. A real run and a step-through run call the same code, so the two cannot
    /// drift apart. Returns <c>true</c> when a real run would stop the sequence after this step.
    /// </summary>
    internal Task<bool> ExecuteLeafAsync(
        SequenceStep step,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<string, ParameterScope, Task<CommandDispatchOutcome>>? commandDispatcher,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        Dictionary<string, string> stepOutcomes,
        SequenceExecutionResult result,
        string sequenceId,
        Func<SequenceActionPayload, CancellationToken, Task<ActionDispatchResult>>? actionDispatcher,
        ParameterScope scope,
        CancellationToken ct) {
      ArgumentNullException.ThrowIfNull(step);
      if (step.StepType is SequenceStepType.Loop or SequenceStepType.If) {
        throw new ArgumentException("A loop step or an if step is not a leaf step.", nameof(step));
      }

      return ExecuteSingleStepAsync(
          step,
          executeCommandAsync,
          commandDispatcher,
          gateEvaluator,
          conditionEvaluator,
          new DelayRangeMs { Min = DefaultInterStepDelayMinMs, Max = DefaultInterStepDelayMaxMs },
          stepOutcomes,
          result,
          sequenceId,
          actionDispatcher,
          scope,
          dryRun: false,
          ct);
    }

    private async Task<bool> ExecuteSingleStepAsync(
        SequenceStep originalStep,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<string, ParameterScope, Task<CommandDispatchOutcome>>? commandDispatcher,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        DelayRangeMs interStepDelayRange,
        Dictionary<string, string> stepOutcomes,
        SequenceExecutionResult result,
        string sequenceId,
        Func<SequenceActionPayload, CancellationToken, Task<ActionDispatchResult>>? actionDispatcher,
        ParameterScope scope,
        bool dryRun,
        CancellationToken ct) {
      // Substitution happens here and only here, so a parameter resolves identically whether the step
      // sits at the top level, in a loop body, or in an if branch (feature 078, FR-016). Loop and if
      // steps are dispatched from the untouched original, since their bodies substitute per iteration.
      var step = originalStep.StepType is SequenceStepType.Loop or SequenceStepType.If
          ? originalStep
          : ApplyScope(originalStep, scope);
      var stepKey = !string.IsNullOrWhiteSpace(step.StepId) ? step.StepId : step.CommandId;

      // ── Loop step dispatch ────────────────────────────────────────────
      if (step.StepType == SequenceStepType.Loop) {
        return await ExecuteGuardedLoopStepAsync(
            step,
            executeCommandAsync,
            commandDispatcher,
            gateEvaluator,
            conditionEvaluator,
            interStepDelayRange,
            stepOutcomes,
            result,
            sequenceId,
            _config.LoopMaxIterations,
            actionDispatcher,
            scope,
            dryRun,
            ct).ConfigureAwait(false);
      }

      // ── If step dispatch (top level: no iteration context, break cannot occur) ──
      if (step.StepType == SequenceStepType.If) {
        var (ifEarlyStop, _, _) = await ExecuteIfStepAsync(
            step,
            executeCommandAsync,
            commandDispatcher,
            gateEvaluator,
            conditionEvaluator,
            interStepDelayRange,
            stepOutcomes,
            result,
            sequenceId,
            scope,
            actionDispatcher,
            dryRun,
            ct).ConfigureAwait(false);
        return ifEarlyStop;
      }

      // Feature 088: every per-step guard — leaf or composite — is answered by the shared evaluator,
      // so a step guard and a loop guard cannot drift apart in how they combine conditions. The
      // reporting below is unchanged for the two leaf forms: same conditionType, same conditionResult,
      // same messages. A composite reports its rule as the conditionType and names the child that
      // settled the result, which is what makes a false guard diagnosable.
      if (step.Condition is not null) {
        var guard = await EvaluateStepGuardAsync(
            step.Condition,
            stepKey,
            scope,
            conditionEvaluator,
            stepOutcomes,
            result,
            (status, conditionType, conditionResult, detail) => result.AddStep(
                step.CommandId,
                0,
                status,
                conditionType: conditionType,
                conditionResult: conditionResult,
                actionOutcome: string.Equals(status, "Failed", StringComparison.Ordinal) ? "failed" : "skipped",
                message: detail,
                stepId: step.StepId),
            ct).ConfigureAwait(false);
        if (guard != StepGuardDecision.Run) {
          return guard == StepGuardDecision.Fail;
        }
      }

      var appliedDelay = GetAppliedDelay(step);
      if (appliedDelay > 0) {
        if (_logger != null) LogDelayApplied(_logger, step.CommandId, appliedDelay, null);
        await Task.Delay(appliedDelay, ct).ConfigureAwait(false);
      }

      if (step.Gate != null && gateEvaluator != null
          && await WaitForGateTimeoutAsync(step, gateEvaluator, sequenceId, result, ct).ConfigureAwait(false)) {
        return true; // early stop
      }

      // Feature 186: a placeholder in the image field of an inline WaitForImage step resolves against the
      // scope of the step. It resolves before the dry-run check, so a dry run finds an unknown name too.
      var waitConfig = step.WaitForImage;
      if (waitConfig is not null
          && !CommandStepResolver.TryResolveWaitForImage(waitConfig, scope, out waitConfig, out var waitError)) {
        var waitMessage = waitError!.ToMessage(stepKey);
        result.AddStep(
            stepKey,
            appliedDelay,
            "Failed",
            conditionType: step.Condition is null ? null : step.Condition.Type,
            conditionResult: step.Condition is null ? null : "true",
            actionOutcome: "failed",
            message: waitMessage,
            stepId: step.StepId);
        result.Fail(waitMessage);
        if (!string.IsNullOrWhiteSpace(stepKey)) stepOutcomes[stepKey] = "failed";
        return true;
      }

      // Feature 214: a goal-reached step ends the run. It touches no device, so a dry run also ends here.
      if (step.StepType == SequenceStepType.Action
          && string.Equals(step.Action?.Type, ActionTypes.GoalReached, StringComparison.OrdinalIgnoreCase)) {
        return RecordGoalReachedStep(step, stepKey, appliedDelay, sequenceId, result, stepOutcomes);
      }

      if (TryRecordDryRunSkip(step, stepKey, appliedDelay, dryRun, result, stepOutcomes)) {
        return false;
      }

      if (IsWaitForImageStep(step)) {
        await RecordWaitForImageStepAsync(step, waitConfig, stepKey, appliedDelay, conditionEvaluator, sequenceId, result, stepOutcomes, ct).ConfigureAwait(false);
        return false;
      }

      // ── Service-level action dispatch (reschedule-self 065, notify 087) ─────────────────
      // These touch no device. They are dispatched through the injected callback before the command
      // fallback, record their outcome as the step result, and NEVER early-stop the sequence
      // (FR-012; 087 FR-024). When no dispatcher is supplied they fall through (legacy no-op).
      //
      // Not early-stopping is the whole point for notify: a guard sequence that has detected an
      // unusable screen must still finish its own recovery logic even if the alert cannot be sent.
      if (step.StepType == SequenceStepType.Action
          && actionDispatcher is not null
          && IsServiceLevelAction(step.Action)) {
        return await RecordServiceLevelActionAsync(step, stepKey, appliedDelay, actionDispatcher, result, stepOutcomes, ct).ConfigureAwait(false);
      }

      // ── Primitive action dispatch (tap / swipe / key / connect-to-game /
      //    ensure-game-running) ──────────────────────────────────────────────
      // Dispatched through the injected callback to the session/game pipeline. A failed
      // dispatch fails the step and stops the sequence — a primitive step must never report
      // success when nothing reached the device. Without a dispatcher the step falls through
      // to the command path (callers that execute primitives via executeCommandAsync).
      if (step.StepType == SequenceStepType.Action
          && actionDispatcher is not null
          && IsDispatchedPrimitiveAction(step.Action)) {
        return await RunPrimitiveActionStepAsync(step, stepKey, appliedDelay, actionDispatcher, result, stepOutcomes, ct).ConfigureAwait(false);
      }

      return await RunCommandStepAsync(
          originalStep,
          step,
          stepKey,
          appliedDelay,
          scope,
          executeCommandAsync,
          commandDispatcher,
          result,
          stepOutcomes).ConfigureAwait(false);
    }

    // The parts of ExecuteSingleStepAsync are named methods. The build-time analyzers need much time for
    // one large method, so each part is its own method (feature 133). The behavior is the same.

    /// <summary>
    /// Waits until the gate of a step passes. Returns <c>true</c> when the gate timeout is reached
    /// (the sequence stops early), <c>false</c> when the gate passed.
    /// </summary>
    private async Task<bool> WaitForGateTimeoutAsync(
        SequenceStep step,
        Func<SequenceStep, CancellationToken, Task<bool>> gateEvaluator,
        string sequenceId,
        SequenceExecutionResult result,
        CancellationToken ct) {
      if (_logger != null) LogGateStart(_logger, step.CommandId, step.Gate!.TargetId ?? string.Empty, step.Gate.Condition.ToString(), step.TimeoutMs.GetValueOrDefault(0), null);
      var deadline = step.TimeoutMs.HasValue && step.TimeoutMs.Value > 0
          ? DateTimeOffset.UtcNow.AddMilliseconds(step.TimeoutMs.Value)
          : (DateTimeOffset?)null;
      while (true) {
        ct.ThrowIfCancellationRequested();
        var ok = await gateEvaluator(step, ct).ConfigureAwait(false);
        if (ok) {
          if (_logger != null) LogGatePassed(_logger, step.CommandId, null);
          return false;
        }

        if (deadline.HasValue && DateTimeOffset.UtcNow >= deadline.Value) {
          if (_logger != null) LogGateTimeout(_logger, step.CommandId, sequenceId, null);
          result.Fail("Gating timeout reached");
          return true; // early stop
        }

        await Task.Delay(100, ct).ConfigureAwait(false);
      }
    }

    // ── Dry-run leaf-dispatch gate (feature 082, FR-002/FR-006/FR-007/FR-015) ───────────
    // Intercepts every step family that would otherwise dispatch input to the emulator, start or
    // use a session, or read live capture state — wait-for-image, reschedule-self, and every
    // dispatched primitive action (tap/swipe/key/connect-to-game/ensure-game-running/
    // go-to-home-screen/ensure-emulator-running) — before any of those blocks run, reporting a
    // uniform skipped_dry_run outcome instead. Deliberately does NOT intercept the ordinary
    // command-referencing fallback below: that path preserves its own stale-commandId existence
    // check via CommandDispatchOutcome.SkippedDryRun (see the RequireDispatch handling further
    // down), which a blanket skip here would silently swallow (FR-010).
    private static bool TryRecordDryRunSkip(
        SequenceStep step,
        string stepKey,
        int appliedDelay,
        bool dryRun,
        SequenceExecutionResult result,
        Dictionary<string, string> stepOutcomes) {
      if (!(dryRun && (IsWaitForImageStep(step)
          || (step.StepType == SequenceStepType.Action && IsServiceLevelAction(step.Action))
          || (step.StepType == SequenceStepType.Action && IsDispatchedPrimitiveAction(step.Action))))) {
        return false;
      }

      result.AddStep(
          stepKey,
          appliedDelay,
          "Succeeded",
          conditionType: step.Condition is null ? null : step.Condition.Type,
          conditionResult: step.Condition is null ? null : "true",
          actionOutcome: DryRunOutcomes.SkippedDryRun,
          message: $"dry run: '{step.Action?.Type}' was not dispatched");
      if (!string.IsNullOrWhiteSpace(stepKey)) stepOutcomes[stepKey] = DryRunOutcomes.SkippedDryRun;
      return true;
    }

    // Feature 214: records the goal-reached step and ends the run. Always returns true (early stop).
    private bool RecordGoalReachedStep(
        SequenceStep step,
        string stepKey,
        int appliedDelay,
        string sequenceId,
        SequenceExecutionResult result,
        Dictionary<string, string> stepOutcomes) {
      var text = string.Empty;
      if (GameBot.Domain.Commands.GoalReached.GoalReachedPayload.TryRead(step.Action, out var payload, out _)) {
        text = payload!.Message;
      }
      else if (step.Action is not null
          && step.Action.Parameters.TryGetValue("message", out var raw)
          && raw is not null) {
        // A text that is too long after the substitution is cut. A blank text cannot come from a saved sequence.
        text = raw as string ?? raw.ToString() ?? string.Empty;
      }

      if (text.Length > GameBot.Domain.Commands.GoalReached.GoalReachedPayload.MaxMessageLength) {
        text = text.Substring(0, GameBot.Domain.Commands.GoalReached.GoalReachedPayload.MaxMessageLength);
      }

      if (_logger != null && text.Contains("{{", StringComparison.Ordinal)) {
        LogGoalPlaceholderUnresolved(_logger, sequenceId, stepKey, null);
      }

      result.AddStep(
          stepKey,
          appliedDelay,
          "Succeeded",
          conditionType: step.Condition is null ? null : step.Condition.Type,
          conditionResult: step.Condition is null ? null : "true",
          actionOutcome: "goal_reached",
          message: text,
          stepId: step.StepId);
      if (!string.IsNullOrWhiteSpace(stepKey)) stepOutcomes[stepKey] = "goal_reached";
      result.ReachGoal(text);
      return true;
    }

    private async Task RecordWaitForImageStepAsync(
        SequenceStep step,
        WaitForImageConfig? waitConfig,
        string stepKey,
        int appliedDelay,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        string sequenceId,
        SequenceExecutionResult result,
        Dictionary<string, string> stepOutcomes,
        CancellationToken ct) {
      var waitOutcome = await WaitForImageAsync(waitConfig,conditionEvaluator, sequenceId, stepKey, ct).ConfigureAwait(false);
      // Feature 181: the wait result holds the matched image of this step, not the guard.
      result.SetPendingMatch(stepKey, null);
      result.AddStep(
          stepKey,
          appliedDelay,
          "Succeeded",
          conditionType: step.Condition is null ? null : step.Condition.Type,
          conditionResult: step.Condition is null ? null : "true",
          actionOutcome: waitOutcome.ExitCondition,
          waitForImageDetails: waitOutcome.Detail);
      if (!string.IsNullOrWhiteSpace(stepKey)) stepOutcomes[stepKey] = "success";
    }

    // Returns true when the step failed and the sequence stops (only a WaitForStill step, feature 174).
    private static async Task<bool> RecordServiceLevelActionAsync(
        SequenceStep step,
        string stepKey,
        int appliedDelay,
        Func<SequenceActionPayload, CancellationToken, Task<ActionDispatchResult>> actionDispatcher,
        SequenceExecutionResult result,
        Dictionary<string, string> stepOutcomes,
        CancellationToken ct) {
      // Feature 142: a quiz handler needs the id of its own step. The id is ambient only for the dispatch.
      using var quizStep = IsQuizAction(step.Action) ? GameBot.Domain.Quiz.QuizStepScope.Push(stepKey) : null;
      var dispatch = await actionDispatcher(step.Action!, ct).ConfigureAwait(false);
      // Feature 174: a WaitForStill step with a region outside the screen gives the outcome "failed". That
      // fails the step and stops the sequence.
      if (IsWaitForStillAction(step.Action)
          && string.Equals(dispatch.Outcome, "failed", StringComparison.OrdinalIgnoreCase)) {
        var reason = !string.IsNullOrWhiteSpace(dispatch.Message)
          ? dispatch.Message
          : $"step '{stepKey}' {step.Action!.Type} failed";
        result.AddStep(
            stepKey,
            appliedDelay,
            "Failed",
            conditionType: step.Condition is null ? null : step.Condition.Type,
            conditionResult: step.Condition is null ? null : "true",
            actionOutcome: "failed",
            message: reason);
        result.Fail(reason);
        if (!string.IsNullOrWhiteSpace(stepKey)) stepOutcomes[stepKey] = "failed";
        return true;
      }

      result.AddStep(
          stepKey,
          appliedDelay,
          "Succeeded",
          conditionType: step.Condition is null ? null : step.Condition.Type,
          conditionResult: step.Condition is null ? null : "true",
          actionOutcome: dispatch.Outcome,
          message: dispatch.Message,
          removed: dispatch.Removed,
          smartScheduling: dispatch.SmartScheduling);
      // Feature 142: a quiz step records its own outcome (pick_N, unreadable, stored, ...), so a later
      // commandOutcome condition can read it. Feature 174: a WaitForStill step records still or
      // timeout_elapsed. Other service-level steps record "success".
      if (!string.IsNullOrWhiteSpace(stepKey)) {
        stepOutcomes[stepKey] = (IsQuizAction(step.Action) || IsWaitForStillAction(step.Action))
            && !string.IsNullOrWhiteSpace(dispatch.Outcome)
          ? dispatch.Outcome
          : "success";
      }

      return false;
    }

    /// <summary>
    /// Runs a primitive action step through the action dispatcher. Returns <c>true</c> when the
    /// dispatch failed (the sequence stops early).
    /// </summary>
    private static async Task<bool> RunPrimitiveActionStepAsync(
        SequenceStep step,
        string stepKey,
        int appliedDelay,
        Func<SequenceActionPayload, CancellationToken, Task<ActionDispatchResult>> actionDispatcher,
        SequenceExecutionResult result,
        Dictionary<string, string> stepOutcomes,
        CancellationToken ct) {
      var inputDispatch = await actionDispatcher(step.Action!, ct).ConfigureAwait(false);
      if (string.Equals(inputDispatch.Outcome, "failed", StringComparison.OrdinalIgnoreCase)) {
        var reason = !string.IsNullOrWhiteSpace(inputDispatch.Message)
            ? inputDispatch.Message
            : $"step '{stepKey}' {step.Action!.Type} dispatch failed";
        result.AddStep(
            stepKey,
            appliedDelay,
            "Failed",
            conditionType: step.Condition is null ? null : step.Condition.Type,
            conditionResult: step.Condition is null ? null : "true",
            actionOutcome: "failed",
            message: reason);
        result.Fail(reason);
        if (!string.IsNullOrWhiteSpace(stepKey)) stepOutcomes[stepKey] = "failed";
        return true;
      }

      result.AddStep(
          stepKey,
          appliedDelay,
          "Succeeded",
          conditionType: step.Condition is null ? null : step.Condition.Type,
          conditionResult: step.Condition is null ? null : "true",
          actionOutcome: inputDispatch.Outcome,
          message: inputDispatch.Message);
      // Feature 129: a restart records its own state. A condition on success matches it too.
      if (!string.IsNullOrWhiteSpace(stepKey)) {
        stepOutcomes[stepKey] = string.Equals(inputDispatch.Outcome, StepOutcomeStates.Restarted, StringComparison.OrdinalIgnoreCase)
            ? StepOutcomeStates.Restarted
            : "success";
      }
      return false;
    }

    /// <summary>
    /// Runs a step that refers to a command. Returns <c>true</c> when the sequence must stop early.
    /// </summary>
    private async Task<bool> RunCommandStepAsync(
        SequenceStep originalStep,
        SequenceStep step,
        string stepKey,
        int appliedDelay,
        ParameterScope scope,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<string, ParameterScope, Task<CommandDispatchOutcome>>? commandDispatcher,
        SequenceExecutionResult result,
        Dictionary<string, string> stepOutcomes) {
      // The step's bindings become an inner layer, so the invoked command sees them ahead of
      // anything inherited. The command's own declarations are layered on by the caller, which is
      // the only place that can load them (feature 078). A {{name}} placeholder in a binding value
      // resolves against the step scope, the same scope that the step guard uses (feature 115).
      // When a placeholder does not resolve, the step fails and the command does not run.
      var commandScope = scope;
      if (originalStep.ParameterBindings is { Count: > 0 }) {
        var callee = _commands is null || string.IsNullOrWhiteSpace(step.CommandId)
            ? null
            : await _commands.GetAsync(step.CommandId, CancellationToken.None).ConfigureAwait(false);
        if (!scope.TryBindChild(ParameterScopeLayers.Command, originalStep.ParameterBindings, out var bound, out var bindingError, callee?.Parameters)) {
          var bindingMessage = bindingError.ToMessage(stepKey);
          result.AddStep(
              step.CommandId,
              appliedDelay,
              "Failed",
              conditionType: step.Condition is null ? null : step.Condition.Type,
              conditionResult: step.Condition is null ? null : "true",
              actionOutcome: "failed",
              message: bindingMessage,
              stepId: step.StepId);
          result.Fail(bindingMessage);
          if (!string.IsNullOrWhiteSpace(stepKey)) stepOutcomes[stepKey] = "failed";
          return true;
        }

        commandScope = bound;
      }

      if (_logger != null) LogCommandStart(_logger, step.CommandId, null);
      var cmdStart = DateTimeOffset.UtcNow;
      var cmdDispatch = CommandDispatchOutcome.Executed;
      try {
        cmdDispatch = commandDispatcher is not null
            ? await commandDispatcher(step.CommandId, commandScope).ConfigureAwait(false)
            : CommandDispatchOutcome.Executed;
        if (commandDispatcher is null) await executeCommandAsync(step.CommandId, commandScope).ConfigureAwait(false);
      }
      catch (Exception ex) {
        var reason = !string.IsNullOrWhiteSpace(ex.Message) ? ex.Message : $"step '{stepKey}' command execution failed";
        result.AddStep(
            step.CommandId,
            appliedDelay,
            "Failed",
            conditionType: step.Condition is null ? null : step.Condition.Type,
            conditionResult: step.Condition is null ? null : "true",
            actionOutcome: "failed",
            message: reason,
            stepId: step.StepId);
        result.Fail(reason);
        if (!string.IsNullOrWhiteSpace(stepKey)) stepOutcomes[stepKey] = "failed";
        return true;
      }
      var durationMs = (int)(DateTimeOffset.UtcNow - cmdStart).TotalMilliseconds;

      // Feature 167: the latest command run of this step replaces the older step states. A dry run does
      // not run the command, so it keeps the older entry.
      if (!cmdDispatch.SkippedDryRun && !string.IsNullOrWhiteSpace(stepKey)) {
        CommandStepStateScope.Current?.Set(stepKey, cmdDispatch.StepStates);
      }

      // The command ran without throwing, but nothing it contained reached the device — an
      // image-anchored tap that never found its template is the usual cause. Reporting "executed"
      // here is what let a recovery guard look successful while changing nothing on screen, so the
      // miss is always recorded honestly. Whether it also STOPS the sequence is the author's call:
      // "tap it if it is there" is a legitimate and common pattern (loops that drain a list until
      // nothing matches end precisely on a miss), so only a step marked RequireDispatch fails.
      if (!cmdDispatch.Dispatched) {
        return RecordUndispatchedCommand(originalStep, step, stepKey, appliedDelay, cmdDispatch, durationMs, result, stepOutcomes);
      }

      result.AddStep(
          step.CommandId,
          appliedDelay,
          "Succeeded",
          conditionType: step.Condition is null ? null : step.Condition.Type,
          conditionResult: step.Condition is null ? null : "true",
          actionOutcome: "executed",
          stepId: step.StepId);
      if (!string.IsNullOrWhiteSpace(stepKey)) stepOutcomes[stepKey] = "success";
      if (_logger != null) LogCommandEnd(_logger, step.CommandId, durationMs, null);
      return false;
    }

    /// <summary>
    /// Records a command that ran but dispatched no input to the device. Returns <c>true</c> when
    /// the step requires dispatch (the sequence stops early).
    /// </summary>
    private bool RecordUndispatchedCommand(
        SequenceStep originalStep,
        SequenceStep step,
        string stepKey,
        int appliedDelay,
        CommandDispatchOutcome cmdDispatch,
        int durationMs,
        SequenceExecutionResult result,
        Dictionary<string, string> stepOutcomes) {
      // Feature 082 (FR-002/FR-006/FR-010): the commandId resolved to a real command, but a
      // dry-run skipped actually dispatching it — distinct from a genuine "nothing dispatched"
      // miss, so it must never trip the RequireDispatch failure check below.
      if (cmdDispatch.SkippedDryRun) {
        result.AddStep(
            step.CommandId,
            appliedDelay,
            "Succeeded",
            conditionType: step.Condition is null ? null : step.Condition.Type,
            conditionResult: step.Condition is null ? null : "true",
            actionOutcome: DryRunOutcomes.SkippedDryRun,
            message: "dry run: command was not dispatched",
            stepId: step.StepId);
        if (!string.IsNullOrWhiteSpace(stepKey)) stepOutcomes[stepKey] = DryRunOutcomes.SkippedDryRun;
        if (_logger != null) LogCommandEnd(_logger, step.CommandId, durationMs, null);
        return false;
      }

      var missReason = !string.IsNullOrWhiteSpace(cmdDispatch.Reason)
          ? cmdDispatch.Reason!
          : "command dispatched no input to the device";
      if (originalStep.RequireDispatch) {
        var failure = $"step '{stepKey}' requires dispatch but {missReason}";
        result.AddStep(
            step.CommandId,
            appliedDelay,
            "Failed",
            conditionType: step.Condition is null ? null : step.Condition.Type,
            conditionResult: step.Condition is null ? null : "true",
            actionOutcome: "not_executed",
            message: failure,
            stepId: step.StepId);
        result.Fail(failure);
        if (!string.IsNullOrWhiteSpace(stepKey)) stepOutcomes[stepKey] = "failed";
        if (_logger != null) LogCommandEnd(_logger, step.CommandId, durationMs, null);
        return true;
      }

      result.AddStep(
          step.CommandId,
          appliedDelay,
          "Succeeded",
          conditionType: step.Condition is null ? null : step.Condition.Type,
          conditionResult: step.Condition is null ? null : "true",
          actionOutcome: "not_executed",
          message: missReason,
          stepId: step.StepId);
      if (!string.IsNullOrWhiteSpace(stepKey)) stepOutcomes[stepKey] = "not_executed";
      if (_logger != null) LogCommandEnd(_logger, step.CommandId, durationMs, null);
      return false;
    }

    /// <summary>
    /// Actions handled by the service rather than the device: <c>reschedule-self</c> (feature 065)
    /// and <c>notify</c> (feature 087). Neither touches the emulator, so neither fails a step when
    /// it cannot be carried out, and both run even when the device is unreachable — which for
    /// notify is precisely the case that matters.
    /// </summary>
    internal static bool IsServiceLevelAction(SequenceActionPayload? action) {
      return string.Equals(action?.Type, ActionTypes.RescheduleSelf, StringComparison.OrdinalIgnoreCase)
          || string.Equals(action?.Type, ActionTypes.Notify, StringComparison.OrdinalIgnoreCase)
          || IsQuizAction(action)
          || IsWaitForStillAction(action);
    }

    /// <summary>True for a <c>WaitForStill</c> action (feature 174).</summary>
    public static bool IsWaitForStillAction(SequenceActionPayload? action) {
      return string.Equals(action?.Type, ActionTypes.WaitForStill, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True for a <c>quiz-lookup</c> or <c>quiz-learn</c> action (feature 142).</summary>
    public static bool IsQuizAction(SequenceActionPayload? action) {
      return string.Equals(action?.Type, ActionTypes.QuizLookup, StringComparison.OrdinalIgnoreCase)
          || string.Equals(action?.Type, ActionTypes.QuizLearn, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// True for an <c>ensure-game-running</c> action with <c>forceRestart</c> true (feature 129).
    /// A bad value gives false. The run reports that error itself.
    /// </summary>
    internal static bool IsForceRestartAction(SequenceActionPayload? action) {
      return string.Equals(action?.Type, ActionTypes.EnsureGameRunning, StringComparison.OrdinalIgnoreCase)
          && EnsureGameRunningPayload.TryRead(action, out var forceRestart, out _)
          && forceRestart;
    }

    private static bool IsDispatchedPrimitiveAction(SequenceActionPayload? action) {
      return string.Equals(action?.Type, ActionTypes.Tap, StringComparison.OrdinalIgnoreCase)
          || string.Equals(action?.Type, ActionTypes.Swipe, StringComparison.OrdinalIgnoreCase)
          || string.Equals(action?.Type, ActionTypes.Key, StringComparison.OrdinalIgnoreCase)
          || string.Equals(action?.Type, ActionTypes.ConnectToGame, StringComparison.OrdinalIgnoreCase)
          || string.Equals(action?.Type, ActionTypes.EnsureGameRunning, StringComparison.OrdinalIgnoreCase)
          || string.Equals(action?.Type, ActionTypes.GoToHomeScreen, StringComparison.OrdinalIgnoreCase)
          || string.Equals(action?.Type, ActionTypes.EnsureEmulatorRunning, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsWaitForImageStep(SequenceStep step) {
      return step.WaitForImage is not null
          || string.Equals(step.Action?.Type, ActionTypes.WaitForImage, StringComparison.OrdinalIgnoreCase)
          || string.Equals(step.Action?.Type, PrimitiveActionTypes.WaitForImage, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<WaitForImageStepOutcome> WaitForImageAsync(
        WaitForImageConfig? waitConfig,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        string sequenceId,
        string stepKey,
        CancellationToken ct) {
      var effectiveConfig = waitConfig ?? new WaitForImageConfig();
      var timeoutMs = Math.Max(0, effectiveConfig.TimeoutMs);
      var detectionTarget = effectiveConfig.DetectionTarget;
      var deadline = DateTimeOffset.UtcNow.AddMilliseconds(timeoutMs);
      var detail = new WaitForImageStepResultDetails {
        TimeoutMs = timeoutMs,
        EffectiveTimeoutMs = timeoutMs,
        ReferenceImageId = detectionTarget?.ReferenceImageId,
        Confidence = detectionTarget?.Confidence,
        ImageLoadStatus = detectionTarget is null || string.IsNullOrWhiteSpace(detectionTarget.ReferenceImageId)
              ? null
              : "loaded"
      };

      // Feature 181: the latest run of the step counts, so an older match is removed first.
      StepImageMatchScope.Current?.Clear(stepKey);

      if (detectionTarget is null || string.IsNullOrWhiteSpace(detectionTarget.ReferenceImageId)) {
        // A wait with no image to look for is a plain delay, not a search that failed. Reported as
        // such so the log distinguishes "paused on purpose" from "looked for something and never
        // found it" — the command executor draws the same distinction, and treats a delay as executed.
        await WaitUntilDeadlineAsync(deadline, ct).ConfigureAwait(false);
        detail.ExitCondition = "delay_elapsed";
        return new WaitForImageStepOutcome("delay_elapsed", detail);
      }

      if (conditionEvaluator is null) {
        await WaitUntilDeadlineAsync(deadline, ct).ConfigureAwait(false);
        detail.ExitCondition = "image_unavailable";
        detail.ImageLoadStatus = "unavailable";
        return new WaitForImageStepOutcome("image_unavailable", detail);
      }

      var condition = new Condition {
        Source = "image",
        TargetId = detectionTarget.ReferenceImageId,
        Mode = "Present",
        ConfidenceThreshold = detectionTarget.Confidence,
        PixelRegion = detectionTarget.Region
      };

      // Feature 180: a written list. The wait ends when any image is visible. For "absent", no image is visible.
      // Feature 181: the first item that returns true is the matched image.
      var matchedListId = new System.Runtime.CompilerServices.StrongBox<string?>(null);
      if (detectionTarget.ReferenceImageIds is { Count: > 1 } listIds) {
        var singleEvaluator = conditionEvaluator;
        conditionEvaluator = async (item, token) => {
          foreach (var listId in listIds) {
            var listCondition = new Condition {
              Source = item.Source,
              TargetId = listId,
              Mode = item.Mode,
              ConfidenceThreshold = item.ConfidenceThreshold,
              PixelRegion = item.PixelRegion
            };
            if (await singleEvaluator(listCondition, token).ConfigureAwait(false)) {
              matchedListId.Value = listId;
              return true;
            }
          }

          return false;
        };
      }

      // Feature 166 (FR-012): the image evaluator writes each pass into this scope, for the timeout log line.
      using var passScope = ImageDetectionPassScope.Push();
      // Feature 175: an unknown value is a save error, so a bad value here counts as present.
      var untilAbsent = WaitForImageUntil.TryParse(effectiveConfig.Until, out var parsedAbsent) && parsedAbsent;
      if (untilAbsent) {
        var absentNeeded = Math.Max(1, effectiveConfig.AbsentCaptures ?? WaitForImageUntil.DefaultAbsentCaptures);
        var absentPoll = await PollAbsentConditionAsync(condition, conditionEvaluator, deadline, absentNeeded, ct).ConfigureAwait(false);
        FillPassDetails(detail, absentPoll, ImageDetectionPassScope.Current?.LastPass);
        if (absentPoll.Result == WaitPollResult.Detected) {
          detail.ExitCondition = "image_absent";
          return new WaitForImageStepOutcome("image_absent", detail);
        }
        if (absentPoll.Result == WaitPollResult.Unavailable) {
          await WaitUntilDeadlineAsync(deadline, ct).ConfigureAwait(false);
          detail.ExitCondition = "image_unavailable";
          detail.ImageLoadStatus = "unavailable";
          return new WaitForImageStepOutcome("image_unavailable", detail);
        }

        LogWaitForImageTimeout(sequenceId, stepKey, detectionTarget, absentPoll, ImageDetectionPassScope.Current?.LastPass);
        detail.ExitCondition = "timeout_elapsed";
        detail.StaleReason = TimeoutStaleReason(ImageDetectionPassScope.Current?.LastPass);
        return new WaitForImageStepOutcome("timeout_elapsed", detail);
      }

      var presentPoll = await PollImageConditionAsync(condition, conditionEvaluator, deadline, ct).ConfigureAwait(false);
      var pollResult = presentPoll.Result;
      FillPassDetails(detail, presentPoll, ImageDetectionPassScope.Current?.LastPass);
      if (pollResult == WaitPollResult.Detected) {
        detail.ExitCondition = "image_detected";
        // Feature 181: report the matched image. A single image is its own match.
        detail.MatchedImageId = matchedListId.Value ?? detectionTarget.ReferenceImageId;
        StepImageMatchScope.Current?.Set(stepKey, detail.MatchedImageId, ImageDetectionPassScope.Current?.LastPass?.BestScore);
        return new WaitForImageStepOutcome("image_detected", detail);
      }
      if (pollResult == WaitPollResult.Unavailable) {
        await WaitUntilDeadlineAsync(deadline, ct).ConfigureAwait(false);
        detail.ExitCondition = "image_unavailable";
        detail.ImageLoadStatus = "unavailable";
        return new WaitForImageStepOutcome("image_unavailable", detail);
      }

      LogWaitForImageTimeout(sequenceId, stepKey, detectionTarget, presentPoll, ImageDetectionPassScope.Current?.LastPass);
      detail.ExitCondition = "timeout_elapsed";
      detail.StaleReason = TimeoutStaleReason(ImageDetectionPassScope.Current?.LastPass);
      return new WaitForImageStepOutcome("timeout_elapsed", detail);
    }

    private enum WaitPollResult { Detected, Unavailable, TimedOut }

    /// <summary>The result of a poll loop: the result, the number of passes, and the number of stale passes (feature 197).</summary>
    private readonly record struct WaitPollStats(WaitPollResult Result, int PassCount, int StalePassCount);

    /// <summary>The value of <c>staleReason</c> (feature 197): <c>stale_frame</c> when the last pass was on a stale frame.</summary>
    internal const string StaleFrameReason = "stale_frame";

    /// <summary>The value of <c>staleReason</c> (feature 232): <c>capture_transparent</c> when the step saw transparent captures and the last pass had no usable frame.</summary>
    internal const string CaptureTransparentReason = "capture_transparent";

    private static string? StaleReasonOf(ImageDetectionPass? lastPass) =>
      lastPass?.Frame is { Stale: true } ? StaleFrameReason : null;

    // Feature 232 (research R-006): at the timeout of a wait step, a transparent period that the step saw
    // gives the reason capture_transparent when the last pass had no usable frame. The deadline does not change.
    private static string? TimeoutStaleReason(ImageDetectionPass? lastPass) {
      var noUsableFrame = lastPass is null || !lastPass.FrameAvailable || lastPass.Frame is { Stale: true };
      if (noUsableFrame && GameBot.Domain.Sessions.FrameReadScope.Current?.TransparentCountSinceStepEnd > 0) {
        return CaptureTransparentReason;
      }

      return StaleReasonOf(lastPass);
    }

    /// <summary>True when the last pass that the evaluator wrote was on a stale frame (feature 197).</summary>
    private static bool LastPassWasStale() =>
      ImageDetectionPassScope.Current?.LastPass?.Frame is { Stale: true };

    /// <summary>
    /// Feature 197 (FR-007): writes the frame data of the last pass and the pass counts into the step details.
    /// </summary>
    private static void FillPassDetails(WaitForImageStepResultDetails detail, WaitPollStats stats, ImageDetectionPass? lastPass) {
      detail.PassCount = stats.PassCount;
      detail.StalePassCount = stats.StalePassCount;
      detail.CaptureId = lastPass?.Frame?.FrameId;
      detail.FrameAgeMs = lastPass?.Frame?.AgeMs;
      detail.BestScore = lastPass?.BestScore;
    }

    /// <summary>
    /// Evaluates the image condition of a <c>WaitForImage</c> step until it is true or the time ends
    /// (feature 166, FR-010). The first evaluation runs at once. No evaluation starts at or after the
    /// deadline, and the last wait ends 50 ms before the deadline (<see cref="WaitForImageSchedule"/>).
    /// Returns the result, the number of evaluations, and the number of evaluations on a stale frame
    /// (feature 197). A pass on a stale frame has no frame, so it is false and the wait continues.
    /// </summary>
    private async Task<WaitPollStats> PollImageConditionAsync(
        Condition condition,
        Func<Condition, CancellationToken, Task<bool>> conditionEvaluator,
        DateTimeOffset deadline,
        CancellationToken ct) {
      var pollInterval = TimeSpan.FromMilliseconds(Math.Max(1, _config.CaptureIntervalMs));
      var passCount = 0;
      var staleCount = 0;
      var isLastPass = false;
      while (true) {
        passCount++;
        // Clear the last pass, so that the pass of an earlier capture is never read for this one.
        var scope = ImageDetectionPassScope.Current;
        if (scope is not null) scope.LastPass = null;
        try {
          var seen = await conditionEvaluator(condition, ct).ConfigureAwait(false);
          if (LastPassWasStale()) staleCount++;
          if (seen) {
            return new WaitPollStats(WaitPollResult.Detected, passCount, staleCount);
          }
        }
        catch {
          return new WaitPollStats(WaitPollResult.Unavailable, passCount, staleCount);
        }

        if (isLastPass) break;
        var next = WaitForImageSchedule.NextWait(deadline - DateTimeOffset.UtcNow, pollInterval);
        if (next.Stop) break;
        if (next.Wait > TimeSpan.Zero) await Task.Delay(next.Wait, ct).ConfigureAwait(false);
        // Read the clock again: an evaluation starts only before the deadline.
        if (DateTimeOffset.UtcNow >= deadline) break;
        isLastPass = next.IsLastWait;
      }
      return new WaitPollStats(WaitPollResult.TimedOut, passCount, staleCount);
    }

    /// <summary>
    /// The poll loop of a <c>WaitForImage</c> step in absent mode (feature 175). It has the same schedule as
    /// <see cref="PollImageConditionAsync"/>. Each pass runs the evaluator in <c>Present</c> mode and reads
    /// the pass that the evaluator wrote: an image that is not seen on a good capture is <see cref="PassKind.Absent"/>.
    /// A pass with no frame, or with no pass written, is <see cref="PassKind.Failed"/> and never counts as absent.
    /// <see cref="AbsentCaptureCounter"/> holds the count rule. The result <c>Detected</c> means the image is gone.
    /// </summary>
    private async Task<WaitPollStats> PollAbsentConditionAsync(
        Condition condition,
        Func<Condition, CancellationToken, Task<bool>> conditionEvaluator,
        DateTimeOffset deadline,
        int absentNeeded,
        CancellationToken ct) {
      var pollInterval = TimeSpan.FromMilliseconds(Math.Max(1, _config.CaptureIntervalMs));
      var counter = new AbsentCaptureCounter(absentNeeded);
      var passCount = 0;
      var staleCount = 0;
      var isLastPass = false;
      while (true) {
        passCount++;
        // Clear the last pass, so that a stale pass of an earlier capture is never read for this one.
        var scope = ImageDetectionPassScope.Current;
        if (scope is not null) scope.LastPass = null;
        PassKind kind;
        try {
          var seen = await conditionEvaluator(condition, ct).ConfigureAwait(false);
          // Feature 197: a stale frame is no frame, so a stale pass is Failed and never absent.
          if (LastPassWasStale()) staleCount++;
          kind = seen
            ? PassKind.Seen
            : scope?.LastPass is { FrameAvailable: true } ? PassKind.Absent : PassKind.Failed;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) {
          throw;
        }
        catch {
          return new WaitPollStats(WaitPollResult.Unavailable, passCount, staleCount);
        }

        if (counter.Observe(kind)) {
          return new WaitPollStats(WaitPollResult.Detected, passCount, staleCount);
        }

        if (isLastPass) break;
        var next = WaitForImageSchedule.NextWait(deadline - DateTimeOffset.UtcNow, pollInterval);
        if (next.Stop) break;
        if (next.Wait > TimeSpan.Zero) await Task.Delay(next.Wait, ct).ConfigureAwait(false);
        if (DateTimeOffset.UtcNow >= deadline) break;
        isLastPass = next.IsLastWait;
      }
      return new WaitPollStats(WaitPollResult.TimedOut, passCount, staleCount);
    }

    /// <summary>
    /// Writes one debug line when an inline <c>WaitForImage</c> step times out (feature 166, FR-012). The
    /// frame state is <c>unknown</c> when no evaluator wrote a pass. The API response does not change.
    /// </summary>
    private void LogWaitForImageTimeout(string sequenceId, string stepKey, DetectionTarget detectionTarget, WaitPollStats stats, ImageDetectionPass? lastPass) {
      if (_logger is null || !_logger.IsEnabled(LogLevel.Debug)) return;
      var frameState = lastPass is null ? "unknown" : (lastPass.FrameAvailable ? "true" : "false");
      var bestScore = lastPass?.BestScore is { } score ? score.ToString("0.000", CultureInfo.InvariantCulture) : "none";
      var confidence = detectionTarget.Confidence.ToString(CultureInfo.InvariantCulture);
      var referenceImageId = detectionTarget.ReferenceImageId;
      SequenceRunnerLog.WaitForImageTimedOut(_logger, sequenceId, stepKey, referenceImageId, confidence, stats.PassCount, stats.StalePassCount, frameState, bestScore);
    }

    private static async Task WaitUntilDeadlineAsync(DateTimeOffset deadline, CancellationToken ct) {
      var remaining = deadline - DateTimeOffset.UtcNow;
      if (remaining > TimeSpan.Zero) {
        await Task.Delay(remaining, ct).ConfigureAwait(false);
      }
    }

    private Task<bool> ExecuteSingleStepAsync(
        SequenceStep step,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<string, ParameterScope, Task<CommandDispatchOutcome>>? commandDispatcher,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator,
        SequenceExecutionResult result,
        string sequenceId,
        CancellationToken ct) {
      return ExecuteSingleStepAsync(
          step,
          executeCommandAsync,
          commandDispatcher,
          gateEvaluator,
          conditionEvaluator: null,
          interStepDelayRange: new DelayRangeMs { Min = DefaultInterStepDelayMinMs, Max = DefaultInterStepDelayMaxMs },
          stepOutcomes: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
          result,
          sequenceId,
          actionDispatcher: null,
          // Legacy blocks path: no parameter scope, matching pre-feature behaviour.
          ParameterScope.Empty,
          dryRun: false,
          ct);
    }

    // ══════════════════════════════════════════════════════════════════════
    // Loop step execution (T011 / T019 / T021 / T023)
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>What the guard (the step condition) of a step tells the runner to do.</summary>
    internal enum StepGuardDecision {
      /// <summary>The guard is true. Run the step.</summary>
      Run,
      /// <summary>The guard is false. The step is recorded as skipped. The sequence continues.</summary>
      Skip,
      /// <summary>The guard evaluation failed. The step is recorded as failed. The sequence stops.</summary>
      Fail
    }

    /// <summary>
    /// Evaluates the guard of a step with the shared condition evaluator. The <c>Action</c> path and the
    /// <c>Loop</c> path both use this method, so the two guards have the same rules (issue #232).
    /// For <see cref="StepGuardDecision.Skip"/> and <see cref="StepGuardDecision.Fail"/>, the method calls
    /// <paramref name="record"/> with (status, conditionType, conditionResult, detail) and sets the step
    /// outcome. For a skip, detail names the composite child that settled the guard, or is null. For a
    /// failure, detail is the failure message, and the method also fails the run result.
    /// </summary>
    internal static async Task<StepGuardDecision> EvaluateStepGuardAsync(
        SequenceStepCondition condition,
        string? stepKey,
        ParameterScope scope,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        Dictionary<string, string> stepOutcomes,
        SequenceExecutionResult result,
        Action<string, string, string, string?> record,
        CancellationToken ct) {
      var conditionType = condition.Type;
      ConditionEvaluation conditionOutcome;
      SequenceStepCondition resolved;
      var imageMatchScope = StepImageMatchScope.Current;
      _ = imageMatchScope?.TakeNoted();

      // Feature 223: the collector keeps one operand result for each leaf that the evaluation reaches.
      using var operandScope = ConditionOperandTraceScope.Push(out var operands);
      try {
        // Feature 114: the guard uses the scope of the step, so a placeholder in an imageVisible
        // leaf gets the value of this step.
        resolved = ResolveCondition(condition, scope, "condition", stepKey);
        conditionOutcome = await SequenceStepConditionEvaluator
            .EvaluateAsync(resolved, conditionEvaluator, stepOutcomes, SequenceRunContext.Current?.LastRunEvaluator, ct)
            .ConfigureAwait(false);
      }
      catch (ConditionEvaluationException ex) {
        var failureMessage = ex.Kind switch {
          ConditionEvaluationFailureKind.ParameterUnresolved or ConditionEvaluationFailureKind.ParameterValueInvalid => ex.Message,
          ConditionEvaluationFailureKind.ImageEvaluatorUnavailable =>
            "Per-step imageVisible condition evaluator is unavailable",
          ConditionEvaluationFailureKind.CommandOutcomeUnavailable =>
            $"Step '{stepKey}' commandOutcome reference '{ex.Detail}' is unavailable",
          _ => $"Step '{stepKey}' condition evaluation failed: {ex.Message}"
        };
        return FailGuard(failureMessage);
      }
      catch (Exception ex) {
        return FailGuard($"Step '{stepKey}' condition evaluation failed: {ex.Message}");
      }

      // Issue #338: the text that an ocrText condition read. A guard that passes has no log entry of its
      // own, so its lines are dropped here and do not leak into a later step.
      var guardOcrLog = OcrTextEvaluationScope.DrainLog();

      // Feature 181: only a top-level, non-negated imageVisible condition gives a matched image. The
      // latest result of the step counts, so any other result removes the older entry.
      if (imageMatchScope is not null && !string.IsNullOrWhiteSpace(stepKey)) {
        var noted = imageMatchScope.TakeNoted();
        if (resolved is ImageVisibleStepCondition { Negate: false } && conditionOutcome.Value && noted is not null) {
          imageMatchScope.Set(stepKey, noted.MatchedImageId, noted.Confidence);
          result.SetPendingMatch(stepKey, noted);
        }
        else {
          imageMatchScope.Clear(stepKey);
          result.SetPendingMatch(stepKey, null);
        }
      }

      result.SetPendingConditionTrace(
        stepKey ?? string.Empty, BuildGuardTrace(conditionOutcome.Value, conditionOutcome.Value ? "true" : "false", null, operands));
      if (conditionOutcome.Value) {
        return StepGuardDecision.Run;
      }

      var guardDetail = conditionOutcome.DecidingPath is null
        ? null
        : $"condition {conditionOutcome.DecidingPath} ({conditionOutcome.DecidingDescription}) settled the guard";
      if (guardOcrLog.Length > 0) {
        guardDetail = guardDetail is null ? guardOcrLog : $"{guardDetail} [{guardOcrLog}]";
      }

      record("Skipped", conditionType, "false", guardDetail);
      if (!string.IsNullOrWhiteSpace(stepKey)) stepOutcomes[stepKey] = "skipped";
      return StepGuardDecision.Skip;

      StepGuardDecision FailGuard(string failureMessage) {
        _ = OcrTextEvaluationScope.DrainLog();
        result.SetPendingConditionTrace(stepKey ?? string.Empty, BuildGuardTrace(false, "error", failureMessage, operands));
        record("Failed", conditionType, "error", failureMessage);
        result.Fail(failureMessage);
        if (!string.IsNullOrWhiteSpace(stepKey)) stepOutcomes[stepKey] = "failed";
        return StepGuardDecision.Fail;
      }
    }

    /// <summary>
    /// Features 223 and 224: builds the condition trace of a step guard, an If condition, or a Break
    /// condition from the operand results.
    /// </summary>
    private static ConditionEvaluationTrace BuildGuardTrace(
        bool value, string branch, string? failureReason, ConditionOperandTraceScope operands) =>
      new(value, branch, failureReason, operands.Results, Array.Empty<Dictionary<string, object?>>());

    /// <summary>
    /// Executes a top-level <see cref="SequenceStepType.Loop"/> step and first obeys its guard (issue #232).
    /// Before this fix, the runner did not look at the condition of a Loop step, so the loop also ran
    /// when its condition was false. Now the guard is evaluated one time, before the first iteration,
    /// with the same rules as the guard of an Action step. A false guard gives a Skipped Loop entry
    /// with no iterations. A failed evaluation fails the step and stops the sequence. A true guard runs
    /// the loop as before; the Loop entry then shows the guard type and the result "true".
    /// Returns <c>true</c> when the sequence must stop.
    /// </summary>
    private async Task<bool> ExecuteGuardedLoopStepAsync(
        SequenceStep step,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<string, ParameterScope, Task<CommandDispatchOutcome>>? commandDispatcher,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        DelayRangeMs interStepDelayRange,
        Dictionary<string, string> stepOutcomes,
        SequenceExecutionResult result,
        string sequenceId,
        int globalMaxIterations,
        Func<SequenceActionPayload, CancellationToken, Task<ActionDispatchResult>>? actionDispatcher,
        ParameterScope scope,
        bool dryRun,
        CancellationToken ct) {
      var loopKey = LoopStepKey(step);

      if (step.Condition is not null) {
        var guard = await EvaluateStepGuardAsync(
            step.Condition,
            loopKey,
            scope,
            conditionEvaluator,
            stepOutcomes,
            result,
            (status, conditionType, conditionResult, detail) => result.AddLoopStep(
                loopKey,
                status,
                Array.Empty<LoopIterResult>(),
                message: string.Equals(status, "Skipped", StringComparison.Ordinal)
                  ? (detail is null
                    ? $"Loop '{loopKey}' skipped: its condition is false."
                    : $"Loop '{loopKey}' skipped: its condition is false; {detail}.")
                  : detail,
                conditionType: conditionType,
                conditionResult: conditionResult),
            ct).ConfigureAwait(false);
        if (guard != StepGuardDecision.Run) {
          return guard == StepGuardDecision.Fail;
        }
      }

      var earlyStop = await ExecuteLoopStepAsync(
          step,
          executeCommandAsync,
          commandDispatcher,
          gateEvaluator,
          conditionEvaluator,
          interStepDelayRange,
          stepOutcomes,
          result,
          sequenceId,
          globalMaxIterations,
          actionDispatcher,
          scope,
          dryRun,
          ct).ConfigureAwait(false);

      if (step.Condition is not null) {
        result.SetConditionForLatestLoopStep(loopKey, step.Condition.Type, "true");
      }

      return earlyStop;
    }

    /// <summary>The key of a Loop step in the run result and in the step outcomes.</summary>
    internal static string LoopStepKey(SequenceStep step)
        => !string.IsNullOrWhiteSpace(step.StepId) ? step.StepId : $"loop@{step.Order}";

    /// <summary>
    /// Executes a <see cref="SequenceStepType.Loop"/> step.  Returns <c>true</c> when the
    /// outer sequence should stop early (failure), <c>false</c> otherwise.
    /// Perf: per-iteration dispatch overhead is dominated by body-step I/O (commands,
    /// condition evaluations). In-memory loop dispatch cost is negligible (&lt;1 ms/iter).
    /// </summary>
    private async Task<bool> ExecuteLoopStepAsync(
        SequenceStep step,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<string, ParameterScope, Task<CommandDispatchOutcome>>? commandDispatcher,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        DelayRangeMs interStepDelayRange,
        Dictionary<string, string> stepOutcomes,
        SequenceExecutionResult result,
        string sequenceId,
        int globalMaxIterations,
        Func<SequenceActionPayload, CancellationToken, Task<ActionDispatchResult>>? actionDispatcher,
        ParameterScope scope,
        bool dryRun,
        CancellationToken ct) {
      var stepKey = LoopStepKey(step);
      var maxIterations = step.Loop?.MaxIterations ?? globalMaxIterations;

      // Feature 218: an exception that leaves the loop (cancel, time limit, error) adds a Failed record
      // for the loop, so the step log of a run that ends early shows the loop.
      result.OpenLoop(stepKey);
      try {
        switch (step.Loop) {
          case CountLoopConfig countCfg:
            return await ExecuteCountLoopAsync(step, stepKey, countCfg,
                executeCommandAsync, commandDispatcher, gateEvaluator, conditionEvaluator, interStepDelayRange,
                stepOutcomes, result, sequenceId, actionDispatcher, scope, dryRun, ct).ConfigureAwait(false);

          case WhileLoopConfig whileCfg:
            return await ExecuteWhileLoopAsync(step, stepKey, whileCfg, maxIterations,
                executeCommandAsync, commandDispatcher, gateEvaluator, conditionEvaluator, interStepDelayRange,
                stepOutcomes, result, sequenceId, actionDispatcher, scope, dryRun, ct).ConfigureAwait(false);

          case RepeatUntilLoopConfig ruCfg:
            return await ExecuteRepeatUntilLoopAsync(step, stepKey, ruCfg, maxIterations,
                executeCommandAsync, commandDispatcher, gateEvaluator, conditionEvaluator, interStepDelayRange,
                stepOutcomes, result, sequenceId, actionDispatcher, scope, dryRun, ct).ConfigureAwait(false);

          default:
            result.DiscardOpenLoop(stepKey);
            result.AddStep(stepKey, 0, "Failed", message: $"Loop step '{stepKey}' has missing or unknown loop configuration.");
            result.Fail($"Loop step '{stepKey}' has missing or unknown loop configuration.");
            stepOutcomes[stepKey] = "failed";
            return true;
        }
      }
      catch (Exception) when (result.IsLoopOpen(stepKey)) {
        result.CloseLoopOnEarlyEnd(stepKey);
        throw;
      }
    }

    /// <summary>Count-based loop: executes body exactly <see cref="CountLoopConfig.Count"/> times.</summary>
    private async Task<bool> ExecuteCountLoopAsync(
        SequenceStep step,
        string stepKey,
        CountLoopConfig cfg,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<string, ParameterScope, Task<CommandDispatchOutcome>>? commandDispatcher,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        DelayRangeMs interStepDelayRange,
        Dictionary<string, string> stepOutcomes,
        SequenceExecutionResult result,
        string sequenceId,
        Func<SequenceActionPayload, CancellationToken, Task<ActionDispatchResult>>? actionDispatcher,
        ParameterScope scope,
        bool dryRun,
        CancellationToken ct) {
      var iterResults = new List<LoopIterResult>();
      var priorIterationExecutedSteps = false;
      var breakFired = false;
      string? brokeVia = null;

      for (var i = 0; i < cfg.Count; i++) {
        ct.ThrowIfCancellationRequested();
        result.NoteLoopPassStarted(stepKey);

        if (i > 0 && priorIterationExecutedSteps) {
          var interStepDelay = SampleInterStepDelay(interStepDelayRange);
          await Task.Delay(interStepDelay, ct).ConfigureAwait(false);
          result.SetInterStepDelayForLatestStep(interStepDelay);
        }

        var iterCtx = scope.WithIteration(i + 1);
        var (earlyStop, breakTriggered, stepCount, iterBrokeVia) = await ExecuteLoopBodyAsync(
            step.Body, executeCommandAsync, commandDispatcher, gateEvaluator, conditionEvaluator, interStepDelayRange,
            stepOutcomes, result, sequenceId, iterCtx, actionDispatcher, dryRun, ct).ConfigureAwait(false);

        iterResults.Add(new LoopIterResult { IterationIndex = i + 1, BreakTriggered = breakTriggered, StepCount = stepCount });
        priorIterationExecutedSteps = stepCount > 0;

        if (earlyStop) {
          // Feature 214: a goal-reached step inside the body ends the loop. That is not a failure.
          result.AddLoopStep(stepKey, result.IsGoalReached ? "Succeeded" : "Failed", iterResults);
          stepOutcomes[stepKey] = result.IsGoalReached ? "success" : "failed";
          return true;
        }
        if (breakTriggered) { breakFired = true; brokeVia = iterBrokeVia; break; }
      }

      result.AddLoopStep(stepKey, breakFired ? "true" : "Succeeded", iterResults,
          exitReason: new LoopExitReason { BrokeVia = brokeVia, ExhaustedMaxIterations = false });
      stepOutcomes[stepKey] = "success";
      return false;
    }

    /// <summary>While loop: re-evaluates condition before each iteration.</summary>
    private async Task<bool> ExecuteWhileLoopAsync(
        SequenceStep step,
        string stepKey,
        WhileLoopConfig cfg,
        int maxIterations,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<string, ParameterScope, Task<CommandDispatchOutcome>>? commandDispatcher,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        DelayRangeMs interStepDelayRange,
        Dictionary<string, string> stepOutcomes,
        SequenceExecutionResult result,
        string sequenceId,
        Func<SequenceActionPayload, CancellationToken, Task<ActionDispatchResult>>? actionDispatcher,
        ParameterScope scope,
        bool dryRun,
        CancellationToken ct) {
      var iterResults = new List<LoopIterResult>();
      var iterations = 0;
      var priorIterationExecutedSteps = false;
      string? brokeVia = null;

      while (true) {
        ct.ThrowIfCancellationRequested();

        bool condResult;
        try {
          // Feature 114: the condition runs before the iteration, so {{iteration}} is the number of
          // the iteration that is about to run.
          condResult = await EvaluateLoopConditionAsync(
              cfg.Condition, scope.WithIteration(iterations + 1), "loop.condition", stepKey,
              conditionEvaluator, stepOutcomes, ct).ConfigureAwait(false);
        }
        catch (Exception ex) {
          result.AddLoopStep(stepKey, "Failed", iterResults, $"Loop '{stepKey}' condition evaluation failed: {ex.Message}");
          result.Fail($"Loop '{stepKey}' condition evaluation failed: {ex.Message}");
          stepOutcomes[stepKey] = "failed";
          return true;
        }

        // Issue #338: the text that an ocrText condition read goes in the loop step, so the log shows it.
        var whileOcrLog = OcrTextEvaluationScope.DrainLog();
        if (!condResult) {
          // condition false on entry (or after last iteration)
          var status = iterations == 0 ? "Skipped" : "false";
          result.AddLoopStep(stepKey, status, iterResults,
              message: whileOcrLog.Length == 0 ? null : whileOcrLog,
              exitReason: new LoopExitReason { BrokeVia = null, ExhaustedMaxIterations = false });
          stepOutcomes[stepKey] = iterations == 0 ? "skipped" : "success";
          return false;
        }

        if (priorIterationExecutedSteps) {
          var interStepDelay = SampleInterStepDelay(interStepDelayRange);
          await Task.Delay(interStepDelay, ct).ConfigureAwait(false);
          result.SetInterStepDelayForLatestStep(interStepDelay);
        }

        iterations++;
        result.NoteLoopPassStarted(stepKey);
        if (iterations > maxIterations) {
          if (cfg.ExitOnMaxIterations) {
            var gaveUp = $"Loop '{stepKey}' gave up after {maxIterations} iterations with its condition still true.";
            result.AddLoopStep(stepKey, "exhausted", iterResults, gaveUp,
                exitReason: new LoopExitReason { BrokeVia = null, ExhaustedMaxIterations = true });
            stepOutcomes[stepKey] = "not_executed";
            return false;
          }
          result.AddLoopStep(stepKey, "Failed", iterResults, $"Loop '{stepKey}' exceeded maximum iterations ({maxIterations}).",
              exitReason: new LoopExitReason { BrokeVia = null, ExhaustedMaxIterations = true });
          result.Fail($"Loop '{stepKey}' exceeded maximum iterations ({maxIterations}).");
          stepOutcomes[stepKey] = "failed";
          return true;
        }

        var iterCtx = scope.WithIteration(iterations);
        var (earlyStop, breakTriggered, stepCount, iterBrokeVia) = await ExecuteLoopBodyAsync(
            step.Body, executeCommandAsync, commandDispatcher, gateEvaluator, conditionEvaluator, interStepDelayRange,
            stepOutcomes, result, sequenceId, iterCtx, actionDispatcher, dryRun, ct).ConfigureAwait(false);

        iterResults.Add(new LoopIterResult { IterationIndex = iterations, BreakTriggered = breakTriggered, StepCount = stepCount });
        priorIterationExecutedSteps = stepCount > 0;

        if (earlyStop) {
          // Feature 214: a goal-reached step inside the body ends the loop. That is not a failure.
          result.AddLoopStep(stepKey, result.IsGoalReached ? "Succeeded" : "Failed", iterResults);
          stepOutcomes[stepKey] = result.IsGoalReached ? "success" : "failed";
          return true;
        }
        if (breakTriggered) { brokeVia = iterBrokeVia; break; }
      }

      result.AddLoopStep(stepKey, "true", iterResults,
          exitReason: new LoopExitReason { BrokeVia = brokeVia, ExhaustedMaxIterations = false });
      stepOutcomes[stepKey] = "success";
      return false;
    }

    /// <summary>Repeat-until loop: executes body at least once then checks exit condition.</summary>
    private async Task<bool> ExecuteRepeatUntilLoopAsync(
        SequenceStep step,
        string stepKey,
        RepeatUntilLoopConfig cfg,
        int maxIterations,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<string, ParameterScope, Task<CommandDispatchOutcome>>? commandDispatcher,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        DelayRangeMs interStepDelayRange,
        Dictionary<string, string> stepOutcomes,
        SequenceExecutionResult result,
        string sequenceId,
        Func<SequenceActionPayload, CancellationToken, Task<ActionDispatchResult>>? actionDispatcher,
        ParameterScope scope,
        bool dryRun,
        CancellationToken ct) {
      var iterResults = new List<LoopIterResult>();
      var iterations = 0;
      var priorIterationExecutedSteps = false;
      string? brokeVia = null;
      var untilOcrLog = string.Empty;

      while (true) {
        ct.ThrowIfCancellationRequested();
        untilOcrLog = string.Empty;

        if (priorIterationExecutedSteps) {
          var interStepDelay = SampleInterStepDelay(interStepDelayRange);
          await Task.Delay(interStepDelay, ct).ConfigureAwait(false);
          result.SetInterStepDelayForLatestStep(interStepDelay);
        }

        iterations++;
        result.NoteLoopPassStarted(stepKey);

        var iterCtx = scope.WithIteration(iterations);
        var (earlyStop, breakTriggered, stepCount, iterBrokeVia) = await ExecuteLoopBodyAsync(
            step.Body, executeCommandAsync, commandDispatcher, gateEvaluator, conditionEvaluator, interStepDelayRange,
            stepOutcomes, result, sequenceId, iterCtx, actionDispatcher, dryRun, ct).ConfigureAwait(false);

        iterResults.Add(new LoopIterResult { IterationIndex = iterations, BreakTriggered = breakTriggered, StepCount = stepCount });
        priorIterationExecutedSteps = stepCount > 0;

        if (earlyStop) {
          // Feature 214: a goal-reached step inside the body ends the loop. That is not a failure.
          result.AddLoopStep(stepKey, result.IsGoalReached ? "Succeeded" : "Failed", iterResults);
          stepOutcomes[stepKey] = result.IsGoalReached ? "success" : "failed";
          return true;
        }
        if (breakTriggered) { brokeVia = iterBrokeVia; break; }

        if (iterations >= maxIterations) {
          if (cfg.ExitOnMaxIterations) {
            var gaveUp = $"Loop '{stepKey}' gave up after {maxIterations} iterations with its exit condition still false.";
            result.AddLoopStep(stepKey, "exhausted", iterResults, gaveUp,
                exitReason: new LoopExitReason { BrokeVia = null, ExhaustedMaxIterations = true });
            stepOutcomes[stepKey] = "not_executed";
            return false;
          }
          result.AddLoopStep(stepKey, "Failed", iterResults, $"Loop '{stepKey}' exceeded maximum iterations ({maxIterations}).",
              exitReason: new LoopExitReason { BrokeVia = null, ExhaustedMaxIterations = true });
          result.Fail($"Loop '{stepKey}' exceeded maximum iterations ({maxIterations}).");
          stepOutcomes[stepKey] = "failed";
          return true;
        }

        // Evaluate exit condition after body executes
        bool exitCond;
        try {
          // Feature 114: {{iteration}} is the number of the iteration that just ran.
          exitCond = await EvaluateLoopConditionAsync(
              cfg.Condition, iterCtx, "loop.condition", stepKey,
              conditionEvaluator, stepOutcomes, ct).ConfigureAwait(false);
        }
        catch (Exception ex) {
          result.AddLoopStep(stepKey, "Failed", iterResults, $"Loop '{stepKey}' exit condition evaluation failed: {ex.Message}");
          result.Fail($"Loop '{stepKey}' exit condition evaluation failed: {ex.Message}");
          stepOutcomes[stepKey] = "failed";
          return true;
        }

        // Issue #338: keep the text that an ocrText exit condition read, so the log shows it.
        untilOcrLog = OcrTextEvaluationScope.DrainLog();
        if (exitCond) break;
      }

      result.AddLoopStep(stepKey, "true", iterResults,
          message: untilOcrLog.Length == 0 ? null : untilOcrLog,
          exitReason: new LoopExitReason { BrokeVia = brokeVia, ExhaustedMaxIterations = false });
      stepOutcomes[stepKey] = "success";
      return false;
    }


    /// <summary>
    /// Executes a <see cref="SequenceStepType.If"/> step: evaluates the condition exactly once
    /// (same semantics as a while-loop condition, including failure on evaluation errors), then
    /// runs the then branch (<see cref="SequenceStep.Body"/>) or else branch
    /// (<see cref="SequenceStep.ElseBody"/>) with loop-body semantics. Returns
    /// (<c>earlyStop</c>, <c>breakTriggered</c>); a break inside a branch propagates to the
    /// enclosing loop.
    /// </summary>
    private async Task<(bool EarlyStop, bool BreakTriggered, string? BrokeVia)> ExecuteIfStepAsync(
        SequenceStep step,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<string, ParameterScope, Task<CommandDispatchOutcome>>? commandDispatcher,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        DelayRangeMs interStepDelayRange,
        Dictionary<string, string> stepOutcomes,
        SequenceExecutionResult result,
        string sequenceId,
        ParameterScope iterScope,
        Func<SequenceActionPayload, CancellationToken, Task<ActionDispatchResult>>? actionDispatcher,
        bool dryRun,
        CancellationToken ct) {
      var stepKey = !string.IsNullOrWhiteSpace(step.StepId) ? step.StepId : $"if@{step.Order}";

      if (step.If is null) {
        result.AddStep(stepKey, 0, "Failed", message: $"If step '{stepKey}' has missing if configuration.");
        result.Fail($"If step '{stepKey}' has missing if configuration.");
        stepOutcomes[stepKey] = "failed";
        return (true, false, null);
      }

      var condDesc = DescribeBreakCondition(step.If.Condition);

      bool condResult;
      // Feature 224: collect the operand results of the If condition. The collector ends before the branch runs.
      var operandHandle = ConditionOperandTraceScope.Push(out var operands);
      try {
        // Feature 114: resolve against the scope of the step, and describe the resolved condition,
        // so that the log shows the image id that the run used.
        var resolvedIf = ResolveCondition(step.If.Condition, iterScope, "if.condition", stepKey);
        condDesc = DescribeBreakCondition(resolvedIf);
        condResult = await EvaluateResolvedConditionAsync(
            resolvedIf, conditionEvaluator, stepOutcomes, ct).ConfigureAwait(false);
      }
      catch (Exception ex) {
        result.SetPendingConditionTrace(stepKey, BuildGuardTrace(false, "error", ex.Message, operands));
        operandHandle.Dispose();
        result.AddStep(stepKey, 0, "Failed",
            conditionType: condDesc.Type,
            conditionResult: "error",
            actionOutcome: "failed",
            message: $"If '{stepKey}' condition evaluation failed: {ex.Message}{WithOcrLog(OcrTextEvaluationScope.DrainLog())}");
        result.Fail($"If '{stepKey}' condition evaluation failed: {ex.Message}");
        stepOutcomes[stepKey] = "failed";
        return (true, false, null);
      }

      var branch = condResult ? step.Body : step.ElseBody ?? Array.Empty<SequenceStep>();
      var branchName = condResult ? "then" : "else";
      var hasBranchSteps = branch.Count > 0;
      // Issue #338: the text that an ocrText condition read goes in the step message.
      var ifOcrLog = WithOcrLog(OcrTextEvaluationScope.DrainLog());

      // Record the branch decision before the branch steps so the log reads causally.
      result.SetPendingConditionTrace(
          stepKey, BuildGuardTrace(condResult, condResult ? "true" : "false", null, operands));
      operandHandle.Dispose();
      result.AddStep(stepKey, 0, "Succeeded",
          conditionType: condDesc.Type,
          conditionResult: condResult ? "true" : "false",
          actionOutcome: hasBranchSteps ? branchName : "none",
          message: hasBranchSteps
            ? $"If '{stepKey}': {condDesc.Detail} evaluated to {(condResult ? "true" : "false")} → {branchName} branch{ifOcrLog}"
            : $"If '{stepKey}': {condDesc.Detail} evaluated to {(condResult ? "true" : "false")} → no {branchName} branch (no-op){ifOcrLog}");

      if (!hasBranchSteps) {
        stepOutcomes[stepKey] = "skipped";
        return (false, false, null);
      }

      var (earlyStop, breakTriggered, _, brokeVia) = await ExecuteLoopBodyAsync(
          branch, executeCommandAsync, commandDispatcher, gateEvaluator, conditionEvaluator, interStepDelayRange,
          stepOutcomes, result, sequenceId, iterScope, actionDispatcher, dryRun, ct).ConfigureAwait(false);

      if (earlyStop) {
        stepOutcomes[stepKey] = result.IsGoalReached ? "success" : "failed";
        return (true, false, null);
      }

      stepOutcomes[stepKey] = "success";
      return (false, breakTriggered, brokeVia);
    }

    /// <summary>
    /// Executes the body steps for one loop iteration.  Returns
    /// (<c>earlyStop</c>, <c>breakTriggered</c>, <c>stepsExecuted</c>, <c>brokeVia</c>).
    /// <c>brokeVia</c> is the firing Break step's own StepId (even when reached through a
    /// nested If), or null when no break fired.
    /// A break step whose condition cannot be evaluated is recorded as a neutral "No break"
    /// (feature 066, FR-002a) and the loop continues — it does not set earlyStop.
    /// </summary>
    private async Task<(bool EarlyStop, bool BreakTriggered, int StepCount, string? BrokeVia)> ExecuteLoopBodyAsync(
        IReadOnlyList<SequenceStep> bodySteps,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<string, ParameterScope, Task<CommandDispatchOutcome>>? commandDispatcher,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        DelayRangeMs interStepDelayRange,
        Dictionary<string, string> stepOutcomes,
        SequenceExecutionResult result,
        string sequenceId,
        ParameterScope iterScope,
        Func<SequenceActionPayload, CancellationToken, Task<ActionDispatchResult>>? actionDispatcher,
        bool dryRun,
        CancellationToken ct) {
      var stepsExecuted = 0;
      var orderedBodySteps = bodySteps.OrderBy(s => s.Order).ToList();

      for (var bodyIndex = 0; bodyIndex < orderedBodySteps.Count; bodyIndex++) {
        var step = orderedBodySteps[bodyIndex];
        ct.ThrowIfCancellationRequested();

        if (step.StepType == SequenceStepType.Break) {
          var brkKey = string.IsNullOrWhiteSpace(step.StepId) ? "break" : step.StepId;

          if (step.BreakCondition is null) {
            // Unconditional break — fired.
            result.AddStep(brkKey, 0, "Succeeded",
                conditionType: "unconditional",
                conditionResult: "true",
                actionOutcome: BreakOutcomes.Break,
                message: "Unconditional break triggered");
            stepOutcomes[brkKey] = BreakOutcomes.Break;
            return (false, true, stepsExecuted, brkKey);
          }

          var condDesc = DescribeBreakCondition(step.BreakCondition);

          // Conditional break
          bool breakCond;
          var evalError = false;
          // Feature 224: collect the operand results of the Break condition. The collector ends
          // before the delay, the continue, and the return.
          var breakHandle = ConditionOperandTraceScope.Push(out var breakOperands);
          try {
            // Feature 114: an unresolved name is an evaluation error, so it gives "No break" as
            // feature 066 FR-002a requires.
            var resolvedBreak = ResolveCondition(step.BreakCondition, iterScope, "breakCondition", brkKey);
            condDesc = DescribeBreakCondition(resolvedBreak);
            breakCond = await EvaluateResolvedConditionAsync(
                resolvedBreak, conditionEvaluator, stepOutcomes, ct).ConfigureAwait(false);
          }
          catch (Exception ex) {
            // FR-002a: a break-condition evaluation error is treated exactly like a false
            // condition — a neutral "No break". The loop continues and the run is not failed.
            evalError = true;
            breakCond = false;
            result.SetPendingConditionTrace(brkKey, BuildGuardTrace(false, "error", ex.Message, breakOperands));
            breakHandle.Dispose();
            result.AddStep(brkKey, 0, "Succeeded",
                conditionType: condDesc.Type,
                conditionResult: "error",
                actionOutcome: BreakOutcomes.NoBreak,
                message: $"No break: {condDesc.Detail} could not be evaluated ({ex.Message}){WithOcrLog(OcrTextEvaluationScope.DrainLog())}");
            stepOutcomes[brkKey] = BreakOutcomes.NoBreak;
          }

          // Issue #338: the text that an ocrText condition read goes in the step message.
          var brkOcrLog = WithOcrLog(OcrTextEvaluationScope.DrainLog());

          if (!evalError) {
            result.SetPendingConditionTrace(
                brkKey, BuildGuardTrace(breakCond, breakCond ? "true" : "false", null, breakOperands));
          }
          breakHandle.Dispose();

          if (breakCond) {
            // Conditional break — fired.
            result.AddStep(brkKey, 0, "Succeeded",
                conditionType: condDesc.Type,
                conditionResult: "true",
                actionOutcome: BreakOutcomes.Break,
                message: $"Break triggered: {condDesc.Detail} evaluated to true{brkOcrLog}");
            stepOutcomes[brkKey] = BreakOutcomes.Break;
            return (false, true, stepsExecuted, brkKey);
          }

          if (!evalError) {
            // Conditional break — did not fire. A neutral "No break" (never Skipped), the loop
            // continues, and the run is not influenced (feature 066, FR-003/FR-006).
            result.AddStep(brkKey, 0, "Succeeded",
                conditionType: condDesc.Type,
                conditionResult: "false",
                actionOutcome: BreakOutcomes.NoBreak,
                message: $"No break: {condDesc.Detail} evaluated to false{brkOcrLog}");
            stepOutcomes[brkKey] = BreakOutcomes.NoBreak;
          }

          if (bodyIndex < orderedBodySteps.Count - 1) {
            var delayMs = SampleInterStepDelay(interStepDelayRange);
            await Task.Delay(delayMs, ct).ConfigureAwait(false);
            result.SetInterStepDelayForLatestStep(delayMs);
          }
          continue; // condition false → keep executing body
        }

        if (step.StepType == SequenceStepType.If) {
          // Nested if: executed with the current iteration context so branch steps keep
          // {{iteration}} substitution, and a break inside a branch exits the enclosing loop.
          var (ifEarlyStop, ifBreakTriggered, ifBrokeVia) = await ExecuteIfStepAsync(
              step, executeCommandAsync, commandDispatcher, gateEvaluator, conditionEvaluator, interStepDelayRange,
              stepOutcomes, result, sequenceId, iterScope, actionDispatcher, dryRun, ct).ConfigureAwait(false);
          stepsExecuted++;

          if (ifEarlyStop) return (true, false, stepsExecuted, null);
          if (ifBreakTriggered) return (false, true, stepsExecuted, ifBrokeVia);

          if (bodyIndex < orderedBodySteps.Count - 1) {
            var ifDelayMs = SampleInterStepDelay(interStepDelayRange);
            await Task.Delay(ifDelayMs, ct).ConfigureAwait(false);
            result.SetInterStepDelayForLatestStep(ifDelayMs);
          }
          continue;
        }

        // Substitution is performed inside ExecuteSingleStepAsync against the iteration scope, so the
        // body step is passed through untouched here.
        var earlyStop = await ExecuteSingleStepAsync(
            step,
            executeCommandAsync,
            commandDispatcher,
            gateEvaluator,
            conditionEvaluator,
            interStepDelayRange,
            stepOutcomes,
            result,
            sequenceId,
            actionDispatcher,
            iterScope,
            dryRun,
            ct).ConfigureAwait(false);
        stepsExecuted++;

        if (earlyStop) return (true, false, stepsExecuted, null);

        if (bodyIndex < orderedBodySteps.Count - 1) {
          var delayMs = SampleInterStepDelay(interStepDelayRange);
          await Task.Delay(delayMs, ct).ConfigureAwait(false);
          result.SetInterStepDelayForLatestStep(delayMs);
        }
      }

      return (false, false, stepsExecuted, null);
    }

    /// <summary>
    /// Evaluates a <see cref="SequenceStepCondition"/> within a loop context. First resolves the
    /// placeholders of the condition against <paramref name="scope"/> (feature 114).
    /// Throws when a placeholder has no value, or when the evaluator is unavailable or throws.
    /// </summary>
    internal static Task<bool> EvaluateLoopConditionAsync(
        SequenceStepCondition condition,
        ParameterScope scope,
        string fieldPathPrefix,
        string stepKey,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        Dictionary<string, string> stepOutcomes,
        CancellationToken ct) {
      var resolved = ResolveCondition(condition, scope, fieldPathPrefix, stepKey);
      return EvaluateResolvedConditionAsync(resolved, conditionEvaluator, stepOutcomes, ct);
    }

    /// <summary>
    /// Resolves each placeholder in <c>imageVisible.imageId</c> (feature 114), <c>ocrText.pattern</c>, and
    /// <c>ocrText.expected</c> (feature 165), and the run value of each <c>parameter</c> leaf (feature 193),
    /// of <paramref name="condition"/> against <paramref name="scope"/>.
    /// Throws <see cref="ConditionEvaluationException"/> with
    /// <see cref="ConditionEvaluationFailureKind.ParameterUnresolved"/> when a name has no value or the full
    /// result is empty. Throws with <see cref="ConditionEvaluationFailureKind.ParameterValueInvalid"/> when a
    /// resolved <c>ocrText.pattern</c> is not a valid regular expression.
    /// </summary>
    internal static SequenceStepCondition ResolveCondition(
        SequenceStepCondition condition,
        ParameterScope scope,
        string fieldPathPrefix,
        string? stepKey) {
      if (SequenceStepConditionResolver.TryResolve(condition, scope, fieldPathPrefix, out var resolved, out var error, out _)) {
        return resolved;
      }

      throw new ConditionEvaluationException(
          ToFailureKind(error!.Reason),
          error.ParameterName,
          error.ToMessage(stepKey ?? string.Empty));
    }

    /// <summary>
    /// Gives the failure kind for a <see cref="ParameterResolutionReasons"/> value (feature 165).
    /// <see cref="ParameterResolutionReasons.InvalidPattern"/>, <see cref="ParameterResolutionReasons.ListInSingleField"/>,
    /// and <see cref="ParameterResolutionReasons.NotANumber"/> (a <c>parameter</c> condition on a <c>number</c>
    /// parameter whose run value is not a whole number, feature 193) give
    /// <see cref="ConditionEvaluationFailureKind.ParameterValueInvalid"/>. All other reasons give
    /// <see cref="ConditionEvaluationFailureKind.ParameterUnresolved"/>.
    /// </summary>
    internal static ConditionEvaluationFailureKind ToFailureKind(string reason) =>
        reason == ParameterResolutionReasons.InvalidPattern
            || reason == ParameterResolutionReasons.ListInSingleField
            || reason == ParameterResolutionReasons.NotANumber
            ? ConditionEvaluationFailureKind.ParameterValueInvalid
            : ConditionEvaluationFailureKind.ParameterUnresolved;

    /// <summary>
    /// Evaluates a condition that has no placeholders left.
    /// Throws when the evaluator is unavailable or throws.
    /// </summary>
    internal static async Task<bool> EvaluateResolvedConditionAsync(
        SequenceStepCondition condition,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        Dictionary<string, string> stepOutcomes,
        CancellationToken ct) {
      // Feature 088: shares the evaluator with the per-step guard above, so composites behave
      // identically in a loop condition, a break condition and a step condition. The evaluator
      // already applies Negate, and it throws ConditionEvaluationException — an InvalidOperationException
      // carrying the same messages this method used to build — so callers see no change.
      // Feature 105: the ambient queue context answers a lastRun leaf; with no context it is false.
      var evaluation = await SequenceStepConditionEvaluator
          .EvaluateAsync(condition, conditionEvaluator, stepOutcomes, SequenceRunContext.Current?.LastRunEvaluator, ct)
          .ConfigureAwait(false);

      return evaluation.Value;
    }

    /// <summary>Formats the drained <c>ocrText</c> log lines as a message tail. Empty when there is no line.</summary>
    private static string WithOcrLog(string log) => log.Length == 0 ? string.Empty : $" [{log}]";

    internal static (string Type, string Detail) DescribeBreakCondition(SequenceStepCondition condition) {
      var negatePrefix = condition.Negate ? "NOT " : "";
      if (condition is ImageVisibleStepCondition img)
        return ("imageVisible", SequenceStepConditionEvaluator.Describe(img));
      if (condition is CommandOutcomeStepCondition co)
        return ("commandOutcome", $"{negatePrefix}commandOutcome(stepRef={co.StepRef}, expected={co.ExpectedState})");
      // Feature 088: a composite renders as its rule over its children, e.g.
      // all(imageVisible(imageId=x, ...), NOT imageVisible(imageId=y, ...)), so a break reason still
      // says which signals were involved rather than just naming a type.
      if (condition is CompositeStepCondition composite)
        return (composite.Type, SequenceStepConditionEvaluator.Describe(composite));
      if (condition is CommandStepOutcomeStepCondition stepOutcome)
        return (stepOutcome.Type, SequenceStepConditionEvaluator.Describe(stepOutcome));
      if (condition is LastRunStepCondition lastRun)
        return (lastRun.Type, SequenceStepConditionEvaluator.Describe(lastRun));
      if (condition is OcrTextStepCondition ocrText)
        return (ocrText.Type, SequenceStepConditionEvaluator.Describe(ocrText));
      if (condition is ParameterStepCondition parameter)
        return (parameter.Type, SequenceStepConditionEvaluator.Describe(parameter));
      return (condition.GetType().Name, $"{negatePrefix}{condition.GetType().Name}");
    }

    /// <summary>
    /// Returns a copy of <paramref name="step"/> with <c>{{key}}</c> placeholders in
    /// <see cref="SequenceStep.Action"/> parameters substituted from <paramref name="scope"/>.
    /// <para>
    /// <see cref="SequenceStep.CommandId"/> keeps its historical substitution so a loop body may still
    /// build a command id from <c>{{iteration}}</c>, but parameter names are rejected there at save
    /// time, which keeps the dangling-reference validation exact (feature 078, FR-007).
    /// </para>
    /// <para>
    /// Every member is listed explicitly, so a field added to <see cref="SequenceStep"/> and forgotten
    /// here would be silently dropped — <see cref="SequenceStep.ParameterBindings"/> in particular must
    /// survive, or bindings would vanish for steps inside a loop body.
    /// </para>
    /// </summary>
    /// <param name="step">The stored step, left unmodified.</param>
    /// <param name="scope">The scope in effect where this step is dispatched.</param>
    private static SequenceStep ApplyScope(SequenceStep step, ParameterScope scope) {
      var context = scope.ToSubstitutionContext();
      if (context.Count == 0) return step;

      var substitutedCommandId = TemplateSubstitutor.Substitute(step.CommandId, context);
      var substitutedAction = step.Action is not null
          ? TemplateSubstitutor.SubstitutePayload(step.Action, context)
          : null;

      // EVERY member of SequenceStep must be copied. Anything omitted here is silently erased from the
      // step that actually executes — which is how WaitForImage once vanished from action steps. When
      // adding a field to SequenceStep, add it here too.
      return new SequenceStep {
        Order = step.Order,
        StepId = step.StepId,
        Label = step.Label,
        CommandId = substitutedCommandId,
        CommandReference = step.CommandReference,
        StepType = step.StepType,
        Action = substitutedAction,
        WaitForImage = step.WaitForImage,
        Condition = step.Condition,
        ConditionExpression = step.ConditionExpression,
        DelayMs = step.DelayMs,
        DelayRangeMs = step.DelayRangeMs,
        TimeoutMs = step.TimeoutMs,
        Retry = step.Retry,
        Gate = step.Gate,
        // Body / Loop / If / ElseBody / BreakCondition are not deep-substituted: nested steps are
        // substituted when they are themselves dispatched, against the scope in effect there.
        Loop = step.Loop,
        Body = step.Body,
        If = step.If,
        ElseBody = step.ElseBody,
        BreakCondition = step.BreakCondition,
        ParameterBindings = step.ParameterBindings
      };
    }

    private async Task ExecuteBlocksAsync(
        IReadOnlyList<object> blocks,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        SequenceExecutionResult result,
        string sequenceId,
        CancellationToken ct) {
      foreach (var block in blocks) {
        if (block is JsonElement je && je.ValueKind == JsonValueKind.Object) {
          if (!je.TryGetProperty("type", out var tProp) || tProp.ValueKind != JsonValueKind.String)
            continue;
          var type = tProp.GetString();
          if (string.Equals(type, "repeatCount", StringComparison.OrdinalIgnoreCase)) {
            await ExecuteRepeatCountAsync(je, executeCommandAsync, gateEvaluator, conditionEvaluator, result, sequenceId, ct).ConfigureAwait(false);
          }
          else if (string.Equals(type, "repeatUntil", StringComparison.OrdinalIgnoreCase)) {
            await ExecuteRepeatUntilAsync(je, executeCommandAsync, gateEvaluator, conditionEvaluator, result, sequenceId, ct).ConfigureAwait(false);
          }
          else if (string.Equals(type, "while", StringComparison.OrdinalIgnoreCase)) {
            await ExecuteWhileAsync(je, executeCommandAsync, gateEvaluator, conditionEvaluator, result, sequenceId, ct).ConfigureAwait(false);
          }
          else if (string.Equals(type, "ifElse", StringComparison.OrdinalIgnoreCase)) {
            await ExecuteIfElseAsync(je, executeCommandAsync, gateEvaluator, conditionEvaluator, result, sequenceId, ct).ConfigureAwait(false);
          }
        }
        // Exit early if sequence was marked failed by a block (T013)
        if (string.Equals(result.Status, "Failed", StringComparison.OrdinalIgnoreCase) || result.IsGoalReached) {
          return;
        }
      }
    }

    private static bool TryGetArray(JsonElement obj, string prop, out List<object> list) {
      list = new List<object>();
      if (obj.TryGetProperty(prop, out var arr) && arr.ValueKind == JsonValueKind.Array) {
        foreach (var item in arr.EnumerateArray()) list.Add(item);
        return true;
      }
      return false;
    }

    private async Task ExecuteIfElseAsync(
        JsonElement block,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        SequenceExecutionResult result,
        string sequenceId,
        CancellationToken ct) {
      var start = DateTimeOffset.UtcNow;
      if (_logger != null) LogBlockStart(_logger, "ifElse", sequenceId, null);
      if (!block.TryGetProperty("condition", out var condEl) || condEl.ValueKind != JsonValueKind.Object) {
        result.AddBlock(new BlockResult { BlockType = "ifElse", Iterations = 0, DurationMs = 0, Status = "Failed" });
        result.Fail("ifElse missing condition");
        if (_logger != null) LogBlockEnd(_logger, "ifElse", "Failed", 0, 0, null);
        return;
      }
      if (conditionEvaluator == null) {
        result.AddBlock(new BlockResult { BlockType = "ifElse", Iterations = 0, DurationMs = 0, Status = "Failed" });
        result.Fail("ifElse condition evaluator unavailable");
        if (_logger != null) LogBlockEnd(_logger, "ifElse", "Failed", 0, 0, null);
        return;
      }

      var cond = ParseCondition(condEl);
      bool takeIf;
      try {
        takeIf = await conditionEvaluator(cond, ct).ConfigureAwait(false);
      }
      catch (Exception ex) {
        result.AddBlock(new BlockResult { BlockType = "ifElse", Iterations = 0, DurationMs = 0, Status = "Failed" });
        result.Fail($"ifElse condition evaluation failed: {ex.Message}");
        if (_logger != null) LogBlockEnd(_logger, "ifElse", "Failed", 0, 0, null);
        return;
      }

      if (_logger != null) LogBlockEvaluation(_logger, "ifElse", "condition", takeIf, null);
      var stepsProp = takeIf ? "steps" : "elseSteps";
      if (TryGetArray(block, stepsProp, out var items) && items.Count > 0) {
        await ExecuteStepsCollectionAsync(items, executeCommandAsync, gateEvaluator, conditionEvaluator, result, sequenceId, ct).ConfigureAwait(false);
      }
      var dur = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
      result.AddBlock(new BlockResult { BlockType = "ifElse", Iterations = 1, Evaluations = 1, BranchTaken = takeIf ? "then" : "else", DurationMs = dur, Status = "Succeeded" });
      if (_logger != null) {
        LogBlockDecision(_logger, "ifElse", takeIf ? "then" : "else", 0, null);
        LogBlockEnd(_logger, "ifElse", "Succeeded", 1, 1, null);
      }
    }

    private async Task ExecuteWhileAsync(
        JsonElement block,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        SequenceExecutionResult result,
        string sequenceId,
        CancellationToken ct) {
      var start = DateTimeOffset.UtcNow;
      if (_logger != null) LogBlockStart(_logger, "while", sequenceId, null);
      var cadenceMs = block.TryGetProperty("cadenceMs", out var cm) && cm.ValueKind == JsonValueKind.Number ? Math.Clamp(cm.GetInt32(), 50, 5000) : 100;
      var timeoutMs = block.TryGetProperty("timeoutMs", out var to) && to.ValueKind == JsonValueKind.Number ? Math.Max(0, to.GetInt32()) : (int?)null;
      var maxIterations = block.TryGetProperty("maxIterations", out var mi) && mi.ValueKind == JsonValueKind.Number ? Math.Max(1, mi.GetInt32()) : (int?)null;

      if (!block.TryGetProperty("condition", out var condEl) || condEl.ValueKind != JsonValueKind.Object) {
        result.AddBlock(new BlockResult { BlockType = "while", Iterations = 0, DurationMs = 0, Status = "Failed" });
        return;
      }
      var cond = ParseCondition(condEl);
      var steps = new List<object>();
      TryGetArray(block, "steps", out steps);
      var iterations = 0;
      var startDeadline = timeoutMs.HasValue ? DateTimeOffset.UtcNow.AddMilliseconds(timeoutMs.Value) : (DateTimeOffset?)null;
      var (breakOn, continueOn) = ParseControl(block);
      var evals = 0;

      while (true) {
        ct.ThrowIfCancellationRequested();
        if (breakOn != null && conditionEvaluator != null) {
          // FR-010: guard the breakOn evaluation — an error is treated as false (no break) rather
          // than propagating out and failing the run.
          var brStart = await TryEvaluateBreakOnAsync(conditionEvaluator, breakOn, ct).ConfigureAwait(false);
          evals++;
          if (_logger != null) LogBlockEvaluation(_logger, "while", "breakOn-start", brStart, null);
          if (brStart) {
            var durBreak = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
            result.AddBlock(new BlockResult { BlockType = "while", Iterations = iterations, Evaluations = evals, DurationMs = durBreak, Status = "true" });
            if (_logger != null) {
              LogBlockDecision(_logger, "while", "break", iterations, null);
              LogBlockEnd(_logger, "while", "true", iterations, evals, null);
            }
            return;
          }
        }
        var satisfied = conditionEvaluator != null && await conditionEvaluator(cond, ct).ConfigureAwait(false);
        if (conditionEvaluator != null) evals++;
        if (_logger != null) LogBlockEvaluation(_logger, "while", "condition", satisfied, null);
        if (!satisfied) {
          var durOk = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
          result.AddBlock(new BlockResult { BlockType = "while", Iterations = iterations, Evaluations = evals, DurationMs = durOk, Status = "false" });
          if (_logger != null) LogBlockEnd(_logger, "while", "false", iterations, evals, null);
          return;
        }

        iterations++;
        var skipRest = false;
        foreach (var s in steps) {
          if (s is JsonElement se) {
            if (se.ValueKind == JsonValueKind.Object && se.TryGetProperty("type", out var nestedType)) {
              await ExecuteBlocksAsync(new List<object> { se }, executeCommandAsync, gateEvaluator, conditionEvaluator, result, sequenceId, ct).ConfigureAwait(false);
              if (result.IsGoalReached) return; // feature 214
            }
            else if (se.ValueKind == JsonValueKind.Object) {
              var step = ToSequenceStep(se);
              var earlyStop = await ExecuteSingleStepAsync(step, executeCommandAsync, null, gateEvaluator, result, sequenceId, ct).ConfigureAwait(false);
              if (earlyStop) {
                var dur = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
                result.AddBlock(new BlockResult { BlockType = "while", Iterations = iterations, Evaluations = evals, DurationMs = dur, Status = result.IsGoalReached ? "Succeeded" : "Failed" });
                return;
              }
            }
            if (breakOn != null && conditionEvaluator != null) {
              // FR-010: guard the breakOn evaluation — an error is treated as false (no break).
              var brMid = await TryEvaluateBreakOnAsync(conditionEvaluator, breakOn, ct).ConfigureAwait(false);
              evals++;
              if (_logger != null) LogBlockEvaluation(_logger, "while", "breakOn-mid", brMid, null);
              if (brMid) {
                var dur = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
                result.AddBlock(new BlockResult { BlockType = "while", Iterations = iterations, Evaluations = evals, DurationMs = dur, Status = "true" });
                if (_logger != null) {
                  LogBlockDecision(_logger, "while", "break", iterations, null);
                  LogBlockEnd(_logger, "while", "true", iterations, evals, null);
                }
                return;
              }
            }
            if (continueOn != null && conditionEvaluator != null) {
              var contMid = await conditionEvaluator(continueOn, ct).ConfigureAwait(false);
              evals++;
              if (_logger != null) LogBlockEvaluation(_logger, "while", "continueOn-mid", contMid, null);
              if (contMid) {
                skipRest = true;
                if (_logger != null) LogBlockDecision(_logger, "while", "continue", iterations, null);
                break;
              }
            }
          }
        }
        if (skipRest) {
          // continue to next iteration
        }

        if (maxIterations.HasValue && iterations >= maxIterations.Value) {
          var dur = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
          result.AddBlock(new BlockResult { BlockType = "while", Iterations = iterations, Evaluations = evals, DurationMs = dur, Status = "Failed" });
          if (_logger != null) LogBlockEnd(_logger, "while", "Failed", iterations, evals, null);
          return;
        }
        if (startDeadline.HasValue && DateTimeOffset.UtcNow >= startDeadline.Value) {
          var dur = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
          result.AddBlock(new BlockResult { BlockType = "while", Iterations = iterations, Evaluations = evals, DurationMs = dur, Status = "Failed" });
          if (_logger != null) LogBlockEnd(_logger, "while", "Failed", iterations, evals, null);
          return;
        }
        await Task.Delay(cadenceMs, ct).ConfigureAwait(false);
      }
    }

    /// <summary>
    /// Evaluates a loop-level <c>breakOn</c> condition, treating an evaluation error as
    /// <c>false</c> (no break) per feature 066 (FR-010) so a broken condition can never throw
    /// out of the block and fail the run.  Cancellation is not swallowed.
    /// </summary>
    private static async Task<bool> TryEvaluateBreakOnAsync(
        Func<Condition, CancellationToken, Task<bool>> conditionEvaluator,
        Condition breakOn,
        CancellationToken ct) {
      try {
        return await conditionEvaluator(breakOn, ct).ConfigureAwait(false);
      }
      catch (OperationCanceledException) {
        throw;
      }
      catch {
        return false;
      }
    }

    private async Task ExecuteStepsCollectionAsync(
        List<object> items,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        SequenceExecutionResult result,
        string sequenceId,
        CancellationToken ct) {
      foreach (var s in items) {
        if (s is JsonElement se) {
          if (se.ValueKind == JsonValueKind.Object && se.TryGetProperty("type", out var nestedType)) {
            await ExecuteBlocksAsync(new List<object> { se }, executeCommandAsync, gateEvaluator, conditionEvaluator, result, sequenceId, ct).ConfigureAwait(false);
            if (result.IsGoalReached) return; // feature 214
          }
          else if (se.ValueKind == JsonValueKind.Object) {
            var step = ToSequenceStep(se);
            var earlyStop = await ExecuteSingleStepAsync(step, executeCommandAsync, null, gateEvaluator, result, sequenceId, ct).ConfigureAwait(false);
            if (earlyStop) return;
          }
        }
      }
    }

    private async Task ExecuteRepeatUntilAsync(
        JsonElement block,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        SequenceExecutionResult result,
        string sequenceId,
        CancellationToken ct) {
      var start = DateTimeOffset.UtcNow;
      if (_logger != null) LogBlockStart(_logger, "repeatUntil", sequenceId, null);
      var cadenceMs = block.TryGetProperty("cadenceMs", out var cm) && cm.ValueKind == JsonValueKind.Number ? Math.Clamp(cm.GetInt32(), 50, 5000) : 100;
      var timeoutMs = block.TryGetProperty("timeoutMs", out var to) && to.ValueKind == JsonValueKind.Number ? Math.Max(0, to.GetInt32()) : (int?)null;
      var maxIterations = block.TryGetProperty("maxIterations", out var mi) && mi.ValueKind == JsonValueKind.Number ? Math.Max(1, mi.GetInt32()) : (int?)null;

      // Parse condition
      if (!block.TryGetProperty("condition", out var condEl) || condEl.ValueKind != JsonValueKind.Object) {
        // No condition; treat as failed
        result.AddBlock(new BlockResult { BlockType = "repeatUntil", Iterations = 0, DurationMs = 0, Status = "Failed" });
        result.Fail("repeatUntil missing condition");
        if (_logger != null) LogBlockEnd(_logger, "repeatUntil", "Failed", 0, 0, null);
        return;
      }
      var cond = ParseCondition(condEl);
      var (breakOn, continueOn) = ParseControl(block);
      var evals = 0;

      var iterations = 0;
      var startDeadline = timeoutMs.HasValue ? DateTimeOffset.UtcNow.AddMilliseconds(timeoutMs.Value) : (DateTimeOffset?)null;
      var steps = new List<object>();
      if (block.TryGetProperty("steps", out var stepsProp) && stepsProp.ValueKind == JsonValueKind.Array) {
        foreach (var item in stepsProp.EnumerateArray()) steps.Add(item);
      }

      // Gate-first semantics (FR-17): check before executing steps each iteration
      while (true) {
        ct.ThrowIfCancellationRequested();
        iterations++;
        if (breakOn != null && conditionEvaluator != null) {
          var brStart = await conditionEvaluator(breakOn, ct).ConfigureAwait(false);
          evals++;
          if (_logger != null) LogBlockEvaluation(_logger, "repeatUntil", "breakOn-start", brStart, null);
          if (brStart) {
            var durBreak = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
            result.AddBlock(new BlockResult { BlockType = "repeatUntil", Iterations = iterations, Evaluations = evals, DurationMs = durBreak, Status = "true" });
            if (_logger != null) {
              LogBlockDecision(_logger, "repeatUntil", "break", iterations, null);
              LogBlockEnd(_logger, "repeatUntil", "true", iterations, evals, null);
            }
            return;
          }
        }
        var satisfied = false;
        if (conditionEvaluator != null) {
          satisfied = await conditionEvaluator(cond, ct).ConfigureAwait(false);
          evals++;
          if (_logger != null) LogBlockEvaluation(_logger, "repeatUntil", "condition", satisfied, null);
        }
        if (satisfied) {
          var durOk = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
          result.AddBlock(new BlockResult { BlockType = "repeatUntil", Iterations = iterations - 1, Evaluations = evals, DurationMs = durOk, Status = "Succeeded" });
          if (_logger != null) LogBlockEnd(_logger, "repeatUntil", "Succeeded", iterations - 1, evals, null);
          return;
        }

        // Execute steps when not satisfied
        var skipRest = false;
        foreach (var s in steps) {
          if (s is JsonElement se) {
            if (se.ValueKind == JsonValueKind.Object && se.TryGetProperty("type", out var nestedType)) {
              await ExecuteBlocksAsync(new List<object> { se }, executeCommandAsync, gateEvaluator, conditionEvaluator, result, sequenceId, ct).ConfigureAwait(false);
              if (result.IsGoalReached) return; // feature 214
            }
            else if (se.ValueKind == JsonValueKind.Object) {
              var step = ToSequenceStep(se);
              var earlyStop = await ExecuteSingleStepAsync(step, executeCommandAsync, null, gateEvaluator, result, sequenceId, ct).ConfigureAwait(false);
              if (earlyStop) {
                var dur = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
                result.AddBlock(new BlockResult { BlockType = "repeatUntil", Iterations = iterations, Evaluations = evals, DurationMs = dur, Status = result.IsGoalReached ? "Succeeded" : "Failed" });
                return;
              }
            }
            if (breakOn != null && conditionEvaluator != null) {
              var brMid = await conditionEvaluator(breakOn, ct).ConfigureAwait(false);
              evals++;
              if (_logger != null) LogBlockEvaluation(_logger, "repeatUntil", "breakOn-mid", brMid, null);
              if (brMid) {
                var dur = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
                result.AddBlock(new BlockResult { BlockType = "repeatUntil", Iterations = iterations, Evaluations = evals, DurationMs = dur, Status = "true" });
                if (_logger != null) {
                  LogBlockDecision(_logger, "repeatUntil", "break", iterations, null);
                  LogBlockEnd(_logger, "repeatUntil", "true", iterations, evals, null);
                }
                return;
              }
            }
            if (continueOn != null && conditionEvaluator != null) {
              var contMid = await conditionEvaluator(continueOn, ct).ConfigureAwait(false);
              evals++;
              if (_logger != null) LogBlockEvaluation(_logger, "repeatUntil", "continueOn-mid", contMid, null);
              if (contMid) {
                skipRest = true;
                if (_logger != null) LogBlockDecision(_logger, "repeatUntil", "continue", iterations, null);
                break;
              }
            }
          }
        }
        if (skipRest) {
          // continue to next iteration; safeguards still apply
        }

        // Safeguards: first-hit wins (FR-20)
        if (maxIterations.HasValue && iterations >= maxIterations.Value) {
          var dur = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
          result.AddBlock(new BlockResult { BlockType = "repeatUntil", Iterations = iterations, Evaluations = evals, DurationMs = dur, Status = "Failed" });
          result.Fail($"repeatUntil exceeded maximum iterations ({maxIterations.Value}).");
          if (_logger != null) LogBlockEnd(_logger, "repeatUntil", "Failed", iterations, evals, null);
          return;
        }
        if (startDeadline.HasValue && DateTimeOffset.UtcNow >= startDeadline.Value) {
          var dur = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
          result.AddBlock(new BlockResult { BlockType = "repeatUntil", Iterations = iterations, Evaluations = evals, DurationMs = dur, Status = "Failed" });
          if (_logger != null) LogBlockEnd(_logger, "repeatUntil", "Failed", iterations, evals, null);
          return;
        }

        await Task.Delay(cadenceMs, ct).ConfigureAwait(false);
      }
    }

    private static Condition ParseCondition(JsonElement je) {
      string src = je.TryGetProperty("source", out var s) && s.ValueKind == JsonValueKind.String ? (s.GetString() ?? "") : "";
      string tid = je.TryGetProperty("targetId", out var t) && t.ValueKind == JsonValueKind.String ? (t.GetString() ?? "") : "";
      string mode = je.TryGetProperty("mode", out var m) && m.ValueKind == JsonValueKind.String ? (m.GetString() ?? "Present") : "Present";
      double? conf = je.TryGetProperty("confidenceThreshold", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetDouble() : null;
      Rect? region = null;
      if (je.TryGetProperty("region", out var r) && r.ValueKind == JsonValueKind.Object) {
        region = new Rect {
          X = r.TryGetProperty("x", out var rx) && rx.ValueKind == JsonValueKind.Number ? rx.GetDouble() : 0,
          Y = r.TryGetProperty("y", out var ry) && ry.ValueKind == JsonValueKind.Number ? ry.GetDouble() : 0,
          Width = r.TryGetProperty("width", out var rw) && rw.ValueKind == JsonValueKind.Number ? rw.GetDouble() : 0,
          Height = r.TryGetProperty("height", out var rh) && rh.ValueKind == JsonValueKind.Number ? rh.GetDouble() : 0
        };
      }
      string? lang = je.TryGetProperty("language", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString() : null;
      return new Condition {
        Source = src,
        TargetId = tid,
        Mode = mode,
        ConfidenceThreshold = conf,
        Region = region,
        Language = lang
      };
    }

    private static (Condition? BreakOn, Condition? ContinueOn) ParseControl(JsonElement je) {
      Condition? breakOn = null;
      Condition? continueOn = null;
      if (je.TryGetProperty("breakOn", out var bje) && bje.ValueKind == JsonValueKind.Object) {
        breakOn = ParseCondition(bje);
      }
      if (je.TryGetProperty("continueOn", out var cje) && cje.ValueKind == JsonValueKind.Object) {
        continueOn = ParseCondition(cje);
      }
      return (breakOn, continueOn);
    }

    private async Task ExecuteRepeatCountAsync(
        JsonElement block,
        Func<string, ParameterScope, Task> executeCommandAsync,
        Func<SequenceStep, CancellationToken, Task<bool>>? gateEvaluator,
        Func<Condition, CancellationToken, Task<bool>>? conditionEvaluator,
        SequenceExecutionResult result,
        string sequenceId,
        CancellationToken ct) {
      var start = DateTimeOffset.UtcNow;
      if (_logger != null) LogBlockStart(_logger, "repeatCount", sequenceId, null);

      var maxIterations = block.TryGetProperty("maxIterations", out var mi) && mi.ValueKind == JsonValueKind.Number ? Math.Max(0, mi.GetInt32()) : 0;
      var cadenceMs = block.TryGetProperty("cadenceMs", out var cm) && cm.ValueKind == JsonValueKind.Number ? Math.Max(0, cm.GetInt32()) : 0;
      var iterations = 0;

      if (maxIterations <= 0) {
        result.AddBlock(new BlockResult { BlockType = "repeatCount", Iterations = 0, DurationMs = 0, Status = "Skipped" });
        if (_logger != null) LogBlockEnd(_logger, "repeatCount", "Skipped", 0, 0, null);
        return;
      }

      var steps = new List<object>();
      if (block.TryGetProperty("steps", out var stepsProp) && stepsProp.ValueKind == JsonValueKind.Array) {
        foreach (var item in stepsProp.EnumerateArray()) {
          steps.Add(item);
        }
      }

      var (breakOn, continueOn) = ParseControl(block);
      var evals = 0;

      for (var i = 0; i < maxIterations; i++) {
        ct.ThrowIfCancellationRequested();

        if (breakOn != null && conditionEvaluator != null) {
          var brStart = await conditionEvaluator(breakOn, ct).ConfigureAwait(false);
          evals++;
          if (_logger != null) LogBlockEvaluation(_logger, "repeatCount", "breakOn-start", brStart, null);
          if (brStart) {
            var dur = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
            result.AddBlock(new BlockResult { BlockType = "repeatCount", Iterations = iterations, Evaluations = evals, DurationMs = dur, Status = "Succeeded" });
            if (_logger != null) {
              LogBlockDecision(_logger, "repeatCount", "break", iterations, null);
              LogBlockEnd(_logger, "repeatCount", "Succeeded", iterations, evals, null);
            }
            return;
          }
        }

        var skipRest = false;

        foreach (var s in steps) {
          if (s is JsonElement se) {
            if (se.ValueKind == JsonValueKind.Object && se.TryGetProperty("type", out var nestedType)) {
              await ExecuteBlocksAsync(new List<object> { se }, executeCommandAsync, gateEvaluator, conditionEvaluator, result, sequenceId, ct).ConfigureAwait(false);
              if (result.IsGoalReached) return; // feature 214
            }
            else if (se.ValueKind == JsonValueKind.Object) {
              var step = ToSequenceStep(se);
              var earlyStop = await ExecuteSingleStepAsync(step, executeCommandAsync, null, gateEvaluator, result, sequenceId, ct).ConfigureAwait(false);
              if (earlyStop) {
                var dur = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
                result.AddBlock(new BlockResult { BlockType = "repeatCount", Iterations = iterations, Evaluations = evals, DurationMs = dur, Status = result.IsGoalReached ? "Succeeded" : "Failed" });
                if (_logger != null) LogBlockEnd(_logger, "repeatCount", result.IsGoalReached ? "Succeeded" : "Failed", iterations, evals, null);
                return;
              }
            }

            if (breakOn != null && conditionEvaluator != null) {
              var brMid = await conditionEvaluator(breakOn, ct).ConfigureAwait(false);
              evals++;
              if (_logger != null) LogBlockEvaluation(_logger, "repeatCount", "breakOn-mid", brMid, null);
              if (brMid) {
                var dur = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
                result.AddBlock(new BlockResult { BlockType = "repeatCount", Iterations = iterations, Evaluations = evals, DurationMs = dur, Status = "Succeeded" });
                if (_logger != null) {
                  LogBlockDecision(_logger, "repeatCount", "break", iterations, null);
                  LogBlockEnd(_logger, "repeatCount", "Succeeded", iterations, evals, null);
                }
                return;
              }
            }

            if (continueOn != null && conditionEvaluator != null) {
              var contMid = await conditionEvaluator(continueOn, ct).ConfigureAwait(false);
              evals++;
              if (_logger != null) LogBlockEvaluation(_logger, "repeatCount", "continueOn-mid", contMid, null);
              if (contMid) {
                skipRest = true;
                if (_logger != null) LogBlockDecision(_logger, "repeatCount", "continue", iterations, null);
                break;
              }
            }
          }
        }

        if (skipRest) {
          iterations++;
          if (i < maxIterations - 1 && cadenceMs > 0) {
            await Task.Delay(cadenceMs, ct).ConfigureAwait(false);
          }
          continue;
        }

        iterations++;
        if (i < maxIterations - 1 && cadenceMs > 0) {
          await Task.Delay(cadenceMs, ct).ConfigureAwait(false);
        }
      }

      var durationMs = (int)(DateTimeOffset.UtcNow - start).TotalMilliseconds;
      result.AddBlock(new BlockResult { BlockType = "repeatCount", Iterations = iterations, Evaluations = evals, DurationMs = durationMs, Status = "Succeeded" });
      if (_logger != null) LogBlockEnd(_logger, "repeatCount", "Succeeded", iterations, evals, null);
    }

    private static SequenceStep ToSequenceStep(JsonElement obj) {
      var cmdId = obj.TryGetProperty("commandId", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() ?? string.Empty : string.Empty;
      var order = obj.TryGetProperty("order", out var o) && o.ValueKind == JsonValueKind.Number ? o.GetInt32() : 0;
      var delayMs = obj.TryGetProperty("delayMs", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetInt32() : (int?)null;
      return new SequenceStep {
        Order = order,
        CommandId = cmdId,
        DelayMs = delayMs
      };
    }

    // LoggerMessage delegates to satisfy CA1848
    private static readonly Action<ILogger, string, Exception?> LogSequenceStart =
        LoggerMessage.Define<string>(LogLevel.Information, new EventId(51000, nameof(LogSequenceStart)), "Sequence start {SequenceId}");
    private static readonly Action<ILogger, string, int, Exception?> LogDelayApplied =
        LoggerMessage.Define<string, int>(LogLevel.Debug, new EventId(51001, nameof(LogDelayApplied)), "Delay before command {CommandId} applied: {DelayMs}ms");
    private static readonly Action<ILogger, string, string, string, int, Exception?> LogGateStart =
        LoggerMessage.Define<string, string, string, int>(LogLevel.Information, new EventId(51002, nameof(LogGateStart)), "Gate evaluation start for {CommandId}: Target={TargetId}, Condition={Condition}, TimeoutMs={TimeoutMs}");
    private static readonly Action<ILogger, string, Exception?> LogGatePassed =
        LoggerMessage.Define<string>(LogLevel.Information, new EventId(51003, nameof(LogGatePassed)), "Gate passed for {CommandId}");
    private static readonly Action<ILogger, string, string, Exception?> LogGateTimeout =
        LoggerMessage.Define<string, string>(LogLevel.Warning, new EventId(51004, nameof(LogGateTimeout)), "Gate timeout for {CommandId}; stopping sequence {SequenceId}");
    private static readonly Action<ILogger, string, string, Exception?> LogGoalPlaceholderUnresolved =
        LoggerMessage.Define<string, string>(LogLevel.Warning, new EventId(51500, nameof(LogGoalPlaceholderUnresolved)), "Goal-reached text in sequence {SequenceId} has a placeholder with no value at step {StepKey}");
    private static readonly Action<ILogger, string, Exception?> LogCommandStart =
        LoggerMessage.Define<string>(LogLevel.Information, new EventId(51005, nameof(LogCommandStart)), "Command execute start {CommandId}");
    private static readonly Action<ILogger, string, int, Exception?> LogCommandEnd =
        LoggerMessage.Define<string, int>(LogLevel.Information, new EventId(51006, nameof(LogCommandEnd)), "Command execute end {CommandId} duration {DurationMs}ms");
    private static readonly Action<ILogger, string, string, Exception?> LogSequenceEnd =
        LoggerMessage.Define<string, string>(LogLevel.Information, new EventId(51007, nameof(LogSequenceEnd)), "Sequence end {SequenceId} with status {Status}");
    private static readonly Action<ILogger, string, string, string, Exception?> LogConditionTrace =
        LoggerMessage.Define<string, string, string>(LogLevel.Debug, new EventId(51012, nameof(LogConditionTrace)), "Condition trace for step {StepId}: branch {SelectedBranch} trace {TraceJson}");

    // Block-level logging (T020)
    private static readonly Action<ILogger, string, string, Exception?> LogBlockStart =
        LoggerMessage.Define<string, string>(LogLevel.Information, new EventId(51008, nameof(LogBlockStart)), "Block start {BlockType} for {SequenceId}");
    private static readonly Action<ILogger, string, string, int, int, Exception?> LogBlockEnd =
        LoggerMessage.Define<string, string, int, int>(LogLevel.Information, new EventId(51009, nameof(LogBlockEnd)), "Block end {BlockType} status {Status} iterations {Iterations} evaluations {Evaluations}");
    private static readonly Action<ILogger, string, string, int, Exception?> LogBlockDecision =
        LoggerMessage.Define<string, string, int>(LogLevel.Debug, new EventId(51010, nameof(LogBlockDecision)), "Block decision {BlockType} {Decision} at iteration {Iteration}");
    private static readonly Action<ILogger, string, string, bool, Exception?> LogBlockEvaluation =
        LoggerMessage.Define<string, string, bool>(LogLevel.Debug, new EventId(51011, nameof(LogBlockEvaluation)), "Block eval {BlockType} {Evaluation} outcome {Outcome}");

    private static int GetAppliedDelay(SequenceStep step) {
      if (step.DelayRangeMs != null) {
        var min = Math.Max(0, step.DelayRangeMs.Min);
        var max = Math.Max(min, step.DelayRangeMs.Max);
        // Use non-crypto randomness via a bounded linear congruential fallback to satisfy CA5394 in non-security context
        unchecked {
          var seed = (int)(DateTime.UtcNow.Ticks & 0x00000000FFFFFFFF);
          seed = 1664525 * seed + 1013904223; // LCG step
          var range = max - min + 1;
          var value = min + Math.Abs(seed % range);
          return value;
        }
      }
      return step.DelayMs.GetValueOrDefault(0);
    }

    /// <summary>
    /// Resolves the inter-step delay range for a sequence.
    /// Returns the custom range if configured on the sequence, otherwise returns the default range.
    /// </summary>
    private static DelayRangeMs ResolveInterStepDelayRange(CommandSequence sequence) {
      if (sequence.InterStepDelayRangeMs != null) {
        return sequence.InterStepDelayRangeMs;
      }
      return new DelayRangeMs { Min = DefaultInterStepDelayMinMs, Max = DefaultInterStepDelayMaxMs };
    }

    /// <summary>
    /// Samples a random inter-step delay value uniformly from the inclusive range [min, max].
    /// Uses a non-cryptographic random number generator suitable for timing delays.
    /// </summary>
    private static int SampleInterStepDelay(DelayRangeMs range) {
      if (range.Min >= range.Max) {
        return range.Min;
      }

      // Use non-crypto randomness via a bounded linear congruential fallback to satisfy CA5394 in non-security context
      unchecked {
        var seed = (int)(DateTime.UtcNow.Ticks & 0x00000000FFFFFFFF);
        seed = 1664525 * seed + 1013904223; // LCG step
        var range_size = range.Max - range.Min + 1;
        var value = range.Min + Math.Abs(seed % range_size);
        return value;
      }
    }
  }

  public class SequenceExecutionResult {
    public string SequenceId { get; private set; } = string.Empty;
    public string Status { get; private set; } = "Succeeded";
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset EndedAt { get; private set; }
    private readonly System.Collections.Generic.List<StepResult> _steps = new();
    public System.Collections.Generic.IReadOnlyList<StepResult> Steps => _steps.AsReadOnly();
    private readonly System.Collections.Generic.List<BlockResult> _blocks = new();
    public System.Collections.Generic.IReadOnlyList<BlockResult> Blocks => _blocks.AsReadOnly();
    private readonly System.Collections.Generic.List<ConditionStepTraceResult> _conditionTraces = new();
    public System.Collections.Generic.IReadOnlyList<ConditionStepTraceResult> ConditionTraces => _conditionTraces.AsReadOnly();

    private (string Key, StepImageMatch? Match)? _pendingMatch;

    /// <summary>
    /// Feature 181: keeps the matched image of the guard of a step until the entry of that step is added.
    /// A null match removes the older value.
    /// </summary>
    internal void SetPendingMatch(string stepKey, StepImageMatch? match) {
      _pendingMatch = match is null ? null : (stepKey, match);
    }

    private readonly Dictionary<string, ConditionEvaluationTrace> _pendingTraces = new(StringComparer.Ordinal);

    /// <summary>
    /// Feature 223: keeps the condition trace of the guard of a step until the entry of that step is added.
    /// A null trace removes the older value.
    /// </summary>
    internal void SetPendingConditionTrace(string stepKey, ConditionEvaluationTrace? trace) {
      if (string.IsNullOrWhiteSpace(stepKey)) return;
      if (trace is null) _pendingTraces.Remove(stepKey);
      else _pendingTraces[stepKey] = trace;
    }

    private ConditionEvaluationTrace? TakePendingTrace(string? stepId, string? commandId) {
      foreach (var key in new[] { stepId, commandId }) {
        if (key is not null && _pendingTraces.Remove(key, out var trace)) return trace;
      }

      return null;
    }

    /// <summary>
    /// Feature 223: adds one step entry. Each entry marks the end of a step for the not-before rule of
    /// the frame gate.
    /// </summary>
    private void Record(StepResult step) {
      // Feature 232: the transparent captures of the step go into its record, before the step end is marked.
      var transparency = TakeTransparency();
      if (transparency.Count > 0) {
        step.TransparentCaptureCount = transparency.Count;
        step.TransparentWaitMs = transparency.WaitMs;
      }

      _steps.Add(step);
      GameBot.Domain.Sessions.FrameReadScope.Current?.MarkStepEnded();
    }

    private static (int Count, long WaitMs) TakeTransparency() =>
      GameBot.Domain.Sessions.FrameReadScope.Current?.TakeStepTransparency() ?? (0, 0L);

    public static SequenceExecutionResult Start(string sequenceId) {
      return new SequenceExecutionResult {
        SequenceId = sequenceId,
        StartedAt = DateTimeOffset.UtcNow
      };
    }

    public static SequenceExecutionResult NotFound(string sequenceId) {
      return new SequenceExecutionResult {
        SequenceId = sequenceId,
        Status = "Failed",
        StartedAt = DateTimeOffset.UtcNow,
        EndedAt = DateTimeOffset.UtcNow
      };
    }

    public void AddStep(
        string commandId,
        int appliedDelayMs,
        string status = "Succeeded",
        string? conditionType = null,
        string? conditionResult = null,
        string? actionOutcome = null,
        string? message = null,
        WaitForImageStepResultDetails? waitForImageDetails = null,
        string? stepId = null,
        bool? removed = null,
        SmartSchedulingLogInfo? smartScheduling = null) {
      // Feature 181: the matched image of the guard of this step goes to the entry of the step.
      StepImageMatch? matched = null;
      if (_pendingMatch is { Match: not null } pending
          && (string.Equals(pending.Key, stepId, StringComparison.Ordinal)
              || string.Equals(pending.Key, commandId, StringComparison.Ordinal))) {
        matched = pending.Match;
        _pendingMatch = null;
      }

      Record(new StepResult {
        ConditionTrace = TakePendingTrace(stepId, commandId),
        MatchedImageId = matched?.MatchedImageId,
        MatchedImageConfidence = matched?.Confidence,
        CommandId = commandId,
        StepId = stepId,
        Status = status,
        Attempts = 1,
        DurationMs = 0,
        AppliedDelayMs = appliedDelayMs,
        ConditionType = conditionType,
        ConditionResult = conditionResult,
        ActionOutcome = actionOutcome,
        Message = message,
        Removed = removed,
        SmartScheduling = smartScheduling,
        WaitForImageDetails = waitForImageDetails
      });
    }

    public void AddBlock(BlockResult block) {
      _blocks.Add(block);
    }

    public void AddConditionTrace(string stepId, string? stepLabel, ConditionEvaluationTrace trace) {
      var transparency = TakeTransparency();
      _conditionTraces.Add(new ConditionStepTraceResult {
        StepId = stepId,
        StepLabel = stepLabel,
        Trace = trace,
        TransparentCaptureCount = transparency.Count > 0 ? transparency.Count : null,
        TransparentWaitMs = transparency.Count > 0 ? transparency.WaitMs : null
      });
      GameBot.Domain.Sessions.FrameReadScope.Current?.MarkStepEnded();
    }

    private readonly List<(string StepKey, int PassesStarted)> _openLoops = new();

    /// <summary>Marks a loop as in progress. The loop has no record until it ends or the run ends early.</summary>
    internal void OpenLoop(string stepKey) {
      _openLoops.Add((stepKey, 0));
    }

    /// <summary>Counts a new pass for the last open loop with the given key.</summary>
    internal void NoteLoopPassStarted(string stepKey) {
      var index = FindOpenLoop(stepKey);
      if (index < 0) {
        return;
      }

      _openLoops[index] = (stepKey, _openLoops[index].PassesStarted + 1);
    }

    /// <summary>Returns <c>true</c> when a loop with the given key is in progress.</summary>
    internal bool IsLoopOpen(string stepKey) => FindOpenLoop(stepKey) >= 0;

    /// <summary>Removes the open mark of the last loop with the given key. Does nothing when no mark exists.</summary>
    internal void DiscardOpenLoop(string stepKey) {
      var index = FindOpenLoop(stepKey);
      if (index >= 0) {
        _openLoops.RemoveAt(index);
      }
    }

    /// <summary>
    /// Adds a Failed record for a loop that was in progress when the run ended early. The record
    /// lists the passes that started.
    /// </summary>
    internal void CloseLoopOnEarlyEnd(string stepKey) {
      var index = FindOpenLoop(stepKey);
      if (index < 0) {
        return;
      }

      var passes = _openLoops[index].PassesStarted;
      _openLoops.RemoveAt(index);
      var iterResults = new List<LoopIterResult>(passes);
      for (var pass = 1; pass <= passes; pass++) {
        iterResults.Add(new LoopIterResult { IterationIndex = pass, BreakTriggered = false, StepCount = 0 });
      }

      var message = passes == 0
          ? $"Loop '{stepKey}' stopped before its first pass because the run ended early."
          : $"Loop '{stepKey}' stopped during pass {passes} because the run ended early.";
      AddLoopStep(stepKey, "Failed", iterResults, message);
    }

    private int FindOpenLoop(string stepKey) {
      for (var index = _openLoops.Count - 1; index >= 0; index--) {
        if (string.Equals(_openLoops[index].StepKey, stepKey, StringComparison.Ordinal)) {
          return index;
        }
      }

      return -1;
    }

    public void SetInterStepDelayForLatestStep(int delayMs) {
      if (_steps.Count == 0) {
        return;
      }

      _steps[^1].InterStepDelayMs = delayMs;
    }

    public void AddLoopStep(
        string stepId,
        string status,
        IReadOnlyList<LoopIterResult> iterResults,
        string? message = null,
        LoopExitReason? exitReason = null,
        string? conditionType = null,
        string? conditionResult = null) {
      DiscardOpenLoop(stepId);
      Record(new StepResult {
        ConditionTrace = TakePendingTrace(stepId, null),
        CommandId = stepId,
        Status = status,
        Attempts = 1,
        LoopIterations = iterResults,
        Message = message,
        ExitReason = exitReason,
        ConditionType = conditionType,
        ConditionResult = conditionResult
      });
    }

    /// <summary>
    /// Sets the guard type and the guard result on the last Loop entry with the given key (issue #232).
    /// The runner calls this after a Loop step with a true guard has run. Does nothing when no such
    /// entry exists.
    /// </summary>
    public void SetConditionForLatestLoopStep(string stepKey, string? conditionType, string? conditionResult) {
      for (var index = _steps.Count - 1; index >= 0; index--) {
        var step = _steps[index];
        if (step.LoopIterations is null || !string.Equals(step.CommandId, stepKey, StringComparison.Ordinal)) {
          continue;
        }

        step.ConditionType = conditionType;
        step.ConditionResult = conditionResult;
        step.ConditionTrace ??= TakePendingTrace(stepKey, null);
        return;
      }
    }

    /// <summary>The resolved text of the goal-reached step. Null when the run did not end with a goal.</summary>
    public string? GoalMessage { get; private set; }

    /// <summary>True when a goal-reached step ended the run.</summary>
    public bool IsGoalReached => string.Equals(Status, GoalReachedStatus, StringComparison.Ordinal);

    internal const string GoalReachedStatus = "GoalReached";

    /// <summary>Ends the run with the status GoalReached and the resolved text.</summary>
    public void ReachGoal(string message) {
      EndedAt = DateTimeOffset.UtcNow;
      Status = GoalReachedStatus;
      GoalMessage = message;
    }

    public void Complete() {
      EndedAt = DateTimeOffset.UtcNow;
      if (!string.Equals(Status, "Failed", StringComparison.OrdinalIgnoreCase)
          && !IsGoalReached) {
        Status = "Succeeded";
      }
    }

    public void Fail(string? error) {
      EndedAt = DateTimeOffset.UtcNow;
      Status = "Failed";
    }
  }

  public class ConditionStepTraceResult {
    public string StepId { get; set; } = string.Empty;
    public string? StepLabel { get; set; }
    public ConditionEvaluationTrace Trace { get; set; } = new(false, "none", null, Array.Empty<Dictionary<string, object?>>(), Array.Empty<Dictionary<string, object?>>());

    /// <summary>The count of transparent captures during the step (feature 232). Null when 0.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? TransparentCaptureCount { get; set; }

    /// <summary>The time that the frame gate waited because of transparent captures (feature 232). Null when the count is null.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? TransparentWaitMs { get; set; }
  }

  public class StepResult {
    public int Order { get; set; }
    public string CommandId { get; set; } = string.Empty;
    /// <summary>
    /// The StepId of the sequence step that ran (issue #221). The execution log uses it to find the
    /// correct step when two or more steps use the same command. It is not in the JSON response.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? StepId { get; set; }
    public string Status { get; set; } = "Succeeded";
    public int Attempts { get; set; }
    public int DurationMs { get; set; }
    public string? Error { get; set; }
    public int AppliedDelayMs { get; set; }
    public int? InterStepDelayMs { get; set; }
    public string? ConditionType { get; set; }
    public string? ConditionResult { get; set; }

    /// <summary>
    /// The trace of the guard of the step, with one operand result for each evaluated leaf (feature 223).
    /// Null when the step has no guard. Omitted from the response when null.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ConditionEvaluationTrace? ConditionTrace { get; set; }
    public string? ActionOutcome { get; set; }
    public string? Message { get; set; }
    /// <summary>For a reschedule-self Cancel step: true if a booking was removed. Null for other steps.</summary>
    public bool? Removed { get; set; }

    /// <summary>For a reschedule-self Timer step that smart scheduling postponed (feature 189). Null for other steps.</summary>
    public SmartSchedulingLogInfo? SmartScheduling { get; set; }
    public WaitForImageStepResultDetails? WaitForImageDetails { get; set; }

    /// <summary>
    /// The id of the image that matched in the top-level <c>imageVisible</c> guard of the step (feature 181).
    /// Null when the step has no such guard or no image matched. Omitted from the response when null.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? MatchedImageId { get; set; }

    /// <summary>The similarity of the match of <see cref="MatchedImageId"/>. Omitted from the response when null.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? MatchedImageConfidence { get; set; }

    /// <summary>The count of transparent captures during the step (feature 232). Null when 0. Omitted from the response when null.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? TransparentCaptureCount { get; set; }

    /// <summary>The time that the frame gate waited because of transparent captures (feature 232). Null when the count is null. Omitted from the response when null.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? TransparentWaitMs { get; set; }

    /// <summary>Per-iteration results for loop steps; null for non-loop steps.</summary>
    public IReadOnlyList<LoopIterResult>? LoopIterations { get; set; }
    /// <summary>Why a loop step stopped iterating; null for non-loop steps.</summary>
    public LoopExitReason? ExitReason { get; set; }
  }

  /// <summary>
  /// Structural reason a <see cref="SequenceStepType.Loop"/> step stopped iterating (feature 081 /
  /// FR-001). <see cref="BrokeVia"/> and <see cref="ExhaustedMaxIterations"/> = true are mutually
  /// exclusive; both are null/false when the loop finished its body/condition normally without
  /// either happening.
  /// </summary>
  public sealed class LoopExitReason {
    /// <summary>The StepId of the Break step that fired, or null if none fired.</summary>
    public string? BrokeVia { get; set; }
    /// <summary>True iff the loop ran its full configured MaxIterations without any Break firing.</summary>
    public bool ExhaustedMaxIterations { get; set; }
  }

  public sealed class WaitForImageStepResultDetails {
    public int TimeoutMs { get; set; }
    public int EffectiveTimeoutMs { get; set; }
    public string? ReferenceImageId { get; set; }
    public double? Confidence { get; set; }
    public string? ExitCondition { get; set; }
    public string? ImageLoadStatus { get; set; }

    /// <summary>
    /// The id of the image that matched (feature 181). Set only when the exit condition is
    /// <c>image_detected</c>. Null in all other cases.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? MatchedImageId { get; set; }

    /// <summary>The frame id of the frame of the last pass (feature 197). Null when the last pass had no frame data.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? CaptureId { get; set; }

    /// <summary>The age of the frame of the last pass at the read, in milliseconds (feature 197).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? FrameAgeMs { get; set; }

    /// <summary>The best score of the last pass (feature 197). Null when the last pass had no frame.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? BestScore { get; set; }

    /// <summary>The number of passes (feature 197).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? PassCount { get; set; }

    /// <summary>The number of passes on a stale frame (feature 197).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? StalePassCount { get; set; }

    /// <summary>
    /// <c>stale_frame</c> when the exit condition is <c>timeout_elapsed</c> and the last pass was on a stale
    /// frame (feature 197). Null in all other cases.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? StaleReason { get; set; }
  }

  internal sealed record WaitForImageStepOutcome(string ExitCondition, WaitForImageStepResultDetails Detail);

  /// <summary>Result summary for a single loop iteration.</summary>
  public sealed class LoopIterResult {
    public int IterationIndex { get; set; }
    public bool BreakTriggered { get; set; }
    public int StepCount { get; set; }
  }

  /// <summary>Log lines of <see cref="SequenceRunner"/> with more values than <c>LoggerMessage.Define</c> accepts.</summary>
  internal static partial class SequenceRunnerLog {
    [LoggerMessage(EventId = 51013, Level = LogLevel.Debug, Message = "WaitForImage step {StepKey} of sequence {SequenceId} timed out for image {ReferenceImageId} at confidence {Confidence}: {PassCount} passes ({StalePassCount} on a stale frame), last pass frame available {FrameAvailable}, best score {BestScore}.")]
    public static partial void WaitForImageTimedOut(ILogger logger, string SequenceId, string StepKey, string ReferenceImageId, string Confidence, int PassCount, int StalePassCount, string FrameAvailable, string BestScore);
  }
}
