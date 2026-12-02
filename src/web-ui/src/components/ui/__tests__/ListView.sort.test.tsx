import React from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import { ListView } from '../ListView';
import type { ListColumn } from '../types';

type Row = { id: string; a: string; b: string };
const rows: Row[] = [{ id: '1', a: 'x', b: 'y' }];
const columns: ListColumn<Row>[] = [
  { id: 'a', header: 'A', width: 100, sortKey: 'a', render: (r) => r.a },
  { id: 'b', header: 'B', width: 100, sortKey: 'b', render: (r) => r.b },
  { id: 'c', header: 'C', width: 'flex', render: () => 'c' }
];

describe('ListView sort headers', () => {
  it('shows a button for a column with a sort key and plain text for the others', () => {
    render(<ListView mode="desktop" ariaLabel="t" columns={columns} rows={rows} getRowKey={(r) => r.id} sort={{ key: 'a', direction: 'asc' }} onSortChange={() => undefined} />);
    expect(screen.getByRole('button', { name: 'A' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'B' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'C' })).toBeNull();
  });

  it('sets aria-sort on the headers', () => {
    render(<ListView mode="desktop" ariaLabel="t" columns={columns} rows={rows} getRowKey={(r) => r.id} sort={{ key: 'a', direction: 'desc' }} onSortChange={() => undefined} />);
    const headers = screen.getAllByRole('columnheader');
    expect(headers[0]).toHaveAttribute('aria-sort', 'descending');
    expect(headers[1]).toHaveAttribute('aria-sort', 'none');
    expect(headers[2]).not.toHaveAttribute('aria-sort');
  });

  it('calls onSortChange with the key', () => {
    const onSortChange = jest.fn();
    render(<ListView mode="desktop" ariaLabel="t" columns={columns} rows={rows} getRowKey={(r) => r.id} sort={{ key: 'a', direction: 'asc' }} onSortChange={onSortChange} />);
    fireEvent.click(screen.getByRole('button', { name: 'B' }));
    expect(onSortChange).toHaveBeenCalledWith('b');
  });

  it('shows plain headers with no sort prop', () => {
    render(<ListView mode="desktop" ariaLabel="t" columns={columns} rows={rows} getRowKey={(r) => r.id} />);
    expect(screen.queryByRole('button')).toBeNull();
    expect(screen.getAllByRole('columnheader')[0]).not.toHaveAttribute('aria-sort');
  });
});
