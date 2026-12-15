import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  StandardLogEntryDto,
  StandardLogKind,
  listStandardLogs
} from '../services/executionLogsApi';
import { Button } from '../components/ui/Button';
import { StatusChip } from '../components/ui/StatusChip';
import { formatExactTime, formatRelativeTime, TimestampMode } from './logTime';
import {
  groupHeaderText,
  groupStandardLogs,
  standardDurationText,
  standardMessageText,
  standardNameText,
  standardResultChip
} from './standardLogGroups';
import './SettingsPages.css';

const PAGE_SIZE = 50;
const POLL_INTERVAL_MS = 2000;

export const STANDARD_EMPTY_TEXT = 'No runs found for the current filters.';
export const INSTALL_EMPTY_TEXT = 'No game installs found for the current filters.';

export type StandardLogViewProps = {
  /** Feature 230: 'sequence' (the default) or 'install'. */
  filterKind?: StandardLogKind;
  filterTimestamp: string;
  filterObjectName: string;
  filterStatus: string;
  filterOrigin: string;
  timestampMode: TimestampMode;
  layout: 'desktop' | 'phone';
  /** Desktop only. Called when the user selects "Details" on a run that has a verbose entry. */
  onOpenDetails?: (rootId: string, executionId: string) => void;
  /** A change of this number loads the list again. */
  refreshToken?: number;
};

/** The standard log: one row for each sequence run, in one group for each queue. */
export const StandardLogView: React.FC<StandardLogViewProps> = ({
  filterKind = 'sequence',
  filterTimestamp,
  filterObjectName,
  filterStatus,
  filterOrigin,
  timestampMode,
  layout,
  onOpenDetails,
  refreshToken = 0
}) => {
  const [items, setItems] = useState<StandardLogEntryDto[]>([]);
  const [nextCursor, setNextCursor] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [loadingMore, setLoadingMore] = useState(false);
  const [error, setError] = useState<string | undefined>(undefined);
  const requestId = useRef(0);

  const query = useMemo(
    () => ({
      kind: filterKind,
      filterTimestamp: filterTimestamp.trim() || undefined,
      filterObjectName: filterObjectName.trim() || undefined,
      filterStatus: filterStatus.trim() || undefined,
      origin: filterOrigin || undefined,
      pageSize: PAGE_SIZE
    }),
    [filterKind, filterTimestamp, filterObjectName, filterStatus, filterOrigin]
  );

  const load = useCallback(async (silent = false) => {
    const id = ++requestId.current;
    if (!silent) setLoading(true);
    setError(undefined);
    try {
      const response = await listStandardLogs(query);
      if (id !== requestId.current) return;
      if (silent) {
        // Keep the pages that the user loaded. Update the runs of the first page and add the new runs.
        setItems((previous) => {
          const merged = new Map(previous.map((entry) => [entry.id, entry]));
          response.items.forEach((entry) => merged.set(entry.id, entry));
          return Array.from(merged.values());
        });
      } else {
        setItems(response.items);
        setNextCursor(response.nextCursor ?? null);
      }
    } catch (err: any) {
      if (id !== requestId.current) return;
      if (!silent) {
        setItems([]);
        setNextCursor(null);
      }
      setError(err?.message ?? 'Failed to load the standard log');
    } finally {
      if (id === requestId.current && !silent) setLoading(false);
    }
  }, [query]);

  useEffect(() => {
    void load();
  }, [load]);

  const firstRefresh = useRef(true);
  useEffect(() => {
    if (firstRefresh.current) {
      firstRefresh.current = false;
      return;
    }
    void load();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [refreshToken]);

  const hasRunning = useMemo(() => items.some((entry) => entry.result === 'running'), [items]);
  useEffect(() => {
    if (!hasRunning) return undefined;
    const interval = setInterval(() => {
      void load(true);
    }, POLL_INTERVAL_MS);
    return () => clearInterval(interval);
  }, [hasRunning, load]);

  const loadMore = async () => {
    if (!nextCursor) return;
    setLoadingMore(true);
    try {
      const response = await listStandardLogs({ ...query, cursor: nextCursor });
      setItems((previous) => {
        const merged = new Map(previous.map((entry) => [entry.id, entry]));
        response.items.forEach((entry) => merged.set(entry.id, entry));
        return Array.from(merged.values());
      });
      setNextCursor(response.nextCursor ?? null);
    } catch (err: any) {
      setError(err?.message ?? 'Failed to load the standard log');
    } finally {
      setLoadingMore(false);
    }
  };

  const groups = useMemo(() => groupStandardLogs(items), [items]);

  const installs = filterKind === 'install' || filterKind === 'emulator';

  const renderTime = (timestampUtc: string) =>
    timestampMode === 'exact' ? formatExactTime(timestampUtc) : formatRelativeTime(timestampUtc);

  const renderDesktopGroup = (group: ReturnType<typeof groupStandardLogs>[number]) => (
    <section key={group.key} className="standard-log-group" aria-label={group.title}>
      <h3 className="standard-log-group__header">{groupHeaderText(group)}</h3>
      <div className="execution-logs-scroll">
        <table className="execution-logs-table standard-log-table" aria-label={`Runs of ${group.title}`}>
          <colgroup>
            <col style={{ width: 210 }} />
            <col style={{ width: 240 }} />
            <col style={{ width: 210 }} />
            <col style={{ width: 130 }} />
            <col />
            <col style={{ width: 90 }} />
          </colgroup>
          <thead>
            <tr>
              <th>Started</th>
              <th>{installs ? 'Kind' : 'Sequence'}</th>
              <th>Ended</th>
              <th>Result</th>
              <th>Message</th>
              <th>Details</th>
            </tr>
          </thead>
          <tbody>
            {group.entries.map((entry) => {
              const chip = standardResultChip(entry);
              const message = standardMessageText(entry);
              const failed = entry.result === 'failure';
              return (
                <tr key={entry.id} className="execution-logs-row standard-log-row" data-result={entry.result}>
                  <td className="execution-logs-cell-timestamp">{renderTime(entry.startedAtUtc)}</td>
                  <td className="execution-logs-cell-name" title={standardNameText(entry)}>{standardNameText(entry)}</td>
                  <td className="execution-logs-cell-timestamp">{entry.endedAtUtc ? renderTime(entry.endedAtUtc) : ''}</td>
                  <td className="execution-logs-cell-status"><StatusChip state={chip.state} text={chip.text} /></td>
                  <td className={`execution-logs-cell-info${failed ? ' execution-logs-cell-info--failed' : ''}`} title={message}>{message}</td>
                  <td className="standard-log-cell-details">
                    {entry.hasVerboseEntry && entry.verboseRootId && onOpenDetails && (
                      <button
                        type="button"
                        className="standard-log-details-link"
                        onClick={() => onOpenDetails(entry.verboseRootId as string, entry.id)}
                      >
                        Details
                      </button>
                    )}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </section>
  );

  const renderPhoneGroup = (group: ReturnType<typeof groupStandardLogs>[number]) => (
    <section key={group.key} className="standard-log-group" aria-label={group.title}>
      <h3 className="standard-log-group__header">{groupHeaderText(group)}</h3>
      <ul className="standard-log-cards">
        {group.entries.map((entry) => {
          const chip = standardResultChip(entry);
          const message = standardMessageText(entry);
          const duration = standardDurationText(entry);
          return (
            <li key={entry.id} className="standard-log-card" data-result={entry.result}>
              <div className="standard-log-card__line">
                <span className="standard-log-card__name">{standardNameText(entry)}</span>
                <StatusChip state={chip.state} text={chip.text} />
              </div>
              <div className="standard-log-card__meta">
                <span>{renderTime(entry.startedAtUtc)}</span>
                {duration && <span>{duration}</span>}
              </div>
              {message && (
                <div className={`standard-log-card__message${entry.result === 'failure' ? ' execution-logs-cell-info--failed' : ''}`}>{message}</div>
              )}
            </li>
          );
        })}
      </ul>
    </section>
  );

  return (
    <section className={`standard-log standard-log--${layout}`} aria-label="Standard log">
      {error && <div className="form-error" role="alert">{error}</div>}
      {loading && <div className="form-hint">Loading the standard log...</div>}
      {!loading && !error && items.length === 0 && <div className="form-hint">{installs ? INSTALL_EMPTY_TEXT : STANDARD_EMPTY_TEXT}</div>}
      {!loading && items.length > 0 && groups.map((group) => (layout === 'phone' ? renderPhoneGroup(group) : renderDesktopGroup(group)))}
      {!loading && nextCursor && (
        <div className="standard-log-more">
          <Button variant="secondary" onClick={() => void loadMore()} disabled={loadingMore}>Load more</Button>
        </div>
      )}
    </section>
  );
};
