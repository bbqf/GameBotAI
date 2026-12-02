import type { IconName } from '../ui/icons';
import type { SequenceCommandReference, SequencePrimitiveActionPayload, SequenceStepCondition } from '../../types/sequenceFlow';
import type { ActionStepEntry, StepEntry } from '../../types/stepEntry';
import { summarizePrimitiveAction } from '../sequences/PrimitiveActionFields';
import { QUIZ_LEARN_TYPE, QUIZ_LOOKUP_TYPE } from '../sequences/QuizActionFields';
import { isWaitForStillActionType } from '../sequences/WaitForStillFields';
import { isGoalReachedActionType } from '../sequences/GoalReachedFields';
import { stateTextLower } from '../sequences/conditionText';
import type { StepKind } from './StepRow';
import { RESCHEDULE_OPTIONS, type SequenceStep } from './sequenceStepTypes';

export type { StepKind };

export type StepSummary = {
  kind: StepKind;
  icon: IconName;
  title: string;
  detail?: string;
};

export const getUnresolvedCommandLabel = (reference: SequenceCommandReference | undefined, commandId: string): string => {
  const commandName = reference?.commandName?.trim();
  return commandName ? `${commandName} (unresolved)` : `${commandId} (unresolved)`;
};

export const getDisplayCommandLabel = (
  commandId: string,
  commandReference: SequenceCommandReference | undefined,
  commandLookup: Map<string, string>
): string => {
  const liveLabel = commandLookup.get(commandId);
  return liveLabel ?? getUnresolvedCommandLabel(commandReference, commandId);
};

const OPERATOR_TEXT: Record<string, string> = {
  equals: '=',
  notEquals: '!=',
  greaterThan: '>',
  lessThan: '<',
};

/** The core of a condition text, for example "image logo is visible". It has no leading "If". */
export const describeCondition = (condition: SequenceStepCondition | null | undefined): string => {
  if (!condition) return 'no condition';
  const not = condition.negate === true;
  switch (condition.type) {
    case 'imageVisible':
      return `image ${condition.imageId.trim() || '(none)'} is ${not ? 'not ' : ''}visible`;
    case 'commandOutcome':
      return `step ${condition.stepRef.trim() || '(none)'} is ${not ? 'not ' : ''}${stateTextLower(condition.expectedState)}`;
    case 'commandStepOutcome':
      return `command step ${condition.commandStepOrder > 0 ? condition.commandStepOrder : '(none)'} is ${not ? 'not ' : ''}${condition.expectedState ? stateTextLower(condition.expectedState) : '(none)'}`;
    case 'matchedImage':
      return `matched image is ${not ? 'not ' : ''}${condition.imageId.trim() || '(none)'}`;
    case 'parameter':
      return `${not ? 'not ' : ''}${condition.name.trim() || '(none)'} ${OPERATOR_TEXT[condition.operator] ?? condition.operator} ${String(condition.value)}`;
    default:
      return 'no condition';
  }
};

/** "No condition" or "If image logo is visible". */
export const summarizeCondition = (condition: SequenceStepCondition | null | undefined): string =>
  condition ? `If ${describeCondition(condition)}` : 'No condition';

/** The fields that hold the condition of a step in the form. */
export type StepConditionFields = {
  conditionType: 'none' | 'imageVisible' | 'commandOutcome' | 'commandStepOutcome' | 'matchedImage' | 'parameter';
  conditionNegate?: boolean;
  imageId: string;
  outcomeStepRef: string;
  expectedState: string;
  stepOutcomeOrder?: string;
  stepOutcomeState?: string;
  parameterName?: string;
  parameterOperator?: string;
  parameterValue?: string;
};

/** The condition of a step in the form as a condition object, or null when the step has none. */
export const conditionFromFields = (step: StepConditionFields): SequenceStepCondition | null => {
  const negate = step.conditionNegate ? true : undefined;
  switch (step.conditionType) {
    case 'imageVisible':
      return { type: 'imageVisible', imageId: step.imageId, negate };
    case 'commandOutcome':
      return { type: 'commandOutcome', stepRef: step.outcomeStepRef, expectedState: step.expectedState as never, negate };
    case 'commandStepOutcome': {
      const order = Number.parseInt(step.stepOutcomeOrder ?? '', 10);
      return {
        type: 'commandStepOutcome',
        stepRef: step.outcomeStepRef,
        commandStepOrder: Number.isNaN(order) ? 0 : order,
        expectedState: (step.stepOutcomeState ?? '') as never,
        negate,
      };
    }
    case 'matchedImage':
      return { type: 'matchedImage', stepRef: step.outcomeStepRef, imageId: step.imageId, negate };
    case 'parameter':
      return {
        type: 'parameter',
        name: step.parameterName ?? '',
        operator: (step.parameterOperator ?? 'equals') as never,
        value: step.parameterValue ?? '',
        negate,
      };
    default:
      return null;
  }
};

const countText = (count: number): string => `${count} ${count === 1 ? 'step' : 'steps'}`;

const iconForPrimitive = (type: string): IconName => {
  const lower = type.toLowerCase();
  if (lower === 'tap' || lower === 'primitivetap') return 'tap';
  if (lower === 'waitforimage') return 'image';
  if (isWaitForStillActionType(type)) return 'timer';
  if (isGoalReachedActionType(type)) return 'flag';
  if (lower === 'reschedule-self') return 'reload';
  if (lower === QUIZ_LOOKUP_TYPE || lower === QUIZ_LEARN_TYPE) return 'search';
  return 'runNext';
};

const titleForPrimitive = (action: SequencePrimitiveActionPayload): string => {
  const lower = action.type.toLowerCase();
  if (lower === QUIZ_LOOKUP_TYPE) return 'Quiz lookup';
  if (lower === QUIZ_LEARN_TYPE) return 'Quiz learn';
  if (isWaitForStillActionType(action.type)) return 'Wait for still';
  if (isGoalReachedActionType(action.type)) return 'Goal reached';
  return summarizePrimitiveAction(action);
};

const detailForPrimitive = (action: SequencePrimitiveActionPayload, condition: SequenceStepCondition | null): string => {
  if (isWaitForStillActionType(action.type)) {
    const payload = action.payload ?? {};
    const parts: string[] = [];
    if (payload.stableMs !== undefined) parts.push(`stable ${String(payload.stableMs)} ms`);
    if (payload.timeoutMs !== undefined) parts.push(`timeout ${String(payload.timeoutMs)} ms`);
    if (parts.length > 0) {
      const text = parts.join(', ');
      return condition ? `${text} · ${summarizeCondition(condition)}` : text;
    }
  }
  if (isGoalReachedActionType(action.type)) {
    const message = action.payload?.message;
    if (typeof message === 'string' && message.trim() !== '') {
      return condition ? `${message} · ${summarizeCondition(condition)}` : message;
    }
  }
  return summarizeCondition(condition);
};

const loopTitle = (loopType: string, count: number | undefined, condition: SequenceStepCondition | undefined): string => {
  if (loopType === 'while') return `Repeat while ${describeCondition(condition)}`;
  if (loopType === 'repeatUntil') return `Repeat until ${describeCondition(condition)}`;
  const n = count ?? 0;
  return `Repeat ${n} ${n === 1 ? 'time' : 'times'}`;
};

const loopDetail = (bodyLength: number, maxIterations: number | undefined): string =>
  maxIterations !== undefined && maxIterations !== null && maxIterations > 0
    ? `${countText(bodyLength)}, max. ${maxIterations} iterations`
    : countText(bodyLength);

const ifDetail = (thenLength: number, elseBody: StepEntry[] | undefined): string =>
  elseBody === undefined ? `Then ${countText(thenLength)}` : `Then ${countText(thenLength)}, else ${countText(elseBody.length)}`;

/** The title, the detail, the icon, and the kind of a top step of a sequence. */
export const summarizeSequenceStep = (step: SequenceStep, commandLookup: Map<string, string>): StepSummary => {
  if (step.stepType === 'Loop' && step.loopEntry) {
    const loop = step.loopEntry;
    return {
      kind: 'loop',
      icon: 'loop',
      title: loopTitle(loop.loopType, loop.count, loop.condition),
      detail: loopDetail(loop.body.length, loop.maxIterations),
    };
  }
  if (step.stepType === 'If' && step.ifEntry) {
    const entry = step.ifEntry;
    return {
      kind: 'if',
      icon: 'branch',
      title: entry.condition ? `If ${describeCondition(entry.condition)}` : 'If (no condition)',
      detail: ifDetail(entry.body.length, entry.elseBody),
    };
  }
  if (step.stepType === 'Break') {
    return { kind: 'break', icon: 'stop', title: 'Break', detail: 'Always' };
  }

  const condition = conditionFromFields(step);
  if (step.actionType === 'WaitForImage') {
    const image = step.waitReferenceImageId.trim() || 'any image';
    const timeout = `timeout ${step.waitTimeoutMs.trim() || '0'} ms`;
    return {
      kind: 'action',
      icon: 'image',
      title: step.waitUntil === 'absent' ? `Wait until image is gone: ${image}` : `Wait for image: ${image}`,
      detail: condition ? `${timeout} · ${summarizeCondition(condition)}` : timeout,
    };
  }
  if (step.actionType === 'reschedule-self') {
    const option = step.rescheduleOption ?? 'OncePerRun';
    const label = RESCHEDULE_OPTIONS.find((o) => o.value === option)?.label ?? option;
    return {
      kind: 'action',
      icon: 'reload',
      title: 'Reschedule this sequence',
      detail: condition ? `${label} · ${summarizeCondition(condition)}` : label,
    };
  }
  if (step.actionType === 'primitive' && step.primitiveAction) {
    return {
      kind: 'action',
      icon: iconForPrimitive(step.primitiveAction.type),
      title: titleForPrimitive(step.primitiveAction),
      detail: detailForPrimitive(step.primitiveAction, condition),
    };
  }
  return {
    kind: 'action',
    icon: 'play',
    title: getDisplayCommandLabel(step.commandId, step.commandReference, commandLookup),
    detail: summarizeCondition(condition),
  };
};

/** The title, the detail, the icon, and the kind of a child step of a loop or an if. */
export const summarizeEntry = (entry: StepEntry, commandLookup: Map<string, string>): StepSummary => {
  if (entry.type === 'Break') {
    return {
      kind: 'break',
      icon: 'stop',
      title: 'Break',
      detail: entry.breakCondition ? summarizeCondition(entry.breakCondition) : 'Always',
    };
  }
  if (entry.type === 'If') {
    return {
      kind: 'if',
      icon: 'branch',
      title: entry.condition ? `If ${describeCondition(entry.condition)}` : 'If (no condition)',
      detail: ifDetail(entry.body.length, entry.elseBody),
    };
  }
  if (entry.type === 'Loop') {
    return {
      kind: 'loop',
      icon: 'loop',
      title: loopTitle(entry.loopType, entry.count, entry.condition),
      detail: loopDetail(entry.body.length, entry.maxIterations),
    };
  }
  const action = entry as ActionStepEntry;
  const condition = conditionFromFields(action);
  if (action.primitiveAction) {
    return {
      kind: 'action',
      icon: iconForPrimitive(action.primitiveAction.type),
      title: titleForPrimitive(action.primitiveAction),
      detail: detailForPrimitive(action.primitiveAction, condition),
    };
  }
  return {
    kind: 'action',
    icon: 'play',
    title: action.commandId
      ? getDisplayCommandLabel(action.commandId, action.commandReference, commandLookup)
      : 'Select a command',
    detail: summarizeCondition(condition),
  };
};
