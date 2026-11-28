import React, { useState } from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import { CheckboxList } from '../CheckboxList';

const items = [
  { id: 'a', label: 'Alpha' },
  { id: 'b', label: 'Beta' },
  { id: 'c', label: 'Gamma' },
];

const Harness: React.FC<{ initial?: string[] }> = ({ initial = [] }) => {
  const [selected, setSelected] = useState<Set<string>>(new Set(initial));
  return <CheckboxList ariaLabel="Commands list" title="Commands" items={items} selected={selected} onChange={setSelected} />;
};

const allBox = () => screen.getByRole('checkbox', { name: 'Select all Commands' }) as HTMLInputElement;

describe('CheckboxList', () => {
  it('shows the title, the select-all row, and the count', () => {
    render(<Harness initial={['a']} />);
    expect(screen.getByText('Commands')).toBeInTheDocument();
    expect(screen.getByText('Select all')).toBeInTheDocument();
    expect(screen.getByText('1 of 3')).toBeInTheDocument();
  });

  it('shows the unchecked state', () => {
    render(<Harness />);
    expect(allBox().checked).toBe(false);
    expect(allBox().indeterminate).toBe(false);
  });

  it('shows the mixed state', () => {
    render(<Harness initial={['a']} />);
    expect(allBox().checked).toBe(false);
    expect(allBox().indeterminate).toBe(true);
  });

  it('shows the checked state', () => {
    render(<Harness initial={['a', 'b', 'c']} />);
    expect(allBox().checked).toBe(true);
    expect(allBox().indeterminate).toBe(false);
  });

  it('selects all, then clears all', () => {
    render(<Harness />);
    fireEvent.click(allBox());
    expect(screen.getByText('3 of 3')).toBeInTheDocument();
    fireEvent.click(allBox());
    expect(screen.getByText('0 of 3')).toBeInTheDocument();
  });

  it('selects all from the mixed state', () => {
    render(<Harness initial={['b']} />);
    fireEvent.click(allBox());
    expect(screen.getByText('3 of 3')).toBeInTheDocument();
  });

  it('toggles an item', () => {
    render(<Harness />);
    const alpha = screen.getByRole('checkbox', { name: 'Alpha' }) as HTMLInputElement;
    fireEvent.click(alpha);
    expect(alpha.checked).toBe(true);
    expect(screen.getByText('1 of 3')).toBeInTheDocument();
    fireEvent.click(alpha);
    expect(alpha.checked).toBe(false);
  });
});
