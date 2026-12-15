import type { ChipState } from '../ui/StatusChip';
import type { EmulatorJob, EmulatorRow, EmulatorRowState, EmulatorSettings, EmulatorLimits } from '../../services/emulatorsApi';

/** Feature 234: the texts and the pure rules of the Emulators page. The page, the components, and the tests use the same functions. */

export const EMPTY_TEXT = 'No emulators found.';
export const NOT_AVAILABLE_TEXT = 'No emulator program is found. Install LDPlayer, then open this page again.';
export const ALL_RECOMMENDED_TEXT = 'All emulators use the recommended settings.';
export const UNKNOWN_TEXT = 'not known';

export const stateChip = (state: EmulatorRowState): { state: ChipState; text: string } => {
  switch (state) {
    case 'running': return { state: 'running', text: 'Running' };
    case 'stopped': return { state: 'stopped', text: 'Stopped' };
    case 'waiting': return { state: 'paused', text: 'Waiting' };
    case 'creating': return { state: 'running', text: 'Creating' };
    case 'deleting': return { state: 'running', text: 'Deleting' };
    case 'failed': return { state: 'failed', text: 'Failed' };
    default: return { state: 'unknown', text: 'Unknown' };
  }
};

/** True for a row that a job holds (the row has no actions while the job runs). */
export const isRowBusyWithJob = (row: EmulatorRow): boolean => row.state === 'waiting' || row.state === 'creating' || row.state === 'deleting';

/** The one-line summary of the settings of a row, for example "540 x 960, 240 DPI, 4 CPU, 4096 MB, 30 FPS". */
export const settingsSummary = (row: EmulatorRow): string => {
  const s = row.settings;
  const parts: string[] = [];
  parts.push(s.width != null && s.height != null ? `${s.width} x ${s.height}` : UNKNOWN_TEXT);
  if (s.dpi != null) parts.push(`${s.dpi} DPI`);
  if (s.cpuCores != null) parts.push(`${s.cpuCores} CPU`);
  if (s.memoryMb != null) parts.push(`${s.memoryMb} MB`);
  const fps = row.effectiveFrameRate ?? s.frameRate;
  if (fps != null && fps > 0) parts.push(`${fps} FPS`);
  return parts.join(', ');
};

/** The text of the match with the recommended settings. */
export const differenceText = (row: EmulatorRow): string => {
  if (row.differences.length === 0) return 'Recommended';
  return row.differences.map((d) => `${d.name}: ${d.actual}, use ${d.expected}`).join('; ');
};

export const hasDifferences = (row: EmulatorRow): boolean => row.differences.length > 0;

/** The summary line above the list. */
export const summaryText = (recommended: number, notRecommended: number): string => {
  if (recommended + notRecommended === 0) return '';
  if (notRecommended === 0) return ALL_RECOMMENDED_TEXT;
  return `${recommended} of ${recommended + notRecommended} emulators use the recommended settings.`;
};

/** The names of the queues of a row, for example "Night, Farm". */
export const queueNames = (row: EmulatorRow): string => row.queues.map((q) => q.name).join(', ');

/** A row that is a failed job with no instance has no key. It can only be retried or dismissed. */
export const isJobOnlyRow = (row: EmulatorRow): boolean => !row.key;

const KIND_TEXT: Record<string, string> = {
  create: 'Create',
  copy: 'Copy',
  delete: 'Delete',
  'apply-recommended': 'Apply recommended settings'
};

export const jobKindText = (job: Pick<EmulatorJob, 'kind'>): string => KIND_TEXT[job.kind] ?? job.kind;

const STEP_TEXT: Record<string, string> = {
  create: 'Making the emulator',
  copy: 'Copying the emulator',
  identity: 'Making a new identity',
  settings: 'Applying the settings',
  backup: 'Backing up the account',
  stop: 'Stopping the emulator',
  remove: 'Removing the emulator'
};

export const jobStepText = (step: string | null | undefined): string => (step ? (STEP_TEXT[step] ?? step) : '');

export const backupResultText = (result: string | null | undefined): string => {
  switch (result) {
    case 'made': return 'The account is backed up.';
    case 'no-game': return 'No game with account data. No backup was made.';
    case 'skipped': return 'The backup was skipped.';
    case 'failed': return 'The backup failed.';
    default: return '';
  }
};

/** The number of the host CPU cores or memory that a value uses, as a warning text. Empty when the value fits. */
export const hostWarning = (settings: EmulatorSettings, hostCpuCores: number, hostMemoryMb: number): string => {
  const warnings: string[] = [];
  if (settings.cpuCores != null && hostCpuCores > 0 && settings.cpuCores > hostCpuCores) warnings.push(`This computer has ${hostCpuCores} CPU cores.`);
  if (settings.memoryMb != null && hostMemoryMb > 0 && settings.memoryMb > hostMemoryMb) warnings.push(`This computer has ${hostMemoryMb} MB of memory.`);
  return warnings.join(' ');
};

/** The client check of a name. It gives the same sentences as the server. It returns an empty text for a good name. */
export const nameProblem = (name: string, existing: string[], limits: Pick<EmulatorLimits, 'nameMaxLength' | 'nameForbiddenCharacters'>): string => {
  const trimmed = name.trim();
  if (!trimmed) return 'Type a name.';
  if (trimmed.length > limits.nameMaxLength) return `Use ${limits.nameMaxLength} characters or fewer.`;
  const bad = Array.from(new Set(Array.from(trimmed).filter((c) => limits.nameForbiddenCharacters.includes(c) || c < ' ')));
  if (bad.length > 0) return `Do not use these characters: ${bad.join(' ')}`;
  if (existing.some((n) => n.toLowerCase() === trimmed.toLowerCase())) return 'An emulator with this name exists.';
  return '';
};

/** The settings that differ between the form values and the row. Only these go to the server. */
export const changedSettings = (current: EmulatorSettings, next: EmulatorSettings): EmulatorSettings => {
  const out: EmulatorSettings = {};
  (Object.keys(next) as (keyof EmulatorSettings)[]).forEach((key) => {
    if (next[key] != null && next[key] !== current[key]) (out as Record<string, unknown>)[key] = next[key];
  });
  return out;
};

export const hasChanges = (changed: EmulatorSettings): boolean => Object.keys(changed).length > 0;
