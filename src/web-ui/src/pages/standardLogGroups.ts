import type { ChipView } from './settingsText';
import type { StandardLogEntryDto } from '../services/executionLogsApi';

/** Feature 228: the pure rules of the standard log view. The view and the tests use the same functions. */

export const DIRECT_RUNS_TITLE = 'Direct runs';
export const NO_ERROR_MESSAGE = 'No error message';

export type StandardLogGroup = {
  key: string;
  /** The queue id, or null for the group of the runs with no queue. */
  queueId: string | null;
  title: string;
  runs: number;
  /** The number of runs with the result 'failure' or 'cancelled'. */
  failed: number;
  /** The runs of the group, newest first. */
  entries: StandardLogEntryDto[];
};

const DIRECT_KEY = '__direct__';

const startedMs = (entry: StandardLogEntryDto): number => new Date(entry.startedAtUtc).getTime();

const isFailed = (entry: StandardLogEntryDto): boolean => entry.result === 'failure' || entry.result === 'cancelled';

/** Groups the runs by queue. The group of the newest run is first. The newest run of a group is first. */
export const groupStandardLogs = (items: StandardLogEntryDto[]): StandardLogGroup[] => {
  const groups = new Map<string, StandardLogGroup>();
  const sorted = [...items].sort((a, b) => startedMs(b) - startedMs(a));
  sorted.forEach((entry) => {
    const queueId = entry.queueId ? entry.queueId : null;
    const key = queueId ?? DIRECT_KEY;
    let group = groups.get(key);
    if (!group) {
      group = {
        key,
        queueId,
        title: queueId === null ? DIRECT_RUNS_TITLE : (entry.queueName || queueId),
        runs: 0,
        failed: 0,
        entries: []
      };
      groups.set(key, group);
    }
    group.runs += 1;
    if (isFailed(entry)) group.failed += 1;
    group.entries.push(entry);
  });
  // The map keeps the order of the first insert, and the first insert of a group is its newest run.
  return Array.from(groups.values());
};

/** The text of a group header, for example "Farm · 12 runs · 2 failed". */
export const groupHeaderText = (group: StandardLogGroup): string => {
  const runs = `${group.runs} ${group.runs === 1 ? 'run' : 'runs'}`;
  return group.failed > 0 ? `${group.title} · ${runs} · ${group.failed} failed` : `${group.title} · ${runs}`;
};

/** The name of a row: the sequence name, or the label 'Install' for a game install (feature 230). */
export const standardNameText = (entry: StandardLogEntryDto): string =>
  entry.kind === 'install' ? 'Install' : entry.kind === 'emulator' ? 'Emulator' : (entry.sequenceName ?? '');

/** The status chip of a run. */
export const standardResultChip = (entry: StandardLogEntryDto): ChipView => {
  switch (entry.result) {
    case 'running': return { state: 'running', text: 'Running' };
    case 'success': return entry.goalReached ? { state: 'goal', text: 'Goal reached' } : { state: 'done', text: 'Done' };
    case 'failure': return { state: 'failed', text: 'Failed' };
    case 'cancelled': return { state: 'paused', text: 'Cancelled' };
    default: return { state: 'unknown', text: '—' };
  }
};

/** The message of a run. A failed run with no message shows "No error message". */
export const standardMessageText = (entry: StandardLogEntryDto): string => {
  // Feature 230: the message of an install has the game, the emulator, the result, and a risk acceptance. It always shows.
  if (entry.kind === 'install' || entry.kind === 'emulator') return entry.message?.trim() ? entry.message : (entry.result === 'failure' ? NO_ERROR_MESSAGE : '');
  if (entry.result === 'failure') return entry.message?.trim() ? entry.message : NO_ERROR_MESSAGE;
  if (entry.result === 'cancelled') return entry.message?.trim() ? entry.message : '';
  return '';
};

/** The duration of a finished run, for example "42 s" or "3 min 5 s". Empty while the run is open. */
export const standardDurationText = (entry: StandardLogEntryDto): string => {
  if (!entry.endedAtUtc) return '';
  const totalSeconds = Math.max(0, Math.round((new Date(entry.endedAtUtc).getTime() - startedMs(entry)) / 1000));
  if (totalSeconds < 60) return `${totalSeconds} s`;
  const minutes = Math.floor(totalSeconds / 60);
  const seconds = totalSeconds % 60;
  if (minutes < 60) return seconds === 0 ? `${minutes} min` : `${minutes} min ${seconds} s`;
  const hours = Math.floor(minutes / 60);
  const rest = minutes % 60;
  return rest === 0 ? `${hours} h` : `${hours} h ${rest} min`;
};
