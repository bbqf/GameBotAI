import React from 'react';
import { render, screen, fireEvent } from '@testing-library/react';
import { IfBlock } from '../IfBlock';
import { IfBlockHeader } from '../IfBlockHeader';
import type { IfStepEntry, StepEntry } from '../../../types/stepEntry';
import type { StepTreeActions } from '../StepChildList';
import { summarizeEntry } from '../../steps/sequenceStepSummary';

// IfBlock uses SortableContext and SortableStepItem (dnd-kit).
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

const makeIfEntry = (overrides?: Partial<IfStepEntry>): IfStepEntry => ({
  type: 'If',
  id: 'if-entry-1',
  stepId: 'if-1',
  condition: { type: 'imageVisible', imageId: 'img-1', minSimilarity: null },
  body: [],
  ...overrides,
});

describe('IfBlockHeader', () => {
  it('renders If badge and the same condition controls as a while loop', () => {
    render(
      <IfBlockHeader condition={{ type: 'imageVisible', imageId: 'my-img', minSimilarity: null }} />
    );
    expect(screen.getByTestId('if-type-badge')).toHaveTextContent('If');
    // Shared ConditionFields: NOT toggle, type select, imageVisible fields.
    expect(screen.getByTestId('if-condition-negate')).toBeInTheDocument();
    expect(screen.getByTestId('if-condition-type')).toHaveValue('imageVisible');
    expect(screen.getByTestId('if-condition-imageId')).toHaveValue('my-img');
    // No Max iterations field on if blocks.
    expect(screen.queryByTestId('loop-max-iterations')).not.toBeInTheDocument();
  });

  it('renders commandOutcome condition fields', () => {
    render(
      <IfBlockHeader condition={{ type: 'commandOutcome', stepRef: 'step-1', expectedState: 'success' }} />
    );
    expect(screen.getByTestId('if-condition-type')).toHaveValue('commandOutcome');
    expect(screen.getByTestId('if-condition-stepRef')).toHaveValue('step-1');
    expect(screen.getByTestId('if-condition-expectedState')).toHaveValue('success');
  });

  it('fires onConditionChange when negate is toggled', () => {
    const onConditionChange = jest.fn();
    render(
      <IfBlockHeader
        condition={{ type: 'imageVisible', imageId: 'img', minSimilarity: null }}
        onConditionChange={onConditionChange}
      />
    );
    fireEvent.click(screen.getByTestId('if-condition-negate'));
    expect(onConditionChange).toHaveBeenCalledWith({ type: 'imageVisible', imageId: 'img', minSimilarity: null, negate: true });
  });
});

describe('IfBlock', () => {
  const header = <div data-testid="block-header">Header row</div>;
  const action = (id: string, commandId: string, stepId: string): StepEntry => ({
    type: 'Action', id, stepId, commandId, conditionType: 'none', imageId: '', minSimilarity: '', outcomeStepRef: '', expectedState: 'success',
  });

  it('renders then area with empty state and no else area by default', () => {
    render(<IfBlock ifEntry={makeIfEntry()} header={header} actions={makeActions()} />);
    expect(screen.getByTestId('if-block')).toHaveClass('step-block--if');
    expect(screen.getByTestId('block-header')).toBeInTheDocument();
    expect(screen.getByTestId('if-then-branch')).toBeInTheDocument();
    expect(screen.getByText('Then')).toBeInTheDocument();
    expect(screen.getByTestId('if-then-empty')).toHaveTextContent('No then steps yet.');
    expect(screen.queryByTestId('if-else-branch')).not.toBeInTheDocument();
    // Add else and Remove else are items of the row menu, not buttons of the block.
    expect(screen.queryByTestId('if-add-else')).not.toBeInTheDocument();
    expect(screen.queryByTestId('if-remove-else')).not.toBeInTheDocument();
  });

  it('asks the page to add a then step and an else step', () => {
    const onAddChild = jest.fn();
    render(<IfBlock ifEntry={makeIfEntry({ elseBody: [] })} header={header} actions={makeActions({ onAddChild })} />);
    expect(screen.getByText('Add step to then')).toBeInTheDocument();
    expect(screen.getByText('Add step to else')).toBeInTheDocument();
    fireEvent.click(screen.getByTestId('if-then-add-step'));
    fireEvent.click(screen.getByTestId('if-else-add-step'));
    expect(onAddChild.mock.calls).toEqual([
      ['if-entry-1', 'then', 'action'],
      ['if-entry-1', 'else', 'action'],
    ]);
  });

  it('shows the else area with its own empty text when the if has an else branch', () => {
    render(<IfBlock ifEntry={makeIfEntry({ elseBody: [] })} header={header} actions={makeActions()} />);
    expect(screen.getByTestId('if-else-branch')).toBeInTheDocument();
    expect(screen.getByText('Else')).toBeInTheDocument();
    expect(screen.getByTestId('if-else-empty')).toHaveTextContent('No else steps yet.');
  });

  it('numbers the else steps after the then steps and shows each summary', () => {
    const entry = makeIfEntry({
      body: [action('t1', 'cmd-a', 'then-step-1')],
      elseBody: [action('e1', 'cmd-b', 'else-step-1')],
    });
    const numbers = new Map([['t1', '2.1'], ['e1', '2.2']]);
    render(<IfBlock ifEntry={entry} header={header} actions={makeActions({ numbers })} />);
    expect(screen.getAllByTestId('if-then-step')).toHaveLength(1);
    expect(screen.getAllByTestId('if-else-step')).toHaveLength(1);
    const rows = screen.getAllByTestId('step-row');
    expect(rows[0]).toHaveTextContent('2.1');
    expect(rows[0]).toHaveTextContent('Command A');
    expect(rows[1]).toHaveTextContent('2.2');
    expect(rows[1]).toHaveTextContent('Command B');
  });

  it('calls the row actions of a branch step', () => {
    const actions = makeActions();
    const entry = makeIfEntry({ body: [action('t1', 'cmd-a', 'then-step-1')] });
    render(<IfBlock ifEntry={entry} header={header} actions={actions} />);
    fireEvent.click(screen.getByRole('button', { name: 'Edit Command A' }));
    expect(actions.onEdit).toHaveBeenCalledWith('t1');
    fireEvent.click(screen.getByRole('button', { name: 'More actions for Command A' }));
    fireEvent.click(screen.getByRole('menuitem', { name: 'Delete' }));
    expect(actions.onDelete).toHaveBeenCalledWith('t1');
  });

  it('has no inline command select in a branch (the select is in the side panel)', () => {
    const entry = makeIfEntry({ body: [action('t1', 'cmd-a', 'then-step-1')] });
    render(<IfBlock ifEntry={entry} header={header} actions={makeActions()} />);
    expect(screen.queryByTestId('if-then-command-select')).not.toBeInTheDocument();
  });

  it('offers Add break in branches only when the if block sits inside a loop body', () => {
    const { rerender } = render(<IfBlock ifEntry={makeIfEntry()} header={header} actions={makeActions()} />);
    expect(screen.queryByTestId('if-then-add-break')).not.toBeInTheDocument();

    rerender(<IfBlock ifEntry={makeIfEntry()} header={header} actions={makeActions()} allowBreakSteps />);
    expect(screen.getByTestId('if-then-add-break')).toBeInTheDocument();
  });

  it('never offers loop or nested if buttons inside branches', () => {
    render(<IfBlock ifEntry={makeIfEntry()} header={header} actions={makeActions()} allowBreakSteps />);
    expect(screen.queryByTestId('add-if-step')).not.toBeInTheDocument();
    expect(screen.queryByTestId('add-loop-step')).not.toBeInTheDocument();
  });

  it('has no Remove If button (Delete is in the row menu)', () => {
    render(<IfBlock ifEntry={makeIfEntry()} header={header} actions={makeActions()} />);
    expect(screen.queryByTestId('if-remove')).not.toBeInTheDocument();
  });
});
