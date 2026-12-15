import React from 'react';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { AccountBackupsPage } from '../AccountBackupsPage';
import { listGames } from '../../services/games';
import {
  AccountApiError,
  deleteAccountBackup,
  downloadAccountBackup,
  getAccountJob,
  importAccountBackup,
  listAccountBackups,
  listAccountDeclarations,
  listAccountEmulators,
  precheckAccountJob,
  startAccountBackup,
  startAccountRestore,
  updateAccountBackup,
  type AccountBackup,
  type AccountJob
} from '../../services/accountBackupsApi';

jest.mock('../../services/games', () => ({ listGames: jest.fn() }));
jest.mock('../../services/accountBackupsApi', () => {
  const actual = jest.requireActual('../../services/accountBackupsApi');
  return {
    ...actual,
    listAccountDeclarations: jest.fn(),
    listAccountEmulators: jest.fn(),
    listAccountBackups: jest.fn(),
    precheckAccountJob: jest.fn(),
    startAccountBackup: jest.fn(),
    startAccountRestore: jest.fn(),
    getAccountJob: jest.fn(),
    cancelAccountJob: jest.fn(),
    updateAccountBackup: jest.fn(),
    deleteAccountBackup: jest.fn(),
    downloadAccountBackup: jest.fn(),
    importAccountBackup: jest.fn()
  };
});

const mockGames = listGames as jest.MockedFunction<typeof listGames>;
const mockDeclarations = listAccountDeclarations as jest.MockedFunction<typeof listAccountDeclarations>;
const mockEmulators = listAccountEmulators as jest.MockedFunction<typeof listAccountEmulators>;
const mockList = listAccountBackups as jest.MockedFunction<typeof listAccountBackups>;
const mockPrecheck = precheckAccountJob as jest.MockedFunction<typeof precheckAccountJob>;
const mockBackup = startAccountBackup as jest.MockedFunction<typeof startAccountBackup>;
const mockRestore = startAccountRestore as jest.MockedFunction<typeof startAccountRestore>;
const mockJob = getAccountJob as jest.MockedFunction<typeof getAccountJob>;
const mockUpdate = updateAccountBackup as jest.MockedFunction<typeof updateAccountBackup>;
const mockDelete = deleteAccountBackup as jest.MockedFunction<typeof deleteAccountBackup>;
const mockDownload = downloadAccountBackup as jest.MockedFunction<typeof downloadAccountBackup>;
const mockImport = importAccountBackup as jest.MockedFunction<typeof importAccountBackup>;

const PNS = 'com.global.ztmslg';

const backup = (over: Partial<AccountBackup> = {}): AccountBackup => ({
  id: 'b1', name: 'Main', gameId: 'pns', gameName: 'PNS', packageName: PNS, sourceInstanceName: 'Monday', sourceDeviceSerial: 'emulator-5554',
  gameVersionName: '7.0.241', gameVersionCode: 70241, createdAtUtc: '2026-12-14T10:00:00Z', reason: 'manual', files: [], ...over
});

const job = (over: Partial<AccountJob> = {}): AccountJob => ({
  id: 'j1', kind: 'backup', state: 'copying', stateText: 'Copying the account files', packageName: PNS, gameName: 'PNS', instanceName: 'Monday',
  deviceSerial: 'emulator-5554', confirmations: [], createdAtUtc: '2026-12-14T10:00:00Z', fixSteps: [], actions: [], ...over
});

beforeEach(() => {
  jest.resetAllMocks();
  window.history.replaceState(null, '', '/account-backups');
  mockGames.mockResolvedValue([{ id: 'pns', name: 'PNS', packageName: PNS }, { id: 'nopkg', name: 'No package' }, { id: 'other', name: 'Other', packageName: 'com.other' }]);
  mockDeclarations.mockResolvedValue([{ packageName: PNS, paths: [], source: 'builtIn' }]);
  mockEmulators.mockResolvedValue({ ldPlayerFound: true, items: [
    { index: 0, name: 'Monday', state: 'running', deviceSerial: 'emulator-5554', rootMode: false },
    { index: 1, name: 'Exo', state: 'running', deviceSerial: 'emulator-5556', rootMode: true }
  ] });
  mockList.mockResolvedValue({ items: [], lastRestores: [] });
});

const selectFormTarget = async (game: string, emulator: string) => {
  await waitFor(() => expect(within(screen.getByRole('combobox', { name: 'Emulator' })).getByRole('option', { name: 'Monday' })).toBeInTheDocument());
  fireEvent.change(screen.getByRole('combobox', { name: 'Game' }), { target: { value: game } });
  fireEvent.change(screen.getByRole('combobox', { name: 'Emulator' }), { target: { value: emulator } });
};

describe('AccountBackupsPage: backup (US1)', () => {
  it('starts a backup with no confirmation when root is available and shows the result', async () => {
    mockPrecheck.mockResolvedValue({ instanceName: 'Exo', instanceStopped: false, needsConfirmation: [] });
    mockBackup.mockResolvedValue(job({ instanceName: 'Exo' }));
    mockJob.mockResolvedValue(job({ state: 'done', instanceName: 'Exo', backupName: 'Farm account' }));
    render(<AccountBackupsPage />);
    await selectFormTarget('pns', 'i:1');
    fireEvent.change(screen.getByLabelText('Backup name'), { target: { value: 'Farm account' } });
    await act(async () => { fireEvent.click(screen.getByRole('button', { name: 'Back up' })); });

    expect(mockPrecheck).toHaveBeenCalledWith({ kind: 'backup', gameId: 'pns', instanceIndex: 1 });
    expect(mockBackup).toHaveBeenCalledWith({ gameId: 'pns', name: 'Farm account', confirmations: [], instanceIndex: 1 });
    expect(await screen.findByText('Backup made: Farm account (PNS, Exo)', {}, { timeout: 3000 })).toBeInTheDocument();
    expect(mockJob).toHaveBeenCalledWith('j1');
  });

  it('shows the progress while the job runs', async () => {
    mockPrecheck.mockResolvedValue({ instanceName: 'Exo', instanceStopped: false, needsConfirmation: [] });
    mockBackup.mockResolvedValue(job({ instanceName: 'Exo' }));
    mockJob.mockResolvedValue(job({ instanceName: 'Exo' }));
    render(<AccountBackupsPage />);
    await selectFormTarget('pns', 'i:1');
    fireEvent.click(screen.getByRole('button', { name: 'Back up' }));
    expect(await screen.findByText('Copying the account files')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Back up' })).toBeDisabled();
  });

  it('asks before GameBot changes root and sends the confirmation', async () => {
    mockPrecheck.mockResolvedValue({ instanceName: 'Monday', instanceStopped: false, needsConfirmation: ['rootRestart'] });
    mockBackup.mockResolvedValue(job({ state: 'done', backupName: 'PNS' }));
    render(<AccountBackupsPage />);
    await selectFormTarget('pns', 'i:0');
    fireEvent.click(screen.getByRole('button', { name: 'Back up' }));

    expect(await screen.findByText('GameBot must restart Monday two times (root access on, then off). Continue?')).toBeInTheDocument();
    expect(mockBackup).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole('button', { name: 'Continue' }));
    await waitFor(() => expect(mockBackup).toHaveBeenCalledWith(expect.objectContaining({ confirmations: ['rootRestart'], instanceIndex: 0 })));
  });

  it('starts nothing when the user cancels the root question', async () => {
    mockPrecheck.mockResolvedValue({ instanceName: 'Monday', instanceStopped: false, needsConfirmation: ['rootRestart'] });
    render(<AccountBackupsPage />);
    await selectFormTarget('pns', 'i:0');
    fireEvent.click(screen.getByRole('button', { name: 'Back up' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Cancel' }));
    expect(mockBackup).not.toHaveBeenCalled();
  });

  it('shows the blocking error of the precheck', async () => {
    mockPrecheck.mockResolvedValue({ instanceName: 'Monday', instanceStopped: false, needsConfirmation: [], blockingError: 'root_not_available' });
    render(<AccountBackupsPage />);
    await selectFormTarget('pns', 'i:0');
    fireEvent.click(screen.getByRole('button', { name: 'Back up' }));
    expect(await screen.findByText('GameBot cannot read the game data on this emulator without root access.')).toBeInTheDocument();
    expect(mockBackup).not.toHaveBeenCalled();
  });

  it('gives the reason when GameBot cannot back up the game', async () => {
    render(<AccountBackupsPage />);
    await selectFormTarget('nopkg', 'i:0');
    expect(screen.getByText('Set the package name of the game first.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Back up' })).toBeDisabled();
    fireEvent.change(screen.getByRole('combobox', { name: 'Game' }), { target: { value: 'other' } });
    expect(screen.getByText('GameBot does not know how to back up this game.')).toBeInTheDocument();
  });

  it('shows the error and the fix steps of a failed job', async () => {
    mockPrecheck.mockResolvedValue({ instanceName: 'Monday', instanceStopped: false, needsConfirmation: [] });
    mockBackup.mockResolvedValue(job({ state: 'failed', userMessage: 'The game has no logged-in account on Monday.', fixSteps: ['Log in to the game.'], errorCode: 'account_data_missing', details: 'private:shared_prefs/x.xml' }));
    render(<AccountBackupsPage />);
    await selectFormTarget('pns', 'i:0');
    fireEvent.click(screen.getByRole('button', { name: 'Back up' }));
    expect(await screen.findByText('The game has no logged-in account on Monday.')).toBeInTheDocument();
    expect(screen.getByText('Log in to the game.')).toBeInTheDocument();
    expect(screen.getByText('Details')).toBeInTheDocument();
  });

  it('shows the not supported message', async () => {
    mockEmulators.mockRejectedValue(new AccountApiError(501, 'not_supported', 'Not supported.'));
    render(<AccountBackupsPage />);
    expect(await screen.findByText(/GameBot cannot back up game accounts on this computer/)).toBeInTheDocument();
  });
});

describe('AccountBackupsPage: restore (US2)', () => {
  const openRestore = async () => {
    mockList.mockResolvedValue({ items: [backup()], lastRestores: [] });
    render(<AccountBackupsPage />);
    fireEvent.click(await screen.findByRole('button', { name: 'Restore Main' }));
    const dialog = screen.getByRole('dialog', { name: 'Restore Main' });
    fireEvent.change(within(dialog).getByLabelText('Target emulator'), { target: { value: 'i:1' } });
    return dialog;
  };

  it('shows the replace warning and sends exactly the confirmations of the precheck', async () => {
    mockPrecheck.mockResolvedValue({ instanceName: 'Exo', instanceStopped: false, needsConfirmation: ['replaceAccount'] });
    mockRestore.mockResolvedValue(job({ kind: 'restore', state: 'done', instanceName: 'Exo', backupName: 'Main' }));
    const dialog = await openRestore();

    expect(await within(dialog).findByText(/The account on the target emulator will be replaced/)).toBeInTheDocument();
    expect(mockPrecheck).toHaveBeenCalledWith({ kind: 'restore', backupId: 'b1', instanceIndex: 1 });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Restore' }));

    await waitFor(() => expect(mockRestore).toHaveBeenCalledWith({ backupId: 'b1', confirmations: ['replaceAccount'], instanceIndex: 1 }));
    expect(await screen.findByText('Restored. The game on Exo now uses the account Main.')).toBeInTheDocument();
  });

  it('opens the restore dialog as a modal dialog that is always in view, and Escape closes it', async () => {
    mockPrecheck.mockResolvedValue({ instanceName: 'Exo', instanceStopped: false, needsConfirmation: [] });
    const dialog = await openRestore();
    expect(dialog).toHaveAttribute('aria-modal', 'true');
    expect(dialog.parentElement).toHaveClass('ui-dialog__backdrop');
    expect(within(dialog).getByLabelText('Target emulator')).toHaveFocus();
    fireEvent.keyDown(document, { key: 'Escape' });
    expect(screen.queryByRole('dialog', { name: 'Restore Main' })).not.toBeInTheDocument();
  });

  it('scrolls the restore progress into view when the restore starts', async () => {
    const scroll = jest.fn();
    Element.prototype.scrollIntoView = scroll;
    mockPrecheck.mockResolvedValue({ instanceName: 'Exo', instanceStopped: false, needsConfirmation: [] });
    mockRestore.mockResolvedValue(job({ kind: 'restore', instanceName: 'Exo', backupName: 'Main', state: 'copying' }));
    mockJob.mockResolvedValue(job({ kind: 'restore', instanceName: 'Exo', backupName: 'Main', state: 'copying' }));
    const dialog = await openRestore();
    await waitFor(() => expect(within(dialog).getByRole('button', { name: 'Restore' })).toBeEnabled());
    fireEvent.click(within(dialog).getByRole('button', { name: 'Restore' }));

    const progress = await screen.findByRole('region', { name: 'Restore progress' });
    await waitFor(() => expect(scroll).toHaveBeenCalled());
    expect(scroll.mock.contexts).toContain(progress);
    delete (Element.prototype as { scrollIntoView?: unknown }).scrollIntoView;
  });

  it('scrolls the error into view when the restore does not start', async () => {
    const scroll = jest.fn();
    Element.prototype.scrollIntoView = scroll;
    mockPrecheck.mockResolvedValue({ instanceName: 'Exo', instanceStopped: false, needsConfirmation: [] });
    mockRestore.mockRejectedValue(new AccountApiError(409, 'emulator_busy', 'Exo is busy.'));
    const dialog = await openRestore();
    await waitFor(() => expect(within(dialog).getByRole('button', { name: 'Restore' })).toBeEnabled());
    fireEvent.click(within(dialog).getByRole('button', { name: 'Restore' }));

    expect(await screen.findByText('Exo is busy.')).toBeInTheDocument();
    await waitFor(() => expect(scroll).toHaveBeenCalled());
    delete (Element.prototype as { scrollIntoView?: unknown }).scrollIntoView;
  });

  it('shows the version warning', async () => {
    mockPrecheck.mockResolvedValue({ instanceName: 'Exo', instanceStopped: false, backupVersionName: '7.0.241', targetVersionName: '7.0.239', needsConfirmation: ['replaceAccount', 'newerVersion'] });
    const dialog = await openRestore();
    expect(await within(dialog).findByText(/newer game version \(7.0.241\)/)).toBeInTheDocument();
  });

  it('Back up first makes a backup of the target and then restores', async () => {
    mockPrecheck.mockImplementation(async (req) => (req.kind === 'restore'
      ? { instanceName: 'Exo', instanceStopped: false, needsConfirmation: ['replaceAccount'] }
      : { instanceName: 'Exo', instanceStopped: false, needsConfirmation: [] }));
    mockBackup.mockResolvedValue(job({ id: 'jb', state: 'copying', instanceName: 'Exo' }));
    mockJob.mockResolvedValue(job({ id: 'jb', state: 'done', instanceName: 'Exo', backupName: 'PNS 2026' }));
    mockRestore.mockResolvedValue(job({ id: 'jr', kind: 'restore', state: 'done', instanceName: 'Exo', backupName: 'Main' }));
    const dialog = await openRestore();
    await within(dialog).findByText(/will be replaced/);
    fireEvent.click(within(dialog).getByRole('button', { name: 'Back up first' }));

    await waitFor(() => expect(mockBackup).toHaveBeenCalledWith(expect.objectContaining({ gameId: 'pns', instanceIndex: 1 })));
    await waitFor(() => expect(mockRestore).toHaveBeenCalledWith({ backupId: 'b1', confirmations: ['replaceAccount'], instanceIndex: 1 }), { timeout: 3000 });
    expect(mockBackup.mock.invocationCallOrder[0]).toBeLessThan(mockRestore.mock.invocationCallOrder[0]);
    expect(mockJob).toHaveBeenCalledWith('jb');
  });

  it('shows the last restored backup of each emulator', async () => {
    mockList.mockResolvedValue({ items: [backup()], lastRestores: [{ instanceName: 'Exo', packageName: PNS, backupId: 'b1', backupName: 'Main', restoredAtUtc: '2026-12-14T11:00:00Z', jobId: 'j' }] });
    render(<AccountBackupsPage />);
    const list = await screen.findByRole('list', { name: 'Last restores' });
    expect(within(list).getByText(/Exo: Main/)).toBeInTheDocument();
  });
});

describe('AccountBackupsPage: manage (US3)', () => {
  beforeEach(() => {
    mockList.mockResolvedValue({ items: [backup({ note: 'Old note' }), backup({ id: 'b2', name: 'Imported one', reason: 'import' })], lastRestores: [] });
  });

  it('filters the list by game and emulator', async () => {
    render(<AccountBackupsPage />);
    await screen.findByText('Imported one');
    fireEvent.change(screen.getByLabelText('Filter by game'), { target: { value: 'pns' } });
    await waitFor(() => expect(mockList).toHaveBeenLastCalledWith({ gameId: 'pns', instanceName: undefined }));
    fireEvent.change(screen.getByLabelText('Filter by emulator'), { target: { value: 'Monday' } });
    await waitFor(() => expect(mockList).toHaveBeenLastCalledWith({ gameId: 'pns', instanceName: 'Monday' }));
  });

  it('changes the name and removes the note', async () => {
    mockUpdate.mockResolvedValue(backup({ name: 'New' }));
    render(<AccountBackupsPage />);
    fireEvent.click(await screen.findByRole('button', { name: 'Change Main' }));
    fireEvent.change(screen.getByLabelText('Name'), { target: { value: ' New ' } });
    fireEvent.change(screen.getByLabelText('Note'), { target: { value: '' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(mockUpdate).toHaveBeenCalledWith('b1', { name: 'New', note: null }));
  });

  it('asks before a delete and names the backup', async () => {
    mockDelete.mockResolvedValue();
    render(<AccountBackupsPage />);
    fireEvent.click(await screen.findByRole('button', { name: 'Delete Main' }));
    expect(screen.getByText('Delete the backup "Main"? You cannot undo this.')).toBeInTheDocument();
    expect(mockDelete).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole('button', { name: 'Delete' }));
    await waitFor(() => expect(mockDelete).toHaveBeenCalledWith('b1'));
  });

  it('shows the warning before a download', async () => {
    mockDownload.mockResolvedValue();
    render(<AccountBackupsPage />);
    fireEvent.click(await screen.findByRole('button', { name: 'Download Main' }));
    expect(screen.getByText(/This file gives access to the game account/)).toBeInTheDocument();
    expect(mockDownload).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole('button', { name: 'Download' }));
    await waitFor(() => expect(mockDownload).toHaveBeenCalledWith('b1'));
  });

  it('imports a file and shows an import error', async () => {
    mockImport.mockRejectedValueOnce(new AccountApiError(400, 'invalid_backup_file', 'The file is not a GameBot account backup.', ['Select a .gbaccount.zip file.']));
    render(<AccountBackupsPage />);
    await screen.findByText('Imported one');
    const input = screen.getByLabelText('Import a backup file');
    fireEvent.change(input, { target: { files: [new File(['x'], 'bad.zip')] } });
    expect(await screen.findByText('The file is not a GameBot account backup.')).toBeInTheDocument();
    expect(screen.getByText('Select a .gbaccount.zip file.')).toBeInTheDocument();

    mockImport.mockResolvedValueOnce(backup({ id: 'b3', name: 'From file', reason: 'import' }));
    fireEvent.change(input, { target: { files: [new File(['x'], 'good.gbaccount.zip')] } });
    expect(await screen.findByText('Imported: From file')).toBeInTheDocument();
  });
});
