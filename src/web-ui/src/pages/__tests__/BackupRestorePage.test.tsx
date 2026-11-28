import React from 'react';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { BackupRestorePage } from '../BackupRestorePage';
import { downloadBackup, validateRestore, applyRestore } from '../../services/backup';
import { listCommands } from '../../services/commands';
import { getJson } from '../../lib/api';

jest.mock('../../services/backup');
jest.mock('../../services/commands');
jest.mock('../../lib/api');

const mockDownloadBackup = downloadBackup as jest.MockedFunction<typeof downloadBackup>;
const mockValidateRestore = validateRestore as jest.MockedFunction<typeof validateRestore>;
const mockApplyRestore = applyRestore as jest.MockedFunction<typeof applyRestore>;
const mockListCommands = listCommands as jest.MockedFunction<typeof listCommands>;
const mockGetJson = getJson as jest.MockedFunction<typeof getJson>;

const mockCommands = [
  { id: 'c1', name: 'Attack', steps: [] },
  { id: 'c2', name: 'Defend', steps: [] },
];
const mockSequences = [
  { id: 's1', name: 'Combo A' },
];

const noConflictReport = {
  hasConflicts: false,
  conflictingCommandNames: [],
  conflictingSequenceNames: [],
  conflictingImageIds: [],
  totalCommands: 1,
  totalSequences: 0,
  totalImages: 0,
};

const conflictReport = {
  hasConflicts: true,
  conflictingCommandNames: ['Attack'],
  conflictingSequenceNames: [],
  conflictingImageIds: [],
  totalCommands: 1,
  totalSequences: 0,
  totalImages: 0,
};

const openRestore = () => fireEvent.click(screen.getByRole('radio', { name: 'Restore' }));

const chooseFile = (name = 'backup.zip') => {
  const fileInput = screen.getByTestId('restore-file-input');
  fireEvent.change(fileInput, { target: { files: [new File(['dummy'], name, { type: 'application/zip' })] } });
};

describe('BackupRestorePage', () => {
  beforeEach(() => {
    jest.resetAllMocks();
    mockListCommands.mockResolvedValue(mockCommands);
    mockGetJson.mockResolvedValue(mockSequences);
  });

  it('shows the title and the mode switch with Backup selected', async () => {
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    expect(screen.getByRole('heading', { name: 'Backup & Restore' })).toBeInTheDocument();
    expect(screen.getByRole('radiogroup', { name: 'Mode' })).toBeInTheDocument();
    expect(screen.getByRole('radio', { name: 'Backup' })).toHaveAttribute('aria-checked', 'true');
    expect(screen.getByRole('radio', { name: 'Restore' })).toHaveAttribute('aria-checked', 'false');
  });

  it('shows loading state initially', () => {
    render(<BackupRestorePage />);
    expect(screen.getByText('Loading...')).toBeInTheDocument();
  });

  it('renders commands and sequences after load', async () => {
    render(<BackupRestorePage />);
    expect(await screen.findByText('Attack')).toBeInTheDocument();
    expect(screen.getByText('Defend')).toBeInTheDocument();
    expect(screen.getByText('Combo A')).toBeInTheDocument();
    expect(screen.getByText('What to include')).toBeInTheDocument();
  });

  it('shows empty state when no commands or sequences', async () => {
    mockListCommands.mockResolvedValue([]);
    mockGetJson.mockResolvedValue([]);
    render(<BackupRestorePage />);
    expect(await screen.findByText(/No commands or sequences exist yet/)).toBeInTheDocument();
  });

  it('shows the load error in the message area', async () => {
    mockListCommands.mockRejectedValue(new Error('Lists failed'));
    render(<BackupRestorePage />);
    expect(await screen.findByRole('alert')).toHaveTextContent('Lists failed');
  });

  it('Download backup button is disabled when nothing selected', async () => {
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    expect(screen.getByRole('button', { name: 'Download backup' })).toBeDisabled();
    expect(screen.getByText('0 items selected')).toBeInTheDocument();
  });

  it('Download backup button enables when a command is selected', async () => {
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    fireEvent.click(screen.getByLabelText(/Attack/));
    expect(screen.getByRole('button', { name: 'Download backup' })).not.toBeDisabled();
    expect(screen.getByText('1 items selected')).toBeInTheDocument();
  });

  it('Select all selects all commands and shows the count', async () => {
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    expect(screen.getByText('0 of 2')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('checkbox', { name: 'Select all Commands' }));
    expect((screen.getByLabelText(/Attack/i) as HTMLInputElement).checked).toBe(true);
    expect((screen.getByLabelText(/Defend/i) as HTMLInputElement).checked).toBe(true);
    expect(screen.getByText('2 of 2')).toBeInTheDocument();
    expect(screen.getByText('2 items selected')).toBeInTheDocument();
  });

  it('shows the mixed state of Select all after one item click', async () => {
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    fireEvent.click(screen.getByLabelText(/Attack/i));
    const all = screen.getByRole('checkbox', { name: 'Select all Commands' }) as HTMLInputElement;
    expect(all.checked).toBe(false);
    expect(all.indeterminate).toBe(true);
  });

  it('calls downloadBackup with selected ids on Download backup click', async () => {
    mockDownloadBackup.mockResolvedValue(undefined);
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    fireEvent.click(screen.getByLabelText(/Attack/i));
    fireEvent.click(screen.getByRole('button', { name: 'Download backup' }));
    await waitFor(() => expect(mockDownloadBackup).toHaveBeenCalledWith({ commandIds: ['c1'], sequenceIds: [] }));
  });

  it('shows the download error', async () => {
    mockDownloadBackup.mockRejectedValue(new Error('Disk full'));
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    fireEvent.click(screen.getByLabelText(/Attack/i));
    fireEvent.click(screen.getByRole('button', { name: 'Download backup' }));
    expect(await screen.findByText('Disk full')).toBeInTheDocument();
  });

  it('keeps the backup selection when the mode changes', async () => {
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    fireEvent.click(screen.getByLabelText(/Attack/i));
    openRestore();
    expect(screen.getByRole('radio', { name: 'Restore' })).toHaveAttribute('aria-checked', 'true');
    expect(screen.getByText('1. Select a backup file')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('radio', { name: 'Backup' }));
    expect((screen.getByLabelText(/Attack/i) as HTMLInputElement).checked).toBe(true);
    expect(screen.getByText('1 items selected')).toBeInTheDocument();
  });

  it('shows the file name and the checking text after a file choice', async () => {
    let resolve: (r: typeof noConflictReport) => void = () => undefined;
    mockValidateRestore.mockReturnValue(new Promise((r) => { resolve = r; }));
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    openRestore();
    chooseFile('my-backup.zip');
    expect(screen.getByText('my-backup.zip')).toBeInTheDocument();
    expect(screen.getByText('Checking the file for conflicts…')).toBeInTheDocument();
    resolve(noConflictReport);
    expect(await screen.findByText('2. Check the content')).toBeInTheDocument();
  });

  it('shows the check result without conflicts', async () => {
    mockValidateRestore.mockResolvedValue(noConflictReport);
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    openRestore();
    chooseFile();
    expect(await screen.findByText('2. Check the content')).toBeInTheDocument();
    expect(screen.getByText('1 commands, 0 sequences, 0 images')).toBeInTheDocument();
    expect(screen.getByText('No conflicts.')).toBeInTheDocument();
    expect(screen.getByText('1 items · 0 replaced')).toBeInTheDocument();
  });

  it('shows conflict names in the check result', async () => {
    mockValidateRestore.mockResolvedValue(conflictReport);
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    openRestore();
    chooseFile();
    expect(await screen.findByText('These items exist and will be replaced:')).toBeInTheDocument();
    expect(screen.getByText('Attack')).toBeInTheDocument();
    expect(screen.getByText('1 items · 1 replaced')).toBeInTheDocument();
  });

  it('opens the restore dialog with conflicts as a danger dialog', async () => {
    mockValidateRestore.mockResolvedValue({ ...conflictReport, totalCommands: 200, totalSequences: 6, totalImages: 3, conflictingSequenceNames: ['S1', 'S2'] });
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    openRestore();
    chooseFile();
    await screen.findByText('2. Check the content');
    fireEvent.click(screen.getByRole('button', { name: 'Restore' }));
    const dialog = screen.getByRole('dialog', { name: 'Restore 209 items?' });
    expect(dialog).toHaveTextContent('3 items will be replaced. You cannot undo this.');
    expect(dialog.querySelector('.ui-button--danger')).not.toBeNull();
  });

  it('opens the restore dialog with no conflicts as a normal dialog', async () => {
    mockValidateRestore.mockResolvedValue(noConflictReport);
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    openRestore();
    chooseFile();
    await screen.findByText('2. Check the content');
    fireEvent.click(screen.getByRole('button', { name: 'Restore' }));
    const dialog = screen.getByRole('dialog', { name: 'Restore 1 items?' });
    expect(dialog).toHaveTextContent('No item will be replaced.');
    expect(dialog.querySelector('.ui-button--danger')).toBeNull();
  });

  it('Cancel in the footer clears the file and the result', async () => {
    mockValidateRestore.mockResolvedValue(noConflictReport);
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    openRestore();
    chooseFile();
    await screen.findByText('2. Check the content');
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByText('2. Check the content')).not.toBeInTheDocument();
    expect(screen.queryByText('backup.zip')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Select file…' })).toBeInTheDocument();
  });

  it('Cancel in the dialog keeps the result and does not restore', async () => {
    mockValidateRestore.mockResolvedValue(noConflictReport);
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    openRestore();
    chooseFile();
    await screen.findByText('2. Check the content');
    fireEvent.click(screen.getByRole('button', { name: 'Restore' }));
    const dialog = screen.getByRole('dialog');
    fireEvent.click(Array.from(dialog.querySelectorAll('button')).find((b) => b.textContent === 'Cancel') as HTMLElement);
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(mockApplyRestore).not.toHaveBeenCalled();
    expect(screen.getByText('2. Check the content')).toBeInTheDocument();
  });

  it('confirm calls applyRestore with the file and shows the success state', async () => {
    mockValidateRestore.mockResolvedValue(noConflictReport);
    mockApplyRestore.mockResolvedValue({ restoredCommands: 1, restoredSequences: 0, restoredImages: 0, rolledBack: false });
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    openRestore();
    chooseFile();
    await screen.findByText('2. Check the content');
    fireEvent.click(screen.getByRole('button', { name: 'Restore' }));
    const dialog = screen.getByRole('dialog');
    fireEvent.click(Array.from(dialog.querySelectorAll('button')).find((b) => b.textContent === 'Restore') as HTMLElement);
    expect(await screen.findByText(/Restore complete: 1 commands, 0 sequences, 0 images restored\./)).toBeInTheDocument();
    expect(mockApplyRestore).toHaveBeenCalledWith(expect.objectContaining({ name: 'backup.zip' }));
    fireEvent.click(screen.getByRole('button', { name: 'Restore another file' }));
    expect(screen.getByRole('button', { name: 'Select file…' })).toBeInTheDocument();
  });

  it('rolledBack result shows the error state with Try again', async () => {
    mockValidateRestore.mockResolvedValue(noConflictReport);
    mockApplyRestore.mockResolvedValue({ restoredCommands: 0, restoredSequences: 0, restoredImages: 0, rolledBack: true, errorMessage: 'Storage failure' });
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    openRestore();
    chooseFile();
    await screen.findByText('2. Check the content');
    fireEvent.click(screen.getByRole('button', { name: 'Restore' }));
    const dialog = screen.getByRole('dialog');
    fireEvent.click(Array.from(dialog.querySelectorAll('button')).find((b) => b.textContent === 'Restore') as HTMLElement);
    expect(await screen.findByText(/Storage failure/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(screen.getByRole('button', { name: 'Select file…' })).toBeInTheDocument();
  });

  it('shows the validation error', async () => {
    mockValidateRestore.mockRejectedValue(new Error('Bad archive'));
    render(<BackupRestorePage />);
    await screen.findByText('Attack');
    openRestore();
    chooseFile();
    expect(await screen.findByText('Bad archive')).toBeInTheDocument();
  });
});
