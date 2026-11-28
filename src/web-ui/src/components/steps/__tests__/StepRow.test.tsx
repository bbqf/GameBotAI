import React from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import { StepRow, stepMenu } from '../StepRow';
import { StepAddRow, StepBlock } from '../StepBlock';

const baseProps = () => ({
  id: 's1',
  number: '2.1',
  kind: 'action' as const,
  icon: 'play' as const,
  title: 'Open mail',
  detail: 'If image logo is visible',
  onEdit: jest.fn(),
  onDuplicate: jest.fn(),
  menu: stepMenu({ canUp: true, canDown: true, onUp: jest.fn(), onDown: jest.fn(), onDelete: jest.fn() }),
});

describe('StepRow', () => {
  it('shows the number, the icon box with the kind class, the title, and the detail', () => {
    const { container } = render(<StepRow {...baseProps()} kind="loop" icon="loop" />);
    const row = screen.getByTestId('step-row');
    expect(row).toHaveClass('step-row--loop');
    expect(row).toHaveTextContent('2.1');
    expect(screen.getByText('Open mail')).toHaveAttribute('title', 'Open mail');
    expect(screen.getByText('If image logo is visible')).toHaveAttribute('title', 'If image logo is visible');
    expect(container.querySelector('.step-row__icon svg')).not.toBeNull();
  });

  it('has the three buttons with the title in their names and no other button', () => {
    render(<StepRow {...baseProps()} />);
    const names = screen.getAllByRole('button').map((b) => b.getAttribute('aria-label'));
    expect(names).toEqual(['Edit Open mail', 'Duplicate Open mail', 'More actions for Open mail']);
  });

  it('calls onEdit and onDuplicate', () => {
    const props = baseProps();
    render(<StepRow {...props} />);
    fireEvent.click(screen.getByRole('button', { name: 'Edit Open mail' }));
    fireEvent.click(screen.getByRole('button', { name: 'Duplicate Open mail' }));
    expect(props.onEdit).toHaveBeenCalledTimes(1);
    expect(props.onDuplicate).toHaveBeenCalledTimes(1);
  });

  it('has the menu items Move up, Move down, and Delete (last)', () => {
    render(<StepRow {...baseProps()} />);
    fireEvent.click(screen.getByRole('button', { name: 'More actions for Open mail' }));
    const items = screen.getAllByRole('menuitem').map((i) => i.textContent);
    expect(items).toEqual(['Move up', 'Move down', 'Delete']);
    expect(screen.getByRole('menuitem', { name: 'Delete' })).toHaveClass('ui-menu__item--danger');
  });

  it('turns Move up and Move down off at the ends', () => {
    const props = { ...baseProps(), menu: stepMenu({ canUp: false, canDown: false, onUp: jest.fn(), onDown: jest.fn(), onDelete: jest.fn() }) };
    render(<StepRow {...props} />);
    fireEvent.click(screen.getByRole('button', { name: 'More actions for Open mail' }));
    expect(screen.getByRole('menuitem', { name: 'Move up' })).toHaveAttribute('aria-disabled', 'true');
    expect(screen.getByRole('menuitem', { name: 'Move down' })).toHaveAttribute('aria-disabled', 'true');
  });

  it('puts extra items between Move down and Delete', () => {
    const menu = stepMenu({
      canUp: true, canDown: true, onUp: jest.fn(), onDown: jest.fn(), onDelete: jest.fn(),
      extra: [{ id: 'add-else', label: 'Add else', icon: 'add', onSelect: jest.fn() }],
    });
    expect(menu.map((a) => a.label)).toEqual(['Move up', 'Move down', 'Add else', 'Delete']);
  });

  it('adds the selected class', () => {
    render(<StepRow {...baseProps()} selected />);
    expect(screen.getByTestId('step-row')).toHaveClass('step-row--selected');
  });

  it('turns the buttons off when disabled and turns Edit off with editDisabled', () => {
    const { rerender } = render(<StepRow {...baseProps()} disabled />);
    expect(screen.getByRole('button', { name: 'Edit Open mail' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Duplicate Open mail' })).toBeDisabled();
    rerender(<StepRow {...baseProps()} editDisabled />);
    expect(screen.getByRole('button', { name: 'Edit Open mail' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Duplicate Open mail' })).not.toBeDisabled();
  });

  it('shows the drag handle in the first place', () => {
    render(<StepRow {...baseProps()} dragHandle={<span data-testid="handle" />} />);
    expect(screen.getByTestId('step-row').firstElementChild).toContainElement(screen.getByTestId('handle'));
  });

  it('shows no detail line when there is no detail', () => {
    const { container } = render(<StepRow {...baseProps()} detail={undefined} />);
    expect(container.querySelector('.step-row__detail')).toBeNull();
  });
});

describe('StepBlock', () => {
  it('has the kind class, the header, and the children container', () => {
    render(
      <StepBlock kind="if" testId="if-block" header={<div data-testid="header" />}>
        <div data-testid="child" />
      </StepBlock>
    );
    const block = screen.getByTestId('if-block');
    expect(block).toHaveClass('step-block', 'step-block--if');
    expect(block.firstElementChild).toBe(screen.getByTestId('header'));
    expect(block.querySelector('.step-block__children')).toContainElement(screen.getByTestId('child'));
  });

  it('shows an add row with a label and buttons', () => {
    render(<StepAddRow label="Add step to loop"><button type="button">Add step</button></StepAddRow>);
    expect(screen.getByText('Add step to loop')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Add step' })).toBeInTheDocument();
  });
});
