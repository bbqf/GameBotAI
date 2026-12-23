import { NavigationAreaId } from '../types/navigation';

/** One screen of the phone UI. It is saved in a history entry. */
export type NavigationPosition = {
  area: NavigationAreaId;
  queueId: string | null;
  /** The entry page of a queue (feature 185). Left out or null for any other screen. */
  entryId?: string | null;
  /** The open session of the Monitor area (feature 239). The key is absent when there is none. */
  sessionId?: string;
};

const KNOWN_AREAS: NavigationAreaId[] = [
  'authoring', 'queues', 'monitoring', 'alerts', 'configuration', 'execution', 'execution-logs', 'notifications', 'update', 'gamepacks', 'game-install', 'account-backups', 'emulators', 'more'
];

/** The parameters of the address that name one item (feature 239). A navigation removes them. */
const ITEM_PARAMS = ['queue', 'entry', 'session', 'fromQueue', 'gameId', 'instanceIndex', 'create', 'id'];

/**
 * Build the address query for a position: `?area=<area>[&queue=<id>[&entry=<id>]][&session=<id>]`.
 * An entry needs a queue.
 */
export const buildAddress = (position: NavigationPosition): string => {
  const params = new URLSearchParams();
  params.set('area', position.area);
  if (position.queueId) {
    params.set('queue', position.queueId);
    if (position.entryId) params.set('entry', position.entryId);
  }
  if (position.sessionId) params.set('session', position.sessionId);
  return `?${params.toString()}`;
};

/**
 * Read a position from the address. An unknown or missing area gives `fallbackArea`.
 * The queue id is kept only for the Queues area, and the session id only for the Monitor area.
 */
export const parseAddress = (
  location: { search: string },
  fallbackArea: NavigationAreaId = 'queues'
): NavigationPosition => {
  const params = new URLSearchParams(location.search);
  const requested = params.get('area');
  const area = KNOWN_AREAS.find((a) => a === requested) ?? fallbackArea;
  const queue = params.get('queue');
  const keepQueue = area === 'queues' && (requested === null || requested === 'queues');
  const queueId = keepQueue && queue ? queue : null;
  const entry = params.get('entry');
  const session = area === 'monitoring' ? params.get('session') : null;
  return { area, queueId, ...(queueId && entry ? { entryId: entry } : {}), ...(session ? { sessionId: session } : {}) };
};

type HistoryState = { idx?: number; area?: NavigationAreaId; queueId?: string | null; entryId?: string | null; sessionId?: string } | null;

const readState = (): HistoryState => (window.history.state ?? null) as HistoryState;

const readIdx = (): number => {
  const idx = readState()?.idx;
  return typeof idx === 'number' ? idx : 0;
};

const currentPosition = (): NavigationPosition => parseAddress(window.location);

const samePosition = (a: NavigationPosition, b: NavigationPosition): boolean =>
  a.area === b.area && a.queueId === b.queueId && (a.entryId ?? null) === (b.entryId ?? null) &&
  (a.sessionId ?? null) === (b.sessionId ?? null);

const withQuery = (position: NavigationPosition): string => {
  const params = new URLSearchParams(window.location.search);
  ITEM_PARAMS.forEach((name) => params.delete(name));
  params.set('area', position.area);
  if (position.queueId) params.set('queue', position.queueId);
  if (position.queueId && position.entryId) params.set('entry', position.entryId);
  if (position.sessionId) params.set('session', position.sessionId);
  return `${window.location.pathname}?${params.toString()}`;
};

/** Remove the item parameters from the address of the current entry (feature 239). The entry and its state stay. */
export const clearItemParams = (): void => {
  const params = new URLSearchParams(window.location.search);
  ITEM_PARAMS.forEach((name) => params.delete(name));
  const query = params.toString();
  window.history.replaceState(window.history.state, '', `${window.location.pathname}${query ? `?${query}` : ''}`);
};

/** The old paths that name an item or a page that no longer exists. */
const LEGACY_PATH = /^\/(commands|games|sequences|images|triggers)(\/|$)/i;

/**
 * Remove an old path (for example `/commands/c1/edit`) from the address of the current entry (feature 239). If not, a
 * reload after a tab click opens the item of the path again.
 */
export const clearLegacyPath = (): void => {
  if (!LEGACY_PATH.test(window.location.pathname)) return;
  window.history.replaceState(window.history.state, '', `/${window.location.search}`);
};

/** Add a history entry for a new screen. Add none when the screen is already shown. */
export const pushScreen = (position: NavigationPosition): boolean => {
  if (samePosition(position, currentPosition())) return false;
  window.history.pushState({ idx: readIdx() + 1, ...position }, '', withQuery(position));
  return true;
};

/** Replace the current entry. Keep its index. */
export const replaceScreen = (position: NavigationPosition): void => {
  window.history.replaceState({ idx: readIdx(), ...position }, '', withQuery(position));
};

/** Mark the first entry of the session with `idx` 0. Keep an existing index (for example after a reload). */
export const initFirstEntry = (): void => {
  if (typeof readState()?.idx === 'number') return;
  window.history.replaceState({ ...(readState() ?? {}), idx: 0 }, '', window.location.href);
};

/** True when the current entry is the first entry of the session. */
export const isFirstEntry = (): boolean => readIdx() === 0;
