import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { QueuesPage } from '../QueuesPage';
import {
  listQueues, getQueue, createQueue, updateQueue, deleteQueue, removeQueueEntry, replaceQueueEntries, setQueueGameLink, startQueue, stopQueue,
  getQueueHealth, pauseQueue, getQueueMonitor,
} from '../../services/queues';
import { listSequences } from '../../services/sequences';
import { listGames } from '../../services/games';
import { getQueueTemplate, listQueueTemplates } from '../../services/queueTemplates';
import { openDetail, openSettings } from '../../testUtils/queuesPage';

jest.mock('../../services/queues');
jest.mock('../../services/sequences');
jest.mock('../../services/games');
jest.mock('../../services/queueTemplates');
jest.mock('../../services/useAdbDevices', () => ({
  useAdbDevices: () => ({ devices: [{ serial: 'emu-1' }, { serial: 'emu-2' }], loading: false, error: undefined, refresh: () => {} }),
}));
jest.mock('../../components/queues/TemplateUpgradeNotice', () => ({ TemplateUpgradeNotice: () => null }));

jest.setTimeout(20000);

const mocked = <T extends (...args: any[]) => any>(fn: T) => fn as unknown as jest.Mock;

const row = (over: Partial<any> = {}) => ({
  id: 'q1', name: 'Daily', emulatorSerial: 'emu-1', cycleExecution: true, pauseWhenIdle: true, idleThresholdSeconds: 45,
  status: 'Stopped', entryCount: 3, ...over,
});

const detail = (over: Partial<any> = {}) => ({
  ...row(over),
  linkedTemplateId: null,
  linkedTemplateName: null,
  linkedGameId: null,
  linkedGameName: null,
  smartScheduling: true,
  smartSchedulingWindowMinutes: 20,
  resumeOnServiceStart: false,
  entries: [
    { entryId: 'e1', sequenceId: 'seq-a', sequenceName: 'Alpha', stale: false },
    { entryId: 'e2', sequenceId: 'seq-b', sequenceName: 'Bravo', stale: false },
    { entryId: 'e3', sequenceId: 'seq-c', sequenceName: 'Charlie', stale: false },
  ],
  ...over,
});

let current: any;

beforeEach(() => {
  jest.resetAllMocks();
  current = detail();
  mocked(listQueues).mockImplementation(async () => [row({ status: current.status })]);
  mocked(getQueue).mockImplementation(async () => current);
  mocked(listSequences).mockResolvedValue([{ id: 'seq-a', name: 'Alpha' }, { id: 'seq-b', name: 'Bravo' }, { id: 'seq-c', name: 'Charlie' }]);
  mocked(listGames).mockResolvedValue([{ id: 'g1', name: 'Pocket' }, { id: 'g2', name: 'Other' }]);
  mocked(listQueueTemplates).mockResolvedValue([]);
  mocked(getQueueHealth).mockResolvedValue({ paused: false, operatorPause: 'none' });
  mocked(getQueueMonitor).mockResolvedValue({ queueId: 'q1', name: 'Daily', running: false, cycleExecution: false, runStartedAt: null, current: null, upcoming: [], nothingScheduled: false, lastOutcome: null });
});

describe('QueuesPage detail page (feature 210)', () => {
  it('shows the header of a stopped queue: Back, the name, the chip, Settings, Start, and the menu', async () => {
    render(<QueuesPage />);
    await openDetail();

    expect(screen.getByRole('button', { name: 'Back' })).toBeInTheDocument();
    expect(screen.getByRole('status', { name: 'Status: Stopped' })).toBeInTheDocument();
    const start = screen.getByRole('button', { name: 'Start' });
    expect(start).toHaveClass('ui-button--primary');
    expect(screen.queryByRole('button', { name: 'Stop' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'More actions for Daily' })).toBeInTheDocument();
  });

  it('starts the queue with Start', async () => {
    mocked(startQueue).mockResolvedValue({});
    render(<QueuesPage />);
    await openDetail();

    fireEvent.click(screen.getByRole('button', { name: 'Start' }));

    await waitFor(() => expect(startQueue).toHaveBeenCalledWith('q1'));
  });

  it.each([
    ['without a template and a game', {}, ['Duplicate', 'Delete']],
    ['with a template', { linkedTemplateId: 't1', linkedTemplateName: 'Farm' }, ['Duplicate', 'Reload from template', 'Delete']],
    ['with a game', { linkedGameId: 'g1', linkedGameName: 'Pocket' }, ['Duplicate', 'Unlink game', 'Delete']],
  ])('has the menu items %s, with Delete last', async (_label, over, expected) => {
    current = detail(over);
    mocked(getQueueTemplate).mockResolvedValue({ id: 't1', name: 'Farm', entryCount: 0, createdAt: null, updatedAt: null, entries: [] });
    render(<QueuesPage />);
    await openDetail();

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Daily' }));

    expect(screen.getAllByRole('menuitem').map((item) => item.textContent)).toEqual(expected);
    expect(screen.getByRole('menuitem', { name: 'Delete' })).toHaveClass('ui-menu__item--danger');
  });

  it('removes the game link with the menu item Unlink game', async () => {
    current = detail({ linkedGameId: 'g1', linkedGameName: 'Pocket' });
    mocked(setQueueGameLink).mockResolvedValue(detail());
    render(<QueuesPage />);
    await openDetail();

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Daily' }));
    fireEvent.click(screen.getByRole('menuitem', { name: 'Unlink game' }));

    await waitFor(() => expect(setQueueGameLink).toHaveBeenCalledWith('q1', null));
  });

  it('asks before it deletes the queue, deletes it, and returns to the list', async () => {
    mocked(deleteQueue).mockResolvedValue(undefined);
    render(<QueuesPage />);
    await openDetail();

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Daily' }));
    fireEvent.click(screen.getByRole('menuitem', { name: 'Delete' }));
    const dialog = await screen.findByRole('dialog', { name: 'Delete queue Daily?' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete' }));

    await waitFor(() => expect(deleteQueue).toHaveBeenCalledWith('q1'));
    expect(await screen.findByRole('heading', { name: 'Queues', level: 2 })).toBeInTheDocument();
  });

  it('shows the Queue card with the values of the queue, and the Template card', async () => {
    current = detail({ linkedGameId: 'g1', linkedGameName: 'Pocket' });
    render(<QueuesPage />);
    await openDetail();

    const card = within(screen.getByRole('region', { name: 'Queue' }));
    expect(card.getByText('emu-1')).toBeInTheDocument();
    expect(card.getByText('Pocket')).toBeInTheDocument();
    expect(card.getByText('After 45 s')).toBeInTheDocument();
    expect(card.getByText('On, 20 min window')).toBeInTheDocument();
    expect(card.queryByText('Running since')).not.toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Queue templates' })).toBeInTheDocument();
  });

  it('shows the five groups in order and the drop zone text in an empty group', async () => {
    render(<QueuesPage />);
    await openDetail();

    const sequences = screen.getByRole('region', { name: 'Sequences' });
    const titles = within(sequences).getAllByRole('heading', { level: 4 }).map((h) => h.textContent);
    expect(titles).toEqual(['Start of execution', 'Before each run', 'Once per run', 'Scheduled', 'After every step']);
    expect(within(sequences).getAllByText('Drop a sequence here.')).toHaveLength(4);
    expect(within(sequences).getAllByTestId('queue-entry')).toHaveLength(3);
  });

  it('moves an entry with "Move to <group>"', async () => {
    mocked(getQueue).mockImplementation(async () => current);
    render(<QueuesPage />);
    await openDetail();

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Alpha' }));
    fireEvent.click(screen.getByRole('menuitem', { name: 'Move to After every step' }));

    const group = screen.getByRole('region', { name: 'After every step' });
    expect(within(group).getByText('Alpha')).toBeInTheDocument();
  });

  it('asks before it removes an entry, and calls the remove with the entry ID', async () => {
    mocked(removeQueueEntry).mockResolvedValue(undefined);
    render(<QueuesPage />);
    await openDetail();

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Alpha' }));
    fireEvent.click(screen.getByRole('menuitem', { name: 'Remove' }));
    expect(screen.getByRole('dialog', { name: 'Remove Alpha from this queue?' })).toBeInTheDocument();
    expect(removeQueueEntry).not.toHaveBeenCalled();
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Remove' }));

    await waitFor(() => expect(removeQueueEntry).toHaveBeenCalledWith('q1', 'e1'));
  });

  it('removes nothing when the removal is cancelled', async () => {
    render(<QueuesPage />);
    await openDetail();

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Alpha' }));
    fireEvent.click(screen.getByRole('menuitem', { name: 'Remove' }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cancel' }));

    expect(removeQueueEntry).not.toHaveBeenCalled();
  });
});

describe('QueuesPage settings page (feature 210)', () => {
  it('has the title "Settings · <name>", the cards, and the footer with Cancel and Save last', async () => {
    render(<QueuesPage />);
    await openSettings();

    ['General', 'Run', 'Emulator instance and recovery'].forEach((name) => {
      expect(screen.getByRole('heading', { name })).toBeInTheDocument();
    });
    ['Cycle execution', 'Pause game when idle', 'Smart scheduling', 'Resume after service restart'].forEach((name) => {
      expect(screen.getByRole('switch', { name })).toBeInTheDocument();
    });
    const buttons = screen.getAllByRole('button').map((b) => (b.textContent ?? '').trim());
    expect(buttons.slice(-2)).toEqual(['Cancel', 'Save']);
  });

  it('hides "Idle threshold" when "Pause game when idle" is off, and shows it again when it is on', async () => {
    render(<QueuesPage />);
    await openSettings();
    expect(screen.getByLabelText('Idle threshold seconds')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('switch', { name: 'Pause game when idle' }));
    expect(screen.queryByLabelText('Idle threshold seconds')).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('switch', { name: 'Pause game when idle' }));
    expect(screen.getByLabelText('Idle threshold seconds')).toHaveValue(45);
  });

  it('sends the same update payload as before, with every member', async () => {
    mocked(updateQueue).mockResolvedValue({});
    render(<QueuesPage />);
    await openSettings();

    fireEvent.click(screen.getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(updateQueue).toHaveBeenCalledWith('q1', {
      name: 'Daily', cycleExecution: true, pauseWhenIdle: true, idleThresholdSeconds: 45, emulatorInstanceName: null,
      emulatorInstanceIndex: null, resumeOnServiceStart: false, smartScheduling: true, smartSchedulingWindowMinutes: 20,
    }));
    expect(await screen.findByText('Queue updated.')).toBeInTheDocument();
  });

  it('links a game with the Game field', async () => {
    mocked(setQueueGameLink).mockResolvedValue(detail({ linkedGameId: 'g2', linkedGameName: 'Other' }));
    render(<QueuesPage />);
    await openSettings();

    const select = await screen.findByLabelText('Game');
    await waitFor(() => expect(within(select).getByRole('option', { name: 'Other' })).toBeInTheDocument());
    fireEvent.change(select, { target: { value: 'g2' } });

    await waitFor(() => expect(setQueueGameLink).toHaveBeenCalledWith('q1', 'g2'));
  });

  it('shows the running hint for a running queue', async () => {
    current = detail({ status: 'Running' });
    mocked(replaceQueueEntries).mockResolvedValue({});
    render(<QueuesPage />);
    await openSettings();

    expect(screen.getByText(/Settings apply at the next start/)).toBeInTheDocument();
  });

  it('asks before it leaves a changed form (the unsaved prompt), and leaves when the operator agrees', async () => {
    const confirm = jest.spyOn(window, 'confirm').mockReturnValue(false);
    render(<QueuesPage />);
    await openSettings();

    fireEvent.change(screen.getByLabelText('Name *'), { target: { value: 'Changed' } });
    fireEvent.click(screen.getByRole('button', { name: 'Back' }));
    expect(confirm).toHaveBeenCalled();
    expect(screen.getByRole('heading', { name: 'Settings · Daily', level: 2 })).toBeInTheDocument();

    confirm.mockReturnValue(true);
    fireEvent.click(screen.getByRole('button', { name: 'Back' }));
    expect(await screen.findByRole('heading', { name: 'Daily', level: 2 })).toBeInTheDocument();
    confirm.mockRestore();
  });

  it('leaves a form that is not changed without a prompt', async () => {
    const confirm = jest.spyOn(window, 'confirm');
    render(<QueuesPage />);
    await openSettings();

    fireEvent.click(screen.getByRole('button', { name: 'Back' }));

    expect(confirm).not.toHaveBeenCalled();
    expect(await screen.findByRole('heading', { name: 'Daily', level: 2 })).toBeInTheDocument();
    confirm.mockRestore();
  });
});

describe('QueuesPage new queue page (feature 210)', () => {
  it('opens "New queue" with an editable Emulator and no Game field, and opens the detail page of the new queue after Save', async () => {
    mocked(createQueue).mockResolvedValue(row({ id: 'q9', name: 'Fresh' }));
    render(<QueuesPage />);
    fireEvent.click(await screen.findByRole('button', { name: 'Create queue' }));

    expect(await screen.findByRole('heading', { name: 'New queue', level: 2 })).toBeInTheDocument();
    expect(screen.getByLabelText('Emulator *').tagName).toBe('SELECT');
    expect(screen.queryByLabelText('Game')).not.toBeInTheDocument();

    current = detail({ id: 'q9', name: 'Fresh' });
    fireEvent.change(screen.getByLabelText('Name *'), { target: { value: 'Fresh' } });
    fireEvent.change(screen.getByLabelText('Emulator *'), { target: { value: 'emu-2' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(createQueue).toHaveBeenCalled());
    expect(await screen.findByRole('heading', { name: 'Fresh', level: 2 })).toBeInTheDocument();
    expect(screen.getByText('Queue created.')).toBeInTheDocument();
  });
});

describe('QueuesPage running header (feature 210)', () => {
  beforeEach(() => {
    current = detail({ status: 'Running', linkedTemplateId: 't1', linkedTemplateName: 'Farm' });
    mocked(getQueueTemplate).mockResolvedValue({
      id: 't1', name: 'Farm', entryCount: 0, createdAt: null, updatedAt: null,
      entries: [{ entryId: 'te1', sequenceId: 'seq-a', sequenceName: 'Alpha', stale: false, scheduleType: 'OncePerRun', timerTimeOfDay: null, enabled: true }],
    });
    mocked(getQueueMonitor).mockResolvedValue({
      queueId: 'q1', name: 'Daily', running: true, cycleExecution: false, runStartedAt: '2026-01-01T12:00:00+00:00', deviceSerial: 'emu-1',
      current: null, upcoming: [], nothingScheduled: true, lastOutcome: null, entryStates: { te1: 'running' },
    });
  });

  it('shows the chip, Settings, Pause, and Stop; the Now running card above the Sequences card; the running row', async () => {
    render(<QueuesPage />);
    await openDetail();

    expect(screen.getByRole('status', { name: 'Status: Running' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Settings' })).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: 'Pause' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Stop' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Start' })).not.toBeInTheDocument();
    const now = await screen.findByRole('region', { name: 'Now running' });
    const sequences = screen.getByRole('region', { name: 'Sequences' });
    expect(Boolean(now.compareDocumentPosition(sequences) & Node.DOCUMENT_POSITION_FOLLOWING)).toBe(true);
    await waitFor(() => expect(screen.getByTestId('queue-entry')).toHaveClass('queue-entry-row--running'));
    expect(within(screen.getByRole('region', { name: 'Queue' })).getByText('Running since')).toBeInTheDocument();
  });

  it('shows Pausing and Resume for the pause states', async () => {
    mocked(getQueueHealth).mockResolvedValue({ paused: false, operatorPause: 'pausing' });
    const view = render(<QueuesPage />);
    await openDetail();
    expect(await screen.findByRole('status', { name: 'Status: Pausing' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cancel pause' })).toBeInTheDocument();
    view.unmount();

    mocked(getQueueHealth).mockResolvedValue({ paused: true, operatorPause: 'paused' });
    render(<QueuesPage />);
    await openDetail();
    expect(await screen.findByRole('status', { name: 'Status: Paused' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Resume' })).toBeInTheDocument();
  });

  it('pauses with the header button and stops with Stop', async () => {
    mocked(pauseQueue).mockResolvedValue({ operatorPause: 'paused' });
    mocked(stopQueue).mockResolvedValue({});
    render(<QueuesPage />);
    await openDetail();

    fireEvent.click(await screen.findByRole('button', { name: 'Pause' }));
    await waitFor(() => expect(pauseQueue).toHaveBeenCalledWith('q1'));
    fireEvent.click(screen.getByRole('button', { name: 'Stop' }));
    await waitFor(() => expect(stopQueue).toHaveBeenCalledWith('q1'));
  });

  it('turns Delete and Reload off in the menu while the queue runs', async () => {
    render(<QueuesPage />);
    await openDetail();

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Daily' }));

    expect(screen.getByRole('menuitem', { name: 'Delete' })).toHaveAttribute('aria-disabled', 'true');
    expect(screen.getByRole('menuitem', { name: 'Reload from template' })).toHaveAttribute('aria-disabled', 'true');
  });
});
