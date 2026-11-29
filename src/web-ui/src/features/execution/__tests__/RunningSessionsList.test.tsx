import React from 'react';
import { render, screen, waitFor, fireEvent, within } from '@testing-library/react';
import { ExecutionPage } from '../../../pages/Execution';
import { listCommands } from '../../../services/commands';
import { useGames } from '../../../services/useGames';
import { useAdbDevices } from '../../../services/useAdbDevices';
import { getRunningSessions, startSession, stopSession } from '../../../services/sessionsApi';

jest.mock('../../../services/commands', () => ({ listCommands: jest.fn() }));
jest.mock('../../../services/useGames', () => ({ useGames: jest.fn() }));
jest.mock('../../../services/useAdbDevices', () => ({ useAdbDevices: jest.fn() }));
jest.mock('../../../services/sessionsApi', () => ({
  getRunningSessions: jest.fn(),
  startSession: jest.fn(),
  stopSession: jest.fn()
}));

type CommandsMock = typeof listCommands;
type GamesHook = typeof useGames;
type AdbDevicesHook = typeof useAdbDevices;
type GetRunningMock = typeof getRunningSessions;
type StartSessionMock = typeof startSession;
type StopSessionMock = typeof stopSession;

const mockListCommands = listCommands as jest.MockedFunction<CommandsMock>;
const mockUseGames = useGames as jest.MockedFunction<GamesHook>;
const mockUseAdbDevices = useAdbDevices as jest.MockedFunction<AdbDevicesHook>;
const mockGetRunning = getRunningSessions as jest.MockedFunction<GetRunningMock>;
const mockStartSession = startSession as jest.MockedFunction<StartSessionMock>;
const mockStopSession = stopSession as jest.MockedFunction<StopSessionMock>;

const runningOne = { sessionId: 's-1', gameId: 'g1', emulatorId: 'emu-1', startedAtUtc: new Date().toISOString(), lastHeartbeatUtc: new Date().toISOString(), status: 'Running' as const };
const runningTwo = { sessionId: 's-2', gameId: 'g1', emulatorId: 'emu-1', startedAtUtc: new Date().toISOString(), lastHeartbeatUtc: new Date().toISOString(), status: 'Running' as const };

describe('Running sessions list', () => {
  beforeEach(() => {
    jest.clearAllMocks();
    mockUseGames.mockReturnValue({ loading: false, data: [{ id: 'g1', name: 'Game One' }], error: undefined });
    mockUseAdbDevices.mockReturnValue({
      devices: [{ serial: 'emu-1', state: 'device' }],
      loading: false,
      error: undefined,
      refresh: jest.fn()
    } as any);
    mockListCommands.mockResolvedValue([] as any);
    mockGetRunning.mockResolvedValue([runningOne] as any);
    mockStartSession.mockResolvedValue({ sessionId: runningTwo.sessionId, runningSessions: [runningTwo] } as any);
    mockStopSession.mockResolvedValue(true as any);
  });

  it('shows running sessions from the service', async () => {
    render(<ExecutionPage />);

    const runningSection = await screen.findByRole('list', { name: 'Running sessions' });
    await waitFor(() => expect(within(runningSection).getByText('Game One')).toBeInTheDocument());
    expect(within(runningSection).getByText('emu-1')).toBeInTheDocument();
    expect(within(runningSection).getByRole('status', { name: /Status: Running/i })).toBeInTheDocument();
    expect(screen.getByLabelText('Run details')).toHaveTextContent('s-1');
  });

  it('removes a session after stop refresh', async () => {
    mockGetRunning.mockResolvedValueOnce([runningOne] as any).mockResolvedValueOnce([] as any);

    render(<ExecutionPage />);

    const runningSection = await screen.findByRole('list', { name: 'Running sessions' });
    within(runningSection).getByText('Game One');
    const stopButtons = within(runningSection).getAllByRole('button', { name: 'Stop session of Game One' });
    fireEvent.click(stopButtons[0]);

    await waitFor(() => expect(mockStopSession).toHaveBeenCalledWith('s-1'));
    await waitFor(() => expect(screen.queryByRole('list', { name: 'Running sessions' })).not.toBeInTheDocument());
    expect(screen.getByText('No running sessions.')).toBeInTheDocument();
  });

  it('replaces running session after start refresh', async () => {
    mockGetRunning.mockResolvedValueOnce([runningOne] as any).mockResolvedValueOnce([runningTwo] as any);

    render(<ExecutionPage />);

    const startButton = await screen.findByRole('button', { name: /start session/i });
    await waitFor(() => expect(startButton).toBeEnabled());
    fireEvent.click(startButton);

    await waitFor(() => expect(mockStartSession).toHaveBeenCalled());
    await screen.findByRole('list', { name: 'Running sessions' });
    const details = screen.getByLabelText('Run details');
    await waitFor(() => expect(details).not.toHaveTextContent('s-1'));
    await waitFor(() => expect(screen.getByLabelText('Run details')).toHaveTextContent('s-2'));
  });
});
