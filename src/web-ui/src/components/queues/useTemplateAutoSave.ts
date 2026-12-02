import { useCallback, useEffect, useRef, useState } from 'react';
import type { ConnectionState } from '../../hooks/useConnectionState';
import { QueueTemplateDetail, saveQueueTemplate } from '../../services/queueTemplates';
import { buildTemplateSaveEntries, TemplateEditRow } from './templateEntryEditing';

/** The time between the last input in a text, number, or time field and the save (feature 217, FR-002). */
export const AUTO_SAVE_DELAY_MS = 800;

export type TemplateSaveStatus = 'idle' | 'waiting' | 'saving' | 'saved' | 'error';

/** The state of the save of a running queue editor (feature 217, FR-003). */
export type TemplateSaveState = { status: TemplateSaveStatus; error?: string };

/** One row of the editor. The row ID is the key of the row in the editor. */
export type AutoSaveRow = TemplateEditRow & { rowId: string };

type Options = {
  /** The name of the linked template. The save writes under this name. */
  templateName: string | undefined;
  /** While the state is 'lost', the hook keeps the rows and sends nothing (FR-004c). */
  connectionState: ConnectionState;
  /**
   * Called after each successful save. `final` is true when no later input waits and the save sent every row: the editor
   * then shows the saved template, so the IDs of the new entries stay (FR-004b).
   */
  onSaved?: (saved: QueueTemplateDetail, final: boolean) => void;
};

const messageOf = (err: unknown): string => (err instanceof Error && err.message ? err.message : 'The save failed.');

// A Timer row needs a time of day or a relative offset (FR-004a). The server refuses a Timer row with neither.
const timerError = (row: AutoSaveRow): string | undefined => {
  const sched = row.schedule;
  if (!sched || sched.scheduleType !== 'Timer') return undefined;
  const mode = sched.timerMode ?? (sched.timerRelativeOffset ? 'relative' : 'timeOfDay');
  if (mode === 'relative') return sched.timerRelativeOffset ? undefined : 'A timer entry needs a relative offset.';
  return sched.timerTimeOfDay ? undefined : 'A timer entry needs a time of day.';
};

/**
 * Saves the rows of a running queue editor to the linked template with no click (feature 217). A switch, an order change,
 * an add, or a remove saves at once. A text, number, or time field saves 800 ms after the last input. One save runs at a
 * time, and an input during a save goes out after it with the latest rows.
 */
export const useTemplateAutoSave = ({ templateName, connectionState, onSaved }: Options) => {
  const [state, setState] = useState<TemplateSaveState>({ status: 'idle' });
  const stateRef = useRef<TemplateSaveState>(state);
  const latestRowsRef = useRef<AutoSaveRow[] | null>(null);
  const dirtyRef = useRef(false);
  const inFlightRef = useRef(false);
  const timerRef = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  const baselineRef = useRef(new Map<string, AutoSaveRow>());
  const idMapRef = useRef(new Map<string, string>());
  const mountedRef = useRef(true);
  const nameRef = useRef(templateName);
  const lostRef = useRef(connectionState === 'lost');
  const onSavedRef = useRef(onSaved);
  nameRef.current = templateName;
  lostRef.current = connectionState === 'lost';
  onSavedRef.current = onSaved;

  const publish = useCallback((next: TemplateSaveState) => {
    stateRef.current = next;
    if (mountedRef.current) setState(next);
  }, []);

  const entryIdOf = useCallback((row: AutoSaveRow): string | undefined => row.schedule?.templateEntryId ?? idMapRef.current.get(row.rowId), []);

  /** Remembers the rows as the saved version. The editor calls it after it reads the template. */
  const seed = useCallback((rows: AutoSaveRow[]) => {
    baselineRef.current = new Map();
    idMapRef.current = new Map();
    for (const row of rows) {
      const id = row.schedule?.templateEntryId;
      if (id) baselineRef.current.set(id, row);
    }
  }, []);

  const clearTimer = useCallback(() => {
    if (timerRef.current !== undefined) {
      clearTimeout(timerRef.current);
      timerRef.current = undefined;
    }
  }, []);

  const send = useCallback(async (): Promise<void> => {
    if (inFlightRef.current || !dirtyRef.current || lostRef.current) return;
    const name = nameRef.current;
    const rows = latestRowsRef.current;
    if (!name || !rows) return;
    dirtyRef.current = false;

    // FR-004a: a row that is not valid goes out with its last saved version, or stays out when it is new.
    const toSend: AutoSaveRow[] = [];
    let fieldError: string | undefined;
    for (const row of rows) {
      const problem = timerError(row);
      if (!problem) {
        toSend.push(row);
        continue;
      }
      fieldError ??= problem;
      const id = entryIdOf(row);
      const saved = id ? baselineRef.current.get(id) : undefined;
      if (saved) toSend.push({ ...saved, rowId: row.rowId });
    }

    inFlightRef.current = true;
    publish({ status: 'saving' });
    try {
      const saved = await saveQueueTemplate({
        name,
        entries: buildTemplateSaveEntries(toSend.map((row) => ({
          sequenceId: row.sequenceId,
          schedule: row.schedule ? { ...row.schedule, templateEntryId: entryIdOf(row) } : row.schedule,
        }))),
        overwrite: true,
      });
      const returned = Array.isArray(saved?.entries) ? saved.entries : [];
      if (returned.length === toSend.length) {
        toSend.forEach((row, index) => {
          const id = returned[index]?.entryId;
          if (!id) return;
          idMapRef.current.set(row.rowId, id);
          baselineRef.current.set(id, { ...row, schedule: row.schedule ? { ...row.schedule, templateEntryId: id } : row.schedule });
        });
      }
      inFlightRef.current = false;
      const final = !dirtyRef.current && !fieldError && returned.length === toSend.length && toSend.length === rows.length;
      onSavedRef.current?.(saved, final);
      if (dirtyRef.current) {
        // An input came during the save. The latest rows go out now, with no wait.
        void send();
        return;
      }
      publish(fieldError ? { status: 'error', error: fieldError } : { status: 'saved' });
    } catch (err: unknown) {
      inFlightRef.current = false;
      // The rows stay. "Try again" sends them again (FR-003).
      dirtyRef.current = true;
      publish({ status: 'error', error: messageOf(err) });
    }
  }, [publish, entryIdOf]);

  const schedule = useCallback((rows: AutoSaveRow[], options?: { immediate?: boolean }) => {
    latestRowsRef.current = rows;
    dirtyRef.current = true;
    clearTimer();
    publish({ status: inFlightRef.current ? 'saving' : 'waiting' });
    if (options?.immediate) {
      void send();
      return;
    }
    timerRef.current = setTimeout(() => {
      timerRef.current = undefined;
      void send();
    }, AUTO_SAVE_DELAY_MS);
  }, [publish, send, clearTimer]);

  /** Sends a waiting save at once. */
  const flush = useCallback(() => {
    if (timerRef.current === undefined) return;
    clearTimer();
    void send();
  }, [send, clearTimer]);

  /** Sends the rows of a failed save again. */
  const retry = useCallback(() => {
    if (!latestRowsRef.current) return;
    dirtyRef.current = true;
    void send();
  }, [send]);

  // FR-004c: when the connection comes back, the latest rows go out at once.
  useEffect(() => {
    if (connectionState === 'online' && dirtyRef.current && timerRef.current === undefined && stateRef.current.status !== 'error') {
      void send();
    }
  }, [connectionState, send]);

  // A save that is not done warns before the page closes.
  useEffect(() => {
    if (state.status !== 'saving' && state.status !== 'waiting' && state.status !== 'error') return undefined;
    const handler = (event: BeforeUnloadEvent) => {
      event.preventDefault();
      // Older browsers need a value.
      event.returnValue = '';
    };
    window.addEventListener('beforeunload', handler);
    return () => window.removeEventListener('beforeunload', handler);
  }, [state.status]);

  // A waiting save goes out when the editor closes (FR-004).
  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
      if (timerRef.current !== undefined) {
        clearTimer();
        void send();
      }
    };
  }, [send, clearTimer]);

  return { state, schedule, flush, retry, seed };
};
