import React from 'react';
import { fireEvent, render, screen, within } from '@testing-library/react';
import { SideNav } from '../SideNav';

const groups = [
  { id: 'g1', title: 'First group', items: [{ id: 'a', label: 'Alpha' }, { id: 'b', label: 'Beta' }] },
  { id: 'g2', title: 'Second group', items: [{ id: 'c', label: 'Gamma' }] }
];

describe('SideNav (feature 234)', () => {
  it('shows the group headings and one tab for each item', () => {
    render(<SideNav ariaLabel="Test Navigation" groups={groups} active="b" onSelect={jest.fn()} />);
    const nav = screen.getByRole('navigation', { name: 'Test Navigation' });
    expect(within(nav).getByText('First group')).toBeInTheDocument();
    expect(within(nav).getByText('Second group')).toBeInTheDocument();
    expect(within(nav).getAllByRole('tab').map((t) => t.textContent)).toEqual(['Alpha', 'Beta', 'Gamma']);
    expect(within(nav).getByRole('tab', { name: 'Beta' })).toHaveAttribute('aria-selected', 'true');
    expect(within(nav).getByRole('tab', { name: 'Alpha' })).toHaveAttribute('aria-selected', 'false');
  });

  it('calls onSelect on a click, also on the active item', () => {
    const onSelect = jest.fn();
    render(<SideNav ariaLabel="Test Navigation" groups={groups} active="a" onSelect={onSelect} />);
    fireEvent.click(screen.getByRole('tab', { name: 'Gamma' }));
    expect(onSelect).toHaveBeenLastCalledWith('c');
    fireEvent.click(screen.getByRole('tab', { name: 'Alpha' }));
    expect(onSelect).toHaveBeenLastCalledWith('a');
  });

  it('moves the focus with the arrow keys across the groups', () => {
    render(<SideNav ariaLabel="Test Navigation" groups={groups} active="a" onSelect={jest.fn()} />);
    const alpha = screen.getByRole('tab', { name: 'Alpha' });
    alpha.focus();
    fireEvent.keyDown(alpha, { key: 'ArrowDown' });
    expect(screen.getByRole('tab', { name: 'Beta' })).toHaveFocus();
    fireEvent.keyDown(screen.getByRole('tab', { name: 'Beta' }), { key: 'ArrowDown' });
    expect(screen.getByRole('tab', { name: 'Gamma' })).toHaveFocus();
    fireEvent.keyDown(screen.getByRole('tab', { name: 'Gamma' }), { key: 'ArrowDown' });
    expect(alpha).toHaveFocus();
    fireEvent.keyDown(alpha, { key: 'End' });
    expect(screen.getByRole('tab', { name: 'Gamma' })).toHaveFocus();
  });
});
