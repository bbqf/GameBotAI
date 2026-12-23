import React, { useCallback, useEffect, useRef, useState } from 'react';
import { ConnectionState } from '../../hooks/useConnectionState';
import { usePolling } from '../../hooks/usePolling';
import { toggleTemplateEntry } from '../../lib/queueEntryToggle';
import { isFirstEntry, replaceScreen } from '../../lib/phoneHistory';
import { ApiError } from '../../lib/api';
import {
  getQueue,
  getQueueMonitor,
  runNextEntry,
  startQueue,
  stopQueue,
  QueueDetailDto,
  QueueDto,
  QueueMonitorDto
} from '../../services/queues';
import { getQueueTemplate, saveQueueTemplate, QueueTemplateDetail } from '../../services/queueTemplates';
import { NotLiveBadge } from './NotLiveBadge';
import { buildQueueActivity, buildScheduleRows, describeNow } from './queueActivity';
import { Button, FooterBar, Icon, IconButton as UiIconButton, ListView, RowActionMenu, StatusChip, Toggle, type RowAction } from '../ui';
import { NowRunningCard } from './NowRunningCard';
import { QueueSummaryCard } from './QueueSummaryCard';
import { AREA_LABELS, CANONICAL_AREA_ORDER, areaForScheduleType } from './schedulingAreas';
import { queueChipState, queueStatusInput, type QueueStatusInput } from './queueStatus';
import { loadQueueOverview } from '../../services/queueOverview';
import { filterQueues } from './queueFilter';
import { useQueuePauseCalls } from './QueueRowActions';
import { QueuePauseControls } from './QueuePauseControls';
import { TemplateChangesNotice } from './TemplateChangesNotice';
import { PhoneEntryPage } from './PhoneEntryPage';

export const PHONE_QUEUES_POLL_MS = 5000;

export type PhoneQueuesViewProps = {
  connectionState?: ConnectionState;
  /** Change this number to reload the data (for example after the connection returns). */
  reloadSignal?: number;
  /** The open queue. The owner of the history sets it. Null shows the list. */
  queueId?: string | null;
  /** Called with a queue id to open it, or with null to show the list. */
  onOpenQueue?: (id: string | null) => void;
  /** The open entry of the open queue (feature 185). Set, the view shows the entry page. */
  entryId?: string | null;
  /** Called with a queue id and an entry ID to open the entry page, or with a null entry ID to show the queue detail. */
  onOpenEntry?: (queueId: string, entryId: string | null) => void;
  /**
   * Called with the title for the app bar: the queue name on the detail page, the entry name on the entry page, or null
   * when the list shows (feature 210).
   */
  onTitleChange?: (title: string | null) => void;
  /** Opens the monitor of the emulator of a running queue (feature 239). */
  onOpenMonitor?: (sessionId: string, queueId: string) => void;
};

/** The text of a row of a template that needs an upgrade. Such an entry has no ID, so it cannot open (rule P-03). */
export const UPGRADE_HINT = 'Upgrade the template to open the entry settings.';

const errorText = (err: unknown): string =>
  err instanceof ApiError || err instanceof Error ? err.message : 'The request failed.';

const runLabel = (status: string) => (status === 'Running' ? 'Stop' : 'Start');

const QueueStatusChip: React.FC<{ queue: QueueStatusInput; monitor?: QueueMonitorDto | null }> = ({ queue, monitor }) => (
  <StatusChip {...queueChipState(queue, monitor)} testId="queue-status" />
);

/** The actions of one phone row: Start or Stop as the main icon, and a menu with Open and the pause action. */
const PhoneRowActions: React.FC<{
  queue: QueueDto;
  disabled: boolean;
  lost: boolean;
  onToggle: () => void;
  onOpen: () => void;
  onChanged: () => void;
  onError: (message: string) => void;
}> = ({ queue, disabled, lost, onToggle, onOpen, onChanged, onError }) => {
  const running = queue.status === 'Running';
  const pause = useQueuePauseCalls(queue, { onStart: () => undefined, onChanged, onError });
  const menu: RowAction[] = [{ id: 'open', label: 'Open', ariaLabel: `Open ${queue.name}`, icon: 'open', onSelect: onOpen }];
  if (running) menu.push({ ...pause.slot1Action, disabled: pause.slot1Action.disabled || lost });
  return (
    <>
      <UiIconButton
        icon={running ? 'stop' : 'play'}
        label={`${runLabel(queue.status)} ${queue.name}`}
        title={runLabel(queue.status)}
        size="touch"
        disabled={disabled}
        onClick={onToggle}
      />
      <RowActionMenu size="touch" label={`More actions for ${queue.name}`} actions={menu} />
    </>
  );
};
const StaleMark: React.FC = () => (
  <span className="phone-stale" data-testid="stale-mark">Old data</span>
);

/** Phone view of the queues: cards with a summary, the queue activity, start and stop, and the entry enable switches (contract C-08). */
export const PhoneQueuesView: React.FC<PhoneQueuesViewProps> = ({
  connectionState = 'online',
  reloadSignal = 0,
  queueId = null,
  onOpenQueue,
  entryId = null,
  onOpenEntry,
  onTitleChange,
  onOpenMonitor
}) => {
  const [queues, setQueues] = useState<QueueDto[] | null>(null);
  const [monitors, setMonitors] = useState<Record<string, QueueMonitorDto>>({});
  const [listStale, setListStale] = useState(false);
  const [detail, setDetail] = useState<QueueDetailDto | null>(null);
  const [template, setTemplate] = useState<QueueTemplateDetail | null>(null);
  const [monitor, setMonitor] = useState<QueueMonitorDto | null>(null);
  const [detailStale, setDetailStale] = useState(false);
  // True after the first full read of the detail, the template, and the monitor. The entry page waits for it.
  const [detailLoaded, setDetailLoaded] = useState(false);
  const [notFound, setNotFound] = useState(false);
  const [busy, setBusy] = useState(false);
  const [templateSaves, setTemplateSaves] = useState(0);
  const [message, setMessage] = useState<string | null>(null);
  // The name filter of the list (mockup 1). It stays while a queue is open.
  const [filterName, setFilterName] = useState('');
  const selectedRef = useRef<string | null>(queueId);
  selectedRef.current = queueId;
  const hasListRef = useRef(false);
  const hasDetailRef = useRef<string | null>(null);

  const lost = connectionState === 'lost';

  const loadList = useCallback(async () => {
    try {
      const overview = await loadQueueOverview();
      hasListRef.current = true;
      setQueues(overview.queues);
      setMonitors(overview.monitors);
      setListStale(false);
      setMessage(null);
    } catch (err) {
      if (hasListRef.current) {
        setListStale(true);
      } else {
        setMessage(errorText(err));
        setQueues([]);
      }
    }
  }, []);

  const loadDetail = useCallback(async () => {
    const id = selectedRef.current;
    if (!id) return;
    let failed = false;
    let d: QueueDetailDto;
    try {
      d = await getQueue(id);
    } catch (err) {
      if (selectedRef.current !== id) return;
      if (err instanceof ApiError && err.status === 404) {
        setNotFound(true);
        return;
      }
      if (hasDetailRef.current === id) setDetailStale(true);
      else setMessage(errorText(err));
      return;
    }
    if (selectedRef.current !== id) return;
    setNotFound(false);
    hasDetailRef.current = id;
    setDetail(d);
    let t: QueueTemplateDetail | null = null;
    if (d.linkedTemplateId) {
      try {
        t = await getQueueTemplate(d.linkedTemplateId);
      } catch (err) {
        failed = true;
        if (selectedRef.current === id) setMessage(errorText(err));
      }
    }
    let m: QueueMonitorDto | null = null;
    try {
      m = (await getQueueMonitor(id)) ?? null;
    } catch {
      failed = true;
    }
    if (selectedRef.current !== id) return;
    if (!failed || t) setTemplate(t);
    if (m) setMonitor(m);
    setDetailStale(failed);
    setDetailLoaded(true);
    if (!failed) setMessage(null);
  }, []);

  usePolling(() => { void loadList(); }, { intervalMs: PHONE_QUEUES_POLL_MS, enabled: !queueId && !lost });
  usePolling(() => { void loadDetail(); }, { intervalMs: PHONE_QUEUES_POLL_MS, enabled: !!queueId && !lost });

  // When the connection is lost at the start, load the data once so the screen is not empty.
  useEffect(() => {
    if (!lost) return;
    if (!queueId && queues === null) void loadList();
    if (queueId && !detail) void loadDetail();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [lost, queueId]);

  const firstReload = useRef(true);
  useEffect(() => {
    if (firstReload.current) {
      firstReload.current = false;
      return;
    }
    if (selectedRef.current) void loadDetail();
    else void loadList();
  }, [reloadSignal, loadList, loadDetail]);

  // A new queue id clears the data of the old queue.
  useEffect(() => {
    hasDetailRef.current = null;
    setDetail(null);
    setTemplate(null);
    setMonitor(null);
    setDetailStale(false);
    setDetailLoaded(false);
    setNotFound(false);
    setMessage(null);
  }, [queueId]);

  // Back from the entry page: the list shows again at the place where the operator left it (quickstart, phone step 5).
  const scrollBeforeEntry = useRef<number | null>(null);
  const wasOnEntry = useRef(false);
  useEffect(() => {
    if (entryId) {
      wasOnEntry.current = true;
      return;
    }
    if (wasOnEntry.current && scrollBeforeEntry.current !== null) {
      const top = scrollBeforeEntry.current;
      window.requestAnimationFrame(() => window.scrollTo(0, top));
    }
    wasOnEntry.current = false;
  }, [entryId]);

  // The app bar shows the queue name on the detail page and the entry name on the entry page (feature 210).
  const entryTitle = (() => {
    if (!entryId || !template) return null;
    const entry = template.entries.find((e) => e.entryId === entryId);
    return entry ? entry.sequenceName ?? entry.sequenceId : null;
  })();
  const title = !queueId ? null : entryId ? entryTitle ?? detail?.name ?? null : detail?.name ?? null;
  useEffect(() => {
    onTitleChange?.(title);
  }, [title, onTitleChange]);

  const openEntry = (id: string, entry: string) => {
    scrollBeforeEntry.current = window.scrollY;
    onOpenEntry?.(id, entry);
  };

  const open = (id: string) => onOpenQueue?.(id);

  /** On-screen back of the entry page: back in the history, or the queue detail when this is the first entry. */
  const closeEntry = () => {
    if (!isFirstEntry()) {
      window.history.back();
      return;
    }
    if (queueId) {
      replaceScreen({ area: 'queues', queueId, entryId: null });
      onOpenEntry?.(queueId, null);
    }
  };

  const goToList = () => {
    replaceScreen({ area: 'queues', queueId: null });
    onOpenQueue?.(null);
  };

  const toggleRun = async (queue: Pick<QueueDto, 'id' | 'status'>) => {
    if (busy || lost) return;
    setBusy(true);
    setMessage(null);
    try {
      const updated = queue.status === 'Running' ? await stopQueue(queue.id) : await startQueue(queue.id);
      setQueues((prev) => (prev ?? []).map((q) => (q.id === queue.id ? { ...q, ...updated } : q)));
      setDetail((prev) => (prev && prev.id === queue.id ? { ...prev, ...updated } : prev));
    } catch (err) {
      setMessage(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  const toggleEntry = async (index: number) => {
    if (!template || busy || lost) return;
    setBusy(true);
    setMessage(null);
    try {
      const saved = await saveQueueTemplate(toggleTemplateEntry(template, index));
      setTemplate(saved);
      // A switch on a running queue changes the template only. The notice reads the waiting changes again.
      setTemplateSaves((count) => count + 1);
    } catch (err) {
      setMessage(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  /**
   * Run next (feature 184): one call, no retry (mobile principle 10). The detail is read again after the call, so the row
   * shows the new state. A refused call shows its text in the message area.
   */
  const runNext = async (queueIdToRun: string, entryId: string) => {
    if (busy || lost) return;
    setBusy(true);
    setMessage(null);
    let refused: string | null = null;
    try {
      await runNextEntry(queueIdToRun, entryId);
    } catch (err) {
      refused = errorText(err);
    }
    setBusy(false);
    // The read clears the message on success, so the text of a refused call is set after it.
    await loadDetail();
    if (refused) setMessage(refused);
  };

  if (queueId) {
    if (notFound) {
      return (
        <section className="phone-queue-detail" data-testid="phone-queue-detail">
          <p role="alert">Queue not found</p>
          <Button onClick={goToList}>Go to the queue list</Button>
        </section>
      );
    }
    const rows = detail ? buildScheduleRows(monitor, template, detail) : [];
    if (entryId) {
      // The entry page waits for the first full read, so a reload does not flash "Entry not found".
      if (!detailLoaded || !detail) {
        return (
          <section className="phone-queue-detail" data-testid="phone-queue-detail">
            {message ? <p className="form-hint" role="alert">{message}</p> : <p role="status">Loading…</p>}
          </section>
        );
      }
      return (
        <PhoneEntryPage
          detail={detail}
          template={template}
          entryId={entryId}
          connectionState={connectionState}
          onBack={closeEntry}
          onSaved={(saved) => {
            setTemplate(saved);
            // A save on a running queue changes the template only. The notice reads the waiting changes again.
            setTemplateSaves((count) => count + 1);
          }}
        />
      );
    }
    const running = detail?.status === 'Running';
    const openMonitor = onOpenMonitor && detail ? (sessionId: string) => onOpenMonitor(sessionId, detail.id) : undefined;
    // The rows of each group, in the order of the groups. Without a template the rows have no group.
    const groups: { id: string; title: string | null; rows: typeof rows }[] = [];
    if (template) {
      for (const areaId of CANONICAL_AREA_ORDER) {
        const inGroup = rows.filter((row) => {
          const entry = template.entries[row.index];
          return entry ? areaForScheduleType(entry.scheduleType) === areaId : areaId === 'oncePerRun';
        });
        if (inGroup.length > 0) groups.push({ id: areaId, title: AREA_LABELS[areaId], rows: inGroup });
      }
    } else if (rows.length > 0) {
      groups.push({ id: 'all', title: null, rows });
    }
    return (
      <section className="phone-queue-detail" data-testid="phone-queue-detail">
        {!detail && !message && <p role="status">Loading…</p>}
        {message && <p className="form-hint" role="alert">{message}</p>}
        {detail && (
          <>
            <div className="phone-queue-detail__row">
              <QueueStatusChip queue={queueStatusInput(detail, detail.health)} monitor={monitor} />
              {detail.health?.deviceLiveness?.state === 'not_live' && <NotLiveBadge />}
              {detailStale && <StaleMark />}
            </div>
            {running && (
              <TemplateChangesNotice
                queueId={detail.id}
                hasTemplate={Boolean(detail.linkedTemplateId)}
                paused={detail.health?.operatorPause === 'paused'}
                refreshKey={templateSaves}
                enabled={!lost}
                onChanged={() => void loadDetail()}
              />
            )}
            {running ? (
              <NowRunningCard
                snapshot={monitor ?? undefined}
                activity={buildQueueActivity(queueStatusInput(detail, detail.health), monitor)}
                phone
                onOpenMonitor={openMonitor}
              />
            ) : (
              <section className="ui-card-block phone-queue-activity" aria-label="Queue activity">
                <h3>Activity</h3>
                <dl className="ui-kv">
                  <div className="ui-kv__row">
                    <dt className="ui-kv__label">Now</dt>
                    <dd className="ui-kv__value" data-testid="queue-now">{describeNow(monitor)}</dd>
                  </div>
                  {monitor?.lastOutcome && (
                    <div className="ui-kv__row" data-testid="queue-last-outcome">
                      <dt className="ui-kv__label">Last result</dt>
                      <dd className="ui-kv__value">
                        {monitor.lastOutcome.status}
                        {monitor.lastOutcome.summary ? ` - ${monitor.lastOutcome.summary}` : ''}
                      </dd>
                    </div>
                  )}
                </dl>
              </section>
            )}
            <section className="ui-card-block phone-sequences" aria-label="Sequences">
              <h3>Sequences</h3>
              {rows.length === 0 ? (
                <p className="form-hint">This queue has no entries.</p>
              ) : (
                <>
                  {!template && (
                    <p className="form-hint">
                      {detail.linkedTemplateId
                        ? 'The linked template did not load. The switches are read-only.'
                        : 'No template is linked to this queue. The switches are read-only.'}
                    </p>
                  )}
                  <ul className="phone-card-list phone-sequences__list" aria-label="Queue schedule">
                  {groups.map((group) => (
                    <React.Fragment key={group.id}>
                      {group.title && <li role="presentation" className="phone-sequences__title">{group.title}</li>}
                        {group.rows.map((row) => (
                          <li key={row.key} className={row.enabled ? 'phone-schedule-row' : 'phone-schedule-row phone-schedule-row--disabled'}>
                            {row.entryId ? (
                              <button
                                type="button"
                                className="phone-card__body phone-schedule-row__open"
                                aria-label={`Entry settings for ${row.name}`}
                                onClick={() => openEntry(detail.id, row.entryId as string)}
                              >
                                <span className="phone-card__title" title={row.name}>{row.name}</span>
                                <span className="phone-card__summary" title={row.timingText}>
                                  {row.enabled ? row.timingText : 'disabled'}
                                </span>
                              </button>
                            ) : (
                              <div className="phone-card__body">
                                <span className="phone-card__title" title={row.name}>{row.name}</span>
                                <span className="phone-card__summary" title={row.timingText}>
                                  {row.enabled ? row.timingText : 'disabled'}
                                </span>
                                {template?.needsUpgrade && <span className="phone-schedule-row__hint">{UPGRADE_HINT}</span>}
                              </div>
                            )}
                            {running && row.enabled && row.entryId && (
                              <UiIconButton
                                icon="runNext"
                                label={`Run next ${row.name}`}
                                title={row.entryState === 'idle' ? 'Run next' : row.timingText}
                                size="touch"
                                disabled={busy || lost || row.entryState !== 'idle'}
                                onClick={() => void runNext(detail.id, row.entryId as string)}
                              />
                            )}
                            {row.entryId && <Icon name="open" />}
                            <Toggle
                              checked={row.enabled}
                              hideLabel
                              label={row.name}
                              disabled={!template || busy || lost}
                              onChange={() => void toggleEntry(row.index)}
                            />
                          </li>
                        ))}
                    </React.Fragment>
                  ))}
                  </ul>
                </>
              )}
              {template && !running && <p className="form-hint">Changes apply when the queue starts again.</p>}
              <p className="form-hint">Use a larger screen to edit schedules.</p>
            </section>
            <QueueSummaryCard
              detail={detail}
              running={Boolean(running)}
              phone
              sessionId={running ? monitor?.sessionId : null}
              onOpenMonitor={openMonitor}
            />
            <FooterBar
              right={running ? (
                <>
                  <QueuePauseControls variant="button" queueId={detail.id} health={detail.health ?? null} onChanged={() => void loadDetail()} />
                  <Button variant="danger-outline" icon="stop" disabled={busy || lost} onClick={() => void toggleRun(detail)}>Stop</Button>
                </>
              ) : (
                <Button variant="primary" icon="play" className="ui-button--block" disabled={busy || lost} onClick={() => void toggleRun(detail)}>Start</Button>
              )}
            />
          </>
        )}
      </section>
    );
  }

  const visibleQueues = queues === null ? [] : filterQueues(queues, filterName, '', monitors);

  return (
    <section className="phone-queues" data-testid="phone-queues">
      {message && <p className="form-hint" role="alert">{message}</p>}
      {listStale && <StaleMark />}
      {queues === null && <p role="status">Loading…</p>}
      {queues !== null && queues.length === 0 && !message && <p>No queues yet. Use a larger screen to create one.</p>}
      {queues !== null && queues.length > 0 && (
        <div className="ui-filter-bar ui-filter-bar--phone">
          <input
            type="search"
            aria-label="Filter by name"
            placeholder="Filter by name"
            value={filterName}
            onChange={(e) => setFilterName(e.target.value)}
          />
        </div>
      )}
      {queues !== null && queues.length > 0 && visibleQueues.length === 0 && (
        <p className="form-hint">No queues agree with the filter.</p>
      )}
      {queues !== null && visibleQueues.length > 0 && (
        <ListView<QueueDto>
          mode="phone"
          ariaLabel="Queues"
          columns={[{ id: 'name', header: 'Name', width: 'flex', render: (q) => q.name, text: (q) => q.name }]}
          rows={visibleQueues}
          getRowKey={(q) => q.id}
          rowTestId={(q) => `queue-card-${q.id}`}
          onRowClick={(q) => open(q.id)}
          phone={{
            title: (q) => q.name,
            chip: (q) => <StatusChip {...queueChipState(q, monitors[q.id])} testId="queue-status" />,
            meta: (q) => (
              <>
                {buildQueueActivity(q, monitors[q.id])}
                {listStale ? ' (old data)' : ''}
                {q.status === 'Running' && q.deviceLiveness === 'not_live' && <NotLiveBadge />}
              </>
            ),
          }}
          renderPhoneActions={(q) => (
            <PhoneRowActions
              queue={q}
              disabled={busy || lost}
              lost={lost}
              onToggle={() => void toggleRun(q)}
              onOpen={() => open(q.id)}
              onChanged={() => void loadList()}
              onError={setMessage}
            />
          )}
        />
      )}    </section>
  );
};
