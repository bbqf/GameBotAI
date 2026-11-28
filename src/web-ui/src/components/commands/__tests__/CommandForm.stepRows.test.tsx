import React, { useState } from 'react';
import { fireEvent, render, screen, within } from '@testing-library/react';
import { CommandForm, CommandFormValue, StepEntry } from '../CommandForm';
import { answerStepDialog, chooseStepMenuItem, confirmDialogElement } from '../../../testUtils/stepEditor';

jest.mock('@dnd-kit/core', () => {
  const React = jest.requireActual('react');
  return {
    DndContext: ({ children }: { children: React.ReactNode }) => React.createElement(React.Fragment, null, children),
    PointerSensor: class {},
    useSensor: jest.fn(),
    useSensors: jest.fn(() => []),
  };
});

jest.mock('@dnd-kit/sortable', () => ({
  SortableContext: ({ children }: { children: React.ReactNode }) => <>{children}</>,
  verticalListSortingStrategy: {},
  useSortable: () => ({ attributes: {}, listeners: {}, setNodeRef: jest.fn(), transform: null, transition: undefined, isDragging: false }),
  arrayMove: (arr: unknown[], from: number, to: number) => {
    const result = [...arr];
    const [item] = result.splice(from, 1);
    result.splice(to, 0, item);
    return result;
  },
}));

jest.mock('@dnd-kit/utilities', () => ({
  CSS: { Translate: { toString: () => '' }, Transform: { toString: () => '' } },
}));

jest.mock('../../images/ImageSelectorDropdown', () => ({
  ImageSelectorDropdown: ({ value, onChange, label, id }: { value: string; onChange: (v: string) => void; label?: string; id?: string }) => (
    <div>
      {label && <label htmlFor={id ?? 'mock-img'}>{label}</label>}
      <input id={id ?? 'mock-img'} data-testid={`image-input-${id ?? 'default'}`} value={value} onChange={(e) => onChange(e.target.value)} />
    </div>
  ),
}));

const tapStep: StepEntry = {
  id: 'tap-1',
  type: 'PrimitiveTap',
  primitiveTap: { detectionTarget: { referenceImageId: 'img-a', offsetX: '1', offsetY: '2' } },
};

const waitStep: StepEntry = {
  id: 'wait-1',
  type: 'WaitForImage',
  waitForImage: { timeoutMs: '2000', detectionTarget: { referenceImageId: 'img-b', confidence: '0.8' } },
};

const Harness: React.FC<{ initial: CommandFormValue; onValue?: (v: CommandFormValue) => void; stepFieldErrors?: Record<number, Record<string, string>> }> = ({ initial, onValue, stepFieldErrors }) => {
  const [value, setValue] = useState(initial);
  return (
    <CommandForm
      value={value}
      commandOptions={[]}
      stepFieldErrors={stepFieldErrors}
      onChange={(next) => {
        setValue(next);
        onValue?.(next);
      }}
    />
  );
};

const getSelector = () => screen.getByRole('combobox', { name: /action type/i });
const rowTitles = () => screen.getAllByTestId('step-row').map((row) => row.querySelector('.step-row__title')?.textContent);

describe('CommandForm step rows (feature 208)', () => {
  it('shows each step as a row with number, title, detail, and the three buttons', () => {
    render(<Harness initial={{ name: 'C', steps: [tapStep, waitStep] }} />);
    const rows = screen.getAllByTestId('step-row');
    expect(rows).toHaveLength(2);
    expect(rows[0]).toHaveTextContent('1');
    expect(rows[0]).toHaveTextContent('Tap: img-a');
    expect(rows[0]).toHaveTextContent('Offset (1, 2)');
    expect(rows[1]).toHaveTextContent('2');
    expect(rows[1]).toHaveTextContent('Wait for image: img-b');
    for (const title of ['Tap: img-a', 'Wait for image: img-b']) {
      expect(screen.getByRole('button', { name: `Edit ${title}` })).toBeInTheDocument();
      expect(screen.getByRole('button', { name: `Duplicate ${title}` })).toBeInTheDocument();
      expect(screen.getByRole('button', { name: `More actions for ${title}` })).toBeInTheDocument();
    }
    expect(screen.queryByText('Delete')).toBeNull();
  });

  it('Edit opens the tap panel in the side panel and the row is marked', () => {
    render(<Harness initial={{ name: 'C', steps: [tapStep] }} />);
    fireEvent.click(screen.getByRole('button', { name: 'Edit Tap: img-a' }));
    const panel = screen.getByRole('dialog', { name: 'Edit step' });
    expect(panel).toHaveClass('ui-side-panel');
    expect(within(panel).getByTestId('image-input-tap-panel-image')).toHaveValue('img-a');
    expect(screen.getByTestId('step-row')).toHaveClass('step-row--selected');
    expect(document.querySelector('form.command-form')).toHaveClass('command-form--panel-open');
  });

  it('the confirm button of the panel changes the step and closes the panel', () => {
    const onValue = jest.fn();
    render(<Harness initial={{ name: 'C', steps: [tapStep] }} onValue={onValue} />);
    fireEvent.click(screen.getByRole('button', { name: 'Edit Tap: img-a' }));
    fireEvent.change(screen.getByTestId('image-input-tap-panel-image'), { target: { value: 'img-new' } });
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Save' }));
    expect(onValue.mock.calls[0][0].steps[0].primitiveTap.detectionTarget.referenceImageId).toBe('img-new');
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(screen.getByText('Tap: img-new')).toBeInTheDocument();
  });

  it('the cancel button and the close icon close the panel with no change', () => {
    const onValue = jest.fn();
    render(<Harness initial={{ name: 'C', steps: [tapStep] }} onValue={onValue} />);
    fireEvent.click(screen.getByRole('button', { name: 'Edit Tap: img-a' }));
    fireEvent.change(screen.getByTestId('image-input-tap-panel-image'), { target: { value: 'img-new' } });
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('dialog')).toBeNull();

    fireEvent.click(screen.getByRole('button', { name: 'Edit Tap: img-a' }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Close' }));
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(onValue).not.toHaveBeenCalled();
    expect(screen.getByText('Tap: img-a')).toBeInTheDocument();
  });

  it('a choice in Action type opens the panel for a new step; confirm adds it at the end', () => {
    const onValue = jest.fn();
    render(<Harness initial={{ name: 'C', steps: [tapStep] }} onValue={onValue} />);
    fireEvent.change(getSelector(), { target: { value: 'Swipe' } });
    expect(screen.getByRole('dialog', { name: 'New step' })).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText('Start X *'), { target: { value: '1' } });
    fireEvent.change(screen.getByLabelText('Start Y *'), { target: { value: '2' } });
    fireEvent.change(screen.getByLabelText('End X *'), { target: { value: '3' } });
    fireEvent.change(screen.getByLabelText('End Y *'), { target: { value: '4' } });
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Add' }));
    const steps = onValue.mock.calls[0][0].steps as StepEntry[];
    expect(steps).toHaveLength(2);
    expect(steps[1].type).toBe('Swipe');
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(rowTitles()).toEqual(['Tap: img-a', 'Swipe']);
  });

  it('cancel of a new step adds no step', () => {
    const onValue = jest.fn();
    render(<Harness initial={{ name: 'C', steps: [tapStep] }} onValue={onValue} />);
    fireEvent.change(getSelector(), { target: { value: 'Swipe' } });
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cancel' }));
    expect(onValue).not.toHaveBeenCalled();
    expect(rowTitles()).toEqual(['Tap: img-a']);
  });

  it('Duplicate adds a copy with a new id after the step', () => {
    const onValue = jest.fn();
    render(<Harness initial={{ name: 'C', steps: [tapStep, waitStep] }} onValue={onValue} />);
    fireEvent.click(screen.getByRole('button', { name: 'Duplicate Tap: img-a' }));
    const steps = onValue.mock.calls[0][0].steps as StepEntry[];
    expect(steps.map((s) => s.type)).toEqual(['PrimitiveTap', 'PrimitiveTap', 'WaitForImage']);
    expect(steps[1].id).not.toBe(steps[0].id);
    expect(steps[1].primitiveTap).toEqual(steps[0].primitiveTap);
    expect(rowTitles()).toEqual(['Tap: img-a', 'Tap: img-a', 'Wait for image: img-b']);
  });

  it('Move up is off for the first step and Move down changes the order', () => {
    render(<Harness initial={{ name: 'C', steps: [tapStep, waitStep] }} />);
    fireEvent.click(screen.getByRole('button', { name: 'More actions for Tap: img-a' }));
    expect(screen.getByRole('menuitem', { name: 'Move up' })).toHaveAttribute('aria-disabled', 'true');
    fireEvent.click(screen.getByRole('menuitem', { name: 'Move down' }));
    expect(rowTitles()).toEqual(['Wait for image: img-b', 'Tap: img-a']);

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Tap: img-a' }));
    expect(screen.getByRole('menuitem', { name: 'Move down' })).toHaveAttribute('aria-disabled', 'true');
    fireEvent.click(screen.getByRole('menuitem', { name: 'Move up' }));
    expect(rowTitles()).toEqual(['Tap: img-a', 'Wait for image: img-b']);
  });

  it('Delete asks first; Cancel keeps the step; Delete removes it', () => {
    render(<Harness initial={{ name: 'C', steps: [tapStep, waitStep] }} />);
    chooseStepMenuItem('Tap: img-a', 'Delete');
    expect(within(confirmDialogElement()).getByText('Delete Tap: img-a?')).toBeInTheDocument();
    answerStepDialog('Cancel');
    expect(rowTitles()).toEqual(['Tap: img-a', 'Wait for image: img-b']);

    chooseStepMenuItem('Tap: img-a', 'Delete');
    answerStepDialog('Delete');
    expect(rowTitles()).toEqual(['Wait for image: img-b']);
  });

  it('opens the step with a service field message in the side panel (feature 169)', () => {
    render(<Harness initial={{ name: 'C', steps: [tapStep, waitStep] }} stepFieldErrors={{ 1: { 'waitForImage.timeoutMs': 'Bad timeout' } }} />);
    const panel = screen.getByRole('dialog', { name: 'Edit step' });
    expect(within(panel).getByLabelText(/timeout \(ms\)/i)).toBeInTheDocument();
    expect(screen.getAllByTestId('step-row')[1]).toHaveClass('step-row--selected');
  });

  it('shows the empty text when there is no step', () => {
    render(<Harness initial={{ name: 'C', steps: [] }} />);
    expect(screen.getByText('No steps yet. Select an action type above to add steps.')).toBeInTheDocument();
  });
});
