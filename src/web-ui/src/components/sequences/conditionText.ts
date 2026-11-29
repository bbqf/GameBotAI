import type { CommandStepOutcomeExpectedState, ParameterConditionOperator } from '../../types/sequenceFlow';

/** The condition types of a condition field, as the stored values. */
export type ConditionType = 'imageVisible' | 'commandOutcome' | 'commandStepOutcome' | 'matchedImage' | 'parameter';

/** The option text of each condition type (the stored value does not change). */
export const CONDITION_TYPE_TEXT: Record<ConditionType, string> = {
  imageVisible: 'Image shows',
  commandOutcome: 'Result of a step',
  commandStepOutcome: 'Result of a command step',
  matchedImage: 'Image that matched',
  parameter: 'Parameter value',
};

export const ALL_CONDITION_TYPES: readonly ConditionType[] = [
  'imageVisible',
  'commandOutcome',
  'commandStepOutcome',
  'matchedImage',
  'parameter',
];

export type CommandOutcomeState = 'success' | 'failed' | 'skipped';

export const COMMAND_OUTCOME_TEXT: Record<CommandOutcomeState, string> = {
  success: 'Success',
  failed: 'Failed',
  skipped: 'Skipped',
};

export const COMMAND_OUTCOME_STATES: readonly CommandOutcomeState[] = ['success', 'failed', 'skipped'];

export const COMMAND_STEP_STATE_TEXT: Record<CommandStepOutcomeExpectedState, string> = {
  executed: 'Ran',
  skipped_detection_failed: 'Not found',
  completed_timeout: 'Timed out',
  image_detected: 'Found',
};

export const OPERATOR_SIGN: Record<ParameterConditionOperator, string> = {
  equals: '=',
  notEquals: '≠',
  greaterThan: '>',
  lessThan: '<',
};

export const OPERATOR_NAME: Record<ParameterConditionOperator, string> = {
  equals: 'equals',
  notEquals: 'not equals',
  greaterThan: 'greater than',
  lessThan: 'less than',
};

/** The help text under the NOT switch, for each place of a condition. The break panel has none. */
export const NEGATE_HELP = {
  if: 'The block runs when the condition is false.',
  while: 'The loop runs while the condition is false.',
  repeatUntil: 'The loop stops when the condition is false.',
  step: 'The step runs when the condition is false.',
} as const;

export const SIMILARITY_HELP = 'A value from 0 to 1. Empty means 0.85.';
export const STEP_CONDITION_HELP = 'The step runs only when the condition is true.';
export const COUNT_HELP = 'The loop runs its steps this number of times.';
export const CONTINUE_AT_MAX_HELP = 'The loop stops and the sequence continues. When off, the step fails.';

/** The state names in lower case, for the row details (spec clarification 2). */
export const stateTextLower = (state: string): string => {
  const known: Record<string, string> = { ...COMMAND_OUTCOME_TEXT, ...COMMAND_STEP_STATE_TEXT };
  return (known[state] ?? state).toLowerCase();
};
