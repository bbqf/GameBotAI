import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  ExecutionLogEntryDto,
  ExecutionLogListSortBy,
  ExecutionLogSortDirection,
  ExecutionSubtreeResponseDto,
  ExecutionTreeNodeDto,
  getExecutionLog,
  getExecutionSubtree,
  listExecutionLogs
} from '../services/executionLogsApi';
import { IconButton } from '../components/ui/IconButton';
import { StatusChip } from '../components/ui/StatusChip';
import { GridRow, nodeKey, projectEntryRow, projectNodeRow } from './executionLogGrid';
import { logStatusChip } from './settingsText';
import { formatExactTime, formatRelativeTime, TimestampMode } from './logTime';
import './SettingsPages.css';

const PAGE_SIZE = 50;
const POLL_INTERVAL_MS = 2000;
const GRID_COLUMN_COUNT = 7;
const STEP_THROUGH_ORIGIN = 'step-through';

export const VERBOSE_OFF_EMPTY_TEXT = 'No verbose log entries. Set the Verbose log checkbox to record all details of new runs.';

export type VerboseLogFocus = { rootId: string; executionId: string };

export type VerboseLogGridProps = {
  filterTimestamp: string;
  filterObjectName: string;
  filterStatus: string;
  filterOrigin: string;
  timestampMode: TimestampMode;
  /** False when the verbose log is off. The empty state then tells how to turn it on. */
  verboseEnabled?: boolean;
  /** A run to show: the grid opens the root, expands the path to the run, and marks the row of the run. */
  focus?: VerboseLogFocus;
  /** A change of this number loads the list again. */
  refreshToken?: number;
};

const GridRowView: React.FC<{ row: GridRow; expanded: boolean; highlighted?: boolean; onToggle: () => void }> = ({
  row,
  expanded,
  highlighted = false,
  onToggle
}) => {
  const chip = logStatusChip(row.status);
  const rowRef = useRef<HTMLTableRowElement | null>(null);

  useEffect(() => {
    if (highlighted && rowRef.current && typeof rowRef.current.scrollIntoView === 'function') {
      rowRef.current.scrollIntoView({ block: 'center' });
    }
  }, [highlighted]);

  return (
    <tr
      ref={rowRef}
      className={`execution-logs-row${highlighted ? ' execution-logs-row--focus' : ''}`}
      data-depth={row.depth}
      data-status={row.status}
      aria-current={highlighted ? 'true' : undefined}
    >
      <td className="execution-logs-expand-cell">
        {row.expandable && (
          <IconButton
            icon="open"
            label={expanded ? 'Collapse sub-elements' : 'Expand sub-elements'}
            title={expanded ? 'Collapse sub-elements' : 'Expand sub-elements'}
            ariaExpanded={expanded}
            className={expanded ? 'execution-logs-expand is-open' : 'execution-logs-expand'}
            onClick={onToggle}
          />
        )}
      </td>
      <td className="execution-logs-cell-timestamp">{row.timestamp}</td>
      <td className="execution-logs-cell-name" style={{ paddingLeft: `${16 + row.depth * 24}px` }} title={row.name}>
        {row.name}
      </td>
      <td className="execution-logs-cell-type">{row.type}</td>
      <td className="execution-logs-cell-status"><StatusChip state={chip.state} text={chip.text} /></td>
      <td className="execution-logs-cell-origin">
        {row.origin === STEP_THROUGH_ORIGIN
          ? <span title="The author ran this step in a step-through.">step-through</span>
          : <span className="ui-muted">—</span>}
      </td>
      <td
        className={`execution-logs-cell-info${row.status === 'failure' ? ' execution-logs-cell-info--failed' : ''}`}
        title={row.info}
      >
        {row.info}
      </td>
    </tr>
  );
};

/** Finds the node of a run in a subtree. Gives its row key and the keys of the rows to open on the way. */
const findPath = (
  node: ExecutionTreeNodeDto,
  executionId: string,
  key: string,
  expand: string[]
): { key: string; expand: string[] } | undefined => {
  if (node.executionId === executionId) return { key, expand };
  for (const child of node.children) {
    const childKey = nodeKey(child, key);
    const found = findPath(child, executionId, childKey, [...expand, key]);
    if (found) return found;
  }
  return undefined;
};

/** The verbose log: the grid of the execution log entries with their sub-elements. */
export const VerboseLogGrid: React.FC<VerboseLogGridProps> = ({
  filterTimestamp,
  filterObjectName,
  filterStatus,
  filterOrigin,
  timestampMode,
  verboseEnabled = true,
  focus,
  refreshToken = 0
}) => {
  const [items, setItems] = useState<ExecutionLogEntryDto[]>([]);
  const [loadingList, setLoadingList] = useState(true);
  const [error, setError] = useState<string | undefined>(undefined);
  const [nextPageToken, setNextPageToken] = useState<string | undefined>(undefined);

  const [sortBy, setSortBy] = useState<ExecutionLogListSortBy>('timestamp');
  const [sortDirection, setSortDirection] = useState<ExecutionLogSortDirection>('desc');

  const [expandedKeys, setExpandedKeys] = useState<Set<string>>(() => new Set());
  const [subtrees, setSubtrees] = useState<Record<string, ExecutionSubtreeResponseDto>>({});
  const [loadingSubtreeId, setLoadingSubtreeId] = useState<string | undefined>(undefined);
  const [subtreeError, setSubtreeError] = useState<string | undefined>(undefined);
  const [focusRoot, setFocusRoot] = useState<ExecutionLogEntryDto | undefined>(undefined);
  const [focusKey, setFocusKey] = useState<string | undefined>(undefined);

  const listRequestId = useRef(0);

  const queryState = useMemo(
    () => ({ sortBy, sortDirection, filterTimestamp, filterObjectName, filterStatus, filterOrigin }),
    [sortBy, sortDirection, filterTimestamp, filterObjectName, filterStatus, filterOrigin]
  );

  const loadSubtree = async (id: string) => {
    setLoadingSubtreeId(id);
    setSubtreeError(undefined);
    try {
      const response = await getExecutionSubtree(id);
      setSubtrees((prev) => ({ ...prev, [id]: response }));
    } catch (err: any) {
      setSubtreeError(err?.message ?? 'Failed to load sub-elements');
    } finally {
      setLoadingSubtreeId((current) => (current === id ? undefined : current));
    }
  };

  // Each row toggles independently: flipping one key never touches the others.
  const toggleKey = (key: string) => {
    setExpandedKeys((prev) => {
      const next = new Set(prev);
      if (next.has(key)) {
        next.delete(key);
      } else {
        next.add(key);
      }
      return next;
    });
  };

  // Top-level rows fetch their full subtree once on first expand; nested toggles
  // reuse the cached tree with no further network calls.
  const toggleTopLevel = (id: string) => {
    if (!expandedKeys.has(id) && !subtrees[id]) {
      void loadSubtree(id);
    }
    toggleKey(id);
  };

  const fetchList = useCallback(async (silent = false) => {
    const requestId = ++listRequestId.current;
    if (!silent) setLoadingList(true);
    setError(undefined);
    try {
      const response = await listExecutionLogs({
        sortBy: queryState.sortBy,
        sortDirection: queryState.sortDirection,
        filterTimestamp: queryState.filterTimestamp.trim() || undefined,
        filterObjectName: queryState.filterObjectName.trim() || undefined,
        filterStatus: queryState.filterStatus.trim() || undefined,
        origin: queryState.filterOrigin || undefined,
        pageSize: PAGE_SIZE
      });

      if (requestId !== listRequestId.current) return;

      setItems(response.items ?? []);
      setNextPageToken(response.nextPageToken);
    } catch (err: any) {
      if (requestId !== listRequestId.current) return;
      if (!silent) {
        setItems([]);
        setNextPageToken(undefined);
      }
      setError(err?.message ?? 'Failed to load execution logs');
    } finally {
      if (requestId === listRequestId.current && !silent) {
        setLoadingList(false);
      }
    }
  }, [queryState]);

  useEffect(() => {
    void fetchList();
  }, [fetchList]);

  // The Refresh button of the page changes the token.
  const firstRefresh = useRef(true);
  useEffect(() => {
    if (firstRefresh.current) {
      firstRefresh.current = false;
      return;
    }
    void fetchList();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [refreshToken]);

  // Feature 228: the "Details" link of the standard log. Load the subtree of the root, open the path to the
  // run, and mark the row of the run.
  useEffect(() => {
    if (!focus) {
      setFocusKey(undefined);
      return undefined;
    }
    let cancelled = false;
    const run = async () => {
      try {
        const response = await getExecutionSubtree(focus.rootId);
        if (cancelled) return;
        setSubtrees((prev) => ({ ...prev, [focus.rootId]: response }));
        const found = findPath(response.root, focus.executionId, focus.rootId, []);
        setExpandedKeys((prev) => {
          const next = new Set(prev);
          next.add(focus.rootId);
          (found?.expand ?? []).forEach((key) => next.add(key));
          return next;
        });
        setFocusKey(found?.key ?? focus.rootId);
      } catch (err: any) {
        if (!cancelled) setSubtreeError(err?.message ?? 'Failed to load sub-elements');
      }
    };
    void run();
    return () => {
      cancelled = true;
    };
  }, [focus]);

  // When the root of the run is not in the loaded page, read it and show it at the top.
  useEffect(() => {
    if (!focus || loadingList) return;
    if (items.some((item) => item.id === focus.rootId)) return;
    if (focusRoot?.id === focus.rootId) return;
    let cancelled = false;
    getExecutionLog(focus.rootId)
      .then((entry) => {
        if (!cancelled) setFocusRoot({ ...entry, childCount: Math.max(1, entry.childCount ?? 0) });
      })
      .catch((err: any) => {
        if (!cancelled) setError(err?.message ?? 'Failed to load the execution log entry');
      });
    return () => {
      cancelled = true;
    };
  }, [focus, loadingList, items, focusRoot]);

  const displayItems = useMemo(
    () => (focus && focusRoot && focusRoot.id === focus.rootId && !items.some((item) => item.id === focusRoot.id)
      ? [focusRoot, ...items]
      : items),
    [focus, focusRoot, items]
  );

  // Live updates: while any visible execution is still running, poll the list and
  // refresh any expanded running subtree so nested rows update without a reload.
  const hasRunning = useMemo(() => items.some((item) => item.finalStatus === 'running'), [items]);

  useEffect(() => {
    if (!hasRunning) return undefined;
    const interval = setInterval(() => {
      void fetchList(true);
      items.forEach((item) => {
        if (item.finalStatus === 'running' && expandedKeys.has(item.id)) {
          void loadSubtree(item.id);
        }
      });
    }, POLL_INTERVAL_MS);
    return () => clearInterval(interval);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [hasRunning, fetchList, expandedKeys, items]);

  const toggleSort = (column: ExecutionLogListSortBy) => {
    if (column === sortBy) {
      setSortDirection((previous) => (previous === 'asc' ? 'desc' : 'asc'));
      return;
    }
    setSortBy(column);
    setSortDirection(column === 'timestamp' ? 'desc' : 'asc');
  };

  const renderTimestamp = (timestampUtc: string) =>
    timestampMode === 'exact' ? formatExactTime(timestampUtc) : formatRelativeTime(timestampUtc);

  // Renders a sub-element node row and (when expanded) its descendants. The full
  // tree is already cached, so nested expansion is pure client-side state.
  const renderNodeRows = (node: ExecutionTreeNodeDto, parentKey: string, depth: number): React.ReactNode[] => {
    const nodeTimestamp = node.timestampUtc ? renderTimestamp(node.timestampUtc) : '';
    const row = projectNodeRow(node, parentKey, depth, nodeTimestamp);
    const expanded = expandedKeys.has(row.key);
    const rows: React.ReactNode[] = [
      <GridRowView key={row.key} row={row} expanded={expanded} highlighted={row.key === focusKey} onToggle={() => toggleKey(row.key)} />
    ];
    if (row.expandable && expanded) {
      node.children.forEach((child) => {
        rows.push(...renderNodeRows(child, row.key, depth + 1));
      });
    }
    return rows;
  };

  const renderSubtreeRows = (id: string): React.ReactNode[] => {
    if (loadingSubtreeId === id && !subtrees[id]) {
      return [
        <tr key={`${id}-loading`} className="execution-logs-subtree-row">
          <td colSpan={GRID_COLUMN_COUNT}><span className="form-hint">Loading sub-elements...</span></td>
        </tr>
      ];
    }
    if (subtreeError && expandedKeys.has(id) && !subtrees[id]) {
      return [
        <tr key={`${id}-error`} className="execution-logs-subtree-row">
          <td colSpan={GRID_COLUMN_COUNT}><span className="form-error" role="alert">{subtreeError}</span></td>
        </tr>
      ];
    }
    const subtree = subtrees[id];
    if (!subtree) {
      return [];
    }
    if (subtree.root.children.length === 0) {
      return [
        <tr key={`${id}-empty`} className="execution-logs-subtree-row">
          <td colSpan={GRID_COLUMN_COUNT}><span className="form-hint">No sub-elements were recorded.</span></td>
        </tr>
      ];
    }
    const rows: React.ReactNode[] = [];
    subtree.root.children.forEach((child) => {
      rows.push(...renderNodeRows(child, id, 1));
    });
    return rows;
  };

  return (
    <section className="execution-logs-list" aria-label="Execution logs list">
      {error && <div className="form-error" role="alert">{error}</div>}
      {loadingList && <div className="form-hint">Loading execution logs...</div>}
      {!loadingList && !error && displayItems.length === 0 && (
        <div className="form-hint">
          {verboseEnabled ? 'No execution logs found for the current filters.' : VERBOSE_OFF_EMPTY_TEXT}
        </div>
      )}

      {!loadingList && !error && displayItems.length > 0 && (
        <div className="execution-logs-scroll">
          <table className="execution-logs-table" role="table" aria-label="Execution logs">
            <colgroup>
              <col style={{ width: 48 }} />
              <col style={{ width: 210 }} />
              <col />
              <col style={{ width: 110 }} />
              <col style={{ width: 130 }} />
              <col style={{ width: 120 }} />
              <col style={{ width: 220 }} />
            </colgroup>
            <thead>
              <tr>
                <th className="execution-logs-expand-cell" aria-label="Expand" />
                <th>
                  <button type="button" className="execution-logs-sort" onClick={() => toggleSort('timestamp')}>
                    Time
                  </button>
                </th>
                <th>
                  <button type="button" className="execution-logs-sort" onClick={() => toggleSort('objectName')}>
                    Name
                  </button>
                </th>
                <th>Type</th>
                <th>
                  <button type="button" className="execution-logs-sort" onClick={() => toggleSort('status')}>
                    Status
                  </button>
                </th>
                <th>Origin</th>
                <th>Result</th>
              </tr>
            </thead>
            <tbody>
              {displayItems.map((item) => {
                const row = projectEntryRow(item, renderTimestamp(item.timestampUtc));
                const expanded = expandedKeys.has(item.id);
                return (
                  <React.Fragment key={item.id}>
                    <GridRowView row={row} expanded={expanded} highlighted={item.id === focusKey} onToggle={() => toggleTopLevel(item.id)} />
                    {expanded && renderSubtreeRows(item.id)}
                  </React.Fragment>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      {!loadingList && nextPageToken && <div className="form-hint">More logs are available.</div>}
    </section>
  );
};
