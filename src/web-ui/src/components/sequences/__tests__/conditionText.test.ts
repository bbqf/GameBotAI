import { COMMAND_STEP_OUTCOME_STATES, PARAMETER_CONDITION_OPERATORS } from '../../../types/sequenceFlow';
import {
  ALL_CONDITION_TYPES,
  COMMAND_OUTCOME_STATES,
  COMMAND_OUTCOME_TEXT,
  COMMAND_STEP_STATE_TEXT,
  CONDITION_TYPE_TEXT,
  NEGATE_HELP,
  OPERATOR_NAME,
  OPERATOR_SIGN,
  stateTextLower,
} from '../conditionText';

describe('conditionText', () => {
  it('has a readable text for each condition type, and no text equals its key', () => {
    ALL_CONDITION_TYPES.forEach((type) => {
      expect(CONDITION_TYPE_TEXT[type]).toBeTruthy();
      expect(CONDITION_TYPE_TEXT[type]).not.toBe(type);
    });
  });

  it('has a readable text for each result and each command step state', () => {
    COMMAND_OUTCOME_STATES.forEach((state) => {
      expect(COMMAND_OUTCOME_TEXT[state]).not.toBe(state);
    });
    COMMAND_STEP_OUTCOME_STATES.forEach((state) => {
      expect(COMMAND_STEP_STATE_TEXT[state]).toBeTruthy();
      expect(COMMAND_STEP_STATE_TEXT[state]).not.toBe(state);
    });
  });

  it('has a sign and a name for each operator', () => {
    PARAMETER_CONDITION_OPERATORS.forEach((op) => {
      expect(OPERATOR_SIGN[op]).toBeTruthy();
      expect(OPERATOR_NAME[op]).toBeTruthy();
    });
  });

  it('has the help text of each place of the NOT switch', () => {
    expect(Object.keys(NEGATE_HELP).sort()).toEqual(['if', 'repeatUntil', 'step', 'while']);
  });

  it('gives the state names in lower case for the rows', () => {
    expect(stateTextLower('success')).toBe('success');
    expect(stateTextLower('executed')).toBe('ran');
    expect(stateTextLower('skipped_detection_failed')).toBe('not found');
    expect(stateTextLower('completed_timeout')).toBe('timed out');
    expect(stateTextLower('image_detected')).toBe('found');
    expect(stateTextLower('other')).toBe('other');
  });
});
