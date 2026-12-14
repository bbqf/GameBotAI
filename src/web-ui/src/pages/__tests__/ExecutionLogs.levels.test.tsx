import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { ExecutionLogsPage } from '../ExecutionLogs';
import {
  StandardLogEntryDto,
  getExecutionLog,
  getExecutionLogSettings,
  getExecutionSubtree,
  listExecutionLogs,
  listStandardLogs,
  setExecutionLogSettings
} from '../../services/executionLogsApi';

jest.mock('../../services/executionLogsApi');

const listStandardLogsMock = listStandardLogs as jest.MockedFunction<typeof listStandardLogs>;
const listExecutionLogsMock = listExecutionLogs as jest.MockedFunction<typeof listExecutionLogs>;
const getSettingsMock = getExecutionLogSettings as jest.MockedFunction<typeof getExecutionLogSettings>;
const setSettingsMock = setExecutionLogSettings as jest.MockedFunction<typeof setExecutionLogSettings>;
const getSubtreeMock = getExecutionSubtree as jest.MockedFunction<typeof getExecutionSubtree>;
const getLogMock = getExecutionLog as jest.MockedFunction<typeof getExecutionLog>;

const standardEntry = (overrides: Partial<StandardLogEntryDto>): StandardLogEntryDto => ({
  id: 'run-1',
  queueId: 'q1',
  queueName: 'Farm',
  sequenceId: 's1',
  sequenceName: 'Collect rewards',
  startedAtUtc: '2026-12-08T10:00:00Z',
  endedAtUtc: '2026-12-08T10:00:42Z',
  result: 'success',
  goalReached: false,
  message: null,
  origin: null,
  hasVerboseEntry: false,
  verboseRootId: null,
  ...overrides
});

const verboseRoot = (id: string, name: string) => ({
  id,
  timestampUtc: '2026-12-08T09:00:00Z',
  executionType: 'queue',
  finalStatus: 'success' as const,
  childCount: 1,
  objectRef: { objectType: 'queue', objectId: 'q1', displayNameSnapshot: name },
  summary: `${name} done`
});

describe('ExecutionLogsPage levels', () => {
  beforeEach(() => {
    jest.resetAllMocks();
    listStandardLogsMock.mockResolvedValue({ items: [], nextCursor: null });
    listExecutionLogsMock.mockResolvedValue({ items: [], nextPageToken: undefined });
    getSettingsMock.mockResolvedValue({ verboseEnabled: false, updatedAtUtc: null });
  });

  it('selects the Standard tab at the start and shows the groups and the rows', async () => {
    listStandardLogsMock.mockResolvedValue({
      items: [
        standardEntry({ id: 'a' }),
        standardEntry({ id: 'b', sequenceName: 'Fight boss', result: 'failure', message: 'Image was not found.' }),
        standardEntry({ id: 'c', queueId: null, queueName: null, sequenceName: 'Direct one' })
      ],
      nextCursor: null
    });

    render(<ExecutionLogsPage />);

    expect(screen.getByRole('tab', { name: 'Standard' })).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('tab', { name: 'Verbose' })).toHaveAttribute('aria-selected', 'false');
    expect(await screen.findByText('Collect rewards')).toBeInTheDocument();
    expect(screen.getByText('Farm · 2 runs · 1 failed')).toBeInTheDocument();
    expect(screen.getByText('Direct runs · 1 run')).toBeInTheDocument();
    expect(screen.getByText('Image was not found.')).toBeInTheDocument();
  });

  it('shows "No error message" for a failed run with no message and the empty text for no runs', async () => {
    listStandardLogsMock.mockResolvedValueOnce({ items: [standardEntry({ result: 'failure', message: null })], nextCursor: null });
    const { unmount } = render(<ExecutionLogsPage />);
    expect(await screen.findByText('No error message')).toBeInTheDocument();
    unmount();

    render(<ExecutionLogsPage />);
    expect(await screen.findByText('No runs found for the current filters.')).toBeInTheDocument();
  });

  it('lists the game installs with the Kind filter and shows the risk acceptance text', async () => {
    render(<ExecutionLogsPage />);
    await screen.findByText('No runs found for the current filters.');
    expect(listStandardLogsMock).toHaveBeenLastCalledWith(expect.objectContaining({ kind: 'sequence' }));

    listStandardLogsMock.mockResolvedValue({
      items: [standardEntry({
        id: 'install-1', kind: 'install', queueId: null, queueName: null, sequenceId: null, sequenceName: null,
        message: 'Puzzles on emulator-5554 (apkPure): installed 7.0.315; risk accepted by anna, check missing'
      })],
      nextCursor: null
    });
    fireEvent.change(screen.getByRole('combobox', { name: 'Kind' }), { target: { value: 'install' } });

    await waitFor(() => expect(listStandardLogsMock).toHaveBeenLastCalledWith(expect.objectContaining({ kind: 'install' })));
    expect(await screen.findByText(/risk accepted by anna/)).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Kind' })).toBeInTheDocument();
    expect(screen.getByRole('cell', { name: 'Install' })).toBeInTheDocument();

    listStandardLogsMock.mockResolvedValue({ items: [], nextCursor: null });
    fireEvent.click(screen.getByRole('button', { name: 'Refresh' }));
    expect(await screen.findByText('No game installs found for the current filters.')).toBeInTheDocument();
  });

  it('loads more runs with the cursor', async () => {
    listStandardLogsMock
      .mockResolvedValueOnce({ items: [standardEntry({ id: 'a', sequenceName: 'First run' })], nextCursor: '1' })
      .mockResolvedValueOnce({ items: [standardEntry({ id: 'b', sequenceName: 'Second run', startedAtUtc: '2026-12-08T09:00:00Z' })], nextCursor: null });

    render(<ExecutionLogsPage />);
    fireEvent.click(await screen.findByRole('button', { name: 'Load more' }));

    expect(await screen.findByText('Second run')).toBeInTheDocument();
    expect(screen.getByText('First run')).toBeInTheDocument();
    expect(listStandardLogsMock).toHaveBeenLastCalledWith(expect.objectContaining({ cursor: '1' }));
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Load more' })).not.toBeInTheDocument());
  });

  describe('Verbose log checkbox', () => {
    it('shows the value of the setting and calls the API with the new value on a click', async () => {
      setSettingsMock.mockResolvedValue({ verboseEnabled: true, updatedAtUtc: '2026-12-08T10:00:00Z' });
      render(<ExecutionLogsPage />);

      const checkbox = await screen.findByRole('checkbox', { name: 'Verbose log' });
      await waitFor(() => expect(checkbox).not.toBeDisabled());
      expect(checkbox).not.toBeChecked();
      expect(screen.getByText('Record all details of new runs. This uses more disk space.')).toBeInTheDocument();

      fireEvent.click(checkbox);

      await waitFor(() => expect(setSettingsMock).toHaveBeenCalledWith(true));
      await waitFor(() => expect(checkbox).toBeChecked());
    });

    it('disables the checkbox while the request runs', async () => {
      let resolveRequest: (value: { verboseEnabled: boolean }) => void = () => undefined;
      setSettingsMock.mockReturnValue(new Promise((resolve) => { resolveRequest = resolve; }));
      render(<ExecutionLogsPage />);

      const checkbox = await screen.findByRole('checkbox', { name: 'Verbose log' });
      await waitFor(() => expect(checkbox).not.toBeDisabled());
      fireEvent.click(checkbox);

      await waitFor(() => expect(checkbox).toBeDisabled());
      resolveRequest({ verboseEnabled: true });
      await waitFor(() => expect(checkbox).not.toBeDisabled());
    });

    it('sets the old value back and shows the error text when the request fails', async () => {
      setSettingsMock.mockRejectedValue(new Error('The setting could not be saved.'));
      render(<ExecutionLogsPage />);

      const checkbox = await screen.findByRole('checkbox', { name: 'Verbose log' });
      await waitFor(() => expect(checkbox).not.toBeDisabled());
      fireEvent.click(checkbox);

      expect(await screen.findByText('The setting could not be saved.')).toBeInTheDocument();
      await waitFor(() => expect(checkbox).not.toBeChecked());
    });
  });

  describe('Details link', () => {
    it('shows the link only on a run that has a verbose entry', async () => {
      listStandardLogsMock.mockResolvedValue({
        items: [
          standardEntry({ id: 'with', sequenceName: 'With details', hasVerboseEntry: true, verboseRootId: 'root-1' }),
          standardEntry({ id: 'without', sequenceName: 'Without details', startedAtUtc: '2026-12-08T09:00:00Z' })
        ],
        nextCursor: null
      });

      render(<ExecutionLogsPage />);
      await screen.findByText('With details');

      expect(screen.getAllByRole('button', { name: 'Details' })).toHaveLength(1);
    });

    it('opens the Verbose tab, expands the root, and marks the row of the run', async () => {
      listStandardLogsMock.mockResolvedValue({
        items: [standardEntry({ id: 'seq-1', hasVerboseEntry: true, verboseRootId: 'root-1' })],
        nextCursor: null
      });
      listExecutionLogsMock.mockResolvedValue({ items: [verboseRoot('root-1', 'Farm queue')], nextPageToken: undefined });
      getSubtreeMock.mockResolvedValue({
        executionId: 'root-1',
        finalStatus: 'success',
        root: {
          nodeKind: 'queue', executionId: 'root-1', order: 0, label: 'Farm queue', status: 'success',
          children: [
            { nodeKind: 'sequence', executionId: 'seq-1', order: 1, label: 'Collect rewards', status: 'success', children: [] }
          ]
        }
      });

      render(<ExecutionLogsPage />);
      fireEvent.click(await screen.findByRole('button', { name: 'Details' }));

      expect(screen.getByRole('tab', { name: 'Verbose' })).toHaveAttribute('aria-selected', 'true');
      await waitFor(() => expect(getSubtreeMock).toHaveBeenCalledWith('root-1'));
      const row = (await screen.findByText('Collect rewards')).closest('tr') as HTMLElement;
      await waitFor(() => expect(row).toHaveAttribute('aria-current', 'true'));
      expect(row.className).toContain('execution-logs-row--focus');
    });

    it('reads the root with the single-entry call when the page does not have it', async () => {
      listStandardLogsMock.mockResolvedValue({
        items: [standardEntry({ id: 'seq-1', hasVerboseEntry: true, verboseRootId: 'root-old' })],
        nextCursor: null
      });
      listExecutionLogsMock.mockResolvedValue({ items: [verboseRoot('root-new', 'Newer queue')], nextPageToken: undefined });
      getLogMock.mockResolvedValue(verboseRoot('root-old', 'Older queue') as any);
      getSubtreeMock.mockResolvedValue({
        executionId: 'root-old',
        finalStatus: 'success',
        root: {
          nodeKind: 'queue', executionId: 'root-old', order: 0, label: 'Older queue', status: 'success',
          children: [{ nodeKind: 'sequence', executionId: 'seq-1', order: 1, label: 'Collect rewards', status: 'success', children: [] }]
        }
      });

      render(<ExecutionLogsPage />);
      fireEvent.click(await screen.findByRole('button', { name: 'Details' }));

      await waitFor(() => expect(getLogMock).toHaveBeenCalledWith('root-old'));
      expect(await screen.findByText('Older queue')).toBeInTheDocument();
      const rows = within(screen.getByRole('table', { name: 'Execution logs' })).getAllByRole('row');
      expect(within(rows[1]).getByText('Older queue')).toBeInTheDocument();
    });
  });

  describe('Verbose tab empty state', () => {
    it('tells how to turn the verbose log on when the list is empty and the setting is off', async () => {
      render(<ExecutionLogsPage />);
      await waitFor(() => expect(getSettingsMock).toHaveBeenCalled());
      await waitFor(() => expect(screen.getByRole('checkbox', { name: 'Verbose log' })).not.toBeDisabled());

      fireEvent.click(screen.getByRole('tab', { name: 'Verbose' }));

      expect(await screen.findByText('No verbose log entries. Set the Verbose log checkbox to record all details of new runs.')).toBeInTheDocument();
    });
  });

  describe('shared filter state', () => {
    it('keeps the filters and the time mode when the tab changes, and sends the same values to both lists', async () => {
      render(<ExecutionLogsPage />);
      await waitFor(() => expect(listStandardLogsMock).toHaveBeenCalled());

      fireEvent.change(screen.getByLabelText('Filter by name'), { target: { value: 'farm' } });
      fireEvent.change(screen.getByLabelText('Status'), { target: { value: 'failure' } });
      fireEvent.change(screen.getByLabelText('Origin'), { target: { value: 'step-through' } });
      fireEvent.change(screen.getByLabelText('Filter by time'), { target: { value: '2026' } });
      fireEvent.change(screen.getByLabelText('Time'), { target: { value: 'relative' } });

      await waitFor(() => expect(listStandardLogsMock).toHaveBeenLastCalledWith(expect.objectContaining({
        filterObjectName: 'farm', filterStatus: 'failure', origin: 'step-through', filterTimestamp: '2026'
      })));

      fireEvent.click(screen.getByRole('tab', { name: 'Verbose' }));

      await waitFor(() => expect(listExecutionLogsMock).toHaveBeenLastCalledWith(expect.objectContaining({
        filterObjectName: 'farm', filterStatus: 'failure', origin: 'step-through', filterTimestamp: '2026'
      })));
      expect(screen.getByLabelText('Filter by name')).toHaveValue('farm');
      expect(screen.getByLabelText('Status')).toHaveValue('failure');
      expect(screen.getByLabelText('Origin')).toHaveValue('step-through');
      expect(screen.getByLabelText('Filter by time')).toHaveValue('2026');
      expect(screen.getByLabelText('Time')).toHaveValue('relative');

      fireEvent.change(screen.getByLabelText('Status'), { target: { value: 'success' } });
      fireEvent.click(screen.getByRole('tab', { name: 'Standard' }));

      expect(screen.getByLabelText('Status')).toHaveValue('success');
      await waitFor(() => expect(listStandardLogsMock).toHaveBeenLastCalledWith(expect.objectContaining({
        filterObjectName: 'farm', filterStatus: 'success'
      })));
    });
  });
});
