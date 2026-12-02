import React from 'react';
import { render, screen, fireEvent } from '@testing-library/react';
import { PrimitiveActionFields } from '../PrimitiveActionFields';
import {
  GOAL_REACHED_TYPE,
  GoalReachedFields,
  createDefaultGoalReachedAction,
  isGoalReachedActionType,
} from '../GoalReachedFields';
import { summarizeSequenceStep } from '../../steps/sequenceStepSummary';
import { validatePerStepConditions } from '../../../lib/validation';
import type { SequencePrimitiveActionPayload } from '../../../types/sequenceFlow';

const withText = (message: string): SequencePrimitiveActionPayload => ({
  ...createDefaultGoalReachedAction(),
  payload: { message },
});

describe('createDefaultGoalReachedAction', () => {
  it('has the goal-reached type and an empty text', () => {
    const action = createDefaultGoalReachedAction();
    expect(action.type).toBe(GOAL_REACHED_TYPE);
    expect(action.payload).toEqual({ message: '' });
    expect(isGoalReachedActionType('Goal-Reached')).toBe(true);
    expect(isGoalReachedActionType('notify')).toBe(false);
  });
});

describe('GoalReachedFields', () => {
  it('shows a required text field with the placeholder hint', () => {
    render(<GoalReachedFields action={createDefaultGoalReachedAction()} onChange={jest.fn()} idPrefix="g" />);
    expect(screen.getByLabelText('Text')).toBeRequired();
    expect(screen.getByTestId('goal-reached-hint').textContent).toContain('{{step.<stepId>.matchedImageId}}');
    expect(screen.getByTestId('goal-reached-hint').textContent).toContain('{{parameterName}}');
    expect(screen.getByRole('alert')).toHaveTextContent('The text is required.');
  });

  it('writes the text as the message of the payload', () => {
    const onChange = jest.fn();
    render(<GoalReachedFields action={createDefaultGoalReachedAction()} onChange={onChange} idPrefix="g" />);
    fireEvent.change(screen.getByLabelText('Text'), { target: { value: 'Found {{account}}' } });
    const next = onChange.mock.calls[0][0] as SequencePrimitiveActionPayload;
    expect(next).toMatchObject({ type: 'goal-reached', payload: { message: 'Found {{account}}' } });
  });

  it('limits the text to 1000 characters and shows the count', () => {
    render(<GoalReachedFields action={withText('abc')} onChange={jest.fn()} idPrefix="g" />);
    expect(screen.getByLabelText('Text')).toHaveAttribute('maxlength', '1000');
    expect(screen.getByTestId('goal-reached-counter')).toHaveTextContent('3 / 1000');
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('is used by the primitive action form', () => {
    render(<PrimitiveActionFields action={withText('x')} onChange={jest.fn()} scope={[]} idPrefix="p" />);
    expect(screen.getByTestId('goal-reached-fields')).toBeInTheDocument();
  });
});

describe('goal-reached step summary and validation', () => {
  const step = (text: string) => ({
    stepId: 'goal',
    stepType: 'Action',
    actionType: 'primitive',
    primitiveAction: withText(text),
  });

  it('shows the title Goal reached and the text', () => {
    const summary = summarizeSequenceStep(step('Found it') as never, new Map());
    expect(summary.title).toBe('Goal reached');
    expect(summary.detail).toBe('Found it');
    expect(summary.icon).toBe('flag');
  });

  it('blocks a blank text and a text of more than 1000 characters', () => {
    expect(validatePerStepConditions([step('') as never])).toEqual([
      "Step 'goal' goal-reached requires a non-empty 'message'.",
    ]);
    expect(validatePerStepConditions([step('x'.repeat(1001)) as never])).toEqual([
      "Step 'goal' goal-reached 'message' must be at most 1000 characters.",
    ]);
    expect(validatePerStepConditions([step('Found it') as never])).toEqual([]);
  });
});
