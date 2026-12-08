import React from 'react';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { ExecutionLogsPage } from '../ExecutionLogs';
import { mockViewport } from '../../testUtils/viewport';
import { mockStandardApi, renderVerbose } from '../../testUtils/executionLogsTestHelpers';
import { listExecutionLogs, listStandardLogs } from '../../services/executionLogsApi';

jest.mock('../../services/executionLogsApi');

const listExecutionLogsMock = listExecutionLogs as jest.MockedFunction<typeof listExecutionLogs>;

const createListItem = (id: string, name: string, status: string) => ({
  id,
  timestampUtc: '2026-03-02T11:57:00.000Z',
  executionType: 'command' as const,
  finalStatus: status as 'running' | 'success' | 'failure',
  childCount: 0,
  objectRef: {
    objectType: 'command',
    objectId: id,
    displayNameSnapshot: name
  },
  summary: `${name} ${status}`
});

describe('ExecutionLogsPage layout', () => {
  beforeEach(() => {
    jest.resetAllMocks();
    listExecutionLogsMock.mockResolvedValue({
      items: [createListItem('id-1', 'Alpha Command', 'success')],
      nextPageToken: undefined
    });
    jest.spyOn(console, 'error').mockImplementation(() => undefined);
  });

  afterEach(() => {
    jest.restoreAllMocks();
  });

  it('renders a single full-width grid with no separate detail panel at any width', async () => {
    const { container } = renderVerbose();

    expect(await screen.findByText('Alpha Command')).toBeInTheDocument();
    expect(screen.getByLabelText('Execution logs list')).toBeInTheDocument();
    // No detail panel and no phone drill-down "back to list" affordance.
    expect(screen.queryByLabelText('Execution log detail')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /back to list/i })).not.toBeInTheDocument();
    // The grid lives inside a horizontally scrollable container.
    expect(container.querySelector('.execution-logs-scroll')).not.toBeNull();
  });

  it('preserves filter and timestamp-mode state without a separate detail screen', async () => {
    renderVerbose();

    await waitFor(() => expect(listExecutionLogsMock).toHaveBeenCalled());
    fireEvent.change(screen.getByLabelText('Filter by name'), { target: { value: 'alpha' } });
    fireEvent.change(screen.getByLabelText('Time'), { target: { value: 'relative' } });

    await waitFor(() => expect(screen.getByDisplayValue('alpha')).toBeInTheDocument());
    await waitFor(() => expect(screen.getByText('Alpha Command')).toBeInTheDocument());

    // Clicking a row does not navigate away or open a panel; filter/sort state persists.
    fireEvent.click(screen.getByText('Alpha Command'));
    expect(screen.queryByRole('button', { name: /back to list/i })).not.toBeInTheDocument();
    expect(screen.getByDisplayValue('alpha')).toBeInTheDocument();
    expect(screen.getByText(/ago/)).toBeInTheDocument();
    await waitFor(() => expect(listExecutionLogsMock).toHaveBeenLastCalledWith(expect.objectContaining({
      filterObjectName: 'alpha'
    })));
  });
});

describe('ExecutionLogsPage phone layout (feature 228)', () => {
  beforeEach(() => {
    jest.resetAllMocks();
    mockStandardApi(false);
    (listStandardLogs as jest.Mock).mockResolvedValue({
      items: [{
        id: 'run-1', queueId: 'q1', queueName: 'Farm', sequenceId: 's1', sequenceName: 'Collect rewards',
        startedAtUtc: '2026-12-08T10:00:00Z', endedAtUtc: '2026-12-08T10:00:42Z', result: 'failure', goalReached: false,
        message: 'Image was not found.', origin: null, hasVerboseEntry: true, verboseRootId: 'root-1'
      }],
      nextCursor: null
    });
  });

  it('shows the checkbox and the standard log cards, with no tabs, no Verbose tab, and no Details link', async () => {
    const viewport = mockViewport(375, 812);
    try {
      render(<ExecutionLogsPage />);

      expect(await screen.findByText('Collect rewards')).toBeInTheDocument();
      expect(screen.getByRole('checkbox', { name: 'Verbose log' })).toBeInTheDocument();
      expect(screen.getByText('Image was not found.')).toBeInTheDocument();
      expect(screen.getByText('42 s')).toBeInTheDocument();
      expect(screen.queryByRole('tablist')).toBeNull();
      expect(screen.queryByRole('tab', { name: 'Verbose' })).toBeNull();
      expect(screen.queryByRole('button', { name: 'Details' })).toBeNull();
      expect(screen.queryByText('Use a larger screen for this area.')).toBeNull();
      expect(listExecutionLogs).not.toHaveBeenCalled();
    } finally {
      viewport.restore();
    }
  });
});
