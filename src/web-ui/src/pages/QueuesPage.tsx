import React, { useCallback, useEffect, useRef, useState } from 'react';
import {
  QueueDto,
  QueueDetailDto,
  QueueMonitorDto,
  listQueues,
  getQueue,
  createQueue,
  updateQueue,
  deleteQueue,
  duplicateQueue,
  addQueueEntry,
  removeQueueEntry,
  replaceQueueEntries,
  setQueueTemplateLink,
  setQueueGameLink,
  startQueue,
  stopQueue,
} from '../services/queues';
import { listSequences, SequenceDto } from '../services/sequences';
import { loadQueueOverview } from '../services/queueOverview';
import { NotLiveBadge } from '../components/queues/NotLiveBadge';
import { QueueFormValue, isValidSmartWindow } from '../components/queues/QueueForm';
import { hasRecoveryErrors, recoveryFieldErrors, recoveryFormFromDto, recoveryToSend } from '../components/queues/deviceRecoveryForm';
import { QueueRowActions } from '../components/queues/QueueRowActions';
import { EntrySchedule } from '../components/queues/QueueEntryList';
import { QueueSchedulingAreas } from '../components/queues/QueueSchedulingAreas';
import type { ParameterBinding } from '../components/parameters/types';
import { SchedulingAreasState } from '../components/queues/schedulingAreas';
import { QueueTemplateControls } from '../components/queues/QueueTemplateControls';
import { RunningQueueEditor } from '../components/queues/RunningQueueEditor';
import type { TemplateSaveState } from '../components/queues/useTemplateAutoSave';
import { QueueDetail } from '../components/queues/QueueDetail';
import { QueueSettingsPage } from '../components/queues/QueueSettingsPage';
import { buildTemplateSaveEntries, scheduleFromTemplateEntry } from '../components/queues/templateEntryEditing';
import { QueueGameControls } from '../components/queues/QueueGameControls';
import { Button, ConfirmDialog, ListView, PageHeader, StatusChip, type ListColumn } from '../components/ui';
import { queueChipState } from '../components/queues/queueStatus';
import { DuplicateQueueModal, DuplicateQueueEmulator } from '../components/queues/DuplicateQueueModal';
import { saveQueueTemplate, getQueueTemplate, listQueueTemplates, ScheduleType, QueueTemplateEntryDto } from '../services/queueTemplates';
import { sameSequenceOrder } from '../lib/sequenceOrder';
import { ApiError } from '../lib/api';
import { useLeaveGuard } from '../hooks/useLeaveGuard';
import { requestLeave } from '../lib/leaveGuard';
import { usePolling } from '../hooks/usePolling';
import { buildQueueActivity } from '../components/queues/queueActivity';
import { QUEUE_STATUS_FILTER_OPTIONS, filterQueues, type QueueStatusFilter } from '../components/queues/queueFilter';

/** How often the open Edit page checks whether its queue has started (feature 173). */
const START_CHECK_INTERVAL_MS = 5000;

/** How often the list reads the queues and the monitor of each running queue (feature 173). The phone list uses the same time. */
const LIST_POLL_INTERVAL_MS = 5000;

/**
 * The window to send (feature 189). A window out of range is sent only when the switch is on, where the form blocks the
 * save. With the switch off, the stored window stays.
 */
const smartWindowToSend = (form: QueueFormValue): number | undefined =>
  form.smartScheduling || isValidSmartWindow(form.smartSchedulingWindowMinutes) ? form.smartSchedulingWindowMinutes : undefined;

/** Gives the deviceRecovery member of a request, or nothing when the request must have no member (feature 199). */
const recoveryMember = (form: QueueFormValue) => {
  const deviceRecovery = recoveryToSend(form);
  return deviceRecovery === undefined ? {} : { deviceRecovery };
};

/** The form value of a stored queue. */
const formFromQueue = (q: QueueDetailDto): QueueFormValue => ({ name: q.name, emulatorSerial: q.emulatorSerial, cycleExecution: q.cycleExecution, pauseWhenIdle: q.pauseWhenIdle, idleThresholdSeconds: q.idleThresholdSeconds, emulatorInstanceName: q.emulatorInstanceName ?? '', emulatorInstanceIndex: q.emulatorInstanceIndex ?? null, resumeOnServiceStart: q.resumeOnServiceStart ?? false, smartScheduling: q.smartScheduling ?? false, smartSchedulingWindowMinutes: q.smartSchedulingWindowMinutes ?? 15, ...recoveryFormFromDto(q.deviceRecovery) });

const emptyForm: QueueFormValue = { name: '', emulatorSerial: '', cycleExecution: false, pauseWhenIdle: false, idleThresholdSeconds: 30, emulatorInstanceName: '', emulatorInstanceIndex: null, resumeOnServiceStart: false, smartScheduling: false, smartSchedulingWindowMinutes: 15, ...recoveryFormFromDto(null) };

/** The columns of the Queues list (feature 202). The widths are fixed, so a status change does not move a column. */
const queueColumns = (monitors: Record<string, QueueMonitorDto>): ListColumn<QueueDto>[] => [
  { id: 'name', header: 'Name', width: 'flex', render: (q) => q.name, text: (q) => q.name },
  { id: 'cycle', header: 'Cycle', width: 96, render: (q) => (q.cycleExecution ? 'On' : 'Off'), text: (q) => (q.cycleExecution ? 'On' : 'Off') },
  { id: 'status', header: 'Status', width: 132, render: (q) => <StatusChip {...queueChipState(q, monitors[q.id])} testId="queue-status" /> },
  {
    id: 'activity',
    header: 'Activity',
    width: 320,
    cellTestId: 'queue-activity',
    render: (q) => (
      <>
        {buildQueueActivity(q, monitors[q.id])}
        {q.status === 'Running' && q.deviceLiveness === 'not_live' && <> <NotLiveBadge /></>}
      </>
    ),
    text: (q) => buildQueueActivity(q, monitors[q.id]),
  },
];

export type QueuesPageProps = {
  /** The queue that the page opens at its mount, one time (feature 239). */
  openQueueId?: string | null;
  /** Opens the monitor of the emulator of a running queue (feature 239). */
  onOpenMonitor?: (sessionId: string, queueId: string) => void;
};

export const QueuesPage: React.FC<QueuesPageProps> = ({ openQueueId, onOpenMonitor }) => {
  const [queues, setQueues] = useState<QueueDto[]>([]);
  // The monitor of each running queue, for the Activity column. A queue with no entry has no data (not loaded, or the call failed).
  const [monitors, setMonitors] = useState<Record<string, QueueMonitorDto>>({});
  const [sequences, setSequences] = useState<SequenceDto[]>([]);
  const [loading, setLoading] = useState(false);
  const [tableError, setTableError] = useState<string | undefined>(undefined);
  const [tableMessage, setTableMessage] = useState<string | undefined>(undefined);
  // The error of the queue that the page opens at its mount. A good read of the list does not clear it.
  const [openError, setOpenError] = useState<string | undefined>(undefined);
  // The filter bar of the list (mockup 1). The filters stay while a queue is open.
  const [filterName, setFilterName] = useState('');
  const [filterStatus, setFilterStatus] = useState<QueueStatusFilter>('');

  const [creating, setCreating] = useState(false);
  // True while the settings page of the open queue shows (feature 210).
  const [settingsOpen, setSettingsOpen] = useState(false);
  // The form values at the time the settings page opened. The page is dirty when the form differs from them.
  const [initialForm, setInitialForm] = useState<QueueFormValue>(emptyForm);
  const [form, setForm] = useState<QueueFormValue>(emptyForm);
  const [fieldErrors, setFieldErrors] = useState<{ name?: string; emulatorSerial?: string } | undefined>(undefined);
  const [formError, setFormError] = useState<string | undefined>(undefined);
  const [submitting, setSubmitting] = useState(false);

  // Inline save outcomes shown at the click site (replaces the page-top banner for these two saves).
  const [queueSaveResult, setQueueSaveResult] = useState<{ kind: 'success' | 'error'; message: string } | undefined>(undefined);
  const [templateSaveResult, setTemplateSaveResult] = useState<{ kind: 'success' | 'error'; message: string } | undefined>(undefined);

  const [detail, setDetail] = useState<QueueDetailDto | undefined>(undefined);
  // The queue that the Delete item of the row menu asks about (feature 202).
  const [deleteTarget, setDeleteTarget] = useState<{ id: string; name: string } | undefined>(undefined);
  const [deleteBusy, setDeleteBusy] = useState(false);
  const [duplicateSource, setDuplicateSource] = useState<QueueDto | undefined>(undefined);
  const [duplicateError, setDuplicateError] = useState<string | undefined>(undefined);
  const [associatedTemplateName, setAssociatedTemplateName] = useState<string | undefined>(undefined);
  const [pendingLoad, setPendingLoad] = useState<{ name: string; sequenceIds: string[]; templateId: string; templateEntries?: QueueTemplateEntryDto[] } | undefined>(undefined);
  const [pendingReload, setPendingReload] = useState<{ name: string; sequenceIds: string[]; templateId: string; templateEntries?: QueueTemplateEntryDto[] } | undefined>(undefined);

  // Per-entry schedule state (UI-local; not stored in the runtime API).
  // Keys are entryIds from the runtime queue entries.
  const [entrySchedule, setEntrySchedule] = useState<Record<string, EntrySchedule>>({});

  // True when the queue started while the operator edited it. The running editor then keeps the unsaved edits (feature 173).
  const [saveState, setSaveState] = useState<TemplateSaveState>({ status: 'idle' });
  const [pendingLeave, setPendingLeave] = useState<(() => void) | undefined>(undefined);
  const [startedDuringEdit, setStartedDuringEdit] = useState(false);
  // Counts the template saves of the running editor, so the notice of waiting changes reads again.
  const [templateSavedTick, setTemplateSavedTick] = useState(0);
  const detailRef = useRef<QueueDetailDto | undefined>(undefined);
  detailRef.current = detail;

  const refresh = useCallback(async () => {
    setLoading(true);
    try {
      const data = await listQueues();
      setQueues(data);
      setTableError(undefined);
    } catch (err: any) {
      setQueues([]);
      setTableError(err?.message ?? 'Failed to load queues');
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void refresh();
    listSequences().then(setSequences).catch(() => setSequences([]));
  }, [refresh]);

  // A stopped queue can start while its Edit page is open. Only the status changes: the form and the working entries stay.
  // The end of a run is shown by the monitor, which offers the way back to the editor.
  const openId = detail?.id;
  useEffect(() => {
    if (!openId || creating) return;
    const timer = setInterval(() => {
      void getQueue(openId)
        .then((fresh) => {
          const current = detailRef.current;
          if (!fresh || !current || current.id !== openId) return;
          if (current.status === 'Stopped' && fresh.status === 'Running') {
            setStartedDuringEdit(true);
            setDetail({ ...current, status: 'Running' });
          }
        })
        .catch(() => undefined);
    }, START_CHECK_INTERVAL_MS);
    return () => clearInterval(timer);
  }, [openId, creating]);

  const reloadDetail = useCallback(async (id: string) => {
    try {
      setDetail(await getQueue(id));
    } catch (err: any) {
      setFormError(err?.message ?? 'Failed to load queue');
    }
  }, []);

  const openCreate = () => {
    setOpenError(undefined);
    setCreating(true);
    setSettingsOpen(false);
    setDetail(undefined);
    setForm(emptyForm);
    setInitialForm(emptyForm);
    setTableMessage(undefined);
    setFieldErrors(undefined);
    setFormError(undefined);
    setQueueSaveResult(undefined);
    setTemplateSaveResult(undefined);
  };

  const openEdit = async (id: string) => {
    setOpenError(undefined);
    setCreating(false);
    setSettingsOpen(false);
    setFieldErrors(undefined);
    setFormError(undefined);
    setQueueSaveResult(undefined);
    setTemplateSaveResult(undefined);
    setStartedDuringEdit(false);
    const q = await getQueue(id);
    setDetail(q);
    setAssociatedTemplateName(q.linkedTemplateName ?? undefined);
    setForm(formFromQueue(q));
    setInitialForm(formFromQueue(q));

    // Restore per-entry schedule state from the linked template so that the editor
    // reflects previously saved schedule types and saving doesn't overwrite them with OncePerRun.
    if (q.linkedTemplateId && q.entries.length > 0) {
      try {
        const tpl = await getQueueTemplate(q.linkedTemplateId);
        setEntrySchedule(buildScheduleFromTemplateEntries(q.entries.map((e) => e.entryId), tpl.entries));
      } catch {
        // Template may have been deleted; leave entrySchedule empty (defaults to OncePerRun).
      }
    }
  };

  /** Opens the settings page of the open queue. The form starts from the stored values. */
  const openSettings = () => {
    if (!detail) return;
    const values = formFromQueue(detail);
    setForm(values);
    setInitialForm(values);
    setFieldErrors(undefined);
    setFormError(undefined);
    setQueueSaveResult(undefined);
    // The running editor closes, so a later leave must not ask about its old save state (feature 239).
    setSaveState({ status: 'idle' });
    setSettingsOpen(true);
  };

  /** Leaves the settings page and shows the detail page again. */
  const closeSettings = () => {
    setSettingsOpen(false);
    setFieldErrors(undefined);
    setFormError(undefined);
    setQueueSaveResult(undefined);
    if (detail) setForm(formFromQueue(detail));
  };

  /**
   * Feature 217: the editor of a running queue saves by itself. When a save failed or still runs, a leave asks first.
   * A waiting save goes out when the editor closes, so it needs no question. Feature 239: the navigation controls of
   * the app ask the same question through the leave guard.
   */
  useLeaveGuard(saveState.status === 'error' || saveState.status === 'saving', (proceed) => setPendingLeave(() => proceed));

  const closeForms = () => {
    setSaveState({ status: 'idle' });
    setCreating(false);
    setSettingsOpen(false);
    setDetail(undefined);
    setForm(emptyForm);
    setFieldErrors(undefined);
    setFormError(undefined);
    setQueueSaveResult(undefined);
    setTemplateSaveResult(undefined);
    setAssociatedTemplateName(undefined);
    setEntrySchedule({});
    setStartedDuringEdit(false);
  };

  const buildScheduleFromTemplateEntries = (runtimeEntryIds: string[], tplEntries: QueueTemplateEntryDto[]): Record<string, EntrySchedule> => {
    const schedule: Record<string, EntrySchedule> = {};
    runtimeEntryIds.forEach((entryId, i) => {
      const tplEntry = tplEntries[i];
      if (tplEntry) {
        schedule[entryId] = scheduleFromTemplateEntry(tplEntry);
      } else {
        schedule[entryId] = { scheduleType: 'OncePerRun', timerTimeOfDay: '' };
      }
    });
    return schedule;
  };

  // Feature 239: the back arrow of the Monitor page opens this page with the queue of the emulator.
  useEffect(() => {
    if (!openQueueId) return;
    void openEdit(openQueueId).catch((err: any) => setOpenError(err?.message ?? 'Failed to load queue'));
    // Only the mount opens the queue. The page does not open it again when the operator goes to the list.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const validate = (): boolean => {
    const errs: { name?: string; emulatorSerial?: string } = {};
    if (!form.name.trim()) errs.name = 'Name is required';
    if (creating && !form.emulatorSerial.trim()) errs.emulatorSerial = 'Emulator is required';
    setFieldErrors(Object.keys(errs).length ? errs : undefined);
    // Feature 189: the form shows the range message at the window field. A save waits for a valid window.
    const windowOk = !form.smartScheduling || isValidSmartWindow(form.smartSchedulingWindowMinutes);
    // Feature 199: the form shows the recovery messages at their fields. A save waits for valid recovery values.
    const recoveryOk = !hasRecoveryErrors(recoveryFieldErrors(form, form.emulatorInstanceName));
    return Object.keys(errs).length === 0 && windowOk && recoveryOk;
  };

  const submitForm = async () => {
    if (!validate()) return;
    setSubmitting(true);
    setFormError(undefined);
    setQueueSaveResult(undefined);
    try {
      if (creating) {
        const created = await createQueue({ name: form.name.trim(), emulatorSerial: form.emulatorSerial.trim(), cycleExecution: form.cycleExecution, pauseWhenIdle: form.pauseWhenIdle, idleThresholdSeconds: form.idleThresholdSeconds, emulatorInstanceName: form.emulatorInstanceName.trim() || null, emulatorInstanceIndex: form.emulatorInstanceIndex, resumeOnServiceStart: form.resumeOnServiceStart, smartScheduling: form.smartScheduling, smartSchedulingWindowMinutes: smartWindowToSend(form), ...recoveryMember(form) });
        await refresh();
        // The new queue opens on its detail page.
        if (created?.id) await openEdit(created.id);
        else closeForms();
        setTableMessage('Queue created.');
        return;
      } else if (detail) {
        const saved = await updateQueue(detail.id, { name: form.name.trim(), cycleExecution: form.cycleExecution, pauseWhenIdle: form.pauseWhenIdle, idleThresholdSeconds: form.idleThresholdSeconds, emulatorInstanceName: form.emulatorInstanceName.trim() || null, emulatorInstanceIndex: form.emulatorInstanceIndex, resumeOnServiceStart: form.resumeOnServiceStart, smartScheduling: form.smartScheduling, smartSchedulingWindowMinutes: smartWindowToSend(form), ...recoveryMember(form) });
        // Feature 199: the stored settings are now the saved settings. The next save uses them (research R-006).
        if (saved) setForm((f) => ({ ...f, ...recoveryFormFromDto(saved.deviceRecovery) }));
        await refresh();
        // The detail page shows the saved values.
        await reloadDetail(detail.id);
        setSettingsOpen(false);
        setTableMessage('Queue updated.');
        return;
      }
      await refresh();
    } catch (err: any) {
      setQueueSaveResult({ kind: 'error', message: err?.message ?? 'Failed to save queue' });
    } finally {
      setSubmitting(false);
    }
  };

  const runAction = async (id: string, action: (id: string) => Promise<unknown>, successMessage?: string) => {
    try {
      setTableError(undefined);
      await action(id);
      await refresh();
      if (detail?.id === id) await reloadDetail(id);
      if (successMessage) setTableMessage(successMessage);
    } catch (err: any) {
      // Start/stop request errors (e.g. 409 already_running) surface here; the run's own
      // pass/fail outcome is recorded in the Execution logs.
      setTableError(err?.message ?? 'Action failed');
    }
  };

  const handleDuplicate = async (name: string, emulator: DuplicateQueueEmulator) => {
    if (!duplicateSource) return;
    try {
      await duplicateQueue(duplicateSource.id, { name, ...emulator });
      setDuplicateSource(undefined);
      setDuplicateError(undefined);
      setTableMessage(`Queue "${name}" duplicated successfully.`);
      await refresh();
    } catch (err: any) {
      // Keep the dialog open on rejection (e.g. unchanged name) so the user can correct it
      // without losing their place, instead of surfacing this at the page-level tableError.
      setDuplicateError(err instanceof ApiError ? err.message : err?.message ?? 'Failed to duplicate queue');
    }
  };

  const onAddEntry = async (sequenceId: string) => {
    if (!detail) return;
    const newEntry = await addQueueEntry(detail.id, sequenceId);
    setEntrySchedule((prev) => ({ ...prev, [newEntry.entryId]: { scheduleType: 'OncePerRun' as ScheduleType, timerTimeOfDay: '' } }));
    await reloadDetail(detail.id);
    await refresh();
  };

  const onRemoveEntry = async (entryId: string) => {
    if (!detail) return;
    await removeQueueEntry(detail.id, entryId);
    setEntrySchedule((prev) => {
      const next = { ...prev };
      delete next[entryId];
      return next;
    });
    await reloadDetail(detail.id);
    await refresh();
  };

  // Reflect a drag reorder/reassign immediately: reorder the working entries into the new
  // canonical order and apply the new schedule map (cross-area reassignment persists on save).
  const onReorderAndReassign = (next: SchedulingAreasState) => {
    setEntrySchedule(next.schedule);
    setDetail((prev) => {
      if (!prev) return prev;
      const byId = new Map(prev.entries.map((e) => [e.entryId, e]));
      const reordered = next.orderedEntryIds
        .map((id) => byId.get(id))
        .filter((e): e is QueueDetailDto['entries'][number] => Boolean(e));
      return { ...prev, entries: reordered };
    });
  };

  /**
   * Records the values one entry supplies (feature 078). Held in the working schedule map and
   * persisted by the next template save, matching how the schedule fields already behave.
   */
  const onParameterValuesChange = (entryId: string, values: ParameterBinding[]) => {
    setEntrySchedule((prev) => ({
      ...prev,
      [entryId]: { ...(prev[entryId] ?? { scheduleType: 'OncePerRun', timerTimeOfDay: '' }), parameterValues: values },
    }));
  };

  const handleSaveTemplate = async (name: string, overwrite: boolean) => {
    if (!detail) return;
    // Order-aware save: persist the current linear order to the runtime queue first, then build
    // the template entries in that exact order so the positional reload restore stays correct.
    const orderedSequenceIds = detail.entries.map((e) => e.sequenceId);
    const orderedSchedules = detail.entries.map(
      (e) => entrySchedule[e.entryId] ?? { scheduleType: 'OncePerRun' as ScheduleType, timerTimeOfDay: '' }
    );
    await replaceQueueEntries(detail.id, orderedSequenceIds);
    const refreshed = await getQueue(detail.id);
    // replaceQueueEntries regenerates entryIds: re-key the schedule onto the new entries by position.
    const rekeyed: Record<string, EntrySchedule> = {};
    refreshed.entries.forEach((e, i) => {
      rekeyed[e.entryId] = orderedSchedules[i] ?? { scheduleType: 'OncePerRun', timerTimeOfDay: '' };
    });
    const entries = buildTemplateSaveEntries(
      refreshed.entries.map((e, i) => ({ sequenceId: e.sequenceId, schedule: orderedSchedules[i] }))
    );
    const saved = await saveQueueTemplate({ name, entries, overwrite });
    await setQueueTemplateLink(detail.id, saved.id);
    setDetail(refreshed);
    setEntrySchedule(rekeyed);
    setAssociatedTemplateName(name);
    setTemplateSaveResult({ kind: 'success', message: `Template "${name}" saved successfully.` });
  };

  const applyLoad = async (name: string, sequenceIds: string[], templateId: string, tplEntries?: QueueTemplateEntryDto[]) => {
    if (!detail) return;
    try {
      await replaceQueueEntries(detail.id, sequenceIds);
      await setQueueTemplateLink(detail.id, templateId);
      setAssociatedTemplateName(name);
      setTableMessage(`Template "${name}" loaded.`);
      const refreshed = await getQueue(detail.id);
      setDetail(refreshed);
      if (tplEntries) {
        setEntrySchedule(buildScheduleFromTemplateEntries(refreshed.entries.map((e) => e.entryId), tplEntries));
      }
      await refresh();
    } catch (err: any) {
      setTableError(err instanceof ApiError ? err.message : err?.message ?? 'Failed to load template');
    }
  };

  const handleLoadTemplate = async (templateId: string) => {
    if (!detail) return;
    const tpl = await getQueueTemplate(templateId);
    const sequenceIds = tpl.entries.map((e) => e.sequenceId);
    if (detail.entries.length > 0) {
      setPendingLoad({ name: tpl.name, sequenceIds, templateId: tpl.id, templateEntries: tpl.entries });
    } else {
      await applyLoad(tpl.name, sequenceIds, tpl.id, tpl.entries);
    }
  };

  const handleReload = async () => {
    if (!detail || !associatedTemplateName || detail.status === 'Running') return;
    try {
      const templates = await listQueueTemplates();
      const match = templates.find(
        (t) => t.name.toLowerCase() === associatedTemplateName.toLowerCase()
      );
      if (!match) {
        setTableError(`Template "${associatedTemplateName}" is no longer available.`);
        return;
      }
      const tpl = await getQueueTemplate(match.id);
      const templateSeqIds = tpl.entries.map((e) => e.sequenceId);
      const currentSeqIds = detail.entries.map((e) => e.sequenceId);
      if (sameSequenceOrder(currentSeqIds, templateSeqIds)) return; // nothing to discard, no prompt
      if (detail.entries.length > 0) {
        setPendingReload({ name: tpl.name, sequenceIds: templateSeqIds, templateId: match.id, templateEntries: tpl.entries });
      } else {
        await applyLoad(tpl.name, templateSeqIds, match.id, tpl.entries);
      }
    } catch (err: any) {
      setTableError(err instanceof ApiError ? err.message : err?.message ?? 'Failed to reload template');
    }
  };

  const handleLinkGame = async (gameId: string) => {
    if (!detail) return;
    try {
      const updated = await setQueueGameLink(detail.id, gameId);
      setDetail(updated);
      await refresh();
    } catch (err: any) {
      setTableError(err?.message ?? 'Failed to link game');
    }
  };

  const handleUnlinkGame = async () => {
    if (!detail) return;
    try {
      const updated = await setQueueGameLink(detail.id, null);
      setDetail(updated);
      await refresh();
    } catch (err: any) {
      setTableError(err?.message ?? 'Failed to unlink game');
    }
  };

  // Replace/reload confirmation shown inline within the template controls (where the picker was).
  const templateConfirm = pendingLoad
    ? {
        title: 'Replace queue entries',
        message: "Loading this template will replace the queue's current entries.",
        confirmText: 'Replace',
        onCancel: () => setPendingLoad(undefined),
        onConfirm: () => {
          const p = pendingLoad;
          setPendingLoad(undefined);
          if (p) void applyLoad(p.name, p.sequenceIds, p.templateId, p.templateEntries);
        },
      }
    : pendingReload
      ? {
          title: 'Reload template',
          message: "Reloading will replace the queue's current entries with the template's.",
          confirmText: 'Reload',
          onCancel: () => setPendingReload(undefined),
          onConfirm: () => {
            const p = pendingReload;
            setPendingReload(undefined);
            if (p) void applyLoad(p.name, p.sequenceIds, p.templateId, p.templateEntries);
          },
        }
      : undefined;

  const panelOpen = creating || Boolean(detail);
  const visibleQueues = filterQueues(queues, filterName, filterStatus, monitors);

  // Reads the list again (status, pause state) and the monitor of each running queue. A failed call keeps the old data.
  const pollQueues = useCallback(async () => {
    try {
      const overview = await loadQueueOverview();
      setQueues(overview.queues);
      setMonitors(overview.monitors);
    } catch {
      // Keep the rows on screen. The next poll tries again.
    }
  }, []);

  usePolling(() => { void pollQueues(); }, {
    intervalMs: LIST_POLL_INTERVAL_MS,
    enabled: !panelOpen && queues.some((q) => q.status === 'Running'),
  });

  const messages = (
    <>
      {tableMessage && <div className="form-hint" role="status">{tableMessage}</div>}
      {tableError && <div className="form-error" role="alert">{tableError}</div>}
      {openError && <div className="form-error" role="alert">{openError}</div>}
    </>
  );

  /** The messages of the settings page: a save error and a form error. */
  const settingsMessages = (
    <>
      {queueSaveResult && (queueSaveResult.kind === 'success'
        ? <div className="form-hint" role="status">{queueSaveResult.message}</div>
        : <div className="form-error" role="alert">{queueSaveResult.message}</div>)}
      {formError && <div className="form-error" role="alert">{formError}</div>}
    </>
  );

  const settingsDirty = JSON.stringify(form) !== JSON.stringify(initialForm);

  const startMessage = 'Queue started — see Execution logs for progress and the run outcome.';

  /** The props that the detail page needs for the actions of the header and the menu. */
  const detailActions = detail
    ? {
        onBack: () => requestLeave(closeForms),
        onSettings: () => requestLeave(openSettings),
        onStart: () => void runAction(detail.id, startQueue, startMessage),
        onStop: () => void runAction(detail.id, stopQueue, 'Queue stopped.'),
        onDuplicate: () => { setDuplicateError(undefined); setDuplicateSource(detail); },
        onReloadFromTemplate: () => void handleReload(),
        onUnlinkGame: () => void handleUnlinkGame(),
        onDelete: () => setDeleteTarget({ id: detail.id, name: detail.name }),
        onChanged: () => void refresh(),
        onOpenMonitor: onOpenMonitor ? (sessionId: string) => onOpenMonitor(sessionId, detail.id) : undefined,
        onReturnToEditor: async () => {
          // The run has ended (or the operator chose to leave the monitor): reload the queue so
          // the page flips back to the stopped detail and the overview row reflects the stopped status.
          await refresh();
          await openEdit(detail.id);
        },
      }
    : undefined;

  return (
    <section>
      {!panelOpen && (
        <>
          <PageHeader
            title="Queues"
            actions={<Button variant="primary" icon="add" onClick={openCreate}>Create queue</Button>}
          />
          {(tableMessage || tableError || openError) && <div className="ui-message-area">{messages}</div>}
          {queues.length > 0 && (
            <div className="ui-filter-bar">
              <input
                type="search"
                aria-label="Filter by name"
                placeholder="Filter by name"
                value={filterName}
                onChange={(e) => setFilterName(e.target.value)}
              />
              <select aria-label="Status" value={filterStatus} onChange={(e) => setFilterStatus(e.target.value as QueueStatusFilter)}>
                {QUEUE_STATUS_FILTER_OPTIONS.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
              </select>
            </div>
          )}
          <ListView<QueueDto>
            mode="desktop"
            ariaLabel="Queues table"
            tableClassName="queues-table"
            rowClassName="queues-row"
            columns={queueColumns(monitors)}
            rows={visibleQueues}
            getRowKey={(q) => q.id}
            onRowClick={(q) => void openEdit(q.id)}
            actionsColumn={{ header: 'Actions', width: 184 }}
            renderActions={(q) => (
              <QueueRowActions
                queue={q}
                onStart={(id) => void runAction(id, startQueue, startMessage)}
                onStop={(id) => void runAction(id, stopQueue, 'Queue stopped.')}
                onEdit={(id) => void openEdit(id)}
                onDuplicate={() => { setDuplicateError(undefined); setDuplicateSource(q); }}
                onDelete={() => setDeleteTarget({ id: q.id, name: q.name })}
                onChanged={() => void pollQueues()}
                onError={setTableError}
              />
            )}
            state={
              loading && queues.length === 0
                ? { kind: 'loading' }
                : queues.length === 0
                  ? { kind: 'empty', text: 'No queues found.' }
                  : visibleQueues.length === 0
                    ? { kind: 'empty', text: 'No queues agree with the filters.' }
                    : 'ready'
            }
          />
        </>
      )}

      {creating && (
        <QueueSettingsPage
          mode="create"
          value={form}
          onChange={setForm}
          fieldErrors={fieldErrors}
          submitting={submitting}
          dirty={settingsDirty}
          messages={<>{settingsMessages}{messages}</>}
          onCancel={closeForms}
          onSubmit={() => void submitForm()}
        />
      )}

      {detail && !creating && settingsOpen && (
        <QueueSettingsPage
          mode="edit"
          queueName={detail.name}
          value={form}
          onChange={setForm}
          fieldErrors={fieldErrors}
          submitting={submitting}
          running={detail.status === 'Running'}
          dirty={settingsDirty}
          messages={<>{settingsMessages}{messages}</>}
          gameControls={(
            <QueueGameControls
              linkedGameId={detail.linkedGameId}
              linkedGameName={detail.linkedGameName}
              onLink={(gameId) => void handleLinkGame(gameId)}
            />
          )}
          onCancel={closeSettings}
          onSubmit={() => void submitForm()}
        />
      )}

      {detail && detailActions && !creating && !settingsOpen && detail.status === 'Running' && (
        <RunningQueueEditor
          key={`${detail.id}-${startedDuringEdit ? 'carried' : 'template'}`}
          queue={detail}
          sequences={sequences}
          carried={startedDuringEdit ? { entries: detail.entries, schedule: entrySchedule } : undefined}
          onTemplateSaved={() => setTemplateSavedTick((tick) => tick + 1)}
          onSaveStateChange={setSaveState}
          onLinked={() => void reloadDetail(detail.id).then(refresh)}
          layout={(parts) => (
            <QueueDetail
              detail={detail}
              messages={messages}
              sequences={parts.sequences}
              template={parts.template}
              templateRefreshKey={templateSavedTick}
              {...detailActions}
            />
          )}
        />
      )}

      {detail && detailActions && !creating && !settingsOpen && detail.status !== 'Running' && (
        <QueueDetail
          detail={detail}
          messages={messages}
          sequences={(
            <QueueSchedulingAreas
              // Feature 184: this queue does not run, so each row shows Run next off, with the reason.
              runNext={{ queueRunning: false }}
              entries={detail.entries}
              sequences={sequences}
              onAdd={(sid) => void onAddEntry(sid)}
              onRemove={(eid) => void onRemoveEntry(eid)}
              entrySchedule={entrySchedule}
              onReorderAndReassign={onReorderAndReassign}
              onTimerTimeChange={(eid, t) => setEntrySchedule((prev) => ({ ...prev, [eid]: { ...prev[eid] ?? { scheduleType: 'Timer', timerTimeOfDay: '' }, timerTimeOfDay: t } }))}
              onTimerModeChange={(eid, mode) => setEntrySchedule((prev) => ({ ...prev, [eid]: { ...prev[eid] ?? { scheduleType: 'Timer', timerTimeOfDay: '' }, timerMode: mode } }))}
              onTimerRelativeOffsetChange={(eid, offset) => setEntrySchedule((prev) => ({ ...prev, [eid]: { ...prev[eid] ?? { scheduleType: 'Timer', timerTimeOfDay: '' }, timerMode: 'relative', timerRelativeOffset: offset } }))}
              onToggleEnabled={(eid, en) => setEntrySchedule((prev) => ({ ...prev, [eid]: { ...prev[eid] ?? { scheduleType: 'OncePerRun', timerTimeOfDay: '' }, enabled: en } }))}
              onParameterValuesChange={onParameterValuesChange}
            />
          )}
          template={(
            <QueueTemplateControls
              associatedTemplateName={associatedTemplateName}
              associatedTemplateId={detail.linkedTemplateId ?? undefined}
              status={detail.status}
              onSaveTemplate={handleSaveTemplate}
              onLoadTemplate={(id) => void handleLoadTemplate(id)}
              pendingConfirm={templateConfirm}
              saveResult={templateSaveResult}
            />
          )}
          {...detailActions}
        />
      )}

      <DuplicateQueueModal
        open={Boolean(duplicateSource)}
        sourceName={duplicateSource?.name ?? ''}
        suggestedName={`${duplicateSource?.name ?? ''} (copy)`}
        sourceEmulator={{
          emulatorSerial: duplicateSource?.emulatorSerial ?? '',
          emulatorInstanceName: duplicateSource?.emulatorInstanceName ?? null,
          emulatorInstanceIndex: duplicateSource?.emulatorInstanceIndex ?? null,
        }}
        error={duplicateError}
        onCancel={() => { setDuplicateSource(undefined); setDuplicateError(undefined); }}
        onConfirm={(name, emulator) => void handleDuplicate(name, emulator)}
      />

      <ConfirmDialog
        open={Boolean(pendingLeave)}
        title="Leave the page?"
        message="Some edits are not saved. Leave the page?"
        confirmText="Leave"
        cancelText="Stay"
        onCancel={() => setPendingLeave(undefined)}
        onConfirm={() => {
          const action = pendingLeave;
          setPendingLeave(undefined);
          action?.();
        }}
      />

      <ConfirmDialog
        open={Boolean(deleteTarget)}
        title={`Delete queue ${deleteTarget?.name ?? ''}?`}
        message="The queue and its settings are deleted. You cannot undo this."
        confirmText="Delete"
        danger
        busy={deleteBusy}
        onCancel={() => setDeleteTarget(undefined)}
        onConfirm={async () => {
          if (!deleteTarget) return;
          setDeleteBusy(true);
          try {
            await deleteQueue(deleteTarget.id);
            if (detail?.id === deleteTarget.id) closeForms();
            setDeleteTarget(undefined);
            setTableMessage('Queue deleted successfully.');
            await refresh();
          } catch (err: any) {
            setDeleteTarget(undefined);
            if (err instanceof ApiError && err.status === 409) {
              setTableError(err.message || 'Stop the queue before deleting.');
            } else {
              setTableError(err?.message ?? 'Failed to delete queue');
            }
          } finally {
            setDeleteBusy(false);
          }
        }}
      />
    </section>
  );
};
