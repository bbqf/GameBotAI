import type { AccountBackup, AccountEmulator, AccountJob, PrecheckResult } from '../../services/accountBackupsApi';

/** Feature 231: the user texts of the account backup area. */

export const rootRestartText = (instanceName: string): string =>
  `GameBot must restart ${instanceName} two times (root access on, then off). Continue?`;

/** FR-040a: the warning before a restore. */
export const REPLACE_WARNING = 'The account on the target emulator will be replaced. GameBot does not keep a copy of it. Make a backup first if you need it.';

/** FR-052: the warning before a download. */
export const DOWNLOAD_WARNING = 'This file gives access to the game account. Anyone who has the file can use the account. Keep it in a safe place.';

export const newerVersionText = (precheck: PrecheckResult): string =>
  `The backup comes from a newer game version (${precheck.backupVersionName ?? '?'}) than the game on ${precheck.instanceName} (${precheck.targetVersionName ?? '?'}). The game can fail to use the account. Update the game first, or continue.`;

const BLOCKING_TEXT: Record<string, string> = {
  root_not_available: 'GameBot cannot read the game data on this emulator without root access.',
  game_not_installed: 'The game is not installed on this emulator.',
  emulator_busy: 'Another task uses this emulator now.',
  account_job_in_progress: 'A backup or a restore runs on this emulator now.',
  emulator_unreachable: 'GameBot cannot connect to the emulator.'
};

export const blockingText = (code: string): string => BLOCKING_TEXT[code] ?? `The operation cannot start (${code}).`;

export const emulatorKey = (e: AccountEmulator): string => (e.index != null ? `i:${e.index}` : `s:${e.deviceSerial}`);

export const emulatorLabel = (e: AccountEmulator): string => {
  const parts = [e.name];
  if (e.state !== 'running') parts.push('(stopped)');
  if (e.busyBy) parts.push(`(used by ${e.busyBy})`);
  return parts.join(' ');
};

export const formatDate = (value: string | null | undefined): string => {
  if (!value) return '';
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : date.toLocaleString();
};

/** The text of an ended job. */
export const resultText = (job: AccountJob): string => {
  if (job.state === 'done') {
    return job.kind === 'backup'
      ? `Backup made: ${job.backupName ?? ''} (${job.gameName}, ${job.instanceName})`
      : `Restored. The game on ${job.instanceName} now uses the account ${job.backupName ?? ''}.`;
  }
  if (job.state === 'cancelled') return job.userMessage || 'Cancelled.';
  return job.userMessage || 'The operation failed.';
};

export const reasonText = (backup: AccountBackup): string => (backup.reason === 'import' ? 'Imported' : 'Manual');
