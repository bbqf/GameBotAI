import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Button, ConfirmDialog, ListView, PageHeader, StatusChip, type ListColumn, type ListState } from '../components/ui';
import { InfoDialog } from '../components/ui/InfoDialog';
import { useLayoutMode } from '../hooks/useLayoutMode';
import { usePolling } from '../hooks/usePolling';
import {
  clearAlertEvents,
  listAlertEvents,
  type AlertEvent,
  type AlertEventPage,
  type AlertEventSortBy,
  type AlertEventSortDirection
} from '../services/alertEventsApi';
import { chipStateOf } from './alertEventText';
import './AlertsPage.css';

export const ALERTS_AREA_PATH = '/alerts';

const POLL_INTERVAL_MS = 5000;
const PAGE_SIZE = 25;
const FILTER_DEBOUNCE_MS = 300;
const LOAD_ERROR = 'The alert events could not be loaded.';
const CLEAR_ERROR = 'The alert events could not be removed.';

const clearTitle = (count: number) => `Clear ${count} alert ${count === 1 ? 'event' : 'events'}?`;

type Filters = { time: string; status: string; queue: string; sequence: string; text: string; q: string };
const NO_FILTERS: Filters = { time: '', status: '', queue: '', sequence: '', text: '', q: '' };

const FILTER_FIELDS: { key: Exclude<keyof Filters, 'q'>; placeholder: string }[] = [
  { key: 'time', placeholder: 'Filter by time' },
  { key: 'status', placeholder: 'Filter by status' },
  { key: 'queue', placeholder: 'Filter by queue' },
  { key: 'sequence', placeholder: 'Filter by sequence' },
  { key: 'text', placeholder: 'Filter by text' }
];

const phoneTitle = (row: AlertEvent): string => {
  const parts = [row.queueLabel, row.sequenceLabel].filter((p) => p !== '');
  return parts.length === 0 ? '—' : parts.join(' · ');
};

const columns: ListColumn<AlertEvent>[] = [
  { id: 'time', header: 'Time', width: 176, sortKey: 'time', render: (r) => <span className="alerts-time">{r.timeText}</span>, text: (r) => r.timeText },
  { id: 'status', header: 'Status', width: 136, sortKey: 'status', render: (r) => <StatusChip state={chipStateOf(r.status)} text={r.statusText} />, text: (r) => r.statusText },
  { id: 'queue', header: 'Queue', width: 200, sortKey: 'queue', render: (r) => r.queueLabel, text: (r) => r.queueLabel },
  { id: 'sequence', header: 'Sequence', width: 200, sortKey: 'sequence', render: (r) => r.sequenceLabel, text: (r) => r.sequenceLabel },
  { id: 'text', header: 'Text', width: 'flex', sortKey: 'text', render: (r) => <span className="alerts-text">{r.text ?? ''}</span>, text: (r) => r.text ?? '' }
];

/** The Alerts tab: a table of the alert messages that the notification worker decided to send (feature 215). */
export const AlertsPage: React.FC = () => {
  const phone = useLayoutMode() === 'phone';
  const [data, setData] = useState<AlertEventPage | null>(null);
  const [error, setError] = useState(false);
  const [page, setPage] = useState(1);
  const [sort, setSort] = useState<{ key: AlertEventSortBy; direction: AlertEventSortDirection }>({ key: 'time', direction: 'desc' });
  const [input, setInput] = useState<Filters>(NO_FILTERS);
  const [filters, setFilters] = useState<Filters>(NO_FILTERS);
  const [opened, setOpened] = useState<AlertEvent | null>(null);
  // The count of all events, with no filter. The dialog is open while it is not null.
  const [clearCount, setClearCount] = useState<number | null>(null);
  const [clearBusy, setClearBusy] = useState(false);
  const [clearMessage, setClearMessage] = useState<{ kind: 'done' | 'error'; text: string } | null>(null);
  const requestId = useRef(0);

  const load = useCallback(async () => {
    const id = ++requestId.current;
    try {
      const result = await listAlertEvents({
        page,
        pageSize: PAGE_SIZE,
        sortBy: sort.key,
        sortDirection: sort.direction,
        filterTime: filters.time,
        filterStatus: filters.status,
        filterQueue: filters.queue,
        filterSequence: filters.sequence,
        filterText: filters.text,
        q: filters.q
      });
      if (id !== requestId.current) return;
      // A response with no item list is a load error, not a crash of the page.
      if (!Array.isArray(result?.items)) throw new Error('The response has no item list.');
      setData(result);
      setError(false);
      const last = Math.max(1, Math.ceil(result.total / PAGE_SIZE));
      if (page > last) setPage(last);
    } catch {
      if (id === requestId.current) setError(true);
    }
  }, [page, sort, filters]);

  // A change of page, sort, or filter loads at once. The first load comes from the poll hook.
  const first = useRef(true);
  useEffect(() => {
    if (first.current) {
      first.current = false;
      return;
    }
    void load();
  }, [load]);

  usePolling(() => { void load(); }, { intervalMs: POLL_INTERVAL_MS, enabled: true });

  // A filter change applies after a short pause and goes back to page 1.
  useEffect(() => {
    if (input === filters) return;
    const timer = setTimeout(() => {
      setFilters(input);
      setPage(1);
    }, FILTER_DEBOUNCE_MS);
    return () => clearTimeout(timer);
  }, [input, filters]);

  // The clear removes all events, also the events that the filters hide. Thus the dialog gets the count with no filter.
  const openClear = async () => {
    setClearMessage(null);
    try {
      const all = await listAlertEvents({ page: 1, pageSize: 1 });
      if (!Array.isArray(all?.items)) throw new Error('The response has no item list.');
      if (all.total === 0) setClearMessage({ kind: 'done', text: 'There are no alert events to remove.' });
      else setClearCount(all.total);
    } catch {
      setClearMessage({ kind: 'error', text: CLEAR_ERROR });
    }
  };

  const confirmClear = async () => {
    setClearBusy(true);
    try {
      const result = await clearAlertEvents();
      const removed = result?.removed ?? 0;
      setClearMessage({ kind: 'done', text: `${removed} alert ${removed === 1 ? 'event was' : 'events were'} removed.` });
      setClearCount(null);
      setPage(1);
      await load();
    } catch {
      setClearMessage({ kind: 'error', text: CLEAR_ERROR });
      setClearCount(null);
    } finally {
      setClearBusy(false);
    }
  };

  const changeSort = (key: string) => {
    const column = key as AlertEventSortBy;
    setPage(1);
    setSort((current) => (current.key === column
      ? { key: column, direction: current.direction === 'asc' ? 'desc' : 'asc' }
      : { key: column, direction: column === 'time' ? 'desc' : 'asc' }));
  };

  const state: ListState = data === null
    ? (error ? { kind: 'error', text: LOAD_ERROR, onRetry: () => void load() } : { kind: 'loading' })
    : data.items.length === 0 ? { kind: 'empty', text: 'No items.' } : 'ready';

  const total = data?.total ?? 0;
  const lastPage = Math.max(1, Math.ceil(total / PAGE_SIZE));
  const noFilter = Object.values(filters).every((v) => v.trim() === '');

  return (
    <section className="alerts-page" aria-label="Alerts">
      <PageHeader
        title="Alerts"
        actions={(
          <Button variant="danger-outline" icon="delete" disabled={clearBusy || (total === 0 && noFilter)} onClick={() => void openClear()}>
            Clear list
          </Button>
        )}
      />
      {((error && data !== null) || clearMessage) && (
        <div className="ui-message-area">
          {clearMessage?.kind === 'done' && <div className="form-hint" role="status">{clearMessage.text}</div>}
          {clearMessage?.kind === 'error' && <div className="form-error" role="alert">{clearMessage.text}</div>}
          {error && data !== null && <div className="form-error" role="alert">{LOAD_ERROR}</div>}
        </div>
      )}
      {phone ? (
        <div className="ui-filter-bar ui-filter-bar--phone">
          <input
            type="search"
            placeholder="Filter"
            aria-label="Filter"
            value={input.q}
            onChange={(e) => setInput({ ...input, q: e.target.value })}
          />
        </div>
      ) : (
        <div className="ui-filter-bar alerts-filter-bar">
          {FILTER_FIELDS.map((f) => (
            <input
              key={f.key}
              type="text"
              placeholder={f.placeholder}
              aria-label={f.placeholder}
              value={input[f.key]}
              onChange={(e) => setInput({ ...input, [f.key]: e.target.value })}
            />
          ))}
        </div>
      )}
      <ListView<AlertEvent>
        mode={phone ? 'phone' : 'desktop'}
        ariaLabel="Alert events"
        columns={columns}
        rows={data?.items ?? []}
        getRowKey={(r) => r.id}
        state={state}
        sort={phone ? undefined : sort}
        onSortChange={phone ? undefined : changeSort}
        onRowClick={phone ? setOpened : undefined}
        openLabel={(r) => `Open ${phoneTitle(r)}`}
        phone={{
          title: phoneTitle,
          chip: (r) => <StatusChip state={chipStateOf(r.status)} text={r.statusText} />,
          meta: (r) => r.timeText
        }}
      />
      <div className="alerts-paging">
        <Button variant="secondary" disabled={page <= 1} onClick={() => setPage(page - 1)}>Previous</Button>
        <span>Page {page} of {lastPage}</span>
        <Button variant="secondary" disabled={page >= lastPage} onClick={() => setPage(page + 1)}>Next</Button>
      </div>
      <ConfirmDialog
        open={clearCount !== null}
        title={clearTitle(clearCount ?? 0)}
        message="This removes all alert events from the list and from the disk. You cannot undo this."
        confirmText="Clear"
        danger
        busy={clearBusy}
        onConfirm={() => void confirmClear()}
        onCancel={() => setClearCount(null)}
      />
      <InfoDialog
        open={opened !== null}
        title={opened ? `${opened.statusText} · ${opened.timeText}` : ''}
        onClose={() => setOpened(null)}
      >
        {opened && (
          <>
            <p><strong>Queue</strong><br />{opened.queueLabel || '—'}</p>
            <p><strong>Sequence</strong><br />{opened.sequenceLabel || '—'}</p>
            <p><strong>Text</strong><br />{opened.text || '—'}</p>
          </>
        )}
      </InfoDialog>
    </section>
  );
};
