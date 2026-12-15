import React from 'react';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { EmulatorsPage } from '../EmulatorsPage';
import {
  EmulatorApiError,
  applyRecommended,
  changeEmulatorSettings,
  createEmulator,
  deleteEmulator,
  getRecommended,
  listEmulatorTypes,
  listEmulators,
  startEmulator,
  stopEmulator,
  type EmulatorList,
  type EmulatorRow
} from '../../services/emulatorsApi';

jest.mock('../../services/emulatorsApi', () => {
  const actual = jest.requireActual('../../services/emulatorsApi');
  return {
    ...actual,
    listEmulators: jest.fn(),
    listEmulatorTypes: jest.fn(),
    getRecommended: jest.fn(),
    saveRecommended: jest.fn(),
    changeEmulatorSettings: jest.fn(),
    startEmulator: jest.fn(),
    stopEmulator: jest.fn(),
    createEmulator: jest.fn(),
    deleteEmulator: jest.fn(),
    applyRecommended: jest.fn(),
    retryEmulatorJob: jest.fn(),
    dismissEmulatorJob: jest.fn()
  };
});

const mockList = listEmulators as jest.MockedFunction<typeof listEmulators>;
const mockTypes = listEmulatorTypes as jest.MockedFunction<typeof listEmulatorTypes>;
const mockRecommended = getRecommended as jest.MockedFunction<typeof getRecommended>;
const mockChange = changeEmulatorSettings as jest.MockedFunction<typeof changeEmulatorSettings>;
const mockStart = startEmulator as jest.MockedFunction<typeof startEmulator>;
const mockStop = stopEmulator as jest.MockedFunction<typeof stopEmulator>;
const mockCreate = createEmulator as jest.MockedFunction<typeof createEmulator>;
const mockDelete = deleteEmulator as jest.MockedFunction<typeof deleteEmulator>;
const mockApply = applyRecommended as jest.MockedFunction<typeof applyRecommended>;

const DEFAULTS = { width: 540, height: 960, dpi: 240, cpuCores: 4, memoryMb: 4096, frameRate: 30, lockWindow: true, autoRotate: true, root: false };

const row = (over: Partial<EmulatorRow> = {}): EmulatorRow => ({
  key: 'ldplayer:1', typeId: 'ldplayer', typeName: 'LDPlayer', index: 1, name: 'Monday', state: 'stopped', settings: DEFAULTS,
  effectiveFrameRate: 30, differences: [], queues: [], rootLocked: false, ...over
});

const list = (items: EmulatorRow[], available = true): EmulatorList => ({
  anyTypeAvailable: available,
  items,
  recommendedCount: items.filter((r) => r.differences.length === 0).length,
  notRecommendedCount: items.filter((r) => r.differences.length > 0).length
});

const LIMITS = {
  allowedMemoryMb: [1024, 2048, 4096, 8192], allowedFrameRates: [20, 30, 40, 60], cpuCoresMin: 1, cpuCoresMax: 4, dpiMin: 120, dpiMax: 640,
  sizeMin: 320, sizeMax: 4096, nameMaxLength: 40, nameForbiddenCharacters: ',"\\/:*?<>|'
};

const renderPage = async () => {
  render(<EmulatorsPage />);
  await act(async () => { await Promise.resolve(); });
};

beforeEach(() => {
  jest.clearAllMocks();
  mockTypes.mockResolvedValue({
    items: [{ typeId: 'ldplayer', name: 'LDPlayer', available: true, capabilities: ['start', 'stop', 'frameRate', 'root'], limits: LIMITS }],
    hostCpuCores: 8,
    hostMemoryMb: 16384
  });
  mockRecommended.mockResolvedValue({ typeId: 'ldplayer', settings: DEFAULTS, defaults: DEFAULTS, isDefault: true });
});

describe('EmulatorsPage (feature 234)', () => {
  it('shows the list with the state and the match with the recommended settings', async () => {
    mockList.mockResolvedValue(list([
      row(),
      row({ key: 'ldplayer:2', index: 2, name: 'Exo', state: 'running', differences: [{ name: 'memory', actual: '2048', expected: '4096' }] })
    ]));
    await renderPage();
    expect(await screen.findByText('Monday')).toBeInTheDocument();
    expect(screen.getByText('Exo')).toBeInTheDocument();
    expect(screen.getByText('1 of 2 emulators use the recommended settings.')).toBeInTheDocument();
    expect(screen.getByText('memory: 2048, use 4096')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Stop Exo' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Start Monday' })).toBeEnabled();
  });

  it('shows a notice and no list when no emulator type is available', async () => {
    mockList.mockResolvedValue(list([], false));
    await renderPage();
    expect(await screen.findByText(/No emulator program is found/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Create emulator' })).toBeDisabled();
  });

  it('starts an emulator', async () => {
    mockList.mockResolvedValue(list([row()]));
    mockStart.mockResolvedValue();
    await renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Start Monday' }));
    await waitFor(() => expect(mockStart).toHaveBeenCalledWith('ldplayer:1'));
  });

  it('asks to confirm a stop when the server asks for it', async () => {
    mockList.mockResolvedValue(list([row({ state: 'running' })]));
    mockStop.mockRejectedValueOnce(new EmulatorApiError(400, 'confirmation_required', 'Queue "Night" runs on Monday. Confirm to stop the emulator.'));
    mockStop.mockResolvedValueOnce();
    await renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Stop Monday' }));
    const dialog = await screen.findByRole('dialog', { name: 'Stop the emulator?' });
    expect(within(dialog).getByText(/Queue "Night" runs on Monday/)).toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Stop' }));
    await waitFor(() => expect(mockStop).toHaveBeenLastCalledWith('ldplayer:1', true));
  });

  it('saves only the changed settings of a stopped emulator', async () => {
    mockList.mockResolvedValue(list([row()]));
    mockChange.mockResolvedValue(row());
    await renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Settings of Monday' }));
    const memory = await screen.findByLabelText('Memory (MB)');
    fireEvent.change(memory, { target: { value: '2048' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(mockChange).toHaveBeenCalledWith('ldplayer:1', { memoryMb: 2048 }, false));
  });

  it('asks for a restart before it saves the settings of a running emulator', async () => {
    mockList.mockResolvedValue(list([row({ state: 'running' })]));
    mockChange.mockResolvedValue(row());
    await renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Settings of Monday' }));
    fireEvent.change(await screen.findByLabelText('Memory (MB)'), { target: { value: '2048' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(mockChange).not.toHaveBeenCalled();
    const dialog = await screen.findByRole('dialog', { name: 'Restart the emulator?' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Restart and save' }));
    await waitFor(() => expect(mockChange).toHaveBeenCalledWith('ldplayer:1', { memoryMb: 2048 }, true));
  });

  it('shows the field sentences of the server', async () => {
    mockList.mockResolvedValue(list([row()]));
    mockChange.mockRejectedValue(new EmulatorApiError(400, 'emulator_settings_invalid', 'A value is not valid.', [], { memoryMb: 'Use one of these values: 1024, 2048.' }));
    await renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Settings of Monday' }));
    fireEvent.change(await screen.findByLabelText('Memory (MB)'), { target: { value: '2048' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Use one of these values: 1024, 2048.')).toBeInTheDocument();
  });

  it('creates an emulator and checks the name first', async () => {
    mockList.mockResolvedValue(list([row()]));
    mockCreate.mockResolvedValue({ id: 'j1', kind: 'create', typeId: 'ldplayer', instanceName: 'Farm-3', state: 'waiting' });
    await renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Create emulator' }));
    const name = await screen.findByLabelText('Name');
    fireEvent.change(name, { target: { value: 'Mon/day' } });
    expect(await screen.findByText('Do not use these characters: /')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Create' }));
    expect(mockCreate).not.toHaveBeenCalled();
    fireEvent.change(name, { target: { value: 'Farm-3' } });
    fireEvent.click(screen.getByRole('button', { name: 'Create' }));
    await waitFor(() => expect(mockCreate).toHaveBeenCalledWith({ name: 'Farm-3', copyFromKey: undefined, applyRecommended: true }));
  });

  it('disables a source that is not stopped for a copy', async () => {
    mockList.mockResolvedValue(list([row(), row({ key: 'ldplayer:2', index: 2, name: 'Exo', state: 'running' })]));
    await renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Create emulator' }));
    const exo = await screen.findByRole('option', { name: 'Exo (stop it first)' });
    expect(exo).toBeDisabled();
  });

  it('deletes after the confirmation and names the queues that block the delete', async () => {
    mockList.mockResolvedValue(list([row({ queues: [{ id: 'q1', name: 'Night', running: false }] })]));
    await renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Delete Monday' }));
    const dialog = await screen.findByRole('dialog', { name: 'Delete Monday?' });
    expect(within(dialog).getByText('Night')).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Delete' })).toBeDisabled();
  });

  it('starts a delete and shows a notice', async () => {
    mockList.mockResolvedValue(list([row()]));
    mockDelete.mockResolvedValue({ id: 'j2', kind: 'delete', typeId: 'ldplayer', instanceName: 'Monday', state: 'waiting' });
    await renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Delete Monday' }));
    const dialog = await screen.findByRole('dialog', { name: 'Delete Monday?' });
    expect(within(dialog).getByText(/backs up the game account first/)).toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete' }));
    await waitFor(() => expect(mockDelete).toHaveBeenCalledWith('ldplayer:1', false));
    expect(await screen.findByText('Monday is in the line for delete.')).toBeInTheDocument();
  });

  it('applies the recommended settings to all emulators that differ', async () => {
    mockList.mockResolvedValue(list([
      row({ differences: [{ name: 'memory', actual: '2048', expected: '4096' }] }),
      row({ key: 'ldplayer:2', index: 2, name: 'Exo', state: 'running', differences: [{ name: 'cpu', actual: '2', expected: '4' }] })
    ]));
    mockApply.mockResolvedValue({ batchId: 'b1', jobs: [] });
    await renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Apply recommended to all' }));
    const dialog = await screen.findByRole('dialog', { name: 'Apply the recommended settings' });
    expect(within(dialog).getByText('Exo (running, restarts)')).toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Apply' }));
    await waitFor(() => expect(mockApply).toHaveBeenCalledWith(['ldplayer:1', 'ldplayer:2'], true));
  });

  it('shows a failed job row with retry and dismiss', async () => {
    mockList.mockResolvedValue(list([
      row({ key: null, index: null, name: 'Farm-9', state: 'failed', lastJob: { id: 'j9', kind: 'create', typeId: 'ldplayer', instanceName: 'Farm-9', state: 'failed', errorText: 'The tool failed.' } })
    ]));
    await renderPage();
    expect(await screen.findByText('Create: failed. The tool failed.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Retry Farm-9' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Dismiss Farm-9' })).toBeEnabled();
  });
});
