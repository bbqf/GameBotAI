import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { QueuesPage } from '../../../pages/QueuesPage';
import { PhoneQueuesView } from '../PhoneQueuesView';
import { filterQueues } from '../queueFilter';
import * as queuesApi from '../../../services/queues';
import * as sequencesApi from '../../../services/sequences';

/** The filter bar of the Queues list (mockup 1, rule L-filter). */

jest.mock('../../../services/queues');
jest.mock('../../../services/sequences');
jest.mock('../../../services/queueTemplates');
jest.mock('../../../services/useAdbDevices', () => ({
  useAdbDevices: () => ({ devices: [], loading: false, error: undefined, refresh: () => {} }),
}));

const queuesMock = queuesApi as jest.Mocked<typeof queuesApi>;
const sequencesMock = sequencesApi as jest.Mocked<typeof sequencesApi>;

const queue = (over: Partial<queuesApi.QueueDto> = {}): queuesApi.QueueDto => ({
  id: 'q1', name: 'Daily rewards', emulatorSerial: 'emu-1', cycleExecution: false, pauseWhenIdle: false,
  idleThresholdSeconds: 30, status: 'Stopped', entryCount: 1, linkedTemplateId: null, linkedGameId: null, linkedGameName: null,
  ...over,
});

const QUEUES = [
  queue(),
  queue({ id: 'q2', name: 'Farm gold', status: 'Running', operatorPause: 'none' }),
  queue({ id: 'q3', name: 'Arena loop', status: 'Running', operatorPause: 'paused' }),
  queue({ id: 'q4', name: 'Guild check-in', status: 'Running', operatorPause: 'pausing' }),
];

beforeEach(() => {
  jest.resetAllMocks();
  queuesMock.listQueues.mockResolvedValue(QUEUES);
  queuesMock.getQueueMonitor.mockResolvedValue(undefined as unknown as queuesApi.QueueMonitorDto);
  sequencesMock.listSequences.mockResolvedValue([]);
});

describe('filterQueues', () => {
  it('finds the text in the name and ignores the case', () => {
    expect(filterQueues(QUEUES, '  FARM ').map((q) => q.id)).toEqual(['q2']);
  });

  it('shows all queues when the filters are empty', () => {
    expect(filterQueues(QUEUES, '', '')).toHaveLength(4);
  });

  it('uses the state of the status chip, so Paused also finds a pausing queue', () => {
    expect(filterQueues(QUEUES, '', 'running').map((q) => q.id)).toEqual(['q2']);
    expect(filterQueues(QUEUES, '', 'paused').map((q) => q.id)).toEqual(['q3', 'q4']);
    expect(filterQueues(QUEUES, '', 'stopped').map((q) => q.id)).toEqual(['q1']);
  });

  it('splits the running queues into Running and Idle by the monitor (feature 239)', () => {
    const monitors = { q2: { hasDueWork: false, current: null } as unknown as queuesApi.QueueMonitorDto };

    expect(filterQueues(QUEUES, '', 'idle', monitors).map((q) => q.id)).toEqual(['q2']);
    expect(filterQueues(QUEUES, '', 'running', monitors)).toEqual([]);
  });

  it('applies the name and the status together', () => {
    expect(filterQueues(QUEUES, 'arena', 'stopped')).toEqual([]);
    expect(filterQueues(QUEUES, 'arena', 'paused').map((q) => q.id)).toEqual(['q3']);
  });
});

const rowNames = (table: HTMLElement) =>
  within(table).getAllByRole('row').slice(1).map((r) => within(r).getAllByRole('cell')[0].textContent);

describe('QueuesPage filter bar', () => {
  it('shows the name filter and the Status select under the header', async () => {
    render(<QueuesPage />);
    const table = await screen.findByRole('table', { name: 'Queues table' });
    const bar = document.querySelector('.ui-filter-bar') as HTMLElement;
    expect(bar).not.toBeNull();
    expect(within(bar).getByRole('searchbox', { name: 'Filter by name' })).toHaveAttribute('placeholder', 'Filter by name');
    const status = within(bar).getByRole('combobox', { name: 'Status' });
    expect(within(status).getAllByRole('option').map((o) => o.textContent)).toEqual(['All statuses', 'Running', 'Idle', 'Paused', 'Stopped']);
    // The bar is before the list, not in the table headers.
    expect(bar.compareDocumentPosition(table) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(rowNames(table)).toHaveLength(4);
  });

  it('shows only the rows that agree with the name and the status', async () => {
    render(<QueuesPage />);
    const table = await screen.findByRole('table', { name: 'Queues table' });
    fireEvent.change(screen.getByRole('combobox', { name: 'Status' }), { target: { value: 'paused' } });
    await waitFor(() => expect(rowNames(table)).toEqual(['Arena loop', 'Guild check-in']));
    fireEvent.change(screen.getByRole('searchbox', { name: 'Filter by name' }), { target: { value: 'guild' } });
    await waitFor(() => expect(rowNames(table)).toEqual(['Guild check-in']));
  });

  it('shows an empty state when no queue agrees with the filters', async () => {
    render(<QueuesPage />);
    await screen.findByRole('table', { name: 'Queues table' });
    fireEvent.change(screen.getByRole('searchbox', { name: 'Filter by name' }), { target: { value: 'nothing like this' } });
    expect(await screen.findByText('No queues agree with the filters.')).toBeInTheDocument();
  });

  it('shows no filter bar when there are no queues', async () => {
    queuesMock.listQueues.mockResolvedValue([]);
    render(<QueuesPage />);
    expect(await screen.findByText('No queues found.')).toBeInTheDocument();
    expect(document.querySelector('.ui-filter-bar')).toBeNull();
  });
});

describe('PhoneQueuesView filter', () => {
  it('has only the name filter, and the list shows the rows that agree with it', async () => {
    render(<PhoneQueuesView />);
    await screen.findByTestId('queue-card-q1');
    const bar = document.querySelector('.ui-filter-bar--phone') as HTMLElement;
    expect(within(bar).getByRole('searchbox', { name: 'Filter by name' })).toBeInTheDocument();
    expect(within(bar).queryByRole('combobox')).toBeNull();
    fireEvent.change(within(bar).getByRole('searchbox'), { target: { value: 'gold' } });
    expect(screen.getByTestId('queue-card-q2')).toBeInTheDocument();
    expect(screen.queryByTestId('queue-card-q1')).toBeNull();
  });

  it('shows a hint when no queue agrees with the filter', async () => {
    render(<PhoneQueuesView />);
    await screen.findByTestId('queue-card-q1');
    fireEvent.change(screen.getByRole('searchbox', { name: 'Filter by name' }), { target: { value: 'zzz' } });
    expect(screen.getByText('No queues agree with the filter.')).toBeInTheDocument();
    expect(screen.queryByTestId('queue-card-q1')).toBeNull();
  });
});
