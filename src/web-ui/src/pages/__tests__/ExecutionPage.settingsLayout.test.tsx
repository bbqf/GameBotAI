import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { ExecutionPage } from '../Execution';
import { getRunningSessions } from '../../services/sessionsApi';
import { forceExecuteCommand, listCommands } from '../../services/commands';
import { executeSequence, listSequences } from '../../services/sequences';
import { useGames } from '../../services/useGames';
import { useAdbDevices } from '../../services/useAdbDevices';

jest.mock('../../services/sessionsApi');
jest.mock('../../services/commands');
jest.mock('../../services/sequences');
jest.mock('../../services/useGames');
jest.mock('../../services/useAdbDevices');

const runningMock = getRunningSessions as jest.MockedFunction<typeof getRunningSessions>;
const commandsMock = listCommands as jest.MockedFunction<typeof listCommands>;
const forceMock = forceExecuteCommand as jest.MockedFunction<typeof forceExecuteCommand>;
const sequencesMock = listSequences as jest.MockedFunction<typeof listSequences>;
const executeSequenceMock = executeSequence as jest.MockedFunction<typeof executeSequence>;
const gamesMock = useGames as jest.MockedFunction<typeof useGames>;
const devicesMock = useAdbDevices as jest.MockedFunction<typeof useAdbDevices>;

const session = (id: string, gameId: string, emulatorId: string) => ({
  sessionId: id,
  gameId,
  emulatorId,
  startedAtUtc: new Date().toISOString(),
  lastHeartbeatUtc: new Date().toISOString(),
  status: 'Running' as const
});

describe('Execution page layout (feature 212)', () => {
  beforeEach(() => {
    jest.resetAllMocks();
    gamesMock.mockReturnValue({ data: [{ id: 'g1', name: 'Game One' }, { id: 'g2', name: 'Game Two' }], loading: false, error: undefined } as any);
    devicesMock.mockReturnValue({
      devices: [{ serial: 'emu-1', state: 'device' }, { serial: 'emu-2', state: 'device' }],
      loading: false,
      error: undefined,
      refresh: jest.fn()
    } as any);
    commandsMock.mockResolvedValue([{ id: 'cmd1', name: 'Cmd 1', steps: [] }] as any);
    sequencesMock.mockResolvedValue([{ id: 'seq1', name: 'Seq 1', steps: [] }] as any);
    runningMock.mockResolvedValue([session('s-1', 'g1', 'emu-1'), session('s-2', 'g2', 'emu-2')] as any);
    forceMock.mockResolvedValue({ accepted: 1 } as any);
    executeSequenceMock.mockResolvedValue({} as any);
  });

  it('shows one header, the three cards, and no SessionId field', async () => {
    const { container } = render(<ExecutionPage />);
    await screen.findByRole('list', { name: 'Running sessions' });

    expect(container.querySelectorAll('.ui-page-header').length).toBe(1);
    expect(screen.getByRole('heading', { name: 'Execution' })).toBeInTheDocument();
    for (const name of ['Session', 'Run a command', 'Run a sequence']) {
      expect(screen.getByRole('heading', { name })).toBeInTheDocument();
    }
    expect(screen.queryByLabelText(/SessionId/i)).toBeNull();
    expect(container.textContent).not.toMatch(/sessionId/);
    expect(container.querySelector('.execution-grid')).not.toBeNull();
    expect(screen.getByLabelText('Game')).toBeInTheDocument();
    expect(screen.getByLabelText('Device')).toBeInTheDocument();
    expect(container.querySelector('button.btn')).toBeNull();
  });

  it('selects the game and device of a clicked session row', async () => {
    render(<ExecutionPage />);
    const list = await screen.findByRole('list', { name: 'Running sessions' });
    await waitFor(() => expect(screen.getByLabelText('Game')).toHaveValue('g1'));

    fireEvent.click(within(list).getByRole('button', { name: 'Select session of Game Two on emu-2' }));

    expect(screen.getByLabelText('Game')).toHaveValue('g2');
    expect(screen.getByLabelText('Device')).toHaveValue('emu-2');
    expect(screen.getByLabelText('Run details')).toHaveTextContent('s-2');
    expect(within(list).getByRole('button', { name: 'Select session of Game Two on emu-2' })).toHaveAttribute('aria-pressed', 'true');
  });

  it('runs a command in the selected session', async () => {
    render(<ExecutionPage />);
    const list = await screen.findByRole('list', { name: 'Running sessions' });
    fireEvent.click(within(list).getByRole('button', { name: 'Select session of Game Two on emu-2' }));

    fireEvent.click(screen.getByRole('button', { name: 'Run command' }));

    await waitFor(() => expect(forceMock).toHaveBeenCalledWith('cmd1', 's-2'));
    expect(await screen.findByText('Command accepted: 1')).toBeInTheDocument();
  });

  it('shows the help text with and without a session', async () => {
    const first = render(<ExecutionPage />);
    await screen.findByRole('list', { name: 'Running sessions' });
    // The first game and device are selected, so the help names the session of Game One on emu-1.
    // findBy: the game list and the device list load after the session list, so the text can come one render later.
    expect(await screen.findByText('Runs in the selected session: Game One · emu-1.')).toBeInTheDocument();
    first.unmount();

    runningMock.mockResolvedValue([] as any);
    render(<ExecutionPage />);
    expect(await screen.findByText('Start or select a session first.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Run command' }));
    expect(await screen.findByText('No running session available. Start a session first.')).toBeInTheDocument();
    expect(forceMock).not.toHaveBeenCalled();
  });

  it('shows a command error in the card of the command, not in the session card', async () => {
    forceMock.mockRejectedValue(new Error('Command failed'));
    render(<ExecutionPage />);
    await screen.findByRole('list', { name: 'Running sessions' });

    fireEvent.click(screen.getByRole('button', { name: 'Run command' }));

    const alert = await screen.findByText('Command failed');
    expect(alert.closest('section')).toHaveAttribute('aria-label', 'Run a command');
  });

  it('runs a sequence with the id of the selected session', async () => {
    render(<ExecutionPage />);
    await screen.findByRole('list', { name: 'Running sessions' });
    await waitFor(() => expect(screen.getByLabelText('Sequence')).toHaveValue('seq1'));

    fireEvent.click(screen.getByRole('button', { name: 'Run sequence' }));

    await waitFor(() => expect(executeSequenceMock).toHaveBeenCalledWith('seq1', 's-1'));
    expect((await screen.findByText('Sequence executed successfully.')).closest('section')).toHaveAttribute('aria-label', 'Run a sequence');
  });

  it('turns Start session off with no devices or no games', async () => {
    devicesMock.mockReturnValue({ devices: [], loading: false, error: undefined, refresh: jest.fn() } as any);
    gamesMock.mockReturnValue({ data: [], loading: false, error: undefined } as any);
    runningMock.mockResolvedValue([] as any);
    render(<ExecutionPage />);

    expect(await screen.findByRole('button', { name: 'Start session' })).toBeDisabled();
    expect(screen.getByText('No adb devices detected.')).toBeInTheDocument();
    expect(screen.getByText('No games available.')).toBeInTheDocument();
  });
});
