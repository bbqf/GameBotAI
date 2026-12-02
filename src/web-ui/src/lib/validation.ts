import { ApiError, ApiValidationError } from './api';
import type { ConditionExpression, SequenceFlowUpsertRequest } from '../types/sequenceFlow';
import type {
  CommandStepOutcomeStepCondition,
  MatchedImageStepCondition,
  ParameterStepCondition,
  SequenceLinearStep,
  SequenceStepCondition
} from '../types/sequenceFlow';
import { COMMAND_STEP_OUTCOME_STATES, PARAMETER_CONDITION_OPERATORS } from '../types/sequenceFlow';

export type ParsedValidation = {
  byField: Record<string, string[]>;
  general: string[];
};

const keywordFieldMap: Record<string, string[]> = {
  // Block-related keywords to field associations (heuristics)
  elseSteps: ['blocks[].elseSteps'],
  thenSteps: ['blocks[].thenSteps'],
  cadenceMs: ['blocks[].cadenceMs'],
  maxIterations: ['blocks[].maxIterations'],
  timeoutMs: ['blocks[].timeoutMs'],
  condition: ['blocks[].condition'],
  steps: ['blocks[].steps'],
  type: ['blocks[].type']
};

const normalize = (s: string) => s.trim();

export const parseValidationErrors = (errors: Array<ApiValidationError | string>): ParsedValidation => {
  const res: ParsedValidation = { byField: {}, general: [] };
  for (const e of errors) {
    const msg = typeof e === 'string' ? e : e.message;
    const field = typeof e === 'string' ? undefined : e.field;
    if (field && field.length > 0) {
      const key = normalize(field);
      (res.byField[key] ??= []).push(msg);
      continue;
    }
    // Heuristic: scan for known keywords to assign to a synthetic field path
    const lower = msg.toLowerCase();
    let assigned = false;
    for (const kw of Object.keys(keywordFieldMap)) {
      if (lower.includes(kw.toLowerCase())) {
        const targets = keywordFieldMap[kw];
        for (const t of targets) {
          (res.byField[t] ??= []).push(msg);
        }
        assigned = true;
        break;
      }
    }
    if (!assigned) res.general.push(msg);
  }
  return res;
};

export const parseFromError = (err: unknown): ParsedValidation | null => {
  if (!(err instanceof ApiError)) return null;
  const errs = err.errors ?? [];
  return parseValidationErrors(errs);
};

/** One parameter problem the backend reported, already anchored to a field (feature 078). */
export type ParameterFieldIssue = {
  code: string;
  message: string;
  fieldPath?: string;
  parameterName?: string;
};

/** Parameter problems from a save, keyed by the dotted field path they belong to. */
export type ParsedParameterErrors = {
  /** Keyed by `fieldPath`; a field with no path lands in {@link general} instead. */
  byFieldPath: Record<string, ParameterFieldIssue[]>;
  /** Problems that name no field, e.g. a malformed declaration. */
  general: ParameterFieldIssue[];
  /** The top-level error code, e.g. `unresolvable_parameter_reference`. */
  code?: string;
};

/**
 * Extracts the parameter validation `details` a 400 carries (feature 078, FR-029), so an editor can
 * render each message at the field it concerns rather than as one form-level banner.
 *
 * Returns `null` for anything that is not a parameter error, so callers can fall through to their
 * existing error handling untouched.
 *
 * @param err The rejection from a save call.
 */
export const parseParameterErrors = (err: unknown): ParsedParameterErrors | null => {
  if (!(err instanceof ApiError)) return null;
  const payload = err.payload;
  if (!payload || typeof payload !== 'object') return null;

  const details = (payload as { details?: unknown }).details;
  if (!Array.isArray(details) || details.length === 0) return null;

  const result: ParsedParameterErrors = {
    byFieldPath: {},
    general: [],
    code: typeof (payload as { error?: unknown }).error === 'string'
      ? (payload as { error: string }).error
      : undefined,
  };

  for (const raw of details) {
    if (!raw || typeof raw !== 'object') continue;
    const detail = raw as Record<string, unknown>;
    const message = typeof detail.message === 'string' ? detail.message : undefined;
    if (!message) continue;

    const issue: ParameterFieldIssue = {
      code: typeof detail.code === 'string' ? detail.code : (result.code ?? 'parameter_error'),
      message,
      fieldPath: typeof detail.fieldPath === 'string' ? detail.fieldPath : undefined,
      parameterName: typeof detail.parameterName === 'string' ? detail.parameterName : undefined,
    };

    if (issue.fieldPath) {
      (result.byFieldPath[issue.fieldPath] ??= []).push(issue);
    } else {
      result.general.push(issue);
    }
  }

  // Only a payload that actually carried a parameter issue counts as a parameter error.
  return Object.keys(result.byFieldPath).length > 0 || result.general.length > 0 ? result : null;
};

/**
 * The message to show at one field, or undefined when that field is clean.
 *
 * @param parsed Result of {@link parseParameterErrors}; `null` yields undefined.
 * @param fieldPath Dotted path of the field being rendered, e.g. `ensureEmulatorRunning.adbSerial`.
 */
export const parameterErrorFor = (
  parsed: ParsedParameterErrors | null,
  fieldPath: string,
): string | undefined => parsed?.byFieldPath[fieldPath]?.[0]?.message;

/** A single combined message for form-level display, or undefined when there is nothing to show. */
export const parameterErrorSummary = (
  parsed: ParsedParameterErrors | null,
): string | undefined => {
  if (!parsed) return undefined;
  const all = [...parsed.general, ...Object.values(parsed.byFieldPath).flat()];
  return all.length > 0 ? all.map((i) => i.message).join(' ') : undefined;
};

export const validateConditionalFlow = (flow: Pick<SequenceFlowUpsertRequest, 'entryStepId' | 'steps' | 'links'>): string[] => {
  const errors: string[] = [];
  const stepIds = new Set(flow.steps.map((step) => step.stepId));

  if (!stepIds.has(flow.entryStepId)) {
    errors.push(`Entry step "${flow.entryStepId}" does not exist in the flow graph.`);
  }

  for (const link of flow.links) {
    if (!stepIds.has(link.sourceStepId)) {
      errors.push(`Link "${link.linkId}" has unresolved source step "${link.sourceStepId}".`);
    }
    if (!stepIds.has(link.targetStepId)) {
      errors.push(`Link "${link.linkId}" has unresolved target step "${link.targetStepId}".`);
    }
  }

  for (const step of flow.steps) {
    if (step.stepType === 'action' || step.stepType === 'command') {
      if (!step.payloadRef || !step.payloadRef.trim()) {
        errors.push(`Step "${step.stepId}" requires a primitive/action payload reference.`);
      }
    }

    if (step.stepType !== 'condition') {
      continue;
    }

    if (!step.condition) {
      errors.push(`Condition step "${step.stepId}" requires a condition expression.`);
      continue;
    }

    errors.push(...validateConditionExpression(step.condition, step.stepId));

    const trueLinks = flow.links.filter((link) => link.sourceStepId === step.stepId && link.branchType === 'true');
    const falseLinks = flow.links.filter((link) => link.sourceStepId === step.stepId && link.branchType === 'false');
    const hasBlankBranchTarget = trueLinks.some((link) => !link.targetStepId) || falseLinks.some((link) => !link.targetStepId);

    if (trueLinks.length !== 1 || falseLinks.length !== 1 || hasBlankBranchTarget) {
      errors.push(`Condition step "${step.stepId}" must define one true and one false branch.`);
    }
  }

  return errors;
};

const validateConditionExpression = (expression: ConditionExpression, stepId: string): string[] => {
  const errors: string[] = [];
  const nodeType = expression.nodeType;

  if (nodeType === 'operand') {
    const operand = expression.operand;
    if (!operand) {
      errors.push(`Condition step "${stepId}" has an operand node without operand metadata.`);
      return errors;
    }

    if (!operand.targetRef || !operand.targetRef.trim()) {
      errors.push(`Condition step "${stepId}" must set imageId/targetRef for operand "${operand.operandType}".`);
    }

    if (operand.operandType === 'image-detection') {
      if (!['present', 'absent'].includes((operand.expectedState ?? '').toLowerCase())) {
        errors.push(`Condition step "${stepId}" image-detection expectedState must be present or absent.`);
      }

      if (operand.threshold != null && (operand.threshold < 0 || operand.threshold > 1)) {
        errors.push(`Condition step "${stepId}" threshold must be between 0 and 1.`);
      }
    }

    return errors;
  }

  const children = expression.children ?? [];
  if ((nodeType === 'and' || nodeType === 'or') && children.length < 2) {
    errors.push(`Condition step "${stepId}" ${nodeType.toUpperCase()} node must include at least two children.`);
  }

  if (nodeType === 'not' && children.length !== 1) {
    errors.push(`Condition step "${stepId}" NOT node must include exactly one child.`);
  }

  for (const child of children) {
    errors.push(...validateConditionExpression(child, stepId));
  }

  return errors;
};

/**
 * The outcome states the service accepts, in the same order its error message names them.
 * `break`/`no_break` were added by feature 081; this list was not updated until feature 103, so the
 * editor rejected what the API accepted.
 */
const COMMAND_OUTCOME_STATES = ['success', 'failed', 'skipped', 'break', 'no_break', 'restarted'];
// Feature 142: the outcomes of the quiz steps. A lookup gives pick_N (N from 1). A learn gives stored or a skip.
const QUIZ_OUTCOME_STATES = ['unreadable', 'service_unavailable', 'stored', 'skipped_no_match', 'skipped_ambiguous'];
const QUIZ_PICK_OUTCOME = /^pick_[1-9][0-9]*$/i;
// Feature 174: the two outcomes of a WaitForStill step.
const WAIT_FOR_STILL_OUTCOME_STATES = ['still', 'timeout_elapsed'];
const isAllowedExpectedState = (state: string): boolean =>
  COMMAND_OUTCOME_STATES.includes(state)
  || QUIZ_OUTCOME_STATES.includes(state.toLowerCase())
  || WAIT_FOR_STILL_OUTCOME_STATES.includes(state.toLowerCase())
  || QUIZ_PICK_OUTCOME.test(state);

/**
 * Flattens a step tree into authored (document) order — root steps, with each `Loop` body and each
 * `If` branch expanded in place, recursively — mirroring the service's own index.
 *
 * Feature 103 (issue #193): a reference may name any step reachable from the root, so resolving
 * against the top-level array alone reported the original ceiling's own message
 * ("references unknown prior step") for a perfectly legal nested reference. Flattening also means
 * conditions on nested steps get validated, which they never were.
 */
const flattenStepsInAuthoredOrder = (steps: SequenceLinearStep[]): SequenceLinearStep[] => {
  const flattened: SequenceLinearStep[] = [];

  const walk = (list: SequenceLinearStep[]) => {
    for (const step of list) {
      flattened.push(step);
      if (step.body?.length) {
        walk(step.body);
      }
      if (step.elseBody?.length) {
        walk(step.elseBody);
      }
    }
  };

  walk(steps);
  return flattened;
};

const COMMAND_STEP_OUTCOME_STATE_TEXT = COMMAND_STEP_OUTCOME_STATES.join('|');

const stepRunsCommand = (step: SequenceLinearStep): boolean => {
  if (step.stepType === 'Loop' || step.stepType === 'Break' || step.stepType === 'If') {
    return false;
  }
  return step.primitiveAction?.type === 'command'
    || step.action?.type === 'command'
    || Boolean(step.commandReference?.commandId);
};

/**
 * Feature 167: the rules for a commandStepOutcome condition. The messages are the same as the service
 * messages. The order of the step inside the command is not checked against the command here: only the
 * service can load the command.
 */
const validateCommandStepOutcomeCondition = (
  condition: CommandStepOutcomeStepCondition,
  stepLabel: string,
  position: number,
  positionByStepId: Map<string, number>,
  stepsByStepId: Map<string, SequenceLinearStep>
): string[] => {
  const errors: string[] = [];
  const stepRef = condition.stepRef;
  if (!stepRef?.trim()) {
    errors.push(`Step '${stepLabel}' commandStepOutcome condition requires stepRef.`);
  } else {
    const referencedPosition = positionByStepId.get(stepRef);
    if (referencedPosition === undefined) {
      errors.push(`Step '${stepLabel}' commandStepOutcome references unknown prior step '${stepRef}'.`);
    } else if (referencedPosition >= position) {
      errors.push(`Step '${stepLabel}' commandStepOutcome stepRef '${stepRef}' must reference a prior step.`);
    } else {
      const target = stepsByStepId.get(stepRef);
      if (target && !stepRunsCommand(target)) {
        errors.push(`Step '${stepLabel}' commandStepOutcome stepRef '${stepRef}' must reference a step that runs a command.`);
      }
    }
  }

  if (!Number.isInteger(condition.commandStepOrder) || condition.commandStepOrder < 1) {
    errors.push(`Step '${stepLabel}' commandStepOutcome commandStepOrder must be 1 or more.`);
  }

  if (!(COMMAND_STEP_OUTCOME_STATES as readonly string[]).includes((condition.expectedState ?? '').toLowerCase())) {
    errors.push(`Step '${stepLabel}' commandStepOutcome expectedState must be one of ${COMMAND_STEP_OUTCOME_STATE_TEXT}.`);
  }

  return errors;
};

/**
 * Feature 181: the rules for a matchedImage condition. The messages are the same as the service
 * messages (the part after the step label and the path).
 */
const validateMatchedImageCondition = (
  condition: MatchedImageStepCondition,
  stepLabel: string,
  position: number,
  positionByStepId: Map<string, number>
): string[] => {
  const errors: string[] = [];
  const prefix = `Step '${stepLabel}' condition at $: `;
  const stepRef = condition.stepRef;
  if (!stepRef?.trim()) {
    errors.push(`${prefix}matchedImage condition requires stepRef.`);
  } else {
    const referencedPosition = positionByStepId.get(stepRef);
    if (referencedPosition === undefined) {
      errors.push(`${prefix}matchedImage references unknown prior step '${stepRef}'.`);
    } else if (referencedPosition >= position) {
      errors.push(`${prefix}matchedImage stepRef '${stepRef}' must reference a prior step.`);
    }
  }

  if (!condition.imageId?.trim()) {
    errors.push(`${prefix}matchedImage condition requires imageId.`);
  }

  return errors;
};

/** The operator names of a parameter condition, as one text for the messages (feature 193). */
const PARAMETER_OPERATORS_TEXT = PARAMETER_CONDITION_OPERATORS.join(', ');

/** A declared parameter of the sequence, as the parameter condition rules need it (feature 193). */
export type ConditionParameterDeclaration = { name: string; type: 'text' | 'number'; multiple?: boolean | null };

const WHOLE_NUMBER_TEXT = /^\s*[+-]?\d+\s*$/;

const isParameterValue = (value: unknown): value is string | number =>
  typeof value === 'string' || typeof value === 'number';

/**
 * Feature 193: the rules for a parameter condition. The messages are the same as the service messages.
 * The shape rules use the path `$`. The declaration rules use the slot path, for example `if.condition`.
 * The declaration rules run only when `parameters` is given.
 */
export const validateParameterCondition = (
  condition: ParameterStepCondition,
  stepLabel: string,
  slotPath: string,
  parameters?: ConditionParameterDeclaration[]
): string[] => {
  const errors: string[] = [];
  const shapePrefix = `Step '${stepLabel}' condition at $: `;
  const name = condition.name?.trim() ?? '';
  if (!name) {
    errors.push(`${shapePrefix}parameter condition requires name.`);
  }
  if (!(PARAMETER_CONDITION_OPERATORS as readonly string[]).includes(condition.operator)) {
    errors.push(`${shapePrefix}parameter operator must be one of ${PARAMETER_OPERATORS_TEXT}.`);
  }
  if (condition.value === undefined || condition.value === null || (typeof condition.value === 'string' && condition.value === '')) {
    errors.push(`${shapePrefix}parameter condition requires value.`);
  } else if (!isParameterValue(condition.value)) {
    errors.push(`Step '${stepLabel}' condition parameter value must be a string or a number.`);
  }

  if (!name || parameters === undefined) {
    return errors;
  }

  const prefix = `Step '${stepLabel}' condition at ${slotPath}: parameter '${condition.name}'`;
  const declaration = parameters.find((p) => p.name === condition.name);
  if (!declaration) {
    errors.push(`${prefix} is not a parameter of this sequence.`);
  } else if (declaration.multiple) {
    errors.push(`${prefix} holds a list, and a parameter condition needs one value.`);
  } else if (declaration.type === 'number' && isParameterValue(condition.value) && condition.value !== ''
    && !WHOLE_NUMBER_TEXT.test(String(condition.value))) {
    errors.push(`${prefix} is a number parameter, and value '${String(condition.value)}' is not a whole number.`);
  }

  return errors;
};

export const validatePerStepConditions = (
  steps: SequenceLinearStep[],
  parameters?: ConditionParameterDeclaration[]
): string[] => {
  const errors: string[] = [];
  const seenStepIds = new Set<string>();

  // Duplicate-id reporting stays scoped to the top level, where it always was: the service reports a
  // duplicate nested id with its own distinct message, and raising that here would double-report.
  const ordered = flattenStepsInAuthoredOrder(steps);
  const positionByStepId = new Map<string, number>();
  const stepsByStepId = new Map<string, SequenceLinearStep>();
  ordered.forEach((step, position) => {
    if (step.stepId?.trim() && !positionByStepId.has(step.stepId)) {
      positionByStepId.set(step.stepId, position);
      stepsByStepId.set(step.stepId, step);
    }
  });

  for (let index = 0; index < steps.length; index += 1) {
    const step = steps[index];

    if (!step.stepId?.trim()) {
      errors.push(`Step at index ${index} requires stepId.`);
      continue;
    }

    if (seenStepIds.has(step.stepId)) {
      errors.push(`Duplicate step id '${step.stepId}'.`);
    }
    seenStepIds.add(step.stepId);
  }

  ordered.forEach((step, position) => {
    if (!step.stepId?.trim()) {
      return;
    }

    const stepLabel = step.stepId;

    // Feature 214: the text of a goal-reached step is required and has at most 1000 characters.
    if (step.primitiveAction?.type?.toLowerCase() === 'goal-reached') {
      const text = step.primitiveAction.payload?.message;
      if (typeof text !== 'string' || !text.trim()) {
        errors.push(`Step '${stepLabel}' goal-reached requires a non-empty 'message'.`);
      } else if (text.length > 1000) {
        errors.push(`Step '${stepLabel}' goal-reached 'message' must be at most 1000 characters.`);
      }
    }

    if (step.condition?.type === 'imageVisible') {
      if (!step.condition.imageId?.trim()) {
        errors.push(`Step '${stepLabel}' imageVisible condition requires imageId.`);
      }
      if (step.condition.minSimilarity != null && (step.condition.minSimilarity < 0 || step.condition.minSimilarity > 1)) {
        errors.push(`Step '${stepLabel}' imageVisible minSimilarity must be between 0 and 1.`);
      }
    }

    if (step.condition?.type === 'commandOutcome') {
      const stepRef = step.condition.stepRef;
      if (!stepRef?.trim()) {
        errors.push(`Step '${stepLabel}' commandOutcome condition requires stepRef.`);
      } else {
        const referencedPosition = positionByStepId.get(stepRef);
        if (referencedPosition === undefined) {
          errors.push(`Step '${stepLabel}' commandOutcome references unknown prior step '${stepRef}'.`);
        } else if (referencedPosition >= position) {
          // Resolution and ordering are separate rules: widening the search must not stop enforcing
          // that a reference points backwards.
          errors.push(`Step '${stepLabel}' commandOutcome stepRef '${stepRef}' must reference a prior step.`);
        }
      }

      if (!isAllowedExpectedState(step.condition.expectedState)) {
        errors.push(
          `Step '${stepLabel}' commandOutcome expectedState must be one of ${COMMAND_OUTCOME_STATES.join('|')}.`
        );
      }
    }
    // Feature 167: the same rules as the service, for every slot that holds a condition.
    const slots: Array<SequenceStepCondition | null | undefined> = [
      step.condition,
      step.breakCondition,
      step.if?.condition,
      step.loop && 'condition' in step.loop ? step.loop.condition : undefined
    ];
    const slotPaths = ['condition', 'breakCondition', 'if.condition', 'loop.condition'];
    slots.forEach((slot, slotIndex) => {
      if (slot?.type === 'parameter') {
        errors.push(...validateParameterCondition(slot, stepLabel, slotPaths[slotIndex], parameters));
      }
    });
    for (const slot of slots) {
      if (slot?.type === 'commandStepOutcome') {
        errors.push(...validateCommandStepOutcomeCondition(slot, stepLabel, position, positionByStepId, stepsByStepId));
      }
      if (slot?.type === 'matchedImage') {
        errors.push(...validateMatchedImageCondition(slot, stepLabel, position, positionByStepId));
      }
    }
  });

  return errors;
};
