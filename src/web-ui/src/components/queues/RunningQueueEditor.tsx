import React, { useCallback, useEffect, useRef, useState } from 'react';
import {
  EntryState,
  getQueueMonitor,
  QueueDetailDto,
  QueueEntryDto,
  runNextEntry,
  setQueueTemplateLink,
} from '../../services/queues';
import { ConnectionState } from '../../hooks/useConnectionState';
import { usePolling } from '../../hooks/usePolling';
import { SequenceDto } from '../../services/sequences';
import {
  getQueueTemplate,
  listQueueTemplates,
  QueueTemplateDetail,
  QueueTemplateSummary,
} from '../../services/queueTemplates';
import { EntrySchedule } from './QueueEntryList';
import { QueueSchedulingAreas } from './QueueSchedulingAreas';
import { QueueTemplateControls } from './QueueTemplateControls';
import { Button } from '../ui';
import { SchedulingAreasState } from './schedulingAreas';
import type { ParameterBinding } from '../parameters/types';
import { defaultEntrySchedule, scheduleFromTemplateEntry } from './templateEntryEditing';
import { AutoSaveRow, TemplateSaveState, useTemplateAutoSave } from './useTemplateAutoSave';

export const NO_TEMPLATE_MESSAGE = 'Link a template to edit this queue while it runs.';

export type RunningQueueEditorProps = {
  queue: Pick<QueueDetailDto, 'id' | 'linkedTemplateId' | 'linkedTemplateName' | 'entries'>;
  sequences: SequenceDto[];
  /**
   * Edits that the page already holds, for a queue that started while the operator edited it. The editor starts from them
   * and does not read the template.
   */
  carried?: { entries: QueueEntryDto[]; schedule: Record<string, EntrySchedule> };
  /** Called after each successful template save, so the page can read the waiting changes again. */
  onTemplateSaved?: () => void;
  /** Called each time the state of the save changes, so the page can ask before it leaves with edits that are not saved (feature 217). */
  onSaveStateChange?: (state: TemplateSaveState) => void;
  /** Called after a template is linked to a queue that had none. */
  onLinked?: () => void;
  /** The connection state. When it is 'lost', the editor reads no state and sends no Run next call (feature 184). */
  connectionState?: ConnectionState;
  /**
   * Places the two cards (feature 210). The detail page puts the Sequences card in the main column and the Template card
   * in the side column. Left out, the cards stack: Sequences first.
   */
  layout?: (parts: { sequences: React.ReactNode; template: React.ReactNode }) => React.ReactNode;
};

/** The hint under the Template card of a running queue (feature 210). */
export const RUNNING_EDIT_HINT = 'Changes save at once. They apply to the running queue after the current sequence.';

/** How often the editor reads the entry states from the monitor (feature 184). */
export const ENTRY_STATE_POLL_MS = 5000;

const toRows = (entries: QueueEntryDto[], schedule: Record<string, EntrySchedule>): AutoSaveRow[] =>
  entries.map((e) => ({ rowId: e.entryId, sequenceId: e.sequenceId, schedule: schedule[e.entryId] }));

const messageOf = (err: unknown, fallback: string): string => (err instanceof Error && err.message ? err.message : fallback);

/**
 * The editor of a running queue (feature 173). It reads and changes the linked template only. It never calls the
 * add-entry, remove-entry, or replace-entries calls of the queue. Each edit saves to the template at once or after a
 * short wait (feature 217). The server then applies the saved changes to the run at the next point between two sequences.
 */
export const RunningQueueEditor: React.FC<RunningQueueEditorProps> = ({
  queue,
  sequences,
  carried,
  onTemplateSaved,
  onSaveStateChange,
  onLinked,
  connectionState = 'online',
  layout,
}) => {
  const templateId = queue.linkedTemplateId;
  const lost = connectionState === 'lost';
  // Feature 184: the state of each entry comes from the monitor. The editor reads it again after each Run next call.
  const [entryStates, setEntryStates] = useState<Record<string, EntryState> | undefined>(undefined);
  const [queueRunning, setQueueRunning] = useState(true);
  const [runNextBusy, setRunNextBusy] = useState(false);
  const [runNextError, setRunNextError] = useState<string | undefined>(undefined);
  const runNextBusyRef = useRef(false);

  const loadEntryStates = useCallback(async () => {
    try {
      const monitor = await getQueueMonitor(queue.id);
      if (!monitor) return;
      setQueueRunning(Boolean(monitor.running));
      setEntryStates(monitor.entryStates ?? {});
    } catch {
      // Keep the old states. The next poll tries again.
    }
  }, [queue.id]);

  usePolling(() => { void loadEntryStates(); }, { intervalMs: ENTRY_STATE_POLL_MS, enabled: !lost });

  // One call at a time. The call is never sent again by the editor: a refused call shows its text (mobile principle 10).
  const handleRunNext = async (entryId: string) => {
    if (runNextBusyRef.current || lost) return;
    runNextBusyRef.current = true;
    setRunNextBusy(true);
    setRunNextError(undefined);
    try {
      await runNextEntry(queue.id, entryId);
    } catch (err: unknown) {
      setRunNextError(messageOf(err, 'Run next failed'));
    } finally {
      runNextBusyRef.current = false;
      setRunNextBusy(false);
      void loadEntryStates();
    }
  };
  const [entries, setEntries] = useState<QueueEntryDto[]>(carried?.entries ?? []);
  const [schedule, setSchedule] = useState<Record<string, EntrySchedule>>(carried?.schedule ?? {});
  const [templateName, setTemplateName] = useState<string | undefined>(queue.linkedTemplateName ?? undefined);
  const [loadError, setLoadError] = useState<string | undefined>(undefined);
  const newRowCounter = useRef(0);
  const carriedRef = useRef(carried);
  // The newest rows, for the save. A handler builds the next rows from them, so two quick edits lose nothing.
  const entriesRef = useRef(entries);
  const scheduleRef = useRef(schedule);

  const showTemplate = useCallback((template: QueueTemplateDetail) => {
    const rows = template.entries.map((entry, index) => ({ entry, id: entry.entryId ?? `row-${index}` }));
    const nextEntries = rows.map(({ entry, id }) => ({ entryId: id, sequenceId: entry.sequenceId, sequenceName: entry.sequenceName, stale: entry.stale }));
    const nextSchedule = Object.fromEntries(rows.map(({ entry, id }) => [id, scheduleFromTemplateEntry(entry)]));
    entriesRef.current = nextEntries;
    scheduleRef.current = nextSchedule;
    setEntries(nextEntries);
    setSchedule(nextSchedule);
    setTemplateName(template.name);
  }, []);

  const autoSave = useTemplateAutoSave({
    templateName,
    connectionState,
    onSaved: (saved, final) => {
      // Feature 217 (FR-004b): when no later edit waits, show the saved template, so the new entries keep their IDs.
      if (final) {
        showTemplate(saved);
        autoSave.seed(toRows(entriesRef.current, scheduleRef.current));
      }
      onTemplateSaved?.();
    },
  });

  useEffect(() => { onSaveStateChange?.(autoSave.state); }, [autoSave.state, onSaveStateChange]);

  const { seed } = autoSave;
  useEffect(() => {
    if (carriedRef.current) {
      // The page holds the edits. They are the saved version.
      seed(toRows(entriesRef.current, scheduleRef.current));
      return undefined;
    }
    if (!templateId) return undefined;
    let cancelled = false;
    getQueueTemplate(templateId)
      .then((template) => {
        if (cancelled) return;
        showTemplate(template);
        seed(toRows(entriesRef.current, scheduleRef.current));
        setLoadError(undefined);
      })
      .catch((err: unknown) => { if (!cancelled) setLoadError(messageOf(err, 'Failed to load the template')); });
    return () => { cancelled = true; };
  }, [templateId, showTemplate, seed]);

  // Each edit builds the next rows, keeps them in the refs, and asks the hook to save (feature 217).
  const commit = (nextEntries: QueueEntryDto[], nextSchedule: Record<string, EntrySchedule>, immediate: boolean) => {
    entriesRef.current = nextEntries;
    scheduleRef.current = nextSchedule;
    setEntries(nextEntries);
    setSchedule(nextSchedule);
    autoSave.schedule(toRows(nextEntries, nextSchedule), { immediate });
  };

  const patchSchedule = (entryId: string, patch: Partial<EntrySchedule>, immediate: boolean) => {
    const prev = scheduleRef.current;
    commit(entriesRef.current, { ...prev, [entryId]: { ...(prev[entryId] ?? defaultEntrySchedule()), ...patch } }, immediate);
  };

  const onAdd = (sequenceId: string) => {
    const id = `new-${newRowCounter.current++}`;
    const name = sequences.find((s) => s.id === sequenceId)?.name ?? null;
    commit(
      [...entriesRef.current, { entryId: id, sequenceId, sequenceName: name, stale: false }],
      { ...scheduleRef.current, [id]: defaultEntrySchedule() },
      true,
    );
  };

  const onRemove = (entryId: string) => {
    const nextSchedule = { ...scheduleRef.current };
    delete nextSchedule[entryId];
    commit(entriesRef.current.filter((e) => e.entryId !== entryId), nextSchedule, true);
  };

  const onReorderAndReassign = (next: SchedulingAreasState) => {
    const byId = new Map(entriesRef.current.map((e) => [e.entryId, e]));
    const ordered = next.orderedEntryIds.map((id) => byId.get(id)).filter((e): e is QueueEntryDto => Boolean(e));
    commit(ordered, next.schedule, true);
  };

  if (!templateId) {
    return <NoTemplateView queue={queue} onLinked={onLinked} layout={layout} />;
  }

  const templateCard = (
    <>
      <QueueTemplateControls
        templateOnly
        associatedTemplateName={templateName}
        associatedTemplateId={templateId}
        status="Running"
        onSaveTemplate={() => Promise.resolve()}
        onLoadTemplate={() => undefined}
        saveState={autoSave.state}
        onRetry={autoSave.retry}
      />
      <p className="form-hint queue-template-card__hint">{RUNNING_EDIT_HINT}</p>
    </>
  );
  const sequencesCard = (
    <>
      {loadError && <div className="form-error" role="alert">{loadError}</div>}
      {runNextError && <div className="form-error" role="alert">{runNextError}</div>}
      <QueueSchedulingAreas
        runNext={{ queueRunning, states: entryStates, busy: runNextBusy, lost, onRunNext: (entryId) => void handleRunNext(entryId) }}
        entries={entries}
        sequences={sequences}
        entrySchedule={schedule}
        onAdd={onAdd}
        onRemove={onRemove}
        onReorderAndReassign={onReorderAndReassign}
        onTimerTimeChange={(id, t) => patchSchedule(id, { timerTimeOfDay: t }, false)}
        onTimerModeChange={(id, mode) => patchSchedule(id, { timerMode: mode }, false)}
        onTimerRelativeOffsetChange={(id, offset) => patchSchedule(id, { timerMode: 'relative', timerRelativeOffset: offset }, false)}
        onToggleEnabled={(id, enabled) => patchSchedule(id, { enabled }, true)}
        onParameterValuesChange={(id: string, values: ParameterBinding[]) => patchSchedule(id, { parameterValues: values }, false)}
      />
    </>
  );
  return layout ? <>{layout({ sequences: sequencesCard, template: templateCard })}</> : <>{sequencesCard}{templateCard}</>;
};

type NoTemplateViewProps = Pick<RunningQueueEditorProps, 'queue' | 'onLinked' | 'layout'>;

/** A running queue with no linked template: the entries are read-only, and the operator can link a template. */
const NoTemplateView: React.FC<NoTemplateViewProps> = ({ queue, onLinked, layout }) => {
  const [templates, setTemplates] = useState<QueueTemplateSummary[]>([]);
  const [chosen, setChosen] = useState('');
  const [linking, setLinking] = useState(false);
  const [error, setError] = useState<string | undefined>(undefined);

  useEffect(() => {
    let cancelled = false;
    listQueueTemplates()
      .then((list) => { if (!cancelled) setTemplates(list ?? []); })
      .catch(() => { if (!cancelled) setTemplates([]); });
    return () => { cancelled = true; };
  }, []);

  const link = async () => {
    if (!chosen) return;
    setLinking(true);
    setError(undefined);
    try {
      await setQueueTemplateLink(queue.id, chosen);
      onLinked?.();
    } catch (err: unknown) {
      setError(messageOf(err, 'Failed to link the template'));
    } finally {
      setLinking(false);
    }
  };

  const templateCard = (
    <section className="ui-card-block queue-template-controls" aria-label="Queue templates">
      <h3>Template</h3>
      <p className="form-hint" role="status">{NO_TEMPLATE_MESSAGE}</p>
      <div className="queue-template-card__link">
        <label htmlFor="running-link-template">Template to link</label>
        <select id="running-link-template" value={chosen} onChange={(e) => setChosen(e.target.value)} disabled={linking}>
          <option value="">Select a template…</option>
          {templates.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
        </select>
        <Button icon="link" onClick={() => void link()} disabled={!chosen || linking}>Link template</Button>
      </div>
      {error && <div className="form-error" role="alert">{error}</div>}
    </section>
  );
  const sequencesCard = (
    <section className="ui-card-block queue-sequences" aria-label="Sequences">
      <h3>Sequences</h3>
      <ul className="queue-entries-readonly" aria-label="Queue sequences (read only)">
        {queue.entries.map((entry) => (
          <li key={entry.entryId}>{entry.sequenceName ?? entry.sequenceId}</li>
        ))}
      </ul>
    </section>
  );
  return layout ? <>{layout({ sequences: sequencesCard, template: templateCard })}</> : <>{sequencesCard}{templateCard}</>;
};
