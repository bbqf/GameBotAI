import { deleteJson, getJson } from '../lib/api';

/** The status keys of an alert event (feature 215). */
export type AlertEventStatus =
  | 'success'
  | 'failure'
  | 'cancelled'
  | 'recovered'
  | 'goalReached'
  | 'notLive'
  | 'liveAgain'
  | 'recoveryFailed'
  | 'message';

export type AlertEventSortBy = 'time' | 'status' | 'queue' | 'sequence' | 'text';
export type AlertEventSortDirection = 'asc' | 'desc';

/** One row of the alert event table, as the API gives it. */
export type AlertEvent = {
  id: string;
  occurredAtUtc: string;
  /** The time as `yyyy-MM-dd HH:mm:ss` in the offset of the browser. */
  timeText: string;
  kind: 'run' | 'device' | 'notify' | 'emulator';
  status: AlertEventStatus;
  statusText: string;
  queueId?: string;
  /** The queue name, else the ID, else an empty text. */
  queueLabel: string;
  sequenceId?: string;
  /** The sequence name, else the ID, else an empty text. */
  sequenceLabel: string;
  text?: string;
};

export type AlertEventPage = {
  items: AlertEvent[];
  total: number;
  page: number;
  pageSize: number;
};

export type AlertEventQuery = {
  sortBy?: AlertEventSortBy;
  sortDirection?: AlertEventSortDirection;
  filterTime?: string;
  filterStatus?: string;
  filterQueue?: string;
  filterSequence?: string;
  filterText?: string;
  /** A part of any of the five texts (phone). */
  q?: string;
  page?: number;
  pageSize?: number;
};

/** Removes all alert events from the list and from the disk (feature 216). Gives the count of removed events. */
export const clearAlertEvents = (): Promise<{ removed: number }> => deleteJson<{ removed: number }>('/api/alerts/events');

/** Reads one page of alert events. A blank filter is not sent. The page sends the offset of the browser. */
export const listAlertEvents = (query: AlertEventQuery = {}): Promise<AlertEventPage> => {
  const params = new URLSearchParams();
  const add = (name: string, value: string | number | undefined) => {
    if (value === undefined) return;
    if (typeof value === 'string' && value.trim() === '') return;
    params.set(name, String(value));
  };
  add('sortBy', query.sortBy);
  add('sortDirection', query.sortDirection);
  add('filterTime', query.filterTime);
  add('filterStatus', query.filterStatus);
  add('filterQueue', query.filterQueue);
  add('filterSequence', query.filterSequence);
  add('filterText', query.filterText);
  add('q', query.q);
  add('page', query.page);
  add('pageSize', query.pageSize);
  params.set('tzOffsetMinutes', String(-new Date().getTimezoneOffset()));
  return getJson<AlertEventPage>(`/api/alerts/events?${params.toString()}`);
};
