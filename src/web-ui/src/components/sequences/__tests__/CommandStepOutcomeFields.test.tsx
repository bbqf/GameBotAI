import React from 'react';
import { render, screen, fireEvent, within } from '@testing-library/react';
import { ConditionFields } from '../ConditionFields';
import { BreakConditionFields } from '../BreakConditionFields';
import type { SequenceStepCondition } from '../../../types/sequenceFlow';

jest.mock('../../images/ImageSelectorDropdown', () => ({
  ImageSelectorDropdown: ({ value }: { value: string }) => <input data-testid="image" value={value} readOnly />,
}));

const saved: SequenceStepCondition = {
  type: 'commandStepOutcome',
  stepRef: 'send',
  commandStepOrder: 12,
  expectedState: 'skipped_detection_failed',
};

const steps = [
  { value: 'send', label: 'Step 1 · Wait for image: toast' },
  { value: 'other', label: 'Step 2 · Tap' },
];

describe('ConditionFields - commandStepOutcome (feature 167)', () => {
  it('shows the saved values', () => {
    render(<ConditionFields condition={saved} steps={steps} />);
    expect((screen.getByLabelText('Step') as HTMLSelectElement).value).toBe('send');
    expect((screen.getByLabelText('Command step') as HTMLInputElement).value).toBe('12');
    expect(screen.getByRole('radio', { name: 'Not found' })).toHaveAttribute('aria-checked', 'true');
    expect(screen.getByRole('radio', { name: 'Ran' })).toHaveAttribute('aria-checked', 'false');
  });

  it('lists the four states as readable segments with the stored values', () => {
    render(<ConditionFields condition={saved} steps={steps} />);
    const group = screen.getByRole('radiogroup', { name: 'Expected result' });
    expect(group).toBe(screen.getByTestId('loop-condition-expectedState'));
    expect(within(group).getAllByRole('radio').map((r) => r.textContent)).toEqual(['Ran', 'Not found', 'Timed out', 'Found']);
  });

  it('selects no segment when the saved state is empty', () => {
    render(<ConditionFields condition={{ ...saved, expectedState: '' }} steps={steps} />);
    screen.getAllByRole('radio').forEach((radio) => expect(radio).toHaveAttribute('aria-checked', 'false'));
  });

  it('creates an empty condition when the type changes', () => {
    const onChange = jest.fn();
    render(<ConditionFields condition={{ type: 'imageVisible', imageId: 'a' }} onConditionChange={onChange} />);
    fireEvent.change(screen.getByTestId('loop-condition-type'), { target: { value: 'commandStepOutcome' } });
    expect(onChange).toHaveBeenCalledWith({ type: 'commandStepOutcome', stepRef: '', commandStepOrder: 0, expectedState: '' });
  });

  it('sends an order of 0 when the order field is empty', () => {
    const onChange = jest.fn();
    render(<ConditionFields condition={saved} onConditionChange={onChange} />);
    fireEvent.change(screen.getByTestId('loop-condition-commandStepOrder'), { target: { value: '' } });
    expect(onChange).toHaveBeenCalledWith({ ...saved, commandStepOrder: 0 });
  });

  it('sends the chosen state', () => {
    const onChange = jest.fn();
    render(<ConditionFields condition={saved} onConditionChange={onChange} />);
    fireEvent.click(screen.getByRole('radio', { name: 'Found' }));
    expect(onChange).toHaveBeenCalledWith({ ...saved, expectedState: 'image_detected' });
  });

  it('sends the chosen step', () => {
    const onChange = jest.fn();
    render(<ConditionFields condition={saved} steps={steps} onConditionChange={onChange} />);
    fireEvent.change(screen.getByTestId('loop-condition-stepRef'), { target: { value: 'other' } });
    expect(onChange).toHaveBeenCalledWith({ ...saved, stepRef: 'other' });
  });
});

describe('BreakConditionFields - commandStepOutcome (feature 167)', () => {
  it('shows the condition fields of a break step', () => {
    render(<BreakConditionFields breakCondition={saved} onChange={jest.fn()} />);
    expect((screen.getByTestId('break-type') as HTMLSelectElement).value).toBe('commandStepOutcome');
    expect((screen.getByTestId('break-stepRef') as HTMLSelectElement).value).toBe('send');
    expect((screen.getByTestId('break-commandStepOrder') as HTMLInputElement).value).toBe('12');
    expect(screen.getByRole('radio', { name: 'Not found' })).toHaveAttribute('aria-checked', 'true');
  });

  it('creates an empty condition when the type changes', () => {
    const onChange = jest.fn();
    render(<BreakConditionFields breakCondition={{ type: 'imageVisible', imageId: 'a' }} onChange={onChange} />);
    fireEvent.change(screen.getByTestId('break-type'), { target: { value: 'commandStepOutcome' } });
    expect(onChange).toHaveBeenCalledWith({ type: 'commandStepOutcome', stepRef: '', commandStepOrder: 0, expectedState: '' });
  });
});
