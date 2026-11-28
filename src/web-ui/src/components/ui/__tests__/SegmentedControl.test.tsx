import React from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import { SegmentedControl } from '../SegmentedControl';

const options = [
  { value: 'backup', label: 'Backup' },
  { value: 'restore', label: 'Restore' },
] as const;

const setup = (value: 'backup' | 'restore' = 'backup', disabled = false) => {
  const onChange = jest.fn();
  render(<SegmentedControl ariaLabel="Mode" options={[...options]} value={value} onChange={onChange} disabled={disabled} />);
  return onChange;
};

describe('SegmentedControl', () => {
  it('renders a radio group with its label', () => {
    setup();
    expect(screen.getByRole('radiogroup', { name: 'Mode' })).toBeInTheDocument();
    expect(screen.getAllByRole('radio')).toHaveLength(2);
  });

  it('marks the selected option and gives it the tab stop', () => {
    setup('restore');
    const backup = screen.getByRole('radio', { name: 'Backup' });
    const restore = screen.getByRole('radio', { name: 'Restore' });
    expect(restore).toHaveAttribute('aria-checked', 'true');
    expect(restore).toHaveAttribute('tabindex', '0');
    expect(backup).toHaveAttribute('aria-checked', 'false');
    expect(backup).toHaveAttribute('tabindex', '-1');
  });

  it('calls onChange on a click', () => {
    const onChange = setup();
    fireEvent.click(screen.getByRole('radio', { name: 'Restore' }));
    expect(onChange).toHaveBeenCalledWith('restore');
  });

  it('moves the focus and selects with ArrowRight, with wrap', () => {
    const onChange = setup('restore');
    const restore = screen.getByRole('radio', { name: 'Restore' });
    fireEvent.keyDown(restore, { key: 'ArrowRight' });
    expect(onChange).toHaveBeenCalledWith('backup');
    expect(screen.getByRole('radio', { name: 'Backup' })).toHaveFocus();
  });

  it('moves the focus and selects with ArrowLeft, with wrap', () => {
    const onChange = setup('backup');
    fireEvent.keyDown(screen.getByRole('radio', { name: 'Backup' }), { key: 'ArrowLeft' });
    expect(onChange).toHaveBeenCalledWith('restore');
    expect(screen.getByRole('radio', { name: 'Restore' })).toHaveFocus();
  });

  it('turns off all options when disabled', () => {
    setup('backup', true);
    screen.getAllByRole('radio').forEach((radio) => expect(radio).toBeDisabled());
  });
});
