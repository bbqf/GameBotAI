import React from 'react';
import { render, screen, fireEvent } from '@testing-library/react';
import { SortableSequenceStepList } from '../SortableSequenceStepList';
import type { StepListItem } from '../steps/stepListTypes';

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

const makeItems = (): StepListItem[] => [
  { id: '1', number: '1', kind: 'action', icon: 'play', title: 'Step 1', menu: [], onEdit: jest.fn(), onDuplicate: jest.fn() },
  { id: '2', number: '2', kind: 'action', icon: 'tap', title: 'Step 2', detail: 'desc', menu: [], onEdit: jest.fn(), onDuplicate: jest.fn() },
  {
    id: '3', number: '3', kind: 'loop', icon: 'loop', title: 'Step 3', menu: [], onEdit: jest.fn(), onDuplicate: jest.fn(),
    renderBlock: (header) => <div data-testid="block-3">{header}<span data-testid="child-3">child</span></div>,
  },
];

describe('SortableSequenceStepList', () => {
  it('renders the title of each item', () => {
    render(<SortableSequenceStepList items={makeItems()} />);
    expect(screen.getByText('Step 1')).toBeInTheDocument();
    expect(screen.getByText('Step 2')).toBeInTheDocument();
    expect(screen.getByText('Step 3')).toBeInTheDocument();
  });

  it('renders the number and the detail of an item', () => {
    render(<SortableSequenceStepList items={makeItems()} />);
    expect(screen.getByText('desc')).toBeInTheDocument();
    const rows = screen.getAllByTestId('step-row');
    expect(rows[1]).toHaveTextContent('2');
  });

  it('wraps the row of a block item with renderBlock', () => {
    render(<SortableSequenceStepList items={makeItems()} />);
    const block = screen.getByTestId('block-3');
    expect(block).toContainElement(screen.getByText('Step 3'));
    expect(screen.getByTestId('child-3')).toBeInTheDocument();
  });

  it('shows the empty state message when the list is empty', () => {
    render(<SortableSequenceStepList items={[]} emptyMessage="Nothing here" />);
    expect(screen.getByText('Nothing here')).toBeInTheDocument();
  });

  it('calls onEdit and onDuplicate of the item whose button is selected', () => {
    const items = makeItems();
    render(<SortableSequenceStepList items={items} />);
    fireEvent.click(screen.getByRole('button', { name: 'Edit Step 2' }));
    fireEvent.click(screen.getByRole('button', { name: 'Duplicate Step 1' }));
    expect(items[1].onEdit).toHaveBeenCalledTimes(1);
    expect(items[0].onDuplicate).toHaveBeenCalledTimes(1);
    expect(items[0].onEdit).not.toHaveBeenCalled();
  });

  it('has the three icon buttons in each row and no text button', () => {
    render(<SortableSequenceStepList items={makeItems()} />);
    for (const title of ['Step 1', 'Step 2', 'Step 3']) {
      expect(screen.getByRole('button', { name: `Edit ${title}` })).toBeInTheDocument();
      expect(screen.getByRole('button', { name: `Duplicate ${title}` })).toBeInTheDocument();
      expect(screen.getByRole('button', { name: `More actions for ${title}` })).toBeInTheDocument();
    }
    expect(screen.queryByText('Delete')).toBeNull();
    expect(screen.queryByText('Edit')).toBeNull();
  });

  it('the row buttons are disabled when the disabled prop is true', () => {
    render(<SortableSequenceStepList items={makeItems()} disabled />);
    expect(screen.getByRole('button', { name: 'Edit Step 1' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Duplicate Step 1' })).toBeDisabled();
  });

  it('Edit is off for an item with editDisabled', () => {
    const items = makeItems();
    items[0] = { ...items[0], editDisabled: true };
    render(<SortableSequenceStepList items={items} />);
    expect(screen.getByRole('button', { name: 'Edit Step 1' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Edit Step 2' })).not.toBeDisabled();
  });

  it('marks the selected item', () => {
    const items = makeItems();
    items[1] = { ...items[1], selected: true };
    render(<SortableSequenceStepList items={items} />);
    expect(screen.getAllByTestId('step-row')[1]).toHaveClass('step-row--selected');
  });

  it('renders a drag handle for each item', () => {
    render(<SortableSequenceStepList items={makeItems()} />);
    expect(screen.getAllByLabelText('Drag to reorder')).toHaveLength(3);
  });
});
