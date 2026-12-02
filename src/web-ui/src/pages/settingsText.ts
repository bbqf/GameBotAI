import type { ChipState } from '../components/ui/StatusChip';
import type { CatalogGamepack } from '../services/gamepackCatalog';

/** The words and chip states that the Settings pages share (feature 212). The pages and the tests use the same maps. */

export type ChipView = { state: ChipState; text: string };

/** The chip of an execution log status. The tone names of the design map to chip states: ok = done, fail = failed, idle = stopped. */
export const LOG_STATUS_CHIP: Record<string, ChipView> = {
  running: { state: 'running', text: 'Running' },
  success: { state: 'done', text: 'Done' },
  failure: { state: 'failed', text: 'Failed' },
  goalReached: { state: 'goal', text: 'Goal reached' },
  goal_reached: { state: 'goal', text: 'Goal reached' },
  skipped: { state: 'stopped', text: 'Skipped' },
  not_executed: { state: 'stopped', text: 'Not run' },
  no_break: { state: 'stopped', text: 'No break' },
};

export const logStatusChip = (status: string): ChipView =>
  LOG_STATUS_CHIP[status] ?? { state: 'unknown', text: status ? capitalize(status) : '—' };

/** The first letter as a capital letter. */
/** The chip of a running session (Execution page): the session row and the run details use the same chip. */
export const sessionStatusChip = (status: string | null | undefined): ChipView => {
  switch (`${status ?? ''}`.toLowerCase()) {
    case 'running': return { state: 'running', text: 'Running' };
    case 'stopping': return { state: 'paused', text: 'Stopping' };
    case 'pending': return { state: 'unknown', text: 'Pending' };
    case 'succeeded':
    case 'success': return { state: 'done', text: 'Done' };
    case 'failed':
    case 'error': return { state: 'failed', text: 'Failed' };
    case 'goalreached': return { state: 'goal', text: 'Goal reached' };
    default: return { state: 'unknown', text: 'Unknown' };
  }
};

export const capitalize =(text: string): string => (text ? text.charAt(0).toUpperCase() + text.slice(1) : text);

export type GamepackState = 'installed' | 'update' | 'notInstalled';

type PackLike = Pick<CatalogGamepack, 'installedVersion' | 'versions'>;

export const gamepackState = (pack: PackLike): GamepackState => {
  if (!pack.installedVersion) return 'notInstalled';
  return pack.versions.some((v) => v.updateAvailable) ? 'update' : 'installed';
};

export const gamepackChip = (state: GamepackState): ChipView => {
  switch (state) {
    case 'update': return { state: 'paused', text: 'Update' };
    case 'notInstalled': return { state: 'stopped', text: 'Not installed' };
    default: return { state: 'done', text: 'Installed' };
  }
};

/** The chip of the Update page, or null when no check ran yet. */
export const updateStatusChip = (lastCheckStatus: string | null | undefined, attemptInProgress: boolean): ChipView | null => {
  if (attemptInProgress) return { state: 'running', text: 'Installing…' };
  switch (lastCheckStatus) {
    case 'checkFailed': return { state: 'failed', text: 'Check failed' };
    case 'updateAvailable': return { state: 'paused', text: 'Update available' };
    case 'upToDate': return { state: 'done', text: 'Up to date' };
    default: return null;
  }
};

export type NotesBlock = { kind: 'paragraph'; text: string } | { kind: 'list'; items: string[] };

/** Splits release notes into paragraphs and lists. A line that starts with "- " or "* " is a list item. */
export const parseReleaseNotes = (text: string): NotesBlock[] => {
  const blocks: NotesBlock[] = [];
  let list: string[] | null = null;
  for (const raw of text.split(/\r?\n/)) {
    const line = raw.trim();
    const item = /^[-*]\s+(.*)$/.exec(line);
    if (item) {
      if (!list) {
        list = [];
        blocks.push({ kind: 'list', items: list });
      }
      list.push(item[1]);
      continue;
    }
    list = null;
    if (line) blocks.push({ kind: 'paragraph', text: line });
  }
  return blocks;
};

/** The version that the main action of a gamepack row installs: the update version, else the latest one. */
export const mainActionVersion = (pack: PackLike): string | null => {
  const state = gamepackState(pack);
  if (state === 'update') return pack.versions.find((v) => v.updateAvailable)?.version ?? null;
  if (state === 'notInstalled') return pack.versions[0]?.version ?? null;
  return null;
};
