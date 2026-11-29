import React from 'react';
import { render, screen, fireEvent } from '@testing-library/react';
import { LoopBlockHeader } from '../LoopBlockHeader';
import { BreakConditionFields } from '../BreakConditionFields';
import { LoopBlock } from '../LoopBlock';
import type { LoopStepEntry, StepEntry } from '../../../types/stepEntry';
import type { StepTreeActions } from '../StepChildList';
import { summarizeEntry } from '../../steps/sequenceStepSummary';
import { ConditionStepsContext } from '../conditionSteps';

// LoopBlock now uses SortableContext and SortableStepItem (dnd-kit).
// Mock dnd-kit to avoid needing a full DndContext in unit tests.
jest.mock('@dnd-kit/sortable', () => ({
  SortableContext: ({ children }: { children: React.ReactNode }) => <>{children}</>,
  verticalListSortingStrategy: {},
  useSortable: () => ({
    attributes: {},
    listeners: {},
    setNodeRef: jest.fn(),
    transform: null,
    transition: undefined,
    isDragging: false,
  }),
}));

jest.mock('@dnd-kit/utilities', () => ({
  CSS: { Translate: { toString: () => '' }, Transform: { toString: () => '' } },
}));

jest.mock('../../images/ImageSelectorDropdown', () => ({
  ImageSelectorDropdown: ({ id, label, value, onChange, disabled, 'data-testid': testId }: {
    id?: string; label?: string; value: string; onChange: (v: string) => void; disabled?: boolean;
    'data-testid'?: string;
  }) => (
    <>
      {label && <label htmlFor={id}>{label}</label>}
      <input id={id} data-testid={testId} value={value} disabled={disabled} onChange={(e) => onChange(e.target.value)} />
    </>
  ),
}));

const commandLookup = new Map([['cmd-a', 'Command A'], ['cmd-b', 'Command B']]);

const makeActions = (overrides: Partial<StepTreeActions> = {}): StepTreeActions => ({
  numbers: new Map(),
  selectedId: null,
  summarize: (entry: StepEntry) => summarizeEntry(entry, commandLookup),
  onEdit: jest.fn(),
  onDuplicate: jest.fn(),
  onMove: jest.fn(),
  onDelete: jest.fn(),
  onAddElse: jest.fn(),
  onRemoveElse: jest.fn(),
  onAddChild: jest.fn(),
  ...overrides,
});

describe('LoopBlockHeader', () => {
  it('renders count loop header with editable count input', () => {
    render(<LoopBlockHeader loopType="count" count={10} />);
    expect(screen.queryByTestId('loop-type-badge')).not.toBeInTheDocument();
    const input = screen.getByLabelText('Repeat count') as HTMLInputElement;
    expect(input).toBe(screen.getByTestId('loop-count-input'));
    expect(input.value).toBe('10');
    expect(screen.getByText('The loop runs its steps this number of times.')).toBeInTheDocument();
    expect(screen.queryByText('\u00d7')).not.toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Limit' })).not.toBeInTheDocument();
    // A count loop is bounded by its count: no separate Max field and no {{iteration}} hint.
    expect(screen.queryByTestId('loop-iteration-hint')).not.toBeInTheDocument();
    expect(screen.queryByTestId('loop-max-iterations')).not.toBeInTheDocument();
  });

  it('fires onCountChange when count input is changed', () => {
    const onCountChange = jest.fn();
    render(<LoopBlockHeader loopType="count" count={3} onCountChange={onCountChange} />);
    fireEvent.change(screen.getByTestId('loop-count-input'), { target: { value: '7' } });
    expect(onCountChange).toHaveBeenCalledWith(7);
  });

  it('renders while loop header with condition type selector', () => {
    render(
      <LoopBlockHeader
        loopType="while"
        condition={{ type: 'imageVisible', imageId: 'my-img', minSimilarity: null }}
      />
    );
    expect(screen.queryByTestId('loop-type-badge')).not.toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Condition' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Limit' })).toBeInTheDocument();
    expect(screen.getByText('The loop runs while the condition is false.')).toBeInTheDocument();
    expect(screen.getByTestId('loop-condition-type')).toHaveValue('imageVisible');
    expect(screen.getByTestId('loop-condition-imageId')).toHaveValue('my-img');
    expect(screen.queryByTestId('loop-iteration-hint')).not.toBeInTheDocument();
  });

  it('renders repeatUntil loop header without iteration hint', () => {
    render(
      <LoopBlockHeader
        loopType="repeatUntil"
        condition={{ type: 'imageVisible', imageId: 'done', minSimilarity: null }}
      />
    );
    expect(screen.queryByTestId('loop-type-badge')).not.toBeInTheDocument();
    expect(screen.getByText('The loop stops when the condition is false.')).toBeInTheDocument();
    expect(screen.queryByTestId('loop-iteration-hint')).not.toBeInTheDocument();
  });

  it('renders editable max iterations input for while/repeat-until loops', () => {
    const onMaxChange = jest.fn();
    render(<LoopBlockHeader loopType="repeatUntil" condition={{ type: 'imageVisible', imageId: '', minSimilarity: null }} maxIterations={100} onMaxIterationsChange={onMaxChange} />);
    const input = screen.getByLabelText('Maximum repeats') as HTMLInputElement;
    expect(input).toBe(screen.getByTestId('loop-max-iterations'));
    expect(input.value).toBe('100');
    fireEvent.change(input, { target: { value: '50' } });
    expect(onMaxChange).toHaveBeenCalledWith(50);
  });

  it('renders commandOutcome condition fields for while loop', () => {
    render(
      <LoopBlockHeader
        loopType="while"
        condition={{ type: 'commandOutcome', stepRef: 'step-1', expectedState: 'success' }}
      />
    );
    expect(screen.getByLabelText('Step')).toHaveValue('step-1');
    expect(screen.getByRole('radio', { name: 'Success' })).toHaveAttribute('aria-checked', 'true');
  });

  it('fires onConditionChange when switching condition type', () => {
    const onConditionChange = jest.fn();
    render(
      <LoopBlockHeader
        loopType="while"
        condition={{ type: 'imageVisible', imageId: 'x', minSimilarity: null }}
        onConditionChange={onConditionChange}
      />
    );
    fireEvent.change(screen.getByTestId('loop-condition-type'), { target: { value: 'commandOutcome' } });
    expect(onConditionChange).toHaveBeenCalledWith(
      expect.objectContaining({ type: 'commandOutcome' })
    );
  });

  it('fires onConditionChange when editing imageId', () => {
    const onConditionChange = jest.fn();
    render(
      <LoopBlockHeader
        loopType="while"
        condition={{ type: 'imageVisible', imageId: '', minSimilarity: null }}
        onConditionChange={onConditionChange}
      />
    );
    fireEvent.change(screen.getByTestId('loop-condition-imageId'), { target: { value: 'new-img' } });
    expect(onConditionChange).toHaveBeenCalledWith(
      expect.objectContaining({ type: 'imageVisible', imageId: 'new-img' })
    );
  });

  it('clears max iterations when input is emptied', () => {
    const onMaxChange = jest.fn();
    render(<LoopBlockHeader loopType="repeatUntil" condition={{ type: 'imageVisible', imageId: '', minSimilarity: null }} maxIterations={100} onMaxIterationsChange={onMaxChange} />);
    fireEvent.change(screen.getByTestId('loop-max-iterations'), { target: { value: '' } });
    expect(onMaxChange).toHaveBeenCalledWith(undefined);
  });

  it('shows empty max input when maxIterations is not set', () => {
    render(<LoopBlockHeader loopType="repeatUntil" condition={{ type: 'imageVisible', imageId: '', minSimilarity: null }} />);
    const input = screen.getByTestId('loop-max-iterations') as HTMLInputElement;
    expect(input.value).toBe('');
    expect(input).toHaveAttribute('placeholder', 'No maximum');
  });

  it('sets the continue-at-the-maximum switch for while/repeat-until loops', () => {
    const onExitChange = jest.fn();
    render(
      <LoopBlockHeader
        loopType="while"
        condition={{ type: 'imageVisible', imageId: '', minSimilarity: null }}
        maxIterations={4}
        onExitOnMaxIterationsChange={onExitChange}
      />
    );
    const toggle = screen.getByRole('switch', { name: 'Continue at the maximum' });
    expect(toggle).toBe(screen.getByTestId('loop-exit-on-max'));
    expect(toggle).toHaveAttribute('aria-checked', 'false');
    expect(screen.getByText('The loop stops and the sequence continues. When off, the step fails.')).toBeInTheDocument();
    fireEvent.click(toggle);
    expect(onExitChange).toHaveBeenCalledWith(true);
  });

  it('shows no old texts in the loop panel', () => {
    render(<LoopBlockHeader loopType="while" condition={{ type: 'imageVisible', imageId: '', minSimilarity: null }} />);
    expect(screen.queryByText(/Max:/)).not.toBeInTheDocument();
    expect(screen.queryByText(/Give up at Max/)).not.toBeInTheDocument();
    expect(screen.queryByPlaceholderText('\u221e')).not.toBeInTheDocument();
  });

  it('hides the continue-at-the-maximum switch for a count loop', () => {
    render(<LoopBlockHeader loopType="count" count={3} />);
    expect(screen.queryByTestId('loop-exit-on-max')).not.toBeInTheDocument();
  });
});

describe('BreakConditionFields', () => {
  it('renders unconditional break with Always selected and no badge', () => {
    const onChange = jest.fn();
    render(<BreakConditionFields breakCondition={undefined} onChange={onChange} />);
    const group = screen.getByRole('radiogroup', { name: 'Stop the loop' });
    expect(group).toBe(screen.getByTestId('always-break-toggle'));
    expect(screen.getByRole('radio', { name: 'Always' })).toHaveAttribute('aria-checked', 'true');
    expect(screen.getByRole('radio', { name: 'When a condition is true' })).toHaveAttribute('aria-checked', 'false');
    expect(screen.queryByTestId('break-condition-editor')).not.toBeInTheDocument();
    expect(screen.queryByText('Break')).not.toBeInTheDocument();
  });

  it('choosing "When a condition is true" fires onChange with the default condition', () => {
    const onChange = jest.fn();
    render(<BreakConditionFields breakCondition={undefined} onChange={onChange} />);
    fireEvent.click(screen.getByRole('radio', { name: 'When a condition is true' }));
    expect(onChange).toHaveBeenCalledWith(
      expect.objectContaining({ type: 'imageVisible' })
    );
  });

  it('choosing Always fires onChange with undefined', () => {
    const onChange = jest.fn();
    render(
      <BreakConditionFields
        breakCondition={{ type: 'imageVisible', imageId: 'x', minSimilarity: null }}
        onChange={onChange}
       
      />
    );
    expect(screen.getByTestId('break-condition-editor')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('radio', { name: 'Always' }));
    expect(onChange).toHaveBeenCalledWith(undefined);
  });

  it('lists only the three break condition types', () => {
    render(
      <BreakConditionFields breakCondition={{ type: 'imageVisible', imageId: '', minSimilarity: null }} onChange={jest.fn()} />
    );
    const select = screen.getByTestId('break-type') as HTMLSelectElement;
    expect(Array.from(select.options).map((o) => o.textContent)).toEqual([
      'Image shows', 'Result of a step', 'Result of a command step',
    ]);
  });

  it('shows the NOT switch with no help text', () => {
    const onChange = jest.fn();
    render(
      <BreakConditionFields breakCondition={{ type: 'imageVisible', imageId: '', minSimilarity: null }} onChange={onChange} />
    );
    fireEvent.click(screen.getByRole('switch', { name: 'Invert the condition (NOT)' }));
    expect(onChange).toHaveBeenCalledWith({ type: 'imageVisible', imageId: '', minSimilarity: null, negate: true });
    expect(screen.queryByText(/runs when the condition is false/)).not.toBeInTheDocument();
  });

  it('renders commandOutcome condition fields when condition is commandOutcome', () => {
    const onChange = jest.fn();
    render(
      <BreakConditionFields
        breakCondition={{ type: 'commandOutcome', stepRef: 'step-2', expectedState: 'failed' }}
        onChange={onChange}
       
      />
    );
    expect(screen.getByTestId('break-condition-editor')).toBeInTheDocument();
    expect(screen.getByTestId('break-stepRef')).toHaveValue('step-2');
    expect(screen.getByRole('radio', { name: 'Failed' })).toHaveAttribute('aria-checked', 'true');
  });

  it('changing condition type to imageVisible resets fields', () => {
    const onChange = jest.fn();
    render(
      <BreakConditionFields
        breakCondition={{ type: 'commandOutcome', stepRef: 'step-2', expectedState: 'failed' }}
        onChange={onChange}
       
      />
    );
    fireEvent.change(screen.getByTestId('break-type'), { target: { value: 'imageVisible' } });
    expect(onChange).toHaveBeenCalledWith({ type: 'imageVisible', imageId: '', minSimilarity: null });
  });

  it('editing imageId fires onChange', () => {
    const onChange = jest.fn();
    render(
      <BreakConditionFields
        breakCondition={{ type: 'imageVisible', imageId: '', minSimilarity: null }}
        onChange={onChange}
       
      />
    );
    fireEvent.change(screen.getByTestId('break-imageId'), { target: { value: 'img-abc' } });
    expect(onChange).toHaveBeenCalledWith({ type: 'imageVisible', imageId: 'img-abc', minSimilarity: null });
  });

  it('editing step ref fires onChange', () => {
    const onChange = jest.fn();
    render(
      <ConditionStepsContext.Provider value={[{ value: 'step-5', label: 'Step 1 - Tap' }]}>
        <BreakConditionFields
          breakCondition={{ type: 'commandOutcome', stepRef: '', expectedState: 'success' }}
          onChange={onChange}
        />
      </ConditionStepsContext.Provider>
    );
    fireEvent.change(screen.getByTestId('break-stepRef'), { target: { value: 'step-5' } });
    expect(onChange).toHaveBeenCalledWith({ type: 'commandOutcome', stepRef: 'step-5', expectedState: 'success' });
  });

  it('changing expected state fires onChange', () => {
    const onChange = jest.fn();
    render(
      <BreakConditionFields
        breakCondition={{ type: 'commandOutcome', stepRef: 'step-1', expectedState: 'success' }}
        onChange={onChange}
       
      />
    );
    fireEvent.click(screen.getByRole('radio', { name: 'Skipped' }));
    expect(onChange).toHaveBeenCalledWith({ type: 'commandOutcome', stepRef: 'step-1', expectedState: 'skipped' });
  });
});

describe('LoopBlock', () => {
  const baseLoop: LoopStepEntry = {
    type: 'Loop',
    id: 'loop-1',
    stepId: 'loop-1',
    loopType: 'count',
    count: 3,
    body: [],
  };
  const action = (id: string, commandId: string): StepEntry => ({
    type: 'Action', id, stepId: id, commandId, conditionType: 'none', imageId: '', minSimilarity: '', outcomeStepRef: '', expectedState: 'success',
  });
  const header = <div data-testid="block-header">Header row</div>;

  it('renders the block with the header row and the empty text', () => {
    render(<LoopBlock loop={baseLoop} header={header} actions={makeActions()} />);
    expect(screen.getByTestId('loop-block')).toHaveClass('step-block--loop');
    expect(screen.getByTestId('block-header')).toBeInTheDocument();
    expect(screen.getByTestId('loop-body-empty')).toHaveTextContent('No body steps yet.');
    expect(screen.getByText('Add step to loop')).toBeInTheDocument();
  });

  it('renders each child as a step row with its number and summary', () => {
    const loop: LoopStepEntry = { ...baseLoop, body: [action('a1', 'cmd-a'), { type: 'Break', id: 'brk-1', stepId: 'brk-1', breakCondition: undefined }] };
    const numbers = new Map([['a1', '2.1'], ['brk-1', '2.2']]);
    render(<LoopBlock loop={loop} header={header} actions={makeActions({ numbers })} />);
    const rows = screen.getAllByTestId('step-row');
    expect(rows).toHaveLength(2);
    expect(rows[0]).toHaveTextContent('2.1');
    expect(rows[0]).toHaveTextContent('Command A');
    expect(rows[1]).toHaveTextContent('2.2');
    expect(rows[1]).toHaveTextContent('Break');
    expect(screen.getAllByTestId('loop-body-step')).toHaveLength(2);
  });

  it('has the three add buttons that ask the page to add a child', () => {
    const onAddChild = jest.fn();
    render(<LoopBlock loop={baseLoop} header={header} actions={makeActions({ onAddChild })} />);
    fireEvent.click(screen.getByTestId('add-body-step'));
    fireEvent.click(screen.getByTestId('add-break-step'));
    fireEvent.click(screen.getByTestId('add-if-step'));
    expect(onAddChild.mock.calls).toEqual([
      ['loop-1', 'body', 'action'],
      ['loop-1', 'body', 'break'],
      ['loop-1', 'body', 'if'],
    ]);
    expect(screen.getByTestId('add-body-step')).toHaveTextContent('Add step');
    expect(screen.getByTestId('add-break-step')).toHaveTextContent('Add break');
    expect(screen.getByTestId('add-if-step')).toHaveTextContent('Add if');
  });

  it('calls the row actions with the id of the child', () => {
    const actions = makeActions();
    const loop: LoopStepEntry = { ...baseLoop, body: [action('a1', 'cmd-a'), action('a2', 'cmd-b')] };
    render(<LoopBlock loop={loop} header={header} actions={actions} />);
    fireEvent.click(screen.getByRole('button', { name: 'Edit Command B' }));
    fireEvent.click(screen.getByRole('button', { name: 'Duplicate Command A' }));
    expect(actions.onEdit).toHaveBeenCalledWith('a2');
    expect(actions.onDuplicate).toHaveBeenCalledWith('a1');

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Command A' }));
    expect(screen.getByRole('menuitem', { name: 'Move up' })).toHaveAttribute('aria-disabled', 'true');
    fireEvent.click(screen.getByRole('menuitem', { name: 'Move down' }));
    expect(actions.onMove).toHaveBeenCalledWith('a1', 1);

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Command B' }));
    expect(screen.getByRole('menuitem', { name: 'Move down' })).toHaveAttribute('aria-disabled', 'true');
    fireEvent.click(screen.getByRole('menuitem', { name: 'Delete' }));
    expect(actions.onDelete).toHaveBeenCalledWith('a2');
  });

  it('marks the selected child row', () => {
    const loop: LoopStepEntry = { ...baseLoop, body: [action('a1', 'cmd-a'), action('a2', 'cmd-b')] };
    render(<LoopBlock loop={loop} header={header} actions={makeActions({ selectedId: 'a2' })} />);
    const rows = screen.getAllByTestId('step-row');
    expect(rows[0]).not.toHaveClass('step-row--selected');
    expect(rows[1]).toHaveClass('step-row--selected');
  });

  it('has no inline editor fields and no text buttons in the rows', () => {
    const loop: LoopStepEntry = { ...baseLoop, body: [action('a1', 'cmd-a')] };
    render(<LoopBlock loop={loop} header={header} actions={makeActions()} />);
    expect(screen.queryByTestId('loop-body-command-select')).not.toBeInTheDocument();
    expect(screen.queryByTestId('loop-remove')).not.toBeInTheDocument();
    expect(screen.queryByText('Delete')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Move up')).not.toBeInTheDocument();
  });

  it('applies loop-block--drop-invalid class when isDropInvalid is true', () => {
    render(<LoopBlock loop={baseLoop} header={header} actions={makeActions({ isDropInvalid: true })} />);
    expect(screen.getByTestId('loop-body')).toHaveClass('loop-block--drop-invalid');
  });

  it('does not apply loop-block--drop-invalid class when isDropInvalid is false', () => {
    render(<LoopBlock loop={baseLoop} header={header} actions={makeActions({ isDropInvalid: false })} />);
    expect(screen.getByTestId('loop-body')).not.toHaveClass('loop-block--drop-invalid');
  });

  it('disables the add buttons and the row buttons when disabled', () => {
    const loop: LoopStepEntry = { ...baseLoop, body: [action('a1', 'cmd-a')] };
    render(<LoopBlock loop={loop} header={header} actions={makeActions({ disabled: true })} />);
    expect(screen.getByTestId('add-body-step')).toBeDisabled();
    expect(screen.getByTestId('add-break-step')).toBeDisabled();
    expect(screen.getByTestId('add-if-step')).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Edit Command A' })).toBeDisabled();
  });

  it('shows an if child as a nested if block with the break button in its branches', () => {
    const loop: LoopStepEntry = {
      ...baseLoop,
      body: [{ type: 'If', id: 'if-1', stepId: 'if-1', condition: { type: 'imageVisible', imageId: 'x', minSimilarity: null }, body: [action('t1', 'cmd-a')] }],
    };
    render(<LoopBlock loop={loop} header={header} actions={makeActions({ numbers: new Map([['if-1', '1.1'], ['t1', '1.1.1']]) })} />);
    expect(screen.getByTestId('if-block')).toHaveClass('step-block--if');
    expect(screen.getByText('If image x is visible')).toBeInTheDocument();
    expect(screen.getByText('1.1.1')).toBeInTheDocument();
    expect(screen.getByTestId('if-then-add-break')).toBeInTheDocument();
  });
});
