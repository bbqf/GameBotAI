import React from 'react';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { QueuesPage } from '../QueuesPage';
import { listQueues, getQueue, updateQueue } from '../../services/queues';
import { listSequences } from '../../services/sequences';
import { openDetail, openSettings } from '../../testUtils/queuesPage';

jest.mock('../../services/queues');
jest.mock('../../services/sequences');
jest.mock('../../services/queueTemplates');
jest.mock('../../services/useAdbDevices', () => ({
  useAdbDevices: () => ({ devices: [{ serial: 'emu-1' }], loading: false, error: undefined, refresh: () => {} }),
}));

const listQueuesMock = listQueues as jest.MockedFunction<typeof listQueues>;
const getQueueMock = getQueue as jest.MockedFunction<typeof getQueue>;
const updateQueueMock = updateQueue as jest.MockedFunction<typeof updateQueue>;
const listSequencesMock = listSequences as jest.MockedFunction<typeof listSequences>;

const detail = () => ({
  id: 'q1', name: 'Daily', emulatorSerial: 'emu-9', cycleExecution: false, status: 'Stopped', entryCount: 1,
  entries: [{ entryId: 'e1', sequenceId: 'seq-a', sequenceName: 'A', stale: false }],
});

beforeEach(() => {
  jest.resetAllMocks();
  listQueuesMock.mockResolvedValue([{ id: 'q1', name: 'Daily', emulatorSerial: 'emu-9', cycleExecution: false, status: 'Stopped', entryCount: 1 }] as any);
  listSequencesMock.mockResolvedValue([] as any);
  getQueueMock.mockResolvedValue(detail() as any);
  updateQueueMock.mockResolvedValue({} as any);
});

const openEdit = async () => {
  render(<QueuesPage />);
  await openSettings();
};

const follows = (a: Node, b: Node) =>
  Boolean(a.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING);

describe('QueuesPage detail page layout (feature 210)', () => {
  it('shows the header with the state chip, Settings, Start, and the menu, and the cards of the two columns', async () => {
    render(<QueuesPage />);
    await openDetail();

    expect(screen.getByRole('button', { name: 'Back' })).toBeInTheDocument();
    expect(screen.getByRole('status', { name: 'Status: Stopped' })).toBeInTheDocument();
    const settings = screen.getByRole('button', { name: 'Settings' });
    const start = screen.getByRole('button', { name: 'Start' });
    expect(follows(settings, start)).toBe(true);
    expect(screen.getByRole('button', { name: 'More actions for Daily' })).toBeInTheDocument();
    const sequences = screen.getByRole('region', { name: 'Sequences' });
    const summary = screen.getByRole('region', { name: 'Queue' });
    const templates = screen.getByRole('region', { name: 'Queue templates' });
    expect(follows(sequences, summary)).toBe(true);
    expect(follows(summary, templates)).toBe(true);
    // The old inline form and the old titles are gone.
    expect(screen.queryByText('Edit Queue')).not.toBeInTheDocument();
    expect(screen.queryByText('← Back to list')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Name *')).not.toBeInTheDocument();
  });

  it('Back shows the list again', async () => {
    render(<QueuesPage />);
    await openDetail();
    fireEvent.click(screen.getByRole('button', { name: 'Back' }));
    expect(await screen.findByRole('heading', { name: 'Queues', level: 2 })).toBeInTheDocument();
  });
});

describe('QueuesPage settings page layout', () => {
  it('renders the settings controls in this order: name, emulator, cycle, then Cancel and Save in the footer', async () => {
    await openEdit();
    const name = screen.getByLabelText('Name *');
    const emulator = screen.getByLabelText('Emulator *');
    const cycle = screen.getByRole('switch', { name: 'Cycle execution' });
    const cancel = screen.getByRole('button', { name: 'Cancel' });
    const save = screen.getByRole('button', { name: 'Save' });

    expect(follows(name, emulator)).toBe(true);
    expect(follows(emulator, cycle)).toBe(true);
    expect(follows(cycle, cancel)).toBe(true);
    // Save is last.
    expect(follows(cancel, save)).toBe(true);
    // The template and the sequences are on the detail page.
    expect(screen.queryByRole('region', { name: 'Queue templates' })).not.toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Sequences' })).not.toBeInTheDocument();
  });

  it('shows the emulator read-only with no "cannot be changed" hint', async () => {
    await openEdit();
    const emulator = screen.getByLabelText('Emulator *') as HTMLInputElement;
    expect(emulator).toBeDisabled();
    expect(emulator).toHaveValue('emu-9');
    expect(screen.queryByText(/bound emulator cannot be changed/i)).not.toBeInTheDocument();
  });

  it('Save commits only name + cycle execution', async () => {
    await openEdit();
    fireEvent.change(screen.getByLabelText('Name *'), { target: { value: 'Daily Renamed' } });
    fireEvent.click(screen.getByRole('switch', { name: 'Cycle execution' }));
    fireEvent.click(screen.getByText('Save'));
    await waitFor(() =>
      expect(updateQueueMock).toHaveBeenCalledWith('q1', { name: 'Daily Renamed', cycleExecution: true, emulatorInstanceName: null, emulatorInstanceIndex: null, resumeOnServiceStart: false, smartScheduling: false, smartSchedulingWindowMinutes: 15 })
    );
  });

  it('Cancel closes the settings page and shows the detail page', async () => {
    await openEdit();
    fireEvent.click(screen.getByText('Cancel'));
    expect(await screen.findByRole('heading', { name: 'Daily', level: 2 })).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Settings · Daily' })).not.toBeInTheDocument();
  });
});

describe('QueuesPage overview table columns (US3)', () => {
  it('does not render a Sequences or Emulator column, but keeps Name/Cycle/Status/Activity/Actions', async () => {
    render(<QueuesPage />);
    await screen.findByText('Daily');

    expect(screen.queryByRole('columnheader', { name: 'Sequences' })).not.toBeInTheDocument();
    expect(screen.queryByRole('columnheader', { name: 'Emulator' })).not.toBeInTheDocument();
    ['Name', 'Cycle', 'Status', 'Activity', 'Actions'].forEach((header) => {
      expect(screen.getByRole('columnheader', { name: header })).toBeInTheDocument();
    });
  });

  it('keeps the row actions working with the Sequences column removed', async () => {
    render(<QueuesPage />);
    await screen.findByText('Daily');

    // A stopped queue shows the icons Start, Stop (off), and Edit, and a menu with Duplicate and Delete.
    expect(screen.getByRole('button', { name: 'Start Daily' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Stop Daily' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Edit Daily' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'More actions for Daily' }));
    expect(screen.getByRole('menuitem', { name: 'Duplicate' })).toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'Delete' })).toBeInTheDocument();
  });
});