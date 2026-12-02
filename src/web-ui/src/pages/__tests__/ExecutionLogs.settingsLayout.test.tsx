import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { ExecutionLogsPage } from '../ExecutionLogs';
import { getExecutionSubtree, listExecutionLogs } from '../../services/executionLogsApi';

jest.mock('../../services/executionLogsApi');

const listMock = listExecutionLogs as jest.MockedFunction<typeof listExecutionLogs>;
const subtreeMock = getExecutionSubtree as jest.MockedFunction<typeof getExecutionSubtree>;

const item = (id: string, name: string, finalStatus: string, childCount = 0, summary = `${name} ${finalStatus}`) => ({
  id,
  timestampUtc: '2026-11-29T10:00:00.000Z',
  executionType: 'sequence' as const,
  finalStatus: finalStatus as 'running' | 'success' | 'failure',
  childCount,
  objectRef: { objectType: 'sequence', objectId: id, displayNameSnapshot: name },
  summary
});

describe('Execution logs layout (feature 212)', () => {
  beforeEach(() => {
    jest.resetAllMocks();
    listMock.mockResolvedValue({
      items: [item('a', 'Done run', 'success'), item('b', 'Failed run', 'failure', 1, 'The run failed at step 2.'), item('c', 'Live run', 'running')],
      nextPageToken: undefined
    });
    subtreeMock.mockResolvedValue({
      executionId: 'b',
      finalStatus: 'failure',
      root: {
        nodeKind: 'sequence',
        executionId: 'b',
        order: 0,
        label: 'Failed run',
        status: 'failure',
        children: [{ nodeKind: 'tap', order: 1, label: 'Tap target', status: 'failure', children: [] }]
      }
    });
  });

  it('shows one header with Refresh and one filter bar with named controls', async () => {
    const { container } = render(<ExecutionLogsPage />);
    await screen.findByText('Done run');

    expect(container.querySelectorAll('.ui-page-header').length).toBe(1);
    const bar = container.querySelector('.ui-filter-bar') as HTMLElement;
    expect(bar).not.toBeNull();
    for (const name of ['Filter by name', 'Status', 'Origin', 'Filter by time', 'Time']) {
      expect(within(bar).getByLabelText(name)).toBeInTheDocument();
    }
    expect(screen.getByRole('button', { name: 'Refresh' })).toBeInTheDocument();
    expect(container.querySelector('[class^="btn"], [class*=" btn"]')).toBeNull();
  });

  it('reloads the list on Refresh', async () => {
    render(<ExecutionLogsPage />);
    await screen.findByText('Done run');
    fireEvent.click(screen.getByRole('button', { name: 'Refresh' }));
    await waitFor(() => expect(listMock).toHaveBeenCalledTimes(2));
  });

  it('shows a chip with the status text on each run', async () => {
    render(<ExecutionLogsPage />);
    await screen.findByText('Done run');

    expect(within(screen.getByText('Done run').closest('tr') as HTMLElement).getByText('Done')).toBeInTheDocument();
    expect(within(screen.getByText('Failed run').closest('tr') as HTMLElement).getByText('Failed')).toBeInTheDocument();
    expect(within(screen.getByText('Live run').closest('tr') as HTMLElement).getByText('Running')).toBeInTheDocument();
  });

  it('sends failure when the Status select is Failed', async () => {
    render(<ExecutionLogsPage />);
    await screen.findByText('Done run');

    fireEvent.change(screen.getByLabelText('Status'), { target: { value: 'failure' } });

    await waitFor(() => expect(listMock).toHaveBeenLastCalledWith(expect.objectContaining({ filterStatus: 'failure' })));
    expect(Array.from((screen.getByLabelText('Status') as HTMLSelectElement).options).map((o) => o.text)).toEqual(['All', 'Running', 'Done', 'Failed', 'Goal reached']);
  });

  it('shows no expand button for a run with no steps', async () => {
    render(<ExecutionLogsPage />);
    await screen.findByText('Done run');

    expect(within(screen.getByText('Done run').closest('tr') as HTMLElement).queryByRole('button')).toBeNull();
    const failed = within(screen.getByText('Failed run').closest('tr') as HTMLElement).getByRole('button', { name: 'Expand sub-elements' });
    expect(failed).toHaveAttribute('aria-expanded', 'false');
    fireEvent.click(failed);
    expect(await screen.findByText('Tap target')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Collapse sub-elements' })).toHaveAttribute('aria-expanded', 'true');
  });

  it('marks the result of a failed run with the danger class and indents the steps', async () => {
    render(<ExecutionLogsPage />);
    await screen.findByText('Failed run');
    expect(screen.getByText('The run failed at step 2.')).toHaveClass('execution-logs-cell-info--failed');
    expect(screen.getByText('Done run success')).not.toHaveClass('execution-logs-cell-info--failed');

    fireEvent.click(within(screen.getByText('Failed run').closest('tr') as HTMLElement).getByRole('button', { name: 'Expand sub-elements' }));
    const step = (await screen.findByText('Tap target')).closest('tr') as HTMLElement;
    expect(step).toHaveAttribute('data-depth', '1');
    expect((screen.getByText('Failed run').closest('tr') as HTMLElement)).toHaveAttribute('data-depth', '0');
    expect((await screen.findByText('Tap target')).style.paddingLeft).toBe('40px');
    expect(screen.getByText('Failed run').style.paddingLeft).toBe('16px');
  });

  it('shows the type as a word with a capital first letter', async () => {
    render(<ExecutionLogsPage />);
    await screen.findByText('Done run');
    expect(within(screen.getByText('Done run').closest('tr') as HTMLElement).getByText('Sequence')).toBeInTheDocument();
  });
});
